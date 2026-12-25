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
os dois). No 22.04, rodar o host com `dotnet fsi --define:WEBKIT40 Host.fsx`, que
usa o Photino 3.2.3 (ver `CONTINUACAO.md`). Diagnóstico rápido:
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
init { cenaPadrao with colunas = 10.; linhas = 1.; assets = "/abs/assets" }   // declaração completa da cena
apply [ { k = "q"; s = "quadrado"; x = 5.; y = 0.; estilo = [ Var ("cor", "gold") ] } ]   // TODOS os itens visíveis
let sub = onEvent (fun tecla -> ...)                          // "ArrowLeft", "ArrowRight"...
```

- **`apply` manda a lista completa**, e o JS faz o diff por chave `k`: cria o
  novo, muta o existente, remove o que sumiu. Cada `apply` é autossuficiente,
  então descartar um (a conflation em `requestAnimationFrame`) não corrompe a
  cena. Deltas ("adicione o 42") quebrariam com conflation.
- **`cenaPadrao` traz o que raramente muda** (`Ajustar`, `sprite.svg`,
  `tema.css`, nenhum símbolo inline), e um campo novo em `Cena` não quebra os
  scripts. `colunas`, `linhas` e `assets` são obrigatórios: sem eles o `init`
  falha no script, antes de chegar ao host.
- **`colunas` e `linhas` podem ser fração.** Em 13.5 linhas, um item em
  `y = 13.` aparece pela metade; para preencher tudo, gere
  `0 .. int (ceil cena.linhas) - 1`.
- **`tamanho` diz quem manda: a janela ou a cena.** Com `Bloco 48` (pixels por
  casa) e 24 x 13.5 casas, o SVG mede 1152x648 e o host ajusta a janela a ele, a
  cada `init`. Com `Ajustar`, a cena se estica até a janela, sem distorcer.
  **O tiling vence o ajuste** [medido no Pop!_OS 22.04: a janela ficou em
  960x951]: o SVG mantém a escala, mas é cortado. No 22.04 o tiling não é por
  workspace; a saída é deixar só esta janela flutuante, com Super+G ou, de vez,
  com `{ "title": "^Bancada SVG" }` na lista `float` de
  `~/.config/pop-shell/config.json` (recarregar: Alt+F2, `r`).
- **`estilo` é uma lista de casos fechados** (`Fill`, `Stroke`, `StrokeWidth`,
  `Opacity`, `Var`, `Classe`), que o cliente traduz para `style` e `class` do
  `<use>`. `Css (propriedade, valor)` é a saída de emergência; `transform` não
  adianta nela, porque a posição o sobrescreve. Cada `apply` substitui o estilo
  inteiro: o que saiu da lista some da tela.
- **O estilo chega ao símbolo por herança**, então um valor escrito dentro do
  `<symbol>` vence o do item. O que o símbolo escreve decide o que o item pode
  mudar (medido no WebKitGTK):

  | `fill` no símbolo | `Var ("cor", ...)` | `Fill ...` | sem estilo |
  |---|---|---|---|
  | `var(--cor, inherit)` | age | age | preto |
  | `var(--cor, gold)` | age | ignorado | gold |
  | omitido | ignorado | age | preto |
  | `gold` | ignorado | ignorado | gold |

  **Prefira `var(--cor, inherit)`**: aceita os dois, e `Var` vence se vierem
  juntos. Use uma cor como padrão quando o símbolo precisar aparecer sem estilo
  nenhum. O ignorado falha em silêncio. Vale o mesmo para `stroke`, mas sem
  estilo o traço não aparece.
- **`simbolos` inline vencem os do arquivo** com o mesmo id: é a sobrescrita
  pelo fsi. `init cena` de novo volta ao arquivo.
- **`sonda ()`** (diagnóstico, fora do contrato) devolve cada `<use>` como o
  WebKit o tem agora: `href`, classe, `bbox`, `--cor` e estilo.

## A chave `k`: identidade, não posição

`k` faz o papel da prop `key` do React: diz ao diff qual nó da tela corresponde
a qual item, de um `apply` para o outro. Em `aplicar` (`cena.html`) o JS guarda
um `Map` de chave para `<use>`:

| a chave... | o que acontece | consequência visual |
|---|---|---|
| já existia | o **mesmo** nó é reaproveitado; só `transform`, `style`, `class` e `href` mudam | a `transition` anima o movimento |
| é nova | um `<use>` é criado | nasce já na posição final: sem animação de entrada |
| sumiu da lista | o nó é removido | some na hora |

**Regra: `k` é a identidade da coisa, não a posição dela.** O quadrado do
`teste-bancada.fsx` tem `k = "q"` fixo, e por isso desliza. Com
`k = $"q{x}-{y}"`, cada tecla removeria um nó e criaria outro: o quadrado
"teleportaria". Os tijolos usam a posição (`p{x}-{y}`) e ali está certo, porque
tijolo não se move — a posição **é** a identidade dele.

Num Tetris a escolha aparece na tela: se os blocos fixados tiverem como chave a
casa onde estão, eliminar uma linha só troca cores e a queda não se vê; com
chave de identidade (id da peça + índice do bloco), os mesmos nós descem uma
linha e a `transition` anima a queda. **A animação é decidida no F#, pela forma
de nomear as coisas.**

Diferenças em relação ao React:

- **Obrigatória.** Sem fallback para o índice da lista.
- **Única na cena inteira**, não só entre irmãos: a cena é uma lista plana.
- **Duplicata falha em silêncio.** Duas entradas com o mesmo `k` viram um nó
  só, e a última vence — sem aviso. Ao gerar chaves em laço, confira
  `List.distinctBy _.k` (foi o que validou as 56 da moldura do
  `teste-bancada.fsx`).
- **Lista, não árvore.** Sem aninhamento, o diff tem cerca de 15 linhas.

## O laço RDD

| o que você muda | o que acontece | custo |
|---|---|---|
| `assets/tema.css` (salvar) | troca só o `href` do `<link>` | nada recarrega; transições em andamento continuam |
| `assets/sprite.svg` (salvar) | o host busca o arquivo e o embute de novo no `<defs>` | símbolos redesenhados; os `<use>` e as posições não mudam |
| `init { cena with simbolos = [...] }` no fsi | símbolo inline sobrescreve o do arquivo | nenhum `apply` |
| `cena.html` (salvar) | recarrega a página; o host reenvia último `init` + `apply` | estado do jogo intacto (vive no fsi) |
| `update`/handler no fsi | igual à versão Eto | — |

Tema, sprite, sobrescrita inline e reload da página foram verificados com
`sonda ()`; o sprite embutido, também com captura da janela.

## O que o código não deixa óbvio

- **O `sprite.svg` é embutido na página, não referenciado de fora.** Com
  `<use href="assets/sprite.svg#id">` o WebKitGTK acha o símbolo, mas não pinta
  `url(#...)`: pattern e gradiente ficam vazios mesmo com cor fixa (medido por
  captura). O JS busca o arquivo, insere o conteúdo no `<defs>` e os `<use>`
  apontam para `#id` local. É o mesmo que colar o sprite no `index.html` de um
  app React, com a diferença de que o arquivo continua separado.
