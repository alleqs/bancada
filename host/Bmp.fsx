// SEM DEPENDENCIA, e de proposito: este arquivo e' aritmetica de bytes pura.
// Nao depende do dominio, de toolkit nem de NuGet, entao pode ser copiado inteiro
// para outro projeto — que e' o que um "template de view" da Bancada precisa ser.
// A paleta entra por parametro justamente para nao amarrar aqui as cores do jogo.

/// Escreve um BMP 8bpp (256 cores) a partir de uma matriz de INDICES de paleta.
///
/// O `256` no nome do parametro nao e' decoracao: o cabecalho reserva exatamente
/// `256 * 4` bytes para a tabela de cores, e uma paleta maior escreveria por cima
/// do inicio dos dados de pixel. Nao ha verificacao em runtime — a restricao vive
/// no nome, de proposito, para nao pagar checagem por frame. Paleta MENOR e' ok:
/// as entradas nao preenchidas ficam pretas.
///
/// Era 4bpp e virou 8bpp. Medido: custa 11% a mais no round trip (encode+decode:
/// 1,206 contra 1,082 ms) e dobra os bytes, renderizando identico. Em troca:
///  - some o empacotamento de nibble — um byte por pixel, atribuicao direta;
///  - reescrita parcial (dirty rect) fica byte-alinhada para QUALQUER retangulo,
///    e nao so quando a margem calha de ser par;
///  - destrava mais de 16 indices, que a paleta do Tetris ja estourava assim que
///    o tijolo ganhou um segundo tom.
///
/// `colorMatrix` e' `byte` e nao `int`: um indice cabe num byte, entao `int`
/// gastaria 4x a memoria a toa — 800 KB contra 200 KB por frame nesta resolucao.
let toBmp8bpp (palette256: (int * int * int) array) (colorMatrix: byte array2d) =
    let height = Array2D.length1 colorMatrix
    let width = Array2D.length2 colorMatrix

    let bitsPerPixel = 8
    let rowSize = (width * bitsPerPixel + 31) / 32 * 4  // cada linha alinhada a 4 bytes
    let pixelArraySize = rowSize * height

    let fileHeaderSize = 14
    let infoHeaderSize = 40
    let paletteSize = 256 * 4
    let pixelDataOffset = fileHeaderSize + infoHeaderSize + paletteSize
    let fileSize = pixelDataOffset + pixelArraySize

    let bytes = Array.zeroCreate<byte> fileSize

    let writeU16 offset (value: int) =
        bytes[offset] <- byte (value &&& 0xFF)
        bytes[offset + 1] <- byte (value >>> 8 &&& 0xFF)

    let writeI32 offset (value: int) =
        bytes[offset] <- byte (value &&& 0xFF)
        bytes[offset + 1] <- byte (value >>> 8 &&& 0xFF)
        bytes[offset + 2] <- byte (value >>> 16 &&& 0xFF)
        bytes[offset + 3] <- byte (value >>> 24 &&& 0xFF)

    // BITMAPFILEHEADER
    bytes[0] <- byte 'B'
    bytes[1] <- byte 'M'
    writeI32 2 fileSize
    writeI32 6 0            // reservado (2 + 2 bytes, ambos zerados)
    writeI32 10 pixelDataOffset

    // BITMAPINFOHEADER
    writeI32 14 infoHeaderSize
    writeI32 18 width
    writeI32 22 height       // positivo => bitmap bottom-up
    writeU16 26 1            // planes
    writeU16 28 bitsPerPixel
    writeI32 30 0            // BI_RGB, sem compactação
    writeI32 34 pixelArraySize
    writeI32 38 0            // XPelsPerMeter
    writeI32 42 0            // YPelsPerMeter
    writeI32 46 256          // clrUsed
    writeI32 50 256          // clrImportant

    // paleta de cores (armazenada como BGR + reservado)
    palette256
    |> Array.iteri (fun i (r, g, b) ->
        let offset = fileHeaderSize + infoHeaderSize + i * 4
        bytes[offset] <- byte b
        bytes[offset + 1] <- byte g
        bytes[offset + 2] <- byte r
        bytes[offset + 3] <- 0uy)

    // dados de pixel: 8bpp (1 pixel por byte), linhas de baixo para cima.
    //
    // Tudo por ATRIBUICAO, nunca por acumulo com `|||`: assim a funcao nao depende
    // de `bytes` chegar zerado e continua correta sobre buffer reaproveitado — que
    // e' a otimizacao natural aqui, ja que o array cai no LOH. (A versao 4bpp
    // empacotava dois pixels por byte e essa armadilha era real; a 8bpp ela nem
    // chega a existir, o que foi um dos motivos da mudanca.)
    for y in 0 .. height - 1 do
        let srcRow = height - 1 - y
        let rowOffset = pixelDataOffset + y * rowSize
        for x in 0 .. width - 1 do
            bytes[rowOffset + x] <- colorMatrix[srcRow, x]
        // sobra de alinhamento a 4 bytes: zerada explicitamente, pelo mesmo motivo
        for p in width .. rowSize - 1 do
            bytes[rowOffset + p] <- 0uy

    bytes

// let toBmp colorMatrix = toBmp8bpp defaultPalette colorMatrix


