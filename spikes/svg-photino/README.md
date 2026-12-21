# Spike: host SVG em Photino (`<symbol>` + `<use>` + CSS)

Segundo host da Bancada, paralelo ao `host/App.fsx` (Eto). Em vez de frames de
pixels, a cena é SVG: o script declara símbolos e estilos uma vez (`init`) e
depois manda só posições e classes (`apply`). O WebKit desenha e anima.

**Status: spike validado, fora do pacote.** Não usa o `Bancada.Client` nem o
protocolo binário — mensagens são JSON por linha, para não exigir bump enquanto
o desenho não fecha. O caminho para o protocolo de verdade está no fim.

## Rodar

```
dotnet fsi spikes/svg-photino/Host.fsx        # SVG_PORT troca a porta (padrão 5578)
dotnet fsi spikes/svg-photino/quadrado.fsx    # ou ALT+ENTER bloco a bloco
```

Requisitos de sistema: `libwebkit2gtk-4.1` e glibc ≥ 2.38 (Pop!_OS 24.04 tem
os dois; Ubuntu 22.04 não carrega o `Photino.Native.so`). Diagnóstico rápido:
`ldd ~/.nuget/packages/photino.native/*/runtimes/linux-x64/native/*.so | grep "not found"`.

## Arquivos

| arquivo | de quem é | papel |
|---|---|---|
| `Host.fsx` | host | janela Photino, socket, esquema `app://`, vigias |
| `cena.html` | host | camada JS: `init` / `apply` / `onEvent` |
| `SvgCliente.fsx` | script | `init`, `apply`, `onEvent`, `sonda` |
| `assets/sprite.svg` | script | tileset: um `<symbol>` por peça |
| `assets/tema.css` | script | estilos macro: fundo, transição, paleta por classe |
| `quadrado.fsx` | script | exemplo: quadrado entre duas paredes, ← e → |
| `teste-bancada.fsx` | script | o `examples/teste-bancada.fsx` com o mesmo motor Elmish, trocando só as bordas: tabuleiro 10×20 com moldura, quatro setas |

`assets/` mora aqui só porque o exemplo mora aqui. **Os arquivos são do
script:** o `init` diz qual pasta servir (`assets`, caminho absoluto) e o host
serve e vigia essa pasta, sem saber o que tem nela.

## Contrato

```fsharp
init { viewBox = "0 0 10 1"; assets = "/abs/assets"; sprite = "sprite.svg"
       css = [ "tema.css" ]; simbolos = [] }                 // declaração completa da cena
apply [ { k = "q"; s = "quadrado"; x = 5.; y = 0.; c = "ouro" } ]   // TODOS os itens visíveis
let sub = onEvent (fun tecla -> ...)                          // "ArrowLeft", "ArrowRight"...
```

- **`apply` manda a lista completa**, e o JS faz o diff por chave `k`: cria o
  novo, muta o existente, remove o que sumiu. Cada `apply` é autossuficiente,
  então descartar um (a conflation em `requestAnimationFrame`) não corrompe a
  cena. Deltas ("adicione o 42") quebrariam com conflation.
- **`c` é uma classe, não uma cor.** O script diz "ouro"; o `tema.css` diz que
  ouro é `--cor: gold`. É o papel que a paleta tinha na versão BMP.
- **`simbolos` inline vencem os do arquivo** com o mesmo id: é a sobrescrita
  pelo fsi. `init cena` de novo volta ao arquivo.
- **`sonda ()`** (diagnóstico, fora do contrato) devolve cada `<use>` como o
  WebKit o tem agora: `href`, classe, `bbox` e `--cor`.

## O laço RDD

