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

/// Declaracao completa da cena. Os arquivos sao do SCRIPT: o host so serve
/// `assets` (caminho absoluto) e vigia a pasta.
type Cena =
    { viewBox: string
      assets: string           // pasta servida como app://localhost/assets/
      sprite: string           // arquivo de <symbol>, relativo a assets ("" = nenhum)
      css: string list         // folhas de estilo, relativas a assets
      simbolos: Simbolo list }

/// Instancia de um simbolo. `k` e' a identidade estavel entre frames; `c` e'
/// a classe CSS (o tema.css decide o que ela significa: cor, borda...).
type Item = { k: string; s: string; x: float; y: float; c: string }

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
                        sprintf "%-28s classe=%-6s bbox=%-5s --cor=%s" (p "href") (p "classe") (p "bbox") (p "cor") ]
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
    let s = JsonSerializer.Serialize {| t = "init"; viewBox = c.viewBox; assets = c.assets; sprite = c.sprite
                                        css = c.css; simbolos = c.simbolos |}
    ultimoInit <- Some s
    envia s

/// Lista COMPLETA dos itens visiveis; o host faz o diff por chave.
let apply (itens: Item list) = envia (JsonSerializer.Serialize {| t = "apply"; itens = itens |})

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
