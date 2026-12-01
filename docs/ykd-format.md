# YKD — formato, semântica e limites

Documento produzido na Fase 0 da investigação do formato `ykd` do Pulse
(Final Fantasy XIII, PC/Steam). Todo o conteúdo abaixo foi obtido lendo os
arquivos reais do jogo com a ferramenta `Pulse.YkdProbe`, não por suposição.

- 265 arquivos `ykd` analisados, em 112 pacotes de GUI
- 14.559 blocos, 27.443 grupos de keyframes, 136.778 keyframes, 7.319 recursos
- `Pulse.FS` leu todos os 265 arquivos e regravou **byte a byte idênticos**

## Como reproduzir

```powershell
dotnet run --project Pulse.YkdProbe -c Release -- `
  --game "D:\Steam\steamapps\common\FINAL FANTASY XIII" `
  --all --details 0 --out "$env:TEMP\pulse-ykd-probe"
```

Saídas: `summary.tsv`, `blocks.tsv`, `frames.tsv`, `resources.tsv`,
`tails.tsv`, `texture-index.tsv`, `missing-textures.tsv`, `report.txt`,
`details/*.txt`.

Opções úteis:

| Opção | Efeito |
|---|---|
| `--filter <texto>` | só pacotes cujo caminho contém o texto (padrão `gui/`) |
| `--all` | não filtra pacotes |
| `--max-packages`, `--max-files` | limitam a amostragem |
| `--details <n>` | quantos relatórios completos vão para `report.txt` |
| `--extract` | grava os `.ykd` extraídos |
| `--extract-entry <nome>` | extrai uma entrada do filelist (ex.: um `.grs`) |
| `--list-entries <texto>` | lista entradas do filelist |
| `--wpd <arquivo>` | analisa um WPD de arquivo único (`.grs`) |

## Visão geral

`ykd` não é uma imagem nem um script: é a **definição de uma tela de UI**
(grafo de nós + sprites + animações). A estrutura tem quatro camadas:

```
arquivo
├── header (16 bytes)
├── bloco de fundo (background) — sempre em 0x10
├── blocos (nós da tela, hierarquia + transform + animações)
└── recursos (sprites: textura, recorte, tamanho, flags, gradiente)
```

Cada bloco pode apontar para recursos através da cauda (`tail`), e cada bloco
pode ter animações nomeadas (`in`, `loop`, `out`…), compostas por trilhas de
keyframes.

## Layout de bytes

Todas as posições abaixo são relativas ao começo do segmento `ykd` (o `Offset`
da entrada dentro do pacote WPD). Os offsets internos são absolutos dentro do
segmento. Inteiros e offsets são **little endian**; a "matriz" é **float32
little endian**.

```
0x00  YkdHeader                          16 bytes
0x10  YkdBlock (background)              variável
      YkdOffsets (tabela de blocos)      variável
      YkdBlock[] (blocos)
      YkdOffsets (tabela de recursos)
      YkdResource[] (recursos)
```

O arquivo termina exatamente no fim do último recurso. `Pulse.FS` lança
`InvalidDataException` se houver qualquer byte sobrando, e assume que a
tabela de recursos começa **imediatamente após o último bloco**.

### YkdHeader (16 bytes)

| Offset | Tipo | Campo | Observação |
|---|---|---|---|
| 0x00 | uint32 | Magic | `0x5F444B59` = `"YKD_"` |
| 0x04 | int32 | Unknown1 | `3` em 241 arquivos, `1` em 24 (UI de batalha) |
| 0x08 | u8 ×4 | Unknown2..5 | constante por arquivo; parece hash/versão |
| 0x0C | int32 | Dummy | sempre 0 |

Não há evidência de que `Unknown1` seja versão; os 24 arquivos com `1` são
justamente `gr101/gr200/gr201/gr203/gr_btlmenuacs/gr_finger01` (HUD de
batalha), em todas as variantes de idioma.

### Tabela de offsets

```
int32 Count
int32 Unknown1
int32 Unknown2
int32 Unknown3
int32 Offsets[Count]
int32 Padding[(4 - Count % 4) % 4]   // sempre 0
```

`Unknown1..3` são preservados pelo Pulse, mas não são recalculados. Em alguns
arquivos `Unknown1` de uma tabela contém um valor que parece offset absoluto
(ex.: a tabela de um bloco guarda `0xBE` = 190, que é o tempo final de uma
trilha `loop`), então ainda não se sabe se são ponteiros ou durações.

### YkdBlock

