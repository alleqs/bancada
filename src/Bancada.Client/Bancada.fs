module Bancada
// =====================================================================
// Bancada — protocolo + cliente, num arquivo so (e' o que um dia vira o
// "pacote" nuget/paket: o script so precisa de #load daqui).
//
// BCL pura: sem NuGet, sem toolkit. E' condicao, nao acaso — o script roda
// na PROPRIA sessao fsi do usuario (modo servidor, BANCADA.md §4) e nao
// pode arrastar GUI para dentro dela: compilar contra Eto custa 6,6s, e
// eliminar esse custo e' metade da razao de ser da Bancada.
//
// Linhagem da API: `apply`/`onEvent` seguem a forma do GnuplotDisplay do
// repo charting (`send`/`listenKeys`) — handler -> IDisposable e' de
// proposito a assinatura de uma subscricao Elmish, e serve igual a
// agentes/AsyncSeq. Um `init` explicito (declaracao de layout) entra com o
// designer (M4); por ora o PRIMEIRO Frame declara os slots.
//
// Codec BINARIO (BinaryWriter/Reader), nao JSON/texto: um Frame carrega
// matriz densa de pixels, e a licao "Custo de ASCII" do charting mediu o
// consumidor 23x mais lento parseando texto decimal. Os dois lados sao
// .NET, entao o par BinaryWriter/BinaryReader JA E' o codec (strings UTF8
// com prefixo de tamanho, ints little-endian).
// =====================================================================
open System
open System.IO
open System.Net
open System.Net.Sockets
open System.Threading

// ---- vocabulario FECHADO que a Bancada sabe desenhar sem conhecer dominio ----

type Slot =
    | Image of palette: (int * int * int)[] * pixels: byte[,]
    | Table of (string * string) list
    | Text  of string

type ParaBancada =
    | Frame    of Map<string, Slot>                     // slots nomeados
    | Step     of idx: int * label: string * changed: string list
    | BreakHit of id: int * label: string * locals: string

type DaBancada =
    | Tecla    of string      // notacao de Eto.Forms.Keys: "Right", "Space", "Z"...
    | Dispatch of string
    | TravelTo of int
    | Resume   of int
    | Reload

let PORT =
    match Environment.GetEnvironmentVariable "BANCADA_PORT" with
    | null | "" -> 5577
    | s -> int s

// ---- codec ----

module Wire =

    let private writeSlot (w: BinaryWriter) = function
        | Image (pal, px) ->
            w.Write 1uy
            w.Write pal.Length
            for (r, g, b) in pal do
                w.Write (byte r); w.Write (byte g); w.Write (byte b)
            let h, wd = Array2D.length1 px, Array2D.length2 px
            w.Write h
            w.Write wd
            let flat = Array.zeroCreate<byte> (h * wd)
            Buffer.BlockCopy(px, 0, flat, 0, flat.Length)   // Array2D e' row-major contiguo
            w.Write flat
        | Table kvs ->
            w.Write 2uy
            w.Write (List.length kvs)
            for (k, v) in kvs do w.Write k; w.Write v
        | Text s ->
            w.Write 3uy
            w.Write s

    let private readSlot (r: BinaryReader) =
        match r.ReadByte() with
        | 1uy ->
            let pal = Array.init (r.ReadInt32()) (fun _ ->
                let rr = int (r.ReadByte())
                let gg = int (r.ReadByte())
                let bb = int (r.ReadByte())
                rr, gg, bb)
            let h = r.ReadInt32()
            let wd = r.ReadInt32()
            // ReadBytes bloqueia ate juntar os h*wd bytes (ou EOF) — seguro em NetworkStream
            let flat = r.ReadBytes(h * wd)
            let px = Array2D.zeroCreate<byte> h wd
            Buffer.BlockCopy(flat, 0, px, 0, flat.Length)
            Image (pal, px)
        | 2uy ->
            Table [ for _ in 1 .. r.ReadInt32() ->
                        let k = r.ReadString()
                        let v = r.ReadString()
                        k, v ]
        | 3uy -> Text (r.ReadString())
        | t -> failwithf "Wire: tag de slot desconhecida: %d" t

    let writeParaBancada (w: BinaryWriter) (msg: ParaBancada) =
        match msg with
        | Frame slots ->
            w.Write 1uy
            w.Write (Map.count slots)
            for KeyValue (nome, slot) in slots do
                w.Write nome
                writeSlot w slot
        | Step (i, label, changed) ->
            w.Write 2uy
            w.Write i
            w.Write label
            w.Write (List.length changed)
            for c in changed do w.Write c
        | BreakHit (id, label, locals) ->
            w.Write 3uy
            w.Write id
            w.Write label
            w.Write locals
        w.Flush()

    let readParaBancada (r: BinaryReader) =
        match r.ReadByte() with
        | 1uy ->
            Frame (Map.ofList [ for _ in 1 .. r.ReadInt32() ->
                                    let nome = r.ReadString()
                                    nome, readSlot r ])
        | 2uy ->
            let i = r.ReadInt32()
            let label = r.ReadString()
            let changed = [ for _ in 1 .. r.ReadInt32() -> r.ReadString() ]
            Step (i, label, changed)
        | 3uy ->
            let id = r.ReadInt32()
            let label = r.ReadString()
            let locals = r.ReadString()
            BreakHit (id, label, locals)
        | t -> failwithf "Wire: tag ParaBancada desconhecida: %d" t

    let writeDaBancada (w: BinaryWriter) (msg: DaBancada) =
        match msg with
        | Tecla s    -> w.Write 1uy; w.Write s
        | Dispatch s -> w.Write 2uy; w.Write s
        | TravelTo i -> w.Write 3uy; w.Write i
        | Resume i   -> w.Write 4uy; w.Write i
        | Reload     -> w.Write 5uy
        w.Flush()

    let readDaBancada (r: BinaryReader) =
        match r.ReadByte() with
        | 1uy -> Tecla (r.ReadString())
        | 2uy -> Dispatch (r.ReadString())
        | 3uy -> TravelTo (r.ReadInt32())
        | 4uy -> Resume (r.ReadInt32())
        | 5uy -> Reload
        | t -> failwithf "Wire: tag DaBancada desconhecida: %d" t

