# DevOps — Bancada

Comandos do ciclo de vida do repo. Presume a estrutura:

```
Bancada/
├── src/Bancada.Client/Bancada.Client.fsproj   # a lib versionada
├── host/App.fsx                               # a janela, consome a lib como qualquer script
├── examples/                                  # scripts de fumaça/validação
└── local-feed/                                # saída do `dotnet pack` (gitignored)
```

## Dia a dia

```bash
git status
git diff                       # working tree vs. staged
git diff --staged              # staged vs. último commit
git add src/Bancada.Client/Bancada.fs
git commit -m "mensagem"
git log --oneline --graph -20
```

Nada de `git add .`/`-A` sem revisar `git status` antes — evita comitar
`local-feed/`, `bin/`, `obj/` por descuido caso o `.gitignore` esteja incompleto.

## Antes de bumpar: build de sanity check

```bash
dotnet build -c Release   # na raiz, resolve o .sln inteiro
```

Rode isso **antes** de decidir o número da versão — pega erro de compilação
sem já ter bumpado/tagueado em cima de código quebrado. `-c Release` não é
detalhe: é a mesma configuration que o `dotnet pack` usa depois; buildar em
Debug (o padrão do `dotnet build` sem flag) testa uma configuração e publica
outra. Hoje builda só `Bancada.Client` (é o único projeto no `.sln`), mas o
comando não muda quando mais projetos entrarem — é exatamente o que o `.sln`
compra: um comando cobre o grafo inteiro, sem entrar pasta por pasta.

## Empacotar uma versão nova (bump)

A versão mora em `src/Bancada.Client/Bancada.Client.fsproj`, propriedade
`<Version>`. Não existe comando `dotnet` que incremente sozinho — é edição de
texto mesmo (ou `dotnet-bump`/similar, se um dia valer a pena instalar).

```bash
# 1. edite <Version>0.1.0</Version> -> <Version>0.2.0</Version> no .fsproj

# 2. empacote na pasta do feed local
dotnet pack src/Bancada.Client -c Release -o ./local-feed

# 3. confirme que o .nupkg novo apareceu
ls local-feed/ | grep 0.2.0

# 4. commit + tag na MESMA mensagem/momento — a tag é o que amarra
#    "este commit == esta versão publicada"
git add src/Bancada.Client/Bancada.Client.fsproj
git commit -m "bump Bancada.Client para 0.2.0: <o que mudou no protocolo>"
git tag -a v0.2.0 -m "Bancada.Client 0.2.0"
```

SemVer prático aqui (protocolo é o contrato):
- **patch** (`0.1.0` → `0.1.1`): fix que não muda `Slot`/`ParaBancada`/`DaBancada`.
- **minor** (`0.1.x` → `0.2.0`): novo caso no vocabulário, compatível pra trás
  (ex.: um `Slot` novo que janelas antigas simplesmente ignoram).
- **major** (`0.x` → `1.0.0`): muda ou remove um caso existente — janela e
  script **precisam** estar na mesma major pra se entender.

## Iterando localmente: cuidado com o cache do NuGet

**[medido]** reempacotar a **mesma versão** com conteúdo diferente não chega no
consumidor — o `~/.nuget/packages` global cacheia por id+versão, e sobrescrever
o `.nupkg` no `local-feed/` não invalida esse cache. Testado: editar
`Bancada.fs`, rodar `dotnet pack` de novo sem mudar `<Version>`, e um script
que já tinha resolvido aquela versão continua vendo o código **velho**.

Duas saídas, escolha uma a cada iteração:

```bash
# A) limpar o cache global (rápido, bom pra "só testando")
dotnet nuget locals global-packages --clear

# B) usar uma versão de pre-release só pra iterar, sem gastar um número "de verdade"
#    <Version>0.2.0-dev.1</Version>, dev.2, dev.3... até fechar
```

Prefira (B) quando estiver testando várias vezes seguidas — evita ficar limpando
cache global (que também derruba pacotes de outros projetos) e deixa rastro de
quais tentativas existiram, se precisar comparar depois.

## Consumir uma versão específica num script

```fsharp
#i "nuget: /caminho/absoluto/para/Bancada/local-feed"   // só se a fonte não estiver registrada globalmente
#r "nuget: Bancada.Client, 0.2.0"                        // SEMPRE pin — nunca omita a versão
open Bancada
```

Registrar a fonte uma vez pra não repetir `#i` em todo script:

```bash
dotnet nuget add source /caminho/absoluto/para/Bancada/local-feed --name bancada-local
dotnet nuget list source                       # conferir que ficou registrada
dotnet nuget remove source bancada-local        # desfazer, se precisar
```

### Por que fixar a versão de TODO pacote

Vale para qualquer `#r "nuget: ..."`, não só para o `Bancada.Client`. Sem
versão, o `fsi` procura a mais recente a cada execução:

- **Quebra sem ninguém mexer no código.** Aconteceu com o Photino: o
  `#r "nuget: Photino.NET"` do `Host.fsx` resolvia para o 4.0.16, cujo binário
  nativo exige glibc 2.38, e não abre no notebook (22.04, glibc 2.35). O 3.2.3
  abre. Ver `CONTINUACAO.md`.
- **Arranque mais lento.** **[medido em 25/12/2026, notebook]** script só com o
  Elmish e um `printfn`, pacote já em cache, 4 execuções de cada:

  | | tempo |
  |---|---|
  | `Elmish, 5.0.2` | 1,0 s |
  | `Elmish` (sem versão) | 2,3 a 3,7 s |

- **PC e notebook iguais:** as duas máquinas resolvem o mesmo pacote.

Para atualizar: trocar o número, rodar os exemplos e só então commitar.

## Branches (se/quando o fluxo pedir)

```bash
git switch -c protocolo/novo-slot-table   # nova branch a partir da atual
git switch main
git merge protocolo/novo-slot-table       # depois de validar em examples/
git branch -d protocolo/novo-slot-table
```

Pra um repo solo, sem PR review, branch só compensa quando a mudança é grande
o bastante pra querer voltar atrás de um jeito mais barato que `git revert`.
Mudança pequena: direto na branch principal.

## Desfazer coisas (do mais seguro ao mais destrutivo)

```bash
git restore --staged <arquivo>     # tira do stage, mantém a edição
git restore <arquivo>              # descarta edição não commitada (cuidado)
git commit --amend                 # corrige a MENSAGEM ou adiciona arquivo esquecido
                                    # só antes de dar push/tag — depois disso vira reescrita de história
git revert <hash>                  # desfaz um commit já publicado, criando um novo commit
git reset --soft HEAD~1            # desfaz o último commit, mantém as mudanças staged
```

## Remoto (opcional — git sozinho já cobre o essencial)

```bash
git remote add origin git@github.com:<usuario>/Bancada.git
git push -u origin main
git push --tags                    # tags não vão junto de `git push` por padrão
```

GitHub aqui é só backup/portabilidade entre máquinas — não é pré-requisito pra
versionar (`git tag` já faz isso) nem pro `#r "nuget: ..."` funcionar (o
`local-feed/` é uma pasta comum).