```
uint32 Type
uint32 Index
uint32 AssociatedIndex
uint32 Unknown              // sempre 0 nos 14.559 blocos
float32 Scale[4]            // 1,1,1,1
float32 Rotation[4]         // 0,0,0,1 (radianos)
float32 Position[4]         // x,y,0,1
float32 Pivot[4]            // x,y,0,1
float32 Extra[4]            // 0,0,0,1 (às vezes igual ao Pivot)
YkdOffsets Entries
YkdBlockEntry Entries[]
cauda (depende de Type)
```

- `Index`: id do nó. Não é único quando comparado com o bloco de fundo
  (ambos podem valer 1), mas é único entre os blocos normais.
- `AssociatedIndex`: **id do nó pai**. `0xFFFFFFFF` = raiz.
  Em 12.481 de 12.534 blocos com pai, o id existe no mesmo arquivo (99,6%).
- `Unknown`: sempre 0.

### Cauda por tipo

| Type | Cauda | Conteúdo |
|---|---|---|
| 0 | 16 bytes | `ResourceIndex`, `Variant`, 0, 0 |
| 1 | nenhuma | nó de grupo/container |
| 4 | 16 + N×16 | header `(N, mode, 0, 0)` + N × `(ResourceIndex, ?, 0, 0)` |
| 5, 6 | 48 bytes | parâmetros de texto (3 × Vector4, ver abaixo) |
| outros | nenhuma | |

## Tipos de bloco

| Type | Qtde | Interpretação | Confiança |
|---|---|---|---|
| 0 | 9.422 | sprite (1 recurso) | confirmado pela cauda |
| 1 | 3.271 | grupo/container | alta (sem cauda, filhos) |
| 4 | 471 | nó com N sprites | alta (cauda com N refs) |
| 5 | 474 | texto com tamanho de fonte 16/18/28 | alta |
| 6 | 648 | texto com id/estilo 1..6 | média |
| 2 | 4 | especial em `gr200.ykd` | baixa |
| 3 | 4 | especial em `gr200.ykd` | baixa |
| 2000 | 40 | tela/raiz (variante) | baixa |
| 2001 | 217 | tela/raiz com fundo | média (todo arquivo tem 1) |
| 1002 | 4 | tela/raiz (variante) | baixa |
| 1003 | 4 | tela/raiz (variante) | baixa |

No arquivo, o "bloco de fundo" é o primeiro e usa `Type` 2000/2001/1002/1003.

## Transform: 5 × Vector4

O campo que o Pulse chama de "matriz" (80 bytes) são **20 floats little
endian**, interpretados como 5 vetores de 4 componentes:

| Vetor | Default | Significado | Evidência |
|---|---|---|---|
| Scale | `(1,1,1,1)` | multiplicador do tamanho do recurso | `1×126 × (1280,1) = 1280×126`; `1×1 × (1280,600)`; `254×254` com pivot `127,127` |
| Rotation | `(0,0,0,1)` | ângulos em radianos (X,Y,Z) | valores `0`, `π/2`, `π`; `(0,0,π/2)` etc. |
| Position | `(x,y,0,1)` | posição em pixels | linhas empilhadas em y = 0,126,252,… |
| Pivot | `(x,y,0,1)` | ponto de rotação/escala dentro do elemento | metade do tamanho em vários elementos; `(640,320)` em janelas de tela cheia |
| Extra | `(0,0,0,1)` | desconhecido | 184 blocos não-zero; em 183 é **igual ao Pivot**; 1 exceção |

Modelo de composição que explica os dados (a validar na Fase 2):

```
tamanho_desenhado = tamanho_do_recurso (viewport) * Scale
topo_esquerdo     = Position                       (para nós raiz)
topo_esquerdo     = posição_do_pai + Position      (para filhos)
rotação/escala    = em torno de Pivot
```

- A ordem de desenho parece ser a **ordem dos blocos** no arquivo (fundo
  primeiro). Em `review00`, o fundo 1280×720 (recurso 13) está nos primeiros
  blocos e as linhas por cima vêm depois. A ordem de `Resource.Index` **não**
  é ordem de desenho (13 seria desenhado por último).
- A origem da tela é o canto superior esquerdo em vários arquivos
  (`ms_pict00`: painéis em x=0 e x=360; `review00`: linhas de 1280 px em x=0).
  Em outros, posições negativas aparecem para elementos fora da tela e para
  animações de entrada, então a composição com o pai ainda precisa de teste.

### Bug de leitura no Pulse