// ---- cliente: o lado do SCRIPT ----
// Uma conexao por sessao, guardada no modulo — mesmo desenho do `gp` do
// GnuplotDisplay. Tudo thread-safe: `apply` pode vir do loop Elmish (pool),
// os eventos chegam numa thread de leitura propria.

let mutable private conn : (TcpClient * BinaryWriter) option = None
let mutable private everConnected = false
let private connLock = obj ()
let private handlers = ResizeArray<DaBancada -> unit>()

let private startReader (c: TcpClient) =
    let reader = new BinaryReader(c.GetStream())
    let t = Thread(fun () ->
        try
            while true do
                let msg = Wire.readDaBancada reader
                let hs = lock connLock (fun () -> handlers.ToArray())
                for h in hs do
                    try h msg with e -> eprintfn "Bancada: handler falhou: %s" e.Message
        with _ -> eprintfn "Bancada: conexao de leitura encerrada")
    t.IsBackground <- true
    t.Start()

/// Semantica de falha em dois tempos, de proposito:
///  - NUNCA conectou -> failwith com instrucao (erro de setup, falhe alto);
///  - JA esteve conectado e caiu -> devolve false e o chamador descarta o
///    frame: a Bancada pode ser fechada e reaberta sem derrubar o jogo, e a
///    proxima chamada reconecta (janela e sessao sobrevivem uma a outra —
///    e' o ponto do modo servidor).
let private ensureConnected () : bool =
    lock connLock (fun () ->
        match conn with
        | Some (c, _) when c.Connected -> true
        | _ ->
            try
                let c = new TcpClient()
                c.Connect(IPAddress.Loopback, PORT)
                conn <- Some (c, new BinaryWriter(new BufferedStream(c.GetStream(), 1 <<< 16)))
                everConnected <- true
                startReader c
                true
            with :? SocketException ->
                if everConnected then
                    false
                else
                    failwithf "Bancada nao encontrada em 127.0.0.1:%d — abra-a primeiro: dotnet fsi host/App.fsx, na raiz do repo Bancada (porta configuravel via BANCADA_PORT)" PORT)

/// Manda um ParaBancada (tipicamente um Frame). Analogo ao `send` do
/// GnuplotDisplay.
let apply (msg: ParaBancada) =
    if ensureConnected () then
        try
            lock connLock (fun () ->
                match conn with
                | Some (_, w) -> Wire.writeParaBancada w msg
                | None -> ())
        with e ->
            lock connLock (fun () -> conn <- None)
            eprintfn "Bancada: frame descartado (%s); tentando reconectar no proximo" e.Message

/// Inscreve um handler para eventos da Bancada (teclas etc.). Devolve o
/// IDisposable REAL da inscricao (convencao do CLAUDE.md) — encaixa direto
/// em Program.withSubscription.
let onEvent (handler: DaBancada -> unit) : IDisposable =
    ensureConnected () |> ignore
    lock connLock (fun () -> handlers.Add handler)
    { new IDisposable with
        member _.Dispose() = lock connLock (fun () -> handlers.Remove handler |> ignore) }

