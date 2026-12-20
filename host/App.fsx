#r "nuget: Bancada.Client, 0.1.1"
#r "nuget: Eto.Forms"
#r "nuget: Eto.Platform.Gtk"
#load "Bmp.fsx"
// #load "Bancada.fsx"

// =====================================================================
// Bancada (prototipo M0) — a JANELA-COMO-SERVICO.
//
// Processo dedicado e pre-compilavel: fica aberto, escuta na porta, e o
// script do usuario conecta A PARTIR DA PROPRIA SESSAO fsi (modo servidor,
// BANCADA.md §4). Consequencias que sao o proprio produto:
//  - o script nunca compila contra Eto (os 6,6s medidos somem);
//  - o onUIThread do script morre: toda a higiene de UI thread vive aqui,
//    resolvida UMA vez — a thread principal deste processo RODA o laco GTK,
//    entao nao ha Thread dedicada nem gtk_init fora de lugar;
//  - a janela sobrevive ao script (e vice-versa): fechar/reiniciar o fsi
//    nao queima nada, porque o Application singleton mora AQUI.
//
// Decode do frame (BMP -> Bitmap) acontece na thread do socket, FORA da UI
// (decode custa mais que encode — medido no CLAUDE.md); so a atribuicao
// `Image <-` atravessa via AsyncInvoke.
//
// Prototipo: um cliente por vez; slots Table/Text e mensagens Step/BreakHit
// sao lidos e ignorados (DevTools e' M1). Sem conflation: a 30 teclas/s de
// auto-repeat com decode ~1ms ha folga de sobra; se um dia enfileirar, a
// receita e' a do test15 do charting (ultimo estado vence).
//
// Rodar:  dotnet fsi bancada/App.fsx      [BANCADA_PORT troca a porta]
// =====================================================================

open System
open System.IO
open System.Net
open System.Net.Sockets
open System.Threading
open Eto.Forms
open Eto.Drawing
open Bancada

let app = new Application()

// ---- janela ----
let status = new Label(Text = sprintf "aguardando conexao em 127.0.0.1:%d" PORT)
let stack = new StackLayout(Spacing = 8, Padding = Padding 10)
// GTK reserva as setas (e Space/Enter/...) para navegacao de foco; um filho
// focavel intercepta a tecla primeiro — mesmo truque do views/Eto.fsx
let inputSurface = new Drawable(CanFocus = true)
let form = new Form(Title = "Bancada", ClientSize = Size(420, 120), BackgroundColor = Colors.DimGray)
stack.Items.Add(StackLayoutItem status)
inputSurface.Content <- stack
form.Content <- inputSurface
form.Shown.Add(fun _ -> inputSurface.Focus())

let private slots = Collections.Generic.Dictionary<string, ImageView>()
let private onUI (f: unit -> unit) = app.AsyncInvoke f
let private setStatus s = onUI (fun () -> status.Text <- s)

/// O Bitmap chega PRONTO da thread do socket; aqui so widget. Slots nascem
/// no primeiro Frame em que aparecem (o `init` explicito e' assunto do M4).
let private paint nome (bmp: Bitmap) =
    onUI (fun () ->
        match slots.TryGetValue nome with
        | true, iv -> iv.Image <- bmp
        | _ ->
            let iv = new ImageView(Image = bmp)
            slots[nome] <- iv
            stack.Items.Add(StackLayoutItem iv)
            form.ClientSize <- Size(max form.ClientSize.Width (bmp.Width + 40),
                                    form.ClientSize.Height + bmp.Height + 20)
            printfn "slot '%s' criado (%dx%d px)" nome bmp.Width bmp.Height)

// ---- teclado -> cliente conectado ----
// `send` e' trocado a cada conexao; `ignore` quando nao ha ninguem.
let mutable private send : DaBancada -> unit = ignore
inputSurface.KeyDown.Add(fun e ->
    send (Tecla (string e.Key))     // string de Eto.Forms.Keys: "Right", "Space"...
    e.Handled <- true)

let private toBitmap pal px =
    let bytes = Bmp.toBmp8bpp pal px
    use ms = new MemoryStream(bytes)
    new Bitmap(ms)

// ---- servidor ----
let private handleClient (tcp: TcpClient) =
    printfn "cliente conectado"
    setStatus "conectado"
    let stream = tcp.GetStream()
    let reader = new BinaryReader(stream)
    let writer = new BinaryWriter(stream)
    let wLock = obj ()
    send <- fun msg ->
        try lock wLock (fun () -> Wire.writeDaBancada writer msg)
        with _ -> ()                 // cliente sumiu no meio do envio: ignora
    try
        try
            while true do
                match Wire.readParaBancada reader with
                | Frame fs ->
                    for KeyValue (nome, slot) in fs do
                        match slot with
                        | Image (pal, px) when pal.Length <= 256 -> paint nome (toBitmap pal px)
                        | Image _ -> eprintfn "slot '%s': paleta > 256 cores, ignorado" nome
                        | Table _ | Text _ -> ()        // prototipo: so Image
                | Step _ | BreakHit _ -> ()             // DevTools: M1
        with
        | :? EndOfStreamException | :? IOException -> ()
    finally
        send <- ignore
        tcp.Close()
        printfn "cliente desconectou"
        setStatus (sprintf "aguardando conexao em 127.0.0.1:%d" PORT)

let private serve () =
    let listener = new TcpListener(IPAddress.Loopback, PORT)
    listener.Start()
    printfn "Bancada escutando em 127.0.0.1:%d" PORT
    while true do
        handleClient (listener.AcceptTcpClient())

let private acceptThread = Thread(serve, IsBackground = true)
acceptThread.Start()

// processo dedicado => a thread principal E' a do GTK. Fechar a janela
// encerra a Bancada (ela e' o servico; nao ha "ancora" a proteger).
app.Run form
