// Spike: host da Bancada em Photino, com cena SVG (<symbol> + <use>).
// Paralelo ao host/App.fsx (Eto); NAO usa o Bancada.Client nem o protocolo
// binario — mensagens sao JSON por linha, para o spike nao exigir bump.
//
//   dotnet fsi spikes/svg-photino/Host.fsx      (SVG_PORT troca a porta, padrao 5578)
//
// A pagina vem de app://localhost/ (esquema proprio): <use href="assets/x.svg#id">
// externo so carrega da mesma origem, e LoadRawString deixa a pagina sem origem.
//   app://localhost/cena.html    -> esta pasta (a camada JS e' do host)
//   app://localhost/assets/...   -> a pasta que o SCRIPT declarou no init
//
// O host so le os campos de que precisa (t, assets); o resto da linha vai cru
// ao webview. Vigia duas coisas:
//   cena.html (do host)        -> recarrega a pagina; o "pronto" puxa o replay
//   *.css / *.svg (do script)  -> troca so o <link> / os href, sem reload

// Pop!_OS 22.04 (glibc 2.35): dotnet fsi --define:WEBKIT40 Host.fsx  (ver CONTINUACAO.md)
#if WEBKIT40
#r "nuget: Photino.NET, 3.2.3"
#else
#r "nuget: Photino.NET, 4.0.16"
#endif

open System
open System.IO
open System.Net
open System.Net.Sockets
open System.Text.Json
open System.Threading
open Photino.NET

let PORT =
    match Environment.GetEnvironmentVariable "SVG_PORT" with
    | null | "" -> 5578
    | p -> int p

// estado do HOST (nao do JS): o que for preciso para reconstruir a pagina
let mutable private ultimoInit : string option = None
let mutable private ultimoApply : string option = None
let mutable private assets : string option = None
let mutable private paraCliente : string -> unit = ignore

let janela =
    PhotinoWindow()
        .SetLogVerbosity(0)            // PRIMEIRO: senao loga cada chamada (inclusive as Set* abaixo) no stdout
        .SetTitle("Bancada SVG (spike)")
        .SetUseOsDefaultSize(false)
        .SetSize(640, 160)
        .SetDevToolsEnabled(true)      // botao direito > Inspecionar

// de fora da thread de UI, sempre por Invoke (que devolve a janela: API fluente)
let private paraJs (s: string) = janela.Invoke(fun () -> janela.SendWebMessage s |> ignore) |> ignore

// ---- app:// ----
let private tipo (f: string) =
    match Path.GetExtension f with
    | ".html" -> "text/html" | ".css" -> "text/css" | ".svg" -> "image/svg+xml" | _ -> "application/octet-stream"

/// so serve de dentro de `raiz`: "../" no caminho nao escapa da pasta
let private dentroDe (raiz: string) (rel: string) =
    let raiz = Path.GetFullPath raiz + string Path.DirectorySeparatorChar
    let f = Path.GetFullPath(Path.Combine(raiz, rel))
    if f.StartsWith raiz && File.Exists f then Some f else None

let private resolver (url: string) =
    match Uri(url).AbsolutePath.TrimStart '/' with
    | rel when rel.StartsWith "assets/" -> assets |> Option.bind (fun a -> dentroDe a (rel.Substring 7))
    | rel -> dentroDe __SOURCE_DIRECTORY__ rel

janela.RegisterCustomSchemeHandler("app", PhotinoWindow.NetCustomSchemeDelegate(fun _ _ url contentType ->
    match resolver url with
    | Some f -> contentType <- tipo f; new MemoryStream(File.ReadAllBytes f) :> Stream   // le inteiro: nao prende o arquivo
    | None -> eprintfn "app:// nao encontrado: %s" url; contentType <- "text/plain"; new MemoryStream() :> Stream)) |> ignore

janela.RegisterWebMessageReceivedHandler(EventHandler<string>(fun _ msg ->
    if msg.Contains "\"t\":\"pronto\"" then
        // pagina (re)carregada: ja estamos na thread de UI
        for m in [ultimoInit; ultimoApply] |> List.choose id do janela.SendWebMessage m |> ignore
    elif msg.StartsWith "{\"t\":\"erro\"" then
        // ex.: sprite.svg malformado. E' do host: nao vai para o script
        eprintfn "%s" (JsonDocument.Parse(msg).RootElement.GetProperty("msg").GetString())
    else
        paraCliente msg)) |> ignore

