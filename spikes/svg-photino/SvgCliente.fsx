// Lado do script do spike SVG: init / apply / onEvent, por socket, JSON por linha.
// Mesma semantica de conexao do Bancada.Client: conecta na primeira chamada,
// reconecta sozinho se cair. Ao (re)conectar, reenvia o ultimo init — um host
// novo nao conhece a cena.

module SvgCliente

open System
open System.IO
open System.Net.Sockets
open System.Text.Json
open System.Threading

/// Simbolo inline, desenhado numa casa unitaria (viewBox 0 0 1 1). Vence o
/// simbolo de mesmo id do arquivo de sprites: e' a sobrescrita pelo fsi.
type Simbolo = { id: string; svg: string }

/// Quem manda no tamanho: a janela ou a cena.
type Tamanho =
    /// a cena se estica ate a janela, sem distorcer
    | Ajustar
    /// pixels por casa: a janela segue a cena (24 x 13.5 com Bloco 48 = 1152x648)
    | Bloco of int

/// Declaracao completa da cena. Os arquivos sao do SCRIPT: o host so serve
/// `assets` (caminho absoluto) e vigia a pasta. Parta de `cenaPadrao`.
type Cena =
    { colunas: float           // casas; pode ser fracao: a ultima sai cortada
      linhas: float
      tamanho: Tamanho
      assets: string           // pasta servida como app://localhost/assets/
      sprite: string           // arquivo de <symbol>, relativo a assets ("" = nenhum)
      css: string list         // folhas de estilo, relativas a assets
      simbolos: Simbolo list }

/// { cenaPadrao with colunas = ...; linhas = ...; assets = ... }: campo novo em
/// Cena nao quebra os scripts. Os tres sao obrigatorios: `init` confere.
let cenaPadrao =
    { colunas = 0.; linhas = 0.; tamanho = Ajustar; assets = ""
      sprite = "sprite.svg"; css = [ "tema.css" ]; simbolos = [] }

/// Estilo de um item. Chega ao desenho por HERANCA: um valor escrito dentro do
/// <symbol> (fill="gold") vence o do item. Para o item mandar, o simbolo usa
/// var(--cor, inherit): aceita Var e Fill/Stroke, e Var vence (tabela no README).
type Estilo =
    | Fill of string
    | Stroke of string
    | StrokeWidth of float
    | Opacity of float
    /// variavel CSS, sem os hifens: Var ("cor", "tomato") -> --cor: tomato
    | Var of nome: string * valor: string
    /// classe do tema.css: animacoes e temas
    | Classe of string
    /// saida de emergencia: qualquer propriedade CSS (menos transform, que e' a posicao)
    | Css of propriedade: string * valor: string

/// Instancia de um simbolo. `k` e' a identidade estavel entre frames.
type Item = { k: string; s: string; x: float; y: float; estilo: Estilo list }

let PORT =
    match Environment.GetEnvironmentVariable "SVG_PORT" with
    | null | "" -> 5578
    | p -> int p

let private trava = obj ()
let mutable private conn : StreamWriter option = None
let mutable private ultimoInit : string option = None
let private handlers = ResizeArray<string -> unit>()
let private sondas = ResizeArray<string -> unit>()

let private ler (r: StreamReader) =
    try
        let mutable linha = r.ReadLine()
        while not (isNull linha) do
            let raiz = JsonDocument.Parse(linha).RootElement
            match raiz.GetProperty("t").GetString() with
            | "tecla" ->
                let k = raiz.GetProperty("k").GetString()
                for h in lock trava (fun () -> handlers.ToArray()) do h k
            | "sonda" ->
                let usos =
                    [ for u in raiz.GetProperty("usos").EnumerateArray() ->
                        let p (n: string) = u.GetProperty(n).ToString()
                        sprintf "%-28s classe=%-6s bbox=%-5s --cor=%s estilo=[%s]" (p "href") (p "classe") (p "bbox") (p "cor") (p "estilo") ]
                    |> String.concat "\n"
                for h in lock trava (fun () -> let a = sondas.ToArray() in sondas.Clear(); a) do h usos
            | _ -> ()
            linha <- r.ReadLine()
    with _ -> ()
    lock trava (fun () -> conn <- None)

