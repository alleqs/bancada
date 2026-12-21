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

### ⚠ Photino no Pop!_OS 22.04

O host SVG **provavelmente não abre no notebook**. O `Photino.Native.so` exige
glibc 2.38 / GLIBCXX 3.4.31; o 22.04 tem 2.35 / 3.4.30 (já falhou assim em
Ubuntu 22.04 — ver `charting/CLAUDE.md`, seção do webview). Confirmar com:

```bash
ldd ~/.nuget/packages/photino.native/*/runtimes/linux-x64/native/*.so | grep "not found"
```

Saídas, da mais simples à mais trabalhosa:
- atualizar o notebook para Pop!_OS 24.04 (no PC, 24.04 funciona);
- trocar o host do spike por **SharpWebview** (mesmo WebKitGTK; o `cena.html`
  e o protocolo não mudam, só o `Host.fsx`);
- usar o `WebView` do próprio Eto (não testado; canal de volta improvisado).

Também exige `libwebkit2gtk-4.1` (`sudo apt install libwebkit2gtk-4.1-0`).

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
- Regras já decididas: cor fixa no `sprite.svg` quando necessário; `tema.css`
  só para temas e estilos globais; rotação dentro do símbolo (não por classe);
  pattern/gradiente só funcionam porque o sprite é embutido na página.
