# Changelog do fork (NCWE-CE de ygoramaral96)

O que o fork acrescenta ao NCWE Studio do Open2077 (`CHANGELOG.md` é o do upstream). Cada push no `main` gera uma
build: um Release no GitHub com o Studio e o `NCWE.Mcp.exe` numa pasta só, e as notas tiradas da **seção do topo**
deste arquivo, seguidas da lista automática dos PRs. Toda mudança que entra no `main` acrescenta uma seção nova no topo.

## 2026-12-18 — Luz terminada: o remendo pós-export deixa de ser preciso

Tudo o que o `remendo_luz_ncwe.py` do `ncwe-interiores` fazia depois do export agora sai do próprio Studio.

### Novo

- **Painel de luz único:** o painel do #6 passa a mostrar **Acende em cone** (`spotCapsule`) e os ângulos interno e
  externo também na cápsula (antes só no spot, com o `spotCapsule` escondido em Avançado como "uso desconhecido").
  É o conserto provado no jogo na NetWatch: cápsula com cone 135°/1°, sombra e `allowDistantLight` desligado. O render
  do jogo já desenhava a cápsula em cone.
- O painel e o objeto `light` do MCP (`add_elements`/`edit_element`) agora gravam no mesmo lugar: `spotCapsule`,
  canais, GI e "Distant light" ficam no `Light` do elemento, e um enxerga o que o outro gravou.
- **Sombra das malhas do projeto:** seção **Sombra** no Inspector (Sombra do sol / Sombra das lâmpadas: Padrão, Sempre,
  Nunca) e ferramenta MCP `set_mesh_shadows` (ou `cast_shadows`/`cast_local_shadows` no `add_elements`). Grava o
  `castShadows`/`castLocalShadows` do nó. Serve para a caixa invisível `box_game_invisible_shadows_on` barrar a luz.
  Importar, duplicar e prefab mantêm o valor; o `get_objects` mostra também o das malhas do jogo.
- **Sonda sem cor do céu:** "Sem cor do céu" no Inspector da sonda e `hide_sky_color` no MCP (`hideSkyColor` do nó).
- **Aviso de luz tapada no export:** uma luz com sombra até 40 cm acima de uma malha do projeto, a menos de 60 cm na
  horizontal, entra no progresso e no README do export ("dentro da luminária ou acima do forro?"). Só avisa.

### Atenção

- Trocar a unidade no painel mantém o **brilho** (350 lm viram 258 nit). O remendo mantinha o **número** (350 nit). Para
  repetir o valor provado, trocar a unidade e digitar a intensidade.
- Projeto salvo com esses campos e aberto num Studio sem eles: os campos são ignorados e somem ao salvar.

### Provado

- Prova local (`.local/prova-terminar-luz`, 37 itens): painel → `Light` → nó exportado; JSON do `.ncwe`; nó de malha com
  `Always`; sonda com `hideSkyColor`; aviso da luz tapada. As provas de luz e de clareiras antigas continuam passando.
- No Studio da branch, com a cópia do projeto da NetWatch: conserto aplicado pelo painel (`check_light`), pela
  `set_mesh_shadows` e pelo `edit_element` da sonda; o export grava os mesmos campos que o remendo gravava (9 cápsulas,
  10 cascas, 10 sondas). Falta ver no jogo.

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