`YkdBlock` lê os 20 floats com `BinaryReader.ReadBigInt32`
(`Pulse.FS/YKD/YkdBlockHeader.cs:49-50`). Isso **troca os bytes** de cada
palavra. O round-trip funciona (a escrita troca de volta), mas a UI mostra
inteiros hexadecimais invertidos — por isso os números nunca fizeram sentido.
O correto é `BitConverter.ToSingle` (little endian).

## Recursos

Cada recurso é um sprite independente. O `Index` é único por arquivo
(0..1260) e **não** é o índice do bloco; ele é o id referenciado pela cauda
dos blocos.

```
int32 Type
int32 Index
int32 Dummy2      // Pulse exige 0
int32 Dummy3      // Pulse exige 0
char  Name[16]    // ISO-8859-1, terminado em \0
viewport (depende de Type)
```

| Type | Nome | Tamanho | Conteúdo |
|---|---|---|---|
| 0 | Fragment | 48 | `srcX, srcY, srcW, srcH, viewW, viewH, flags, unknown5, corTL, corBL, corTR, corBR` |
| 1 | Empty | 0 | placeholder sem desenho |
| 3 | Full | 48 | 4 floats (`unknownData`), `viewW`, `viewH`, 4 cores, 2 ints |
| 5 | Extra | 64 | igual ao Fragment + 16 bytes de cauda |

- `src*` = recorte dentro do atlas/textura.
- `view*` = tamanho nativo de exibição. O tamanho final é `view * Scale`.
- `flags` (Fragment/Extra): bit 0 = flip horizontal, bit 1 = flip vertical,
  bit 2 (`0x4`) é o mais comum e provavelmente habilita o gradiente/vertex
  color; bits 3+ desconhecidos.
- As 4 cores são BGRA e formam o gradiente de cantos (top-left, bottom-left,
  top-right, bottom-right). Em muitos recursos há alpha 0.
- Em `Full`, `viewW/H` frequentemente é `0,0`; o tamanho vem da textura ou da
  escala. Os 4 floats iniciais (`2.0, 2.0, 1.0, 1.0` etc.) são desconhecidos
  (possivelmente UV/escala de atlas).

### Ligação bloco ↔ recurso

- Tipo 0: `tail.word0` = `Resource.Index` — **9.422/9.422** conferem.
- Tipo 4: cada item da cauda aponta um `Resource.Index` — **1.357/1.357**.
- Tipo 0: `tail.word1` parece uma variante/estado (1, 3, 4, 9, 2, 7, 10, 6).
- Tipo 5/6: a cauda **não** aponta recurso.

Sem essa ligação, um preview não sabe qual sprite pertence a qual nó — é
exatamente o que falta no editor atual.

### Cauda de texto (Type 5/6)

48 bytes = 3 × Vector4:

```
(0, 0, 0, 0)
(largura, altura, fonte, flags)      // type 5: fonte 16/18/28; type 6: id 1..6
(cor1, cor2, cor3, modo)             // cores BGRA; modo 0..14
```

A cauda define a **CAIXA** do texto, não a posição:

- `largura` = quantos pixels o texto pode ocupar — é o limite que corta a
  tradução quando ela fica maior que o original;
- `altura` = altura da caixa (alguns type 6 usam 0/negativo = calculada pela
  fonte);
- `fonte` = tamanho da fonte (type 5) ou id/estilo (type 6);
- `flags` ∈ {0, 1, 4, 5} — modo de exibição/alinhamento (ainda não decodificado
  bit a bit); `modo` ∈ {0, 1, 2, 12, 14}.

A **posição** vem do transform do bloco (`Position` e `Pivot`). Em `review00`,
por exemplo, a caixa 640×32 fica em `Position=(120,84)` com pivô 0; em
`title0`, a caixa 350×18 fica em `Position=(0,4)` com pivô 175 (centralizada).
O app FF13 usa essa leitura para editar **apenas a largura** da caixa e gravar
o container em `mods/`, com teto de 2× a largura original (ou +64 px em caixas
pequenas) limitado pela borda direita da tela.

## Animações

Cada `YkdBlockEntry` tem um nome (`in`, `loop`, `out`, `<empty>`) e uma tabela
de **grupos de keyframes**. Cada grupo é uma trilha independente.

```
YkdFrames (grupo)
  int32 Unknown1     // 0..14; provavelmente id/tipo da trilha
  int32 Unknown2     // quase sempre 0; às vezes 30/60/190 = tempo final do loop
  int32 Count
  int32 Unknown3     // sempre 0
  int32 Offsets[Count]
  padding
  YkdFrame[Count]
```