| o que você muda | o que acontece | custo |
|---|---|---|
| `assets/tema.css` (salvar) | troca só o `href` do `<link>` | nada recarrega; transições em andamento continuam |
| `assets/sprite.svg` (salvar) | troca só os `href` dos `<use>` | símbolos redesenhados, posições intactas |
| `init { cena with simbolos = [...] }` no fsi | símbolo inline sobrescreve o do arquivo | nenhum `apply` |
| `cena.html` (salvar) | recarrega a página; o host reenvia último `init` + `apply` | estado do jogo intacto (vive no fsi) |
| `update`/handler no fsi | igual à versão Eto | — |

Todas as linhas acima foram verificadas com `sonda ()`: `bbox` encolhendo ao
editar o sprite, `--cor` mudando ao editar o tema, `href` local na sobrescrita,
e versões atuais (não as da primeira carga) depois do reload da página.

## O que o código não deixa óbvio

- **A página precisa vir de `app://`, não de `LoadRawString`.** `<use>` externo
  só carrega da mesma origem, e uma página de `LoadRawString` é `about:`, sem
  origem. Medido: `getBBox()` 0×0 com `LoadRawString`, 1×1 com `Load(arquivo)`
  ou com esquema próprio. O esquema próprio venceu porque o host decide o que
  serve (só `cena.html` e a pasta `assets` declarada; `../` não escapa).
- **`Load(Uri "app://...")`, não `Load("app://...")`.** A sobrecarga com string
  trata o argumento como caminho de arquivo, e `StartUrl` também não aceitou —
  ambas terminam em "An initial URL or HTML string must be supplied".
- **Comentário XML não pode conter `--`.** Um `<!-- var(--cor) -->` no
  `sprite.svg` torna o arquivo malformado e o WebKit o descarta inteiro, em
  silêncio: nenhum erro, só `bbox` 0×0. Se o sprite "sumir", valide o XML
  primeiro.
- **Quebra de cache com relógio, não com contador do zero.** `?v=N` força o
  WebKit a buscar de novo, mas se N recomeça em 0 a cada reload da página, o
  `?v=0` volta do cache com a versão da primeira carga (medido).
- **O CSS da página não enxerga dentro de um `<use>`.** `use rect { fill: red }`
  não pega nada. Variáveis CSS e propriedades herdadas atravessam: por isso os
  símbolos usam `fill="var(--cor, gold)"`. Desenhe os sprites pensando nisso.
- **Photino:** `SetLogVerbosity(0)` tem que ser a **primeira** chamada (senão
  cada `Set*` anterior vai para o stdout; mesmo assim ele próprio imprime uma
  linha). O namespace atual é `Photino.NET`, não `PhotinoNET`. Na API fluente
  até `Invoke` devolve a janela, e pede `|> ignore`. Chamadas de fora da thread
  de UI passam por `Invoke`, e o socket só sobe no `WindowCreated` (antes disso
  o `Invoke` não tem alvo).
- **Um cliente por vez**, como no host Eto.

## Situação do Photino (dezembro de 2026)

O último lançamento oficial é o que se usa aqui: Photino.NET 4.0.16 e
Photino.Native 4.0.22, de janeiro de 2025. Desde então o repositório oficial
teve só um commit, em março de 2026, no README. Existem lançamentos recentes de
um **fork de terceiros** (WindowHandle no Linux, bandeja, atalhos globais), não
avaliados. Leitura: projeto parado; o risco é contido porque o protocolo deixa
o host trocável (SharpWebview é o plano B, mesmo WebKitGTK por baixo).

## Caminho para o protocolo de verdade

1. `Cena` e a lista de itens viram casos do vocabulário fechado do
   `Bancada.Client` — versão minor (`0.2.0`): casos novos, que o host Eto ignora.
2. Codec: os itens são poucos e pequenos; JSON ou o `Wire` binário servem.
   A lição de codificação do `charting` só pesa com dado denso (candles da B3).
3. Os atributos do item ficam num conjunto **fechado** (`x`, `y`, classe; talvez
   largura e altura para candles), nunca atributos SVG livres: senão o script
   passa a conhecer SVG e o host deixa de ser trocável.
