// Integracao minima com a Bancada: um quadrado que anda com <- e ->.
// Sem Elmish, sem motor: so estado, apply e onEvent.
//
//   terminal 1:  dotnet fsi host/App.fsx
//   terminal 2:  dotnet fsi examples/minimo.fsx    (ou ALT+ENTER no fsi)
//
// As setas sao pressionadas NA JANELA da Bancada.

#r "nuget: Bancada.Client, 0.1.1"
open Bancada

let COLS, S = 10, 20                              // 10 casas de 20 px
let paleta = [| 0, 0, 0; 255, 255, 0 |]           // indice 0 = fundo, 1 = quadrado
let mutable x = COLS / 2

// o primeiro Frame com o nome "BOARD" cria o slot na janela
let desenha () =
    Frame (Map [ "BOARD", Image (paleta, Array2D.init S (COLS * S) (fun _ c -> if c / S = x then 1uy else 0uy)) ])
    |> Bancada.apply

// onEvent inscreve o handler na hora; `sub` nao e' funcao, e' o IDisposable
// da inscricao — a alca para cancela-la (sub.Dispose ()). Nao precisa ser
// usado para funcionar, mas no RDD faz falta: reenviar este bloco com
// ALT+ENTER inscreve um SEGUNDO handler ao lado do antigo (cada seta passa a
// andar duas casas). Rode sub.Dispose () antes de reenviar. No Elmish quem
// guarda esse IDisposable e' o Program.withSubscription, por isso ele nao
// aparece nos demos MVU.
let sub = Bancada.onEvent (function
    | Tecla "Right" -> x <- min (COLS - 1) (x + 1); desenha ()
    | Tecla "Left"  -> x <- max 0 (x - 1); desenha ()
    | _ -> ())

desenha ()

// modo script: segura o processo (Ctrl+C encerra). No fsi interativo nao bloqueia.
// Environment, e nao `fsi.CommandLineArgs`: o editor nao reconhece o objeto `fsi`.
if System.Environment.GetCommandLineArgs() |> Array.exists (fun a -> a.EndsWith ".fsx") then
    System.Threading.Thread.Sleep System.Threading.Timeout.Infinite
