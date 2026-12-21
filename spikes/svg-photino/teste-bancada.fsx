#r "nuget: Elmish"
#load "SvgCliente.fsx"

open System
open Elmish
open SvgCliente

// Versao SVG do examples/teste-bancada.fsx: o mesmo motor Elmish, trocando
// so as bordas (init/apply no lugar de Frame, classe no lugar de paleta,
// teclas com os nomes do JS). Um quadrado amarelo anda com as setas dentro
// de uma moldura de tijolos.
//
// Antes de rodar, abra a Bancada SVG em outro terminal:
//     dotnet fsi spikes/svg-photino/Host.fsx
// Depois:
//     dotnet fsi spikes/svg-photino/teste-bancada.fsx
// (ou ALT+ENTER numa sessao fsi). Este script conecta nela (modo servidor);
// as setas sao pressionadas NA JANELA da Bancada e voltam para ca como
// "ArrowRight", "ArrowLeft"...

type Pos = int * int
type State = Pos
type Msg = string

// [<Literal>]
// let Right = "Right"
// [<Literal>]
// let Left = "Left"
// [<Literal>]
// let Down = "Down"
// [<Literal>]
// let Up = "Up"
[<Literal>]
let COLS = 10
[<Literal>]
let ROWS = 20
// [<Literal>]
// let BOARD = "BOARD"
// let S = 20
// let palette: (int*int*int)[] = [| 0, 0, 0; 255, 255, 0 |]
// palette[1] <- 255, 0, 0

// `mutable` + lambda envolvendo a leitura (ver RDD.md no repo rdd): permite
// trocar o `update` por ALT+ENTER sem reenviar o Program.run
let mutable update: (Msg -> State -> State) = fun _ _ -> failwith "TODO: ainda precisa ser implementada"

let cena =
    { viewBox = $"0 0 {COLS} {ROWS}"
      assets = System.IO.Path.Combine(__SOURCE_DIRECTORY__, "assets")
      sprite = "sprite.svg"
      css = [ "tema.css" ]
      simbolos = [] }
init cena


// let getNewBoard () : byte array2d = Array2D.zeroCreate (ROWS * S) (COLS * S)

let canMove ((x, y): State) =
    x > 0 && y >= 1 && x < COLS - 1 && y < ROWS - 1

update <- fun msg ((x, y) as pos: State) ->
    // valida a posicao DESTINO, nao a atual: checando `pos`, o movimento a
    // partir da ultima casa livre seria aceito e o quadrado entraria na parede
    let tryMove next = if canMove next then next else pos
    match msg with
    | "ArrowRight" -> tryMove (x + 1, y)
    | "ArrowLeft"  -> tryMove (x - 1, y)
    | "ArrowDown"  -> tryMove (x, y + 1)
    | "ArrowUp"    -> tryMove (x, y - 1)
    | _            -> pos

// Pos e' (x, y): x < COLS, y < ROWS
let getIniState () : State = COLS / 2, ROWS / 2

// A moldura nao depende do estado: calculada uma vez, reaproveitada em todo
// frame. Ainda vai em todo apply, porque apply e' a lista COMPLETA da cena.
// Chaves unicas por casa ("p{x}-{y}"); topo e base vao de 1 a COLS-2 porque
// os cantos ja vem das laterais.
let paredes =
    [ yield! [ for r in [0; ROWS - 1] do
                 for p in 1 .. COLS - 2 -> { k = $"p{p}-{r}"; s = "tijolo"; x = float p; y = float r; c = "parede" } ]
      yield! [ for p in [0; COLS - 1] do
                 for r in 0 .. ROWS - 1 -> { k = $"p{p}-{r}"; s = "tijolo"; x = float p; y = float r; c = "parede" } ] ]

let view ((x, y): State) _dispatch =
    // let m = getNewBoard ()
    apply ({ k = "q"; s = "quadrado"; x = float x; y = float y; c = "ouro" } :: paredes)

// Nao ha "frame inicial" separado: o Program.run ja renderiza o estado
// inicial na largada, e o primeiro Frame que chega declara o slot na Bancada.

Program.mkProgram
    (fun _ -> getIniState (), Cmd.none)
    (fun msg s -> update msg s, Cmd.none)
    view
|> Program.withSubscription (fun _state ->
    [ ["teclado"], fun dispatch ->
        // onEvent devolve o IDisposable REAL da inscricao — encaixa direto
        onEvent dispatch ])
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

// let a = [1; yield! [1..5]; 5]