// ---- vigias ----
let private vigiar pasta filtro (acao: string -> unit) =
    let v = new FileSystemWatcher(pasta, filtro, EnableRaisingEvents = true)
    let disparar (e: FileSystemEventArgs) = Thread.Sleep 50; acao e.Name   // editores gravam em etapas
    v.Changed.Add disparar; v.Created.Add disparar; v.Renamed.Add disparar
    v

let mutable private vigiaAssets : IDisposable option = None

let private vigiarAssets pasta =
    vigiaAssets |> Option.iter _.Dispose()
    vigiaAssets <-
        Some (vigiar pasta "*.*" (fun nome ->
            match Path.GetExtension nome with
            | ".css" -> paraJs """{"t":"recarrega-css"}""";    printfn "%s: estilos trocados" nome
            | ".svg" -> paraJs """{"t":"recarrega-sprite"}"""; printfn "%s: simbolos recarregados" nome
            | _ -> ()) :> IDisposable)

// ---- tamanho ----
/// `bloco` > 0 no init: a area util da janela fica do tamanho exato da cena.
/// Com o tiling ligado quem manda e' o gerenciador de janelas (ver README)
let private ajustarJanela (init: JsonElement) =
    match init.TryGetProperty "bloco", init.TryGetProperty "viewBox" with
    | (true, b), (true, vb) when b.GetInt32() > 0 ->
        let n = vb.GetString().Split([| ' '; ',' |], StringSplitOptions.RemoveEmptyEntries)
        let px (s: string) = Double.Parse(s, Globalization.CultureInfo.InvariantCulture) * float (b.GetInt32()) |> ceil |> int
        let w, h = px n[2], px n[3]
        janela.Invoke(fun () -> janela.SetSize(w, h) |> ignore) |> ignore
        printfn "cena: %dx%d px" w h
    | _ -> ()

// ---- socket ----
let private atender (tcp: TcpClient) =
    printfn "cliente conectado"
    let s = tcp.GetStream()
    let r = new StreamReader(s)
    let w = new StreamWriter(s, AutoFlush = true)
    paraCliente <- fun m -> try lock w (fun () -> w.WriteLine m) with _ -> ()
    try
        try
            let mutable linha = r.ReadLine()
            while not (isNull linha) do
                let raiz = JsonDocument.Parse(linha).RootElement
                match raiz.GetProperty("t").GetString() with
                | "init" ->
                    ultimoInit <- Some linha
                    ajustarJanela raiz
                    match raiz.TryGetProperty "assets" with
                    | true, a when a.ValueKind = JsonValueKind.String && assets <> Some (a.GetString()) ->
                        assets <- Some (a.GetString())
                        vigiarAssets (a.GetString())
                        printfn "assets: %s" (a.GetString())
                    | _ -> ()
                | "apply" -> ultimoApply <- Some linha
                | _ -> ()
                paraJs linha
                linha <- r.ReadLine()
        with :? IOException -> ()
    finally
        paraCliente <- ignore
        tcp.Dispose()
        printfn "cliente desconectou"

let private servir () =
    let l = new TcpListener(IPAddress.Loopback, PORT)
    l.Start()
    printfn "Bancada SVG escutando em 127.0.0.1:%d" PORT
    while true do atender (l.AcceptTcpClient())     // um cliente por vez, como o host Eto

// o socket so sobe com a janela nativa criada: antes disso o Invoke nao tem alvo
janela.RegisterWindowCreatedHandler(EventHandler(fun _ _ ->
    Thread(servir, IsBackground = true).Start()
    vigiar __SOURCE_DIRECTORY__ "cena.html" (fun _ ->
        janela.Invoke(fun () -> janela.Load(Uri "app://localhost/cena.html") |> ignore) |> ignore
        printfn "cena.html recarregada") |> ignore)) |> ignore

// Load(Uri ...): a sobrecarga com string trata o argumento como caminho de arquivo
janela.Load(Uri "app://localhost/cena.html") |> ignore
janela.WaitForClose()
