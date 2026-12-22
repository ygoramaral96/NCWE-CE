# Changelog do fork (NCWE-CE de ygoramaral96)

O que o fork acrescenta ao NCWE Studio do Open2077 (`CHANGELOG.md` é o do upstream). Cada push no `main` gera uma
build: um Release no GitHub com o Studio e o `NCWE.Mcp.exe` numa pasta só, e as notas tiradas da **seção do topo**
deste arquivo, seguidas da lista automática dos PRs. Toda mudança que entra no `main` acrescenta uma seção nova no topo.

## 2026-12-22 — Puxar uma parede pronta: o cômodo acompanha

- **Novo:** a tecla **P** (ou World ▸ Puxar paredes) liga o modo. Arraste uma parede para fora ou para dentro: ela anda reta, as paredes
  que chegam nela esticam ou encurtam com peças inteiras do kit, e o piso e o teto do kit acompanham. Soltar constrói, num só desfazer.
- Portas, janelas, quadros e luminárias que estão na parede vão junto com ela. Peças novas ficam na mesma pasta, com o mesmo material.
- A parede vai de uma junção à outra: num prédio com cômodos vizinhos, só a parede do cômodo puxado sai do lugar, e a do vizinho fica.
  A parede entre dois cômodos, com um lado para cada, anda inteira.
- A distância é arredondada para o que as peças do kit conseguem cobrir. Uma porta na parede vizinha, ou outra parede no caminho, segura.
- **Esc** cancela o arrasto; de novo, sai do modo.
- **MCP:** ferramenta nova `pull_wall` (`wall`, `distance`, `towards`).
- **Limites:** só paredes do projeto feitas com peças de kit (`…wall…_l300…`), sem escala. Móveis no caminho não saem do lugar.

## 2026-12-22 — Vista de construção: um andar por vez, aberto por cima

- **Novo:** a tecla **B** (ou World ▸ Vista de construção) mostra só um andar: somem o teto, tudo o que está acima e as paredes entre a
  câmera e o lugar que você olha. O contorno das paredes escondidas fica no chão. Portas, janelas e quadros somem com a parede deles.
- **Controles:** Page Up e Page Down = andar de cima, andar de baixo · Shift + Page Up/Down = altura do corte (10 cm) · Alt+B = paredes da
  frente escondidas ou à mostra · B de novo (ou Alt+H) = sair. Há também uma barra com botões no topo do Outliner.
- O clique, a peça no cursor e o desenho de cômodos atravessam o que foi cortado. O que está selecionado não some com as paredes da frente.
- Vale para o projeto e para o mundo do jogo, num raio de 45 m do lugar olhado. Prédio feito de uma malha só é cortado na altura do andar.
- É só uma forma de ver: nada muda no projeto nem no export.
- **MCP:** ferramenta nova `construction_view` (`on`, `floor_z`, `storey`, `cut_lift`, `hide_front_walls`); vale também para os screenshots.
- **Limites:** os andares são achados pelas paredes em pé (2,3 m ou mais); um móvel dessa altura e fino conta como parede. Dentro do
  andar, com a câmera na altura de uma pessoa, as paredes da frente não somem.
- A primeira abertura desta versão recompila os gráficos e demora alguns minutos.

## 2026-12-22 — Desenhar paredes e cômodos arrastando no chão

- **Novo:** com um módulo de parede da biblioteca no cursor (nome com `wall` e `_l300`, por exemplo), **arrastar com o botão esquerdo no chão**
  desenha um cômodo com as peças inteiras do próprio kit (1, 2, 3, 6 m...), cantos fechados, prévia e medida na barra de status.
  Soltar constrói num passo só de desfazer, numa pasta própria do Outliner. O clique simples continua colocando uma peça.
- **Piso e teto:** o cômodo ganha piso e, se quiser, teto. Usa os do kit quando ele tem peças para fechar qualquer medida; senão, os comuns do jogo.
- **Controles:** T = cômodo ou parede reta (ângulos de 45°) · F = só paredes, com piso, com piso e teto · R = virar as faces · roda = altura ·
  Esc = cancelar · Z e C, antes de arrastar = girar. O botão direito continua girando a câmera.
