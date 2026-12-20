# Hosts da Bancada: comparação, rumos e projetos

Escrito em dezembro de 2026, depois de testar os dois hosts com os scripts
mínimos — `examples/minimo.fsx` (Eto.Forms + BMP, `host/App.fsx`) e
`spikes/svg-photino/quadrado.fsx` (Photino + SVG). Registra a avaliação de
usabilidade, o que cada host pode virar como engine 2D para praticar RDD, e
ideias de projeto com o motor MVU indicado para cada uma.

## 1. Eto/BMP × Photino/SVG em usabilidade

| aspecto | Eto.Forms + BMP | Photino + SVG |
|---|---|---|
| **o que o script manda** | o frame pronto: paleta e `byte[,]` | a cena: posição e classe de cada item |
| **tamanho do exemplo** | `minimo.fsx`, cerca de 20 linhas, só F# | `quadrado.fsx` + `sprite.svg` + `tema.css` |
| **linguagens envolvidas** | só F# | F# no script; SVG e CSS nos assets; JS no host |
| **bytes por frame** | 78 a 200 KB (a escala vai junto) | algumas centenas de bytes |
| **arte** | gerada em código ou decodificada de PNG | `sprite.svg`, editável no Inkscape |
| **cor** | índice da paleta, decidido no script | classe CSS, decidida no tema |
| **animação** | só o que o script desenhar quadro a quadro | `transition` e `@keyframes` de graça |
| **o que muda ao vivo** | `update` e handler no fsi | isso, mais tema, sprite e símbolo inline, cada um sem perder estado |
| **inspecionar a view** | nada além do log do host | `sonda ()` no fsi e o inspetor do WebKit |
| **texto e HUD** | não existe (`Text` e `Table` são ignorados) | texto é nativo em SVG e HTML |
| **efeito por pixel** | natural: é um framebuffer | difícil: SVG não é feito para isso |
| **escala da janela** | pixels ampliados, fica serrilhado | vetorial, nítido em qualquer tamanho |
| **muitos objetos** (milhares) | custo fixo por frame, independente da quantidade | o diff de DOM vira o custo |
| **como falha** | ruidosa: exceção, frame descartado com aviso | silenciosa: XML malformado ou cache dão `bbox` 0×0, sem erro |
| **dependências de sistema** | GTK | `libwebkit2gtk-4.1`, glibc ≥ 2.38 |
| **maturidade** | no pacote, versão `0.1.1` | spike, JSON por linha |
| **testável sem janela** | sim: o frame é um `byte[,]` puro | sim: a lista de itens também é pura |

Em resumo: **o BMP é mais simples e mais honesto**, porque tudo está no F# e os
erros aparecem. **O SVG é mais expressivo e tem o laço RDD mais rico**, porque
arte, estilo e animação também viram coisas que se mudam ao vivo. O preço é ter
quatro linguagens e falhas silenciosas.

**Com `transition`, a tela fica atrás do modelo.** O quadrado ainda está
deslizando quando o estado já diz que ele chegou. Em jogo de grade ou por turnos
isso é só bonito. Em ação em tempo real (colisão, tiro), o jogador reage ao que
vê, e o que ele vê está 120 ms atrasado. Nesses casos, a transição deve ser curta
ou desligada para os itens que colidem.

## 2. O que dá para projetar como engine 2D para praticar RDD

### Eto/BMP: o "framebuffer"

O modelo é de console 8 bits: um array de pixels e uma paleta. Combina com
programação gráfica de baixo nível, e com os livros de matemática para jogos de
`rdd/books/`.

**Jogos e exercícios que encaixam:**
- **Grade:** Tetris, Snake, Sokoban, Campo Minado.
- **Autômatos:** Game of Life, areia caindo.
- **Algoritmos clássicos implementados à mão:** Bresenham (linha), preenchimento
  por inundação, Mandelbrot, um raycaster ao estilo Wolfenstein.

**O que a engine ganharia:**
- **Slot `Text`/`Table` desenhado de verdade**, para placar e HUD. É a lacuna
  mais evidente hoje.
- **Tileset mais tilemap**: o script manda os ladrilhos uma vez e depois só a
  matriz de índices. A escala sai do socket.
- **Ciclo de paleta:** uma mensagem que troca só a paleta, sem pixels. Era o
  truque clássico de animação barata (água, fogo, cachoeira), e neste modelo
  sai quase de graça.
- **Dirty rect**, se a resolução crescer.

### Photino/SVG: o "grafo de cena"

O modelo é de sprites com identidade. Combina com jogos de objetos que se movem
e de interface rica.

**Jogos que encaixam:** 2048 (as transições fazem o jogo), jogos de cartas
(paciência, jogo da memória), tabuleiro (damas, xadrez com destaque de lances),
Breakout, Asteroids, Pong, quebra-cabeça deslizante.

**O que a engine ganharia**, sempre num vocabulário **fechado**:
- **Rotação, escala e opacidade** no item. O Asteroids depende de rotação.
- **Camadas (z-order):** fundo, peças, HUD.
- **Itens de texto.**
- **Mouse:** o JS manda `{clique, k: "carta-7"}`, só com a chave, e continua
  ignorante do domínio.
- **Efeitos de "disparar e esquecer"** por classe: o script põe a classe
  `explode` e o `@keyframes` do tema faz o resto.
- **Som:** o `<audio>` do HTML resolve, e o Eto não tem equivalente simples.

Limite: na casa dos milhares de objetos (partículas, bandos), o diff de DOM vira
o custo (a mesma lição do Blazor no `charting`). Para isso, o BMP.

## 3. Outros projetos MVU e o motor certo para cada um