- **Ids e estilos do sprite passam a ser da página inteira.** Os ids do host
  usam o prefixo `bancada-` para não colidir. Pattern, gradiente e símbolo não
  podem repetir id entre si (`ondas-pat` × `ondas`). Um `<style>` dentro do
  sprite valeria para a página toda.
- **A página vem de `app://`, não de `LoadRawString`**, que a deixa em `about:`,
  sem origem de onde buscar `assets/`. O host decide o que serve: só esta pasta
  e a `assets` declarada; `../` não escapa.
- **`Load(Uri "app://...")`, não `Load("app://...")`.** A sobrecarga com string
  trata o argumento como caminho de arquivo, e `StartUrl` também não aceitou —
  ambas terminam em "An initial URL or HTML string must be supplied".
- **Comentário XML não pode conter `--`.** Um `<!-- var(--cor) -->` torna o
  `sprite.svg` malformado. O arquivo é recusado, os símbolos anteriores
  continuam na tela e o terminal do host mostra a linha do erro.
- **Quebra de cache com relógio, não com contador do zero.** `?v=N` força o
  WebKit a buscar de novo, mas se N recomeça em 0 a cada reload da página, o
  `?v=0` volta do cache com a versão da primeira carga (medido).
- **Cor: fixa no sprite, ou pelo item com `var(--cor)`.** O `tema.css` é para
  estilos globais. Onde a cor deve variar por item, o símbolo usa
  `fill="var(--cor, inherit)"` e o item manda `Var ("cor", ...)` (ou uma `Classe`
  que defina `--cor`). Isso não alcança pattern
  nem gradiente, que herdam de onde foram definidos e não do `<use>`: neles, use
  cor fixa (um símbolo por variante) ou desenhe com polígonos.
- **Corte seco em gradiente:** duas paradas no mesmo `offset` (50%), como no
  símbolo `bicolor`. De 0% a 100% é uma transição suave.
- **Rotação não pode vir de classe:** o `apply` escreve a posição em
  `style.transform`, que vence o CSS. Gire dentro do símbolo.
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
3. Os atributos do item ficam num conjunto **fechado** (`x`, `y`, `estilo`; talvez
   largura e altura para candles), nunca atributos SVG livres (`Css` fura essa
   regra, e `Var`/`Classe` em parte: reavaliar antes de levar ao pacote): senão o script
   passa a conhecer SVG e o host deixa de ser trocável.
