# Continuação do desenvolvimento (passagem PC → notebook, dezembro de 2026)

Resumo para retomar em outra máquina. Os detalhes estão nos documentos
citados; aqui vai só o mapa e o que não está escrito em outro lugar.

## Os três repositórios (`github.com/alleqs/`)

| repo | o que é | situação |
|---|---|---|
| **charting** | laboratório de motores (Agents, SafeAgent, FRP, AsyncSeq, Elmish) e views (gnuplot, TUI, SVG+kitty/GStreamer) sobre um Tetris | **encerrado**; vale pelo `CLAUDE.md`, que guarda as conclusões |
| **bancada** | janela-como-serviço: o script roda na sua sessão fsi e manda a cena por socket | ativo |
| **rdd** | Snake consumindo a Bancada + `RDD.md` (técnicas para manter a sessão viva) | ativo; destino sugerido para os jogos (`rdd/snake/`, `rdd/plataforma/`) |

Clonar lado a lado, na mesma pasta: o spike SVG ainda é carregado por caminho
relativo entre repositórios (ver "Pendências"). O repositório da Bancada se
chama `bancada` (minúsculas) no GitHub; clone-o para a pasta `Bancada`, que é
o nome usado nos caminhos e na documentação:

```bash
git clone git@github.com:alleqs/bancada.git Bancada
git clone git@github.com:alleqs/rdd.git
git clone git@github.com:alleqs/charting.git
```

## Bancada em uma página

- **Contrato:** `init` (declara a cena uma vez) / `apply` (lista completa de
  itens; diff por chave `k`) / `onEvent` (teclas brutas). Mesmo contrato do
  `charting/CLAUDE.md`, seção "Contrato da camada JS".
- **Host Eto + BMP** (`host/App.fsx`, pacote `Bancada.Client` 0.1.1): frames
  de pixels com paleta. Simples, só F#.
- **Host Photino + SVG** (`spikes/svg-photino/`, fora do pacote, JSON por
  linha): `<symbol>`/`<use>`, `sprite.svg` e `tema.css` do script, transições e
  animações CSS, hot reload de tema, sprite e página. Exemplos: `quadrado.fsx`,
  `teste-bancada.fsx` (moldura de chevrons, bloco bicolor, maré de água/lava).
- Documentos: `README.md`, `spikes/svg-photino/README.md` (armadilhas medidas),
  `docs/hosts-e-projetos.md` (comparação dos hosts e ideias de projeto),
  `DevOps.md` (build, pack, versão).

## Preparar o notebook

1. **.NET 10 SDK** e `git`. Identidade: `git config --global user.name alleqs`
   e `user.email 34761387+alleqs@users.noreply.github.com`.
2. **Feed local da Bancada** (o `.nupkg` não vai para o Git):
   ```bash
   cd Bancada
   dotnet pack src/Bancada.Client -c Release -o ./local-feed
   dotnet nuget add source "$PWD/local-feed" --name bancada-local
   ```
3. **Silenciar os avisos de auditoria do NuGet** (Magick.NET no charting):
   criar `~/.packagemanagement/nuget/Projects/Directory.Build.props` com
   `<Project><PropertyGroup><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>`.
4. Host Eto: GTK já basta. Teste: `dotnet fsi host/App.fsx` e, em outro
   terminal, `dotnet fsi examples/teste-bancada.fsx`.

### Photino no Pop!_OS 22.04 (resolvido em 24/12/2026)

O host SVG **funciona no notebook**, com o Photino.NET fixado em 3.2.3:

```bash
cd spikes/svg-photino
dotnet fsi --define:WEBKIT40 Host.fsx     # notebook (22.04)
dotnet fsi Host.fsx                       # PC (24.04), como antes
```

- **Causa:** o binário oficial do Photino.Native 4.0.22 exige glibc 2.38 /
  GLIBCXX 3.4.31; o 22.04 tem 2.35 / 3.4.30. O 3.2.3 exige só 2.14 / 3.4.30.