`YkdFrame` (32 bytes):

| Campo | Tipo | Observação |
|---|---|---|
| Unknown1 | int32 | tempo (pode ser negativo = atraso antes de iniciar) |
| Unknown2 | float | valor principal da trilha |
| Unknown3 | int32 | tipo 0..3 |
| Unknown4 | int32 | 0 em 136.714 de 136.778; 1 nos demais |
| Unknown5 | float | tangente (igual a Unknown6 em 96% dos keyframes) |
| Unknown6 | float | tangente |
| X | float | valor secundário (quase sempre 1) |
| Y | float | valor secundário (quase sempre 1) |

Fatos medidos:

- `U1` vai de -350 a 1440 e é monotônico dentro do grupo (é o tempo).
- `U3 = 3` **sempre** tem `X = Y = 0` (5.354/5.354) — parece um keyframe
  especial (ocultar/“snap”/sem interpolação).
- `X` e `Y` são `1` em 116.080 e 109.620 de 136.778 keyframes.
- `U2` concentra-se em 0, 1, 0.5, 0.3, 0.8, 1.2, 1.5… e chega a ±1440
  (possivelmente graus em trilhas de rotação).
- Em textos, a animação `in` tem duas trilhas: uma de 0→1 com `X` indo de
  1→0.806 (fade/escala) e outra de 512→0 (deslocamento em pixels).
- `loop` repete a mesma trilha; `out` inverte.

A semântica exata de qual canal cada trilha anima (alpha, escala, posição,
rotação) **ainda não está fechada** — precisa de teste em jogo alterando um
valor por vez. O que está claro é: `U1` = tempo, `U2` = valor, `X/Y` =
valores auxiliares, `U5/U6` = tangentes, `U3` = tipo/especial.

## Dois conjuntos de dados: `.grs` e `.win32.xgr`

O jogo instala **dois** conjuntos de UI:

| Conjunto | Onde | Texturas | YKD |
|---|---|---|---|
| `.win32.xgr` + `.win32.imgb` | entradas separadas no filelist | `txbh`/`vtex` | 265 arquivos analisados |
| `.grs` (WPD de arquivo único) | ex.: `gui/resident/system.grs` | `dds` | versão diferente (menos blocos, mais recursos) |

Exemplo: `gr_btldrive.ykd` tem 172 blocos/58 recursos no `.win32` e 16
blocos/14 recursos no `.grs`; `gr103.ykd` tem 8.512 bytes no `.win32` e
11.552 no `.grs`.

O Pulse só expõe o conjunto `.win32.xgr` (é o que o `UiGameFileCommander`
emparelha). O conjunto `.grs`:

- contém texturas `dds`, que o `DxTextureReader.ReadFromWpd` não sabe ler
  (ele espera `txbh`/`vtex`);
- tem arquivos que o `Pulse.FS` **não consegue abrir**: `gr103.ykd` e
  `gr_btltgtcsr.ykd` falham com `Unexpected value: [-1], expected [0]` porque
  `YkdResource` exige `Dummy2/Dummy3 = 0` (`Pulse.FS/YKD/YkdResource.cs:27-28`);
- não é navegável pelo preview atual.

**Limite importante:** antes de considerar o editor “completo”, é preciso
confirmar em jogo qual conjunto a versão PC usa em cada resolução. O conjunto
`.win32` é o candidato natural (sufixo de plataforma e ferramentas da
comunidade), mas essa confirmação é um teste da Fase 1/2.

## Resolução de texturas

O preview atual faz correspondência exata `Resource.Name ==
WpdEntry.NameWithoutExtension` dentro do **mesmo** pacote. Medições:

- 6.912 de 7.319 referências (94,4%) resolvem no mesmo pacote `.win32`.
- 407 (5,6%) não resolvem localmente.
  - 180 resolvem por nome exato em outro pacote: 140 em outro pacote
    `.win32` e 40 apenas no `.grs` (`pnlicon`, `sysbk1d1`, `btltex02`).
  - 227 continuam sem correspondência: 43 têm **nome vazio**; outras usam
    nomes que só existem no `.grs` (`nvmap001d5_`…) ou nomes com sufixo
    numérico (`btl_number03`, `mission3`), que podem ser variantes/sub-sprites
    resolvidas por outra tabela do jogo.

Ou seja, o nome do recurso é um **nome lógico de sprite/textura**, não
necessariamente o nome de uma entrada WPD. Um preview correto precisa de um
índice global de texturas e de uma regra de fallback (prefixo/sufixo,
`.grs`, placeholder).