- Começar perto de uma parede do projeto continua dela: mesmo ângulo, mesma altura e a grade de 1 m dela, para os cômodos se juntarem.
- **Mudou:** a caixa de colisão que acompanha uma parede do projeto abre junto com a porta ou janela encaixada nela, e fecha se a peça for
  apagada. Antes a passagem aparecia aberta, mas a caixa continuava inteira. Colisão editada à mão não é tocada.
- **Limites:** lado de até 40 m, em módulos inteiros (a medida vai para a mais próxima). Paredes vizinhas de dois cômodos ficam as duas.
  Kits sem peças `_l` no nome não desenham. Desliga junto com a prévia de peças nas Preferences.
- **Provado:** testes novos no `tests/NCWE.Tests` e conferência num Studio do build com sete kits. Não testado no jogo.

## 2026-12-22 — A peça aparece no cursor antes do clique

- **Novo:** malhas e entidades da biblioteca aparecem sob o cursor antes de colocar, e o clique as deixa onde a prévia mostrou.
  A peça pousa no chão ou numa mesa, encosta na parede com os pés no chão, pendura na parede quando é fina (quadro, placa) ou fica sob o teto.
- **Controles:** Z e C = girar 45° (Shift: 5°) · R = meia-volta · roda = altura (Shift: 1 cm) · Alt = exatamente no cursor, sem encaixe.
  O giro e a altura valem para as próximas cópias da mesma peça. Com o Snap ligado, a peça anda pelo passo da grade.
- **Mudou:** móveis se alinham com o que está ao lado, não mais com a laje em que estão apoiados (antes podiam afundar no piso).
  Móvel com a origem num canto fica centrado no cursor. Peças de construção (`architecture`) continuam pela origem.
- Desliga em Edit ▸ Preferences ▸ **Mostrar a peça no cursor antes de colocar**.
- **Limites:** prefabs, luzes, decalques e efeitos ainda não têm prévia. A frente de um móvel vem do modelo: se ele encostar virado, use Z ou C.
- **Provado:** testes novos no `tests/NCWE.Tests` e conferência num Studio do build (piso, parede, quadro, teto, entidade no mundo do jogo). Não testado no jogo.

## 2026-12-21 — Janelas e portas encaixam na parede sob o cursor

- **Novo:** ao colocar uma janela ou porta (ferramenta Place ou uma porta funcional da biblioteca), ela gruda na parede sob o cursor,
  virada para fora: porta no chão, janela a 0,9 m. A parede já aparece recortada **antes do clique**, e o clique grava peça e recorte
  num passo só de desfazer. A prévia não entra no projeto.
- **Controles:** roda = altura (Shift: ajuste fino) · R = virar · T = janela, porta ou nenhuma das duas · Alt = colocar livremente.
  A peça fica inteira dentro da parede e, com o Snap ligado, anda pelo passo da grade. Janela ou porta é reconhecida pelo nome do arquivo.
  Desliga em Edit ▸ Preferences ▸ **Encaixar janelas e portas nas paredes**.
- **Novo:** em porta funcional (`.ent`) o recorte segue o **batente**. A folha, que o modelo desenha aberta, e o teclado não contam.
  Em parede fina o batente encosta na face, para a folha correr por trás. Vale também para "Abrir a parede aqui".
- **Corrigido:** "Abrir a parede aqui" podia escolher a cópia distante do prédio (proxy) no lugar da parede de verdade.
- **Limites:** parede com material do projeto mostra só o contorno do recorte durante a prévia. O recorte muda a malha; a colisão do jogo
  naquela parede continua. Porta de malha simples não ganha caixa de colisão, para não tapar a passagem.
- **Provado:** testes novos no `tests/NCWE.Tests` e conferência num Studio do build (janela, porta de malha, sete portas funcionais, parede do
  projeto e parede do jogo). Não testado no jogo.

## 2026-12-21 — O recorte da parede acompanha a janela ou a porta

- **Novo:** o recorte pertence à peça. Mover, girar ou redimensionar a janela leva o recorte junto; apagar a janela faz a parede
  voltar ao que era; arrastar a janela para outra parede fecha a primeira e abre a segunda. Tudo no mesmo passo de desfazer.
- **Novo:** na tela, botão direito numa janela ou porta encostada na parede ▸ **Abrir a parede aqui**. Vale também para várias peças
  selecionadas ou um grupo ligado (janela feita de módulos): sai um recorte só, do tamanho do conjunto. **Soltar do recorte** desfaz o
  vínculo e deixa o buraco onde está. No MCP: `open_wall {ids}`.