let private conectado () =
    lock trava (fun () ->
        match conn with
        | Some w -> Some w
        | None ->
            try
                let tcp = new TcpClient("127.0.0.1", PORT)
                let s = tcp.GetStream()
                let w = new StreamWriter(s, AutoFlush = true)
                Thread((fun () -> ler (new StreamReader(s))), IsBackground = true).Start()
                ultimoInit |> Option.iter w.WriteLine
                conn <- Some w
                conn
            with :? SocketException ->
                eprintfn "Bancada SVG nao encontrada em 127.0.0.1:%d — abra-a: dotnet fsi spikes/svg-photino/Host.fsx" PORT
                None)

let private envia (s: string) =
    match conectado () with
    | Some w -> try lock trava (fun () -> w.WriteLine s) with _ -> lock trava (fun () -> conn <- None)
    | None -> ()

/// Declara (ou redeclara) a cena inteira. Reenviar com outros `simbolos`
/// troca o desenho de todas as instancias, sem frame novo.
let init (c: Cena) =
    // falha aqui, no script: no host, uma cena invalida derrubaria a janela
    if not (c.colunas > 0. && c.linhas > 0.) then failwith $"Cena: colunas e linhas devem ser > 0 ({c.colunas} x {c.linhas})"
    if not (Directory.Exists c.assets) then failwith $"Cena: pasta de assets nao encontrada: '{c.assets}'"
    let bloco =
        match c.tamanho with
        | Ajustar -> 0
        | Bloco px when px > 0 -> px
        | Bloco px -> failwith $"Cena: Bloco deve ser > 0 ({px})"
    let viewBox = "0 0 " + string c.colunas + " " + string c.linhas      // `string`: sempre com ponto
    let s = JsonSerializer.Serialize {| t = "init"; viewBox = viewBox; bloco = bloco; assets = c.assets; sprite = c.sprite
                                        css = c.css; simbolos = c.simbolos |}
    ultimoInit <- Some s
    envia s

/// Classes e texto CSS de uma lista de estilos. `string` de float e' invariante:
/// 0.8 nunca vira "0,8" numa maquina em pt-BR.
let private traduzir (estilos: Estilo list) =
    let classes = estilos |> List.choose (function Classe c -> Some c | _ -> None)
    let css =
        estilos |> List.choose (function
            | Fill v         -> Some $"fill: {v}"
            | Stroke v       -> Some $"stroke: {v}"
            | StrokeWidth v  -> Some ("stroke-width: " + string v)
            | Opacity v      -> Some ("opacity: " + string v)
            | Var (nome, v)  -> Some $"--{nome}: {v}"
            | Css (prop, v)  -> Some $"{prop}: {v}"
            | Classe _       -> None)
    String.concat " " classes, String.concat "; " css

/// Lista COMPLETA dos itens visiveis; o host faz o diff por chave.
let apply (itens: Item list) =
    let itens =
        [ for i in itens ->
            let c, st = traduzir i.estilo
            {| k = i.k; s = i.s; x = i.x; y = i.y; c = c; st = st |} ]
    envia (JsonSerializer.Serialize {| t = "apply"; itens = itens |})

/// Teclas brutas (nomes do JS: "ArrowLeft", "ArrowRight", " "...). Devolve o
/// IDisposable da inscricao.
let onEvent (h: string -> unit) : IDisposable =
    lock trava (fun () -> handlers.Add h)
    conectado () |> ignore
    { new IDisposable with member _.Dispose() = lock trava (fun () -> handlers.Remove h |> ignore) }

/// Diagnostico, fora do contrato: cada <use> como o WebKit o tem agora.
/// bbox 0x0 = o simbolo nao carregou.
let sonda () =
    let pronto = new ManualResetEventSlim(false)
    let mutable r = "(sem resposta)"
    lock trava (fun () -> sondas.Add(fun s -> r <- s; pronto.Set()))
    envia """{"t":"sonda"}"""
    pronto.Wait 3000 |> ignore
    r