## Limites de modificação observados

1. **Round-trip seguro:** os 265 `.win32.ykd` foram lidos e regravados
   byte a byte idênticos. Regravar sem editar não corrompe.
2. **Nome de 16 bytes:** `YkdResource.WriteToStream` e
   `YkdBlockEntry.WriteToStream` usam `GetBytes` sem verificação
   (`Pulse.FS/YKD/YkdResource.cs:42-44`). Nome > 16 bytes estoura
   `ArgumentException` só no Inject/Save As.
3. **Offsets desconhecidos:** as tabelas têm 3 inteiros preservados mas não
   recalculados. Se algum for offset absoluto (há indícios), mudanças de
   tamanho podem invalidá-lo.
4. **Caudas não editáveis:** o Pulse preserva as caudas tipo 0/4/5/6, mas a
   UI só mostra `ZeroTail` e `Tail56`; as caudas tipo 4 nunca aparecem
   (`YkdBlockOptionalTailsView` é código morto).
5. **Type somente leitura:** não é possível trocar o tipo de um bloco nem
   adicionar/remover blocos, entradas ou keyframes pela UI.
6. **Sem validação:** o Inject grava direto no WPD; não há checagem de
   textura ausente, nome inválido ou referência quebrada.
7. **`Resources` no fim:** o escritor sempre recria a tabela de recursos logo
   após o último bloco, o que é compatível com todos os arquivos analisados.
8. **Sem undo/diff.**

## O que o preview atual mostra (e por que não ajuda)

`UiGameFilePreviewYkd.DrawTexture` (`Pulse.UI/.../UiGameFilePreviewYkd.cs:145-184`)
desenha os recursos em uma **fila horizontal** (`w += SourceWidth`), na ordem
do array de recursos. Ele ignora:

- a posição (`Position`), a escala, a rotação e o pivot dos blocos;
- o `ViewportWidth/Height` (para Fragment/Extra usa `SourceWidth/Height`);
- as cores de gradiente;
- o bloco de fundo;
- as caudas que ligam bloco → recurso;
- as animações.

Além disso, o preview **não redesenha** quando uma propriedade é alterada
(não há `Refresh()` no `PropertyGrid`), então editar `SourceX` não muda a
imagem até rolar/redimensionar.

Conclusão: o editor atual é útil para **inspecionar e corrigir nomes/recortes
de sprites**, mas não para entender ou montar a tela.

## Próximos passos sugeridos

### Fase 1 — robustez e validação
- Trocar a leitura da transform para float32 LE e exibir os 5 vetores.
- Validar nomes (≤16 bytes, ISO-8859-1) antes do Inject.
- Índice global de texturas + fallback `.grs`/prefixo; placeholder para nomes
  não resolvidos.
- Verificar quais `Unknown` de tabela são offsets e recalculá-los.
- Suportar `.grs` (WPD de arquivo único e DDS) ou, no mínimo, detectar e
  avisar que existe uma variante `.grs`.

### Fase 2 — preview de tela
- Montar a tela: fundo → blocos na ordem do arquivo → sprite = recurso do
  tail; tamanho = `view * Scale`; posição = `Position` (com hierarquia);
  rotação/pivot; flags de flip; gradiente de 4 cantos.
- Slider de keyframe + play das trilhas.
- Seleção sincronizada árvore ↔ canvas.
- Validar o modelo visual contra uma tela conhecida (título, shop, review) e
  ajustar a composição.

### Fase 3 — edição visual
- Arrastar/redimensionar escrevendo `Position`/`Scale`/`Pivot`.
- Escolher textura da listagem, editar flags com checkboxes.
- Adicionar/remover/reordenar recursos, blocos, entradas e keyframes.
- Editor de matriz/transform em floats.
- Undo e validação antes do Inject.

## Perguntas em aberto

1. Qual conjunto o jogo carrega (`.win32` vs `.grs`) e em qual resolução?
2. Qual canal cada trilha anima (`U2`, `X`, `Y`) e o que `U3` significa
   exatamente?
3. A composição hierárquica é soma de posições ou matriz completa?
4. A ordem de desenho é sempre a ordem dos blocos?
5. O que são os tipos 2/3/1002/1003/2000/2001?
6. Os `Unknown1..3` das tabelas são offsets? Precisam ser recalculados?
7. Como o jogo resolve nomes como `pnlicon`, `btl_number03`, `mission3`?