- **Mudou:** `place_in_wall` usa o mesmo vínculo e virou um passo só de desfazer (eram dois). O id da parede a usar depois vem na
  resposta (parede do jogo vira cópia do projeto), com aviso quando o corte não pegou na malha.
- **Corrigido:** prefab e copiar/colar perdiam a edição da malha: uma parede recortada colada voltava inteira. Agora a cópia leva
  o recorte, e parede e janela copiadas juntas continuam par.
- **Corrigido:** as malhas de cruzamento de rua saíam no export com oclusor Default; agora None, como as outras malhas do projeto.
- **Limites:** o recorte só se atualiza quando a peça é solta, não durante o arrasto. Se a parede recebeu depois edições face a face
  (apagar, extrudar, UV), o recorte fica onde está, porque mudar o corte trocaria as faces de número. O `.ncwe` abre num Studio
  sem esta versão com o buraco no lugar, mas salvar nele apaga o vínculo.
- **Provado:** 18 testes novos do repo (`tests/NCWE.Tests`) e 14 conferências num Studio do build com projeto novo: normal e chão automáticos,
  mover na parede, trocar de parede, duplicar, prefab, abrir a parede aqui, apagar, desfazer e porta. Não testado no jogo.

## 2026-12-20 — `place_in_wall`: janela ou porta na parede numa chamada (versão mínima)

- **Novo:** comando MCP `place_in_wall {wall, point, kind: "window"|"door", asset | id, sill?, gap?, depth?, normal?, ground_z?, flip?}`.
  Mede a caixa da peça, acha a normal de fora da parede no ponto (a face em pé mais perto, virada para a câmera, ou a `normal`
  dada), mede o chão com o raio do `ground_height` à frente da parede, recorta a parede (largura e altura da peça + folga de
  3 cm; porta começa no chão; janela no peitoril, padrão 0,9 m) com o mesmo código do `edit_mesh cut_opening` e põe a peça
  no plano da parede, com o lado fino ao longo da normal. `id` em vez de `asset` move um objeto já posto. Devolve normal, chão,
  tamanho/posição da peça e o recorte (centro, tamanho, base).
- **Provado:** cópia da NetWatch no Studio do build (canal próprio): janela e porta numa parede de kit; caixa da peça centrada no ponto, dentro do recorte com 3 cm de folga (janela 12,927-14,327 no recorte 12,897-14,357; porta 12,027-14,658 no 12,027-14,688); normal e chão automáticos conferidos; export archivexl ok.
- **Limites (versão mínima):** dois passos de desfazer (recorte e peça), sem vínculo: mover ou apagar a peça depois não mexe
  no recorte. O vínculo vivo fica para a versão completa.

## 2026-12-20 — Changelog em ordem

- **Corrigido:** a seção da sincronização com o Open2077 (`f97a07b`) estava no meio deste arquivo, e o Release da Build 50 saiu
  com as notas de "MCP: vistoria do projeto e volumes do jogo". A seção voltou para logo abaixo da do export sem remendo.
  Sem mudança no código: esta build é igual à 53.

## 2026-12-20 — Export sem remendo: oclusor das peças e céu das sondas

- **Corrigido:** toda malha do projeto (peça nova, não cópia de nó do jogo) saía com `occluderType` Default, e cada parede virava
  oclusor: de dentro, pela porta ou pelo vidro, a cidade sumia. Agora sai **None**, salvo se a peça tiver oclusor próprio
  (Inspector ▸ Oclusão ou `set_mesh_occlusion`). Cópia de nó do jogo continua com o valor do jogo.
- **Novo:** `skyScale` da sonda de reflexo (`ReflectionProbeSettings.SkyScale`, padrão 1 como no jogo): no `.ncwe`, no Inspector
  ("Força do céu") e no MCP (`probe.sky_scale` no `add_elements`/`edit_element`; `get_objects` mostra). Lido das sondas do jogo.
- Com o painel de luz e as clareiras de plantas, o export já grava o que o `remendo_luz_ncwe.py`, o `oclusor_pecas.py` e o
  `sonda.py` faziam depois. Provado no export de uma cópia da NetWatch lida pelo WolvenKit CLI (3.185 peças None, 10 sondas, 9 cápsulas).

