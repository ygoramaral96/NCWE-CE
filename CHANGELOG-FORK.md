# Changelog do fork (NCWE-CE de ygoramaral96)

O que o fork acrescenta ao NCWE Studio do Open2077 (`CHANGELOG.md` é o do upstream). Cada push no `main` gera uma
build: um Release no GitHub com o Studio e o `NCWE.Mcp.exe` numa pasta só, e as notas tiradas da **seção do topo**
deste arquivo, seguidas da lista automática dos PRs. Toda mudança que entra no `main` acrescenta uma seção nova no topo.

## 2026-12-19 — Cópia de prop destrutível e painel de física

- **Corrigido:** copiar um prop destrutível do jogo (Ctrl+D, `duplicate_objects`, prefab, copiar e colar, material, edição de malha)
  fazia uma malha estática. A cópia agora sai com o `Physics` do nó original (todos os valores do nó do jogo) e no lugar onde a
  instância é desenhada. Cópia de objeto do projeto com `Physics` também o mantém.
- **Novo:** Inspector ▸ **Prop destrutível**: liga/desliga e edita cada valor (corpo, quebra, agregado, workspot, dano, preset,
  efeito ao quebrar, máscaras). O padrão é o valor do jogo para a malha; o ↺ de cada campo volta ao do jogo. Num prop do jogo, a
  mudança cria uma cópia do projeto no lugar dele (como material).
- **Novo:** MCP `set_physics` (`destructible`, `like`, `values`, `game_values`); `get_objects` mostra as sobrescritas e os valores gravados.
- `PropPhysics` ganha campos opcionais (cada um sobrescreve o do jogo); sem eles o `.ncwe` continua `{"Like": null}`.
- Cache de setores renovado (`ncwe-snapshot-v34p1`): a 1ª abertura relê os setores.
- Provado: `.local/prova-copia-destr` (18 itens, com os arquivos do jogo e o export).

## 2026-12-19 — Props que reagem a soco (nó destrutível do jogo)

- **Novo:** `AuthoredPlacement.Physics` (`PropPhysics`, opcional `Like`). O export grava o prop como `worldInstancedDestructibleMeshNode` com
  todos os valores copiados do nó do jogo da mesma mesh (tabela embutida de 1926 meshes, lida dos setores). MCP `place_objects`:
  `destructible: true` (+ `destructible_like`); `get_objects` mostra `physics`.
- **Corrigido:** a verificação do export comparava `InstanceOffsets` por referência (falhava em nó com instâncias).
- Sem caixa de colisão nesses props: a forma física vem da própria mesh.

## 2026-12-20 — Sincronizado com o Open2077 (`f97a07b`)

O Open2077 aceitou em 19/12 os PRs #2 a #7 (o #7 é o nosso: campos de luz e zonas de limpeza de plantas). Trazido o `main` deles.

### Novo
- Correção de colaboração: edições que se encontram sempre deixam um projeto que dá para salvar (`EditorDocument.Merge.cs`).
- Integração dos PRs #5/#6/#7 do upstream: o painel de luz lê e grava `spotCapsule`, canais, GI e luz distante pelo `ElementProperties.Light`; `unit` ganha Lux; as áreas de folhagem somam células editadas e caixas de clareira; caminhos de arquivo do MCP e do shell endurecidos.

### Corrigido
- Conflitos resolvidos pegando o texto do upstream (`Automation.Api.cs`, `TerrainExporter.cs`); a regra "tipo errado em `worldFoliage*` é fatal" agora é a do upstream, e a cópia nossa saiu.

### Provado
- Build Release 0 erros; provas de clareira (27/27) e de luz (tudo OK); testes do repo PASS.

## 2026-12-18 — PRs abertos do Open2077 (render do jogo, nuvem, restauração, plantas)

Trazidos os 5 PRs que estavam abertos no Open2077/NCWE-CE (ainda não aceitos por eles), cada um num merge separado.

### Novo

- **Render parecido com o jogo** (Open2077#6, de Dyoreki): modo "Game render" ao lado do sombreamento do Studio, com
  sol e sombras do jogo, névoa, GI, reflexos, AO, bloom e luzes nas unidades e formas do jogo; cada efeito tem chave
  própria no menu Effects. Traz ainda a Library na parte de baixo, a folha de materiais (multilayer com microblends),
  configurações completas de luz com alças no 3D, Repeat (linha, grade, círculo), janela de Preferences e correções.
- **Servidor de nuvem escolhido pelo usuário** (Open2077#2): File → Cloud server…, com confirmação de confiança.
- **Aviso antes de sobrescrever edição mais nova na nuvem** e quando a edição ao vivo cai (Open2077#3).
- **MCP `list_deleted`, `undelete` e `restore_original`** (Open2077#4): achar e devolver objetos do jogo apagados.

### Corrigido

- Plantas do terreno: a busca fica só nas células editadas (antes pegava todos os setores entre duas edições) e
  setores com access point antigo não derrubam mais o export (Open2077#5). A limpeza de plantas usa a mesma busca.
- Leitura de plantas no export: erro de tipo num campo da própria folhagem continua fatal. O #6 passou a ignorar
  qualquer tipo errado ao ler setores; para as plantas, que são copiadas no export, isso copiaria um nó com dado faltando.

### Atenção

- O painel de luz do #6 e os campos de luz do fork (#9) gravam os mesmos campos por caminhos diferentes: numa luz
  ajustada pelo painel do #6, ele vale por cima; nas outras, valem os campos do fork.
- Luz ajustada pelo painel do #6 guarda as configurações no campo de aparência do `.ncwe`: o Studio oficial não as entende.

### Provado

- Build Release: 0 erros. Testes dos PRs: CloudServer 35/35, EditSafety 22/22, NCWE.Tests e TerrainExport 8/8.
- Provas do fork com os arquivos do jogo: limpeza de plantas 27/27, campos de luz ok.
- Não aberto no Studio nem testado no jogo ainda.

## 2026-12-18 — Limpeza de plantas e campos de luz no export

### Novo

- **Limpeza de plantas** (PR #10): elemento novo, uma caixa 3D. No export, as plantas, o lixo e os detritos do jogo
  (papelão, jornal, folhas, pedrinhas: `worldFoliageNode`) dentro dela saem **um por um**; o resto de cada grupo
  continua. Funciona na rua e dentro de prédios, sem mexer no terreno, e aguenta update do jogo (não depende de índice).
  - Studio: camada **Interiores** → "Add a plant clearing in front of the view"; a caixa se move, gira e muda de tamanho
    como a zona de interior; as plantas dentro dela somem do viewport na hora; tipo próprio no Outliner.
  - MCP: `add_elements` com `kind: "PlantClearing"` e `size` [largura, profundidade, altura].
  - O README do export diz quantas plantas saíram.
- **Campos de luz no export** (PR #9): unidade, cápsula como cone (`SpotCapsule`), canais, escala de GI e
  "visto de longe" (`allowDistantLight`). No Inspector (cápsula, unidade, GI, visto de longe) e no MCP (objeto
  `light`). Projeto sem esses campos sai igual ao do 1.0.

### Provado

- Limpeza de plantas: no export com os arquivos do jogo (pedrinhas da porta leste da NetWatch: os mesmos nós que o
  `tirar_folhagem.py` apagava) e no Studio (viewport, painel, export do projeto inteiro). Não testado no jogo.
- Campos de luz: no gerador de nós (`.local/prova-luz`). Valores provados no jogo pelo remendo pós-export da NetWatch.
