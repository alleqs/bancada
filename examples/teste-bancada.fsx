#r "nuget: Bancada.Client, 0.1.1"
#r "nuget: Elmish"

open System
open Elmish
open Bancada        // Frame, Image, Tecla... + Bancada.apply / Bancada.onEvent

// Exemplo de fumaca: um quadrado amarelo que anda com as setas.
//
// Antes de rodar, abra a Bancada em outro terminal:
//     dotnet fsi host/App.fsx
// Depois:
//     dotnet fsi examples/teste-bancada.fsx
// (ou ALT+ENTER numa sessao fsi). Este script conecta nela (modo servidor);
// as setas sao pressionadas NA JANELA da Bancada e voltam para ca como Tecla.

type Pos = int * int
type State = Pos
type Msg = KeyPressed of string

[<Literal>]
let Right = "Right"
[<Literal>]
let Left = "Left"
[<Literal>]
let Down = "Down"
[<Literal>]
let Up = "Up"
[<Literal>]
let COLS = 10
[<Literal>]
let ROWS = 20
[<Literal>]
let BOARD = "BOARD"
let S = 20
let palette: (int*int*int)[] = [| 0, 0, 0; 255, 255, 0 |]
// palette[1] <- 255, 0, 0

// `mutable` + lambda envolvendo a leitura (ver RDD.md no repo rdd): permite
// trocar o `update` por ALT+ENTER sem reenviar o Program.run
let mutable update: (Msg -> State -> State) = fun _ _ -> failwith "TODO: ainda precisa ser implementada"

let getNewBoard () : byte array2d = Array2D.zeroCreate (ROWS * S) (COLS * S)

let canMove ((x, y): State) =
    x >= 0 && y >= 0 && x < COLS && y < ROWS

update <- fun msg ((x, y) as pos: State) ->
    // valida a posicao DESTINO, nao a atual: checando `pos`, na borda o
    // movimento era aceito, o quadrado saia do tabuleiro e o blit do view
    // estourava indice
    let tryMove next = if canMove next then next else pos
    match msg with
    | KeyPressed Right -> tryMove (x + 1, y)
    | KeyPressed Left  -> tryMove (x - 1, y)
    | KeyPressed Down  -> tryMove (x, y + 1)
    | KeyPressed Up    -> tryMove (x, y - 1)
    | KeyPressed _     -> pos

// Pos e' (x, y): x < COLS, y < ROWS
let getIniState () : State = COLS / 2, ROWS / 2

let view ((x, y): State) _dispatch =
    let m = getNewBoard ()
    m[y*S .. (y+1)*S - 1, x*S .. (x+1)*S - 1] <- Array2D.create S S 1uy
    [ BOARD, Image (palette, m) ] |> Map.ofList |> Frame |> Bancada.apply

// Nao ha "frame inicial" separado: o Program.run ja renderiza o estado
// inicial na largada, e o primeiro Frame que chega declara o slot na Bancada.

Program.mkProgram
    (fun _ -> getIniState (), Cmd.none)
    (fun msg s -> update msg s, Cmd.none)
    view
|> Program.withSubscription (fun _state ->
    [ ["teclado"], fun dispatch ->
        // onEvent devolve o IDisposable REAL da inscricao — encaixa direto
        Bancada.onEvent (function
            | Tecla k -> dispatch (KeyPressed k)
            | _ -> ()) ])
|> Program.run

// Modo script segura o processo; em sessao interativa nada bloqueia (RDD).
// Checagem simples de "rodando como script": basta aqui porque este arquivo
// nunca e' carregado por outro. (O repo rdd tem a versao completa,
// Utils.Script.EhEntryPoint, que distingue QUAL script foi invocado.)
// Encerrar: Ctrl+C.
let ehModoScript =
    Environment.GetCommandLineArgs() |> Array.exists (fun a -> a.EndsWith ".fsx")

if ehModoScript then
    (new Threading.ManualResetEventSlim false).Wait()