- **Por que condicional:** o 3.2.3 usa `libwebkit2gtk-4.0`, que o Ubuntu 24.04
  não traz mais; o 4.x usa `libwebkit2gtk-4.1`. O `#if WEBKIT40` no `Host.fsx`
  escolhe a versão. Sem o `--define`, o notebook busca o 4.x e falha.
  As duas estão fixadas (3.2.3 e 4.0.16); o motivo está no `DevOps.md`.
- **Validado** com WebKitGTK 2.50.4 e a RTX 3050 (driver 535): cena, animações
  e teclado. Se a janela ficar em branco após trocar o driver NVIDIA, tentar
  `WEBKIT_DISABLE_DMABUF_RENDERER=1`.
- **Plano B** (compila e carrega; janela não testada): recompilar o
  `photino.Native` 4 no próprio 22.04, com `libwebkit2gtk-4.1-dev` e
  `libnotify-dev`, sem mudar o código.
- **Decisão:** não atualizar o Pop!_OS por ora. Se um dia for, instalação limpa
  do 26.04, com backup externo antes (a `/home` não é partição separada).

### Estado do notebook (24/12/2026)

- .NET 10.0.405 em `~/.dotnet` (no PATH pelo `~/.bashrc`); feed `bancada-local`
  registrado; identidade do git configurada.
- Repositórios em `~/Documents/repo/fsharp/`: `Bancada` e `rdd` com push por
  SSH (chave cadastrada no GitHub); `charting` ainda por HTTPS.
- Validados: host Eto + `rdd/start.fsx`; host SVG + `teste-bancada.fsx`.
- Ionide instalado no VS Code.
- **Falta:** passo 3 acima (auditoria do NuGet), só necessário para as views
  Magick.NET do charting.

### Notebook lento após acordar da suspensão (em aberto)

Em 24/12/2026 a CPU ficou presa em 400 MHz (normal: ~4500) depois de acordar na
bateria; um script vazio levou 11,9 s, em vez de ~1 s. Checagem rápida:

```bash
(timeout 3 sh -c 'while :; do :; done' &); sleep 2; grep MHz /proc/cpuinfo | sort -k4 -rn | head -1
```

- **~4500 MHz:** normal. **~400 MHz:** travada; ligar o carregador resolveu na
  única vez em que ocorreu. **Não medir desempenho neste estado.**
- **Causa não confirmada.** Suspeitas: driver NVIDIA (535), kernel (6.5) ou BIOS
  ao acordar, talvez por tirar o carregador durante a suspensão. A bateria
  sozinha e o perfil de energia foram descartados por medição.
- **Próximo passo:** `sudo apt full-upgrade`, com backup antes (traz o kernel
  7.2 e o driver NVIDIA 580).

## Pendências e próximos passos

- **Player do jogo de plataforma** (próximo passo combinado): personagem com
  pernas em **polígonos**, quadro a quadro (8 poses, pernas se cruzando; pose
  calculada da distância andada), num `spikes/svg-photino/player.fsx`.
  Precisa de **`keyup`** no `cena.html` e no `SvgCliente.fsx` e de um tick no
  script. Modelo de estado já testado:
  `{ pos; vel; facing: Left|Right; grounded }` e
  `motion p = Idle | Walk | Jump | Fall` calculado de `grounded` e `vel`.
  Protótipos das duas animações (triângulos e pernas em path com CSS) foram
  feitos no PC, fora dos repositórios: refazer a partir desta descrição.
- **`SvgCliente` no pacote:** levar `Cena`/`Item` ao `Bancada.Client` como
  `0.2.0`, para os jogos não dependerem de `#load` por caminho relativo.
- **Moho Pro 12:** testar se exporta sequência de SVG (File > Export); senão,
  `moho2svg` ou script Lua. Desenhar o ciclo de caminhada no lugar.
- Regras já decididas: cor fixa no `sprite.svg` quando necessário; cor por item
  com `var(--cor, inherit)` no símbolo e `estilo` no script; `tema.css`
  só para temas e estilos globais; rotação dentro do símbolo (não por classe);
  pattern/gradiente só funcionam porque o sprite é embutido na página.