| motor | encaixa quando | força | limite |
|---|---|---|---|
| **Elmish** | app interativo com efeitos colaterais | MVU padrão, `Cmd` para assíncrono | fila opaca, sem restart após crash |
| **SafeAgent** | fontes externas que falham ou chegam em rajadas | supervisão, conflation via `CurrentQueueLength`, `Call`/`Cast` | mais código de encanamento |
| **FRP `Seq.scan`** | evolução pura e determinística | o histórico é uma sequência: replay e volta no tempo triviais | polling, sem concorrência real |
| **AsyncSeq** | várias fontes assíncronas mescladas | `merge` de timer, teclado e rede numa linha | depuração de stream é mais opaca |

**Projetos:**

1. **Visualizador de candles da B3**, o domínio já planejado. Host **SVG**:
   candles são retângulos com altura variável (o caso que pede `width`/`height`
   no vocabulário), e eixos e rótulos são texto.
   - Tempo real: **SafeAgent com conflation**, porque cotações chegam em rajadas
     e só a última importa para a tela.
   - Replay de arquivo histórico: **AsyncSeq**. O arquivo vira um stream que se
     mescla com o teclado (pausa, velocidade), e o resultado é determinístico.

2. **Visualizador de algoritmos**: ordenação, BFS e A* numa grade, geração de
   labirinto. Host **BMP** para grade, ou **SVG** para barras de ordenação, onde
   a transição mostra a troca de posição.
   - Motor: **FRP `Seq.scan`**. O algoritmo vira um `seq` que faz `yield` de
     cada passo. Avançar e voltar é só mudar o índice, o que prepara terreno
     para o `Step`/`TravelTo` reservados no protocolo. Provavelmente o projeto
     com **melhor encaixe em RDD** da lista: reescreve-se o algoritmo com
     ALT+ENTER e reassiste-se.

3. **Laboratório de autômatos celulares**: Life, Langton, areia,
   reação-difusão. Host **BMP**, por ser denso e por pixel.
   - Motor: **FRP `Seq.scan`**, porque cada geração é uma função pura da
     anterior. Trocar a regra no fsi muda a simulação em andamento.

4. **Caderno de geometria e matemática** (os livros de `rdd/books/`): vetores,
   transformações, curvas de Bézier, gráficos de funções. Host **SVG**, por ser
   vetorial e nítido, com texto para os rótulos.
   - Motor: **Elmish**. Teclas ajustam parâmetros, e se um cálculo for pesado o
     `Cmd` o tira da thread de UI.

5. **Jogos por turno com IA**: damas, Connect Four, 2048. Host **SVG**.
   - Motor: **Elmish**. A jogada da IA é um `Cmd.OfAsync` que pensa em segundo
     plano e devolve uma mensagem; o turno do jogador é síncrono e puro.

6. **Painel de monitoramento** do sistema ou de um serviço (CPU, logs, filas).
   Host **SVG/HTML**, por ser pesado em texto e tabela.
   - Motor: **SafeAgent supervisionado**. Cada coletor é um agente que pode
     falhar e reiniciar sozinho, no estilo OTP, sem derrubar o painel. A
     conflation cuida dos picos.

7. **Simulação com muitos agentes**: bandos (boids), presa e predador, tráfego.
   Host **BMP**, porque milhares de pontos esmagariam o DOM.
   - Motor: **FRP `Seq.scan`** para a simulação pura, ou **SafeAgent** se ela
     rodar num ritmo próprio e o render tiver de acompanhar com conflation.

8. **O DevTools da própria Bancada**: histórico de mensagens, inspeção de
   estado, volta no tempo. Funciona com qualquer motor, já que instrumenta o
   `update` puro, e é o M1 que já estava planejado.

**Próximo passo sugerido:** o visualizador de algoritmos com `Seq.scan`. Ele
exercita os dois hosts, é o caso mais puro de "editar e ver de novo" no RDD, e
obriga a implementar `Step`/`TravelTo`, que é o próximo marco da Bancada de
qualquer forma. Depois dele, os candles da B3 aproveitam tudo isso já pronto.

## Referências visuais: visualizadores de algoritmos

Exemplos do que um visualizador desses faz, para calibrar a ambição
(links conferidos em dezembro de 2026):

| site | o que mostrar | interesse para a Bancada |
|---|---|---|
| [VisuAlgo](https://visualgo.net/en) ([ordenação](https://visualgo.net/en/sorting)) | ordenação, grafos, árvores, estruturas, com o pseudocódigo destacando a linha em execução | a referência mais completa; avançar/voltar passo a passo é o `Step`/`TravelTo` |
| [PathFinding.js](https://qiao.github.io/PathFinding.js/visual/) | A*, Dijkstra, BFS numa grade em que se desenham paredes com o mouse | o caso "grade" do host BMP |
| [Pathfinding Visualizer](https://clementmihailescu.github.io/Pathfinding-Visualizer/) | o mesmo tema, com geração de labirinto e nós animados | mostra o que a `transition`/`@keyframes` acrescenta |
| [USFCA Data Structure Visualizations](https://www.cs.usfca.edu/~galles/visualization/Algorithms.html) | dezenas de estruturas (heaps, árvores AVL, hash) com controle de velocidade | catálogo de ideias de domínio |
| [Algorithm Visualizer](https://algorithm-visualizer.org/) | código à esquerda, visualização à direita, rodando juntos | o mais próximo do laço RDD: editar o algoritmo e ver de novo |
| [Red Blob Games: A*](https://www.redblobgames.com/pathfinding/a-star/introduction.html) | explicação interativa de BFS, Dijkstra e A*, com diagramas manipuláveis | o melhor texto do tema; diagramas em grade, bom modelo de "caderno" |
