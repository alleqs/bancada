# Bancada

App hospedeiro que serve de **view** para scripts F# com saída gráfica: o
script mantém seu próprio motor MVU e manda frames prontos (imagem, texto,
tabela) por protocolo; a Bancada só desenha e devolve eventos (teclado, por
enquanto).

Analogia: **protoboard** — prototipa. Quando o design fecha, o script exporta
sua própria view e a Bancada sai de cena.

## Rodar

```
dotnet fsi host/App.fsx           # BANCADA_PORT troca a porta (padrão 5577)
```

O `host/App.fsx` consome o pacote `Bancada.Client` como qualquer script, então
o feed local precisa estar empacotado e registrado (ver `DevOps.md`).

A Bancada abre e escuta. Ela nunca lança o script — é ele quem conecta, de
dentro da sua própria sessão fsi.

## Consumir de um script

```fsharp
#r "nuget: Bancada.Client, 0.1.1"   // sempre com versão fixa
open Bancada

// primeiro Frame com um nome novo cria o widget na janela
[ "board", Image (paleta, pixels) ] |> Map.ofList |> Frame |> Bancada.apply

// devolve o IDisposable da inscrição
let sub = Bancada.onEvent (function
    | Tecla k -> printfn "%s" k
    | _ -> ())
```

Se a fonte `bancada-local` não estiver registrada na máquina, acrescente antes
do `#r` um `#i "nuget: /caminho/absoluto/para/Bancada/local-feed"`.

Contrato completo (`Slot`, `ParaBancada`, `DaBancada`) em
`src/Bancada.Client/Bancada.fs`, linhas 31-47; `apply`/`onEvent` a partir da
linha 206. `host/App.fsx` é o outro lado (a janela).

## O que o código não deixa óbvio

- **Só `Image` é desenhado hoje.** `Table` e `Text` trafegam no protocolo, mas
  `App.fsx` recebe e ignora (`Table _ | Text _ -> ()`) — mesma coisa com
  `Step`/`BreakHit`.
- **Um cliente por vez.** O loop de aceitação só atende a próxima conexão
  depois que a atual cair.
- **Reconexão é tolerante, a primeira conexão não é.** Nunca ter conectado →
  `failwith` com instrução de abrir a Bancada. Já ter conectado e cair depois →
  frame descartado, reconecta sozinho na próxima chamada.
- **Paleta acima de 256 cores é ignorada** (aviso em `stderr`; o slot não
  pinta).
