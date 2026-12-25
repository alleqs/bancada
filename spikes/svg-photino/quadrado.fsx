// O minimo.fsx, versao SVG: um quadrado que anda com <- e ->, entre duas
// paredes de tijolo, com transicao CSS entre as casas.
//
//   terminal 1:  dotnet fsi spikes/svg-photino/Host.fsx
//   terminal 2:  ALT+ENTER bloco a bloco (ou dotnet fsi spikes/svg-photino/quadrado.fsx)

#load "SvgCliente.fsx"
open SvgCliente

let COLS = 10

// init: so a declaracao da cena. Desenho em assets/sprite.svg, fundo e
// transicao em assets/tema.css — os dois sao deste script, nao da Bancada.
let cena =
    { viewBox = $"0 0 {COLS} 1"
      bloco = 0                // ajusta a cena a janela
      assets = System.IO.Path.Combine(__SOURCE_DIRECTORY__, "assets")
      sprite = "sprite.svg"
      css = [ "tema.css" ]
      simbolos = [] }
init cena

let mutable x = COLS / 2

// apply: posicoes e estilos. As paredes vao em todo frame: apply e' a lista completa.
let desenha () =
    apply ({ k = "q"; s = "quadrado"; x = float x; y = 0.; estilo = [ Var ("cor", "gold") ] }
           :: [ for p in [0; COLS - 1] -> { k = $"p{p}"; s = "tijolo"; x = float p; y = 0.; estilo = [ Var ("cor", "#777") ] } ])

// `sub` e' o IDisposable da inscricao: rode sub.Dispose () antes de reenviar
// este bloco, senao ficam dois handlers e cada seta anda duas casas
let sub = onEvent (function
    | "ArrowRight" -> x <- min (COLS - 2) (x + 1); desenha ()
    | "ArrowLeft"  -> x <- max 1 (x - 1); desenha ()
    | _ -> ())

desenha ()

// ---- RDD, com o quadrado na tela:
// 1. edite e salve assets/tema.css (ex.: background: #234 no body): o fundo
//    muda sem recarregar nada. A cor do quadrado e' daqui: troque o Var em
//    `desenha` e reenvie `desenha` e `sub`.
// 2. edite e salve assets/sprite.svg (ex.: rx=".5" no quadrado): o desenho muda.
// 3. sobrescreva um simbolo do arquivo pelo fsi, sem tocar no arquivo:
// init { cena with simbolos = [ { id = "quadrado"; svg = "<circle cx='.5' cy='.5' r='.42' fill='var(--cor)'/>" } ] }
//    e volte ao arquivo com: init cena
// 4. veja o que o WebKit tem agora:
// sonda ()

// modo script: segura o processo (Ctrl+C encerra). No fsi interativo nao bloqueia.
// Environment, e nao `fsi.CommandLineArgs`: o editor nao reconhece o objeto `fsi`.
if System.Environment.GetCommandLineArgs() |> Array.exists (fun a -> a.EndsWith ".fsx") then
    System.Threading.Thread.Sleep System.Threading.Timeout.Infinite