## 2026-12-20 — Sincronizado com o Open2077 (`f97a07b`)

O Open2077 aceitou em 19/12 os PRs #2 a #7 (o #7 é o nosso: campos de luz e zonas de limpeza de plantas). Trazido o `main` deles.

### Novo
- Correção de colaboração: edições que se encontram sempre deixam um projeto que dá para salvar (`EditorDocument.Merge.cs`).
- Integração dos PRs #5/#6/#7 do upstream: o painel de luz lê e grava `spotCapsule`, canais, GI e luz distante pelo `ElementProperties.Light`; `unit` ganha Lux; as áreas de folhagem somam células editadas e caixas de clareira; caminhos de arquivo do MCP e do shell endurecidos.

### Corrigido
- Conflitos resolvidos pegando o texto do upstream (`Automation.Api.cs`, `TerrainExporter.cs`); a regra "tipo errado em `worldFoliage*` é fatal" agora é a do upstream, e a cópia nossa saiu.

### Provado
- Build Release 0 erros; provas de clareira (27/27) e de luz (tudo OK); testes do repo PASS.

## 2026-12-18 — MCP: vistoria do projeto e volumes do jogo

### Novo

- **`project {action:"check"}`** (`ProjectChecks`, em `NCWE.Core`): acha edições que exportam bem e dão defeito no jogo, sem
  exportar. Hoje: peça do jogo movida mais de 1 m, nó de workspot apagado (o export falha), cópia de porta de cenário
  (`_static.ent`) ou de porta do jogo, e o low poly da porta que ficou por cima da cópia. Devolve achados com gravidade,
  alvo, detalhe e posição, mais o que não deu para conferir. Só lê. Falta a checagem de oclusor dentro de cômodo.
- **`game_volumes`**: lista os volumes invisíveis do jogo em volta da câmera (fog, canais de luz, GI, sondas, áreas de
  ambiente e de performance), com o que cada um guarda. Liga a camada de volumes do Studio (o usuário vê) e usa o gancho
  `check_volumes` que já existia sem estar anunciado. Editar continua sendo `transform_objects`, `delete_objects` e, para
  sonda, `edit_element`.
- Provado com setor sintético (`.local/prova-vistoria`, 7 conferências); `game_volumes` compilado, não rodado no Studio.

## 2026-12-18 — MCP: edição de ENV probe anunciada

### Novo

- `add_elements` e `edit_element` agora anunciam a sonda de reflexo (`ReflectionProbe`, `.envprobe`): objeto `probe`
  (`edge_scale`, `ambient_mode`, `neighbor_mode`, `emissive_scale`, `streaming_distance`, `priority`, `all_in_shadow`,
  `hide_sky_color`, `light_channels`, `volume_channels`) e `resource` para trocar o arquivo cozido. Probe do jogo vira
  cópia do projeto que a substitui, como as outras. `kind` aceita também `probe`/`envprobe`. Seção nova no Guide.
- O Studio já aceitava tudo isso; faltava o catálogo do MCP dizer.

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

- Depois da sincronização com o upstream (`f97a07b`), o painel guarda `spotCapsule`, canais, GI e luz distante no carregador da luz (como o upstream faz) e lê também o `Light` do MCP; o nó exportado é o mesmo. A `prova-terminar-luz` confere o nó (todos OK); suas 5 conferências de "onde fica guardado" não valem mais.
- Trocar a unidade no painel mantém o **brilho** (350 lm viram 258 nit). O remendo mantinha o **número** (350 nit). Para
  repetir o valor provado, trocar a unidade e digitar a intensidade.
- Projeto salvo com esses campos e aberto num Studio sem eles: os campos são ignorados e somem ao salvar.

### Provado

- Prova local (`.local/prova-terminar-luz`, 37 itens): painel → `Light` → nó exportado; JSON do `.ncwe`; nó de malha com
  `Always`; sonda com `hideSkyColor`; aviso da luz tapada. As provas de luz e de clareiras antigas continuam passando.
- No Studio da branch, com a cópia do projeto da NetWatch: conserto aplicado pelo painel (`check_light`), pela
  `set_mesh_shadows` e pelo `edit_element` da sonda; o export grava os mesmos campos que o remendo gravava (9 cápsulas,
  10 cascas, 10 sondas). Falta ver no jogo.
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
