# Changelog do fork (NCWE-CE de ygoramaral96)

O que o fork acrescenta ao NCWE Studio do Open2077 (`CHANGELOG.md` é o do upstream). Cada push no `main` gera uma
build: um Release no GitHub com o Studio e o `NCWE.Mcp.exe` numa pasta só, e as notas tiradas da **seção do topo**
deste arquivo, seguidas da lista automática dos PRs. Toda mudança que entra no `main` acrescenta uma seção nova no topo.

## 2027-01-01 — Teto das salas de dia, como no jogo

Só a vista do Studio, com "Luz das sondas" ligada no menu de render. Nada muda no projeto nem no export.

**Corrigido**
- **Teto claro demais de dia** nas salas iluminadas por sondas de reflexo: saía 1,4 a 3,7 vezes mais claro do que devia em relação à parede. O jogo desenha o céu das sondas
  em um cubo sem a face de baixo, que fica preta; o Studio a enchia com a cor do horizonte, e essa luz vinha de baixo e batia no teto. Agora o teto
  recebe ~30% daquela luz e as paredes ~91%. O chão não muda.
- Dica dos ícones do jogo em português: o menu se chama "Exibir", não "Ver".

**Provado**
- A regra foi lida no executável do jogo (2.5), não regulada por foto: a máscara das faces a desenhar é `0x2f` e a que falta é a virada para baixo. Que ela fica preta foi
  tirado das fotos do jogo.
- 45 fotos contra o jogo (15 câmeras; 12h, 17h e meia-noite): erro médio 0,0766 -> 0,0701 (0 = igual).
- Diferença média entre teto e parede, jogo x Studio, em 7 salas: 12h de 2,1x para 0,9x; 17h de 2,4x para 1,0x; meia-noite de 1,25x para 1,05x.
- Ainda difere: sala a sala, o teto fica entre 0,5 e 1,4 vez o do jogo de dia.

## 2027-01-01 — Render do jogo a 30 fps e distância dos ícones

Só a vista do Studio. Nada muda no projeto nem no export. A 1ª abertura compila os shaders de novo e pode levar alguns minutos sem responder.

**Novo**
- **Distância dos ícones:** escolha até quantos metros aparecem os ícones do seu projeto e os do jogo (1 a 500 m), para navegar em mapas cheios.
  Está em **Exibir ▸ Distância dos ícones** (valores prontos ou "Outra distância…"), no botão da câmera em cima da vista e nas preferências.
  Ctrl+Shift+roda do mouse muda a dos seus na própria vista. No MCP: `view_settings` com `icon_range`, `project_icon_range` e `project_icons`.
- **"Smooth while moving" (menu de render):** enquanto a câmera anda ou uma peça é arrastada, a cena é desenhada menor e ampliada, para manter 30 fps. Ao
  parar, volta inteira. Os painéis, ícones e alças ficam sempre em tamanho cheio. MCP: `frame_rate.motion_fps` (0 desliga).

**Mais rápido, com a mesma imagem**
- **Névoa:** era metade do quadro em salas com muitas lâmpadas. Agora usa um raio para cada quatro pixels, respeitando as bordas das peças, e só calcula onde a lâmpada
  chega. De ~18 para ~6 ms andando e de ~150 para ~22 ms parado.
- **Lâmpadas:** cada ponto da imagem soma só as lâmpadas que o alcançam.
- **O que está escondido atrás de paredes** não é mais desenhado, e a profundidade é desenhada antes dos materiais.
- **Sombras de lâmpada:** só as faces que a vista usa são desenhadas, e as que não mudaram são guardadas.
- **Vista parada descansa:** fumaça atrás de paredes não faz mais redesenhar tudo, e a exposição automática não recomeça a cada quadro. A placa esquenta menos.

**Corrigido**
- **Studio congelado para sempre com placa NVIDIA:** o driver usa threads próprias que às vezes param uma esperando a outra. O Studio agora pede que ele não as use.
  `NCWE_PERF_OFF=driver-alone` volta ao que era.
- **Sombra em cunha dentro de salas:** era o modelo distante do prédio fazendo sombra nas lâmpadas de dentro.
- **Céu:** a cor de cada hora usa o ângulo real do sol, como no jogo.

**Provado** (notebook RTX 3070 Ti quente, limitada a ~45 W, 3440 x 1400, mapa de interiores com 14 mil peças)
- Girando em 39 cômodos: média de 33,6 fps, 28 a 37 por cômodo na primeira visita. Antes, no mesmo dia: 10 a 29. Rua: 33. À meia-noite: 35.
- 45 fotos contra o jogo: erro médio 0,0787 -> 0,0766 (0 = igual).
- Ainda acontece: engasgo curto ao entrar num lugar que não estava carregado; teto de sala com janela mais claro que no jogo de dia.

## 2026-12-24 — Render do jogo: luz, vidro, névoa, reflexo e brilho com as contas do jogo

Vale no render do jogo. Nada muda no projeto nem no export: só na vista do Studio. As contas foram lidas dos arquivos e dos shaders do jogo (2.5);
nenhum valor foi regulado para uma foto bater.

- **Luz do dia:** o céu tem a força do jogo em cada hora, e a exposição automática mede a imagem como o jogo mede (faixas de luz, cortes e limites).
  Salas com janela deixam de ficar escuras de dia.
- **Lâmpadas:** alcance, queda, cone, cápsula, cor por temperatura e o limite de luz de perto seguem o jogo. Só acende o ar a lâmpada marcada para isso.
- **Vidro:** tinge o que está atrás dele, em vez de cobrir com cinza; a rua volta a aparecer pela janela.
- **Névoa:** os volumes de névoa do jogo e do projeto têm o tamanho, a borda e a prioridade certos. Some o véu cinza dentro dos prédios à noite.
- **Reflexo na tela:** refeito como o do jogo. Somem as manchas no piso.
- **Brilho em volta das luzes (Bloom):** refeito como o do jogo, com a luz que passa do branco.
- **Sombras de lâmpadas:** até 24 lâmpadas com sombra ao mesmo tempo (eram 8), escolhidas só entre as que aparecem na vista.
- **Corrigido:** as peças do projeto (paredes, divisórias, móveis) não faziam sombra: a luz das lâmpadas, do sol e do céu passava por elas. Agora
  fazem, e seguem a opção "Sombra" de cada peça, a mesma que vai no export.
- **Corrigido:** a borda suave da sombra escurecia o próprio piso longe do pé da lâmpada, em anéis.
- **Corrigido:** portas funcionais saíam com a cor do material padrão, e não a da aparência delas; peça cujo material em camadas não existe no jogo sai
  preta, como no jogo.
- **Cor das paredes, pisos e móveis:** a tinta de cada camada do material segue a conta do jogo, e as camadas se somam na ordem dele. Material com mais
  camadas que a máscara da peça não desenha as que sobram. Vale em toda vista do Studio.
- **Telas:** cor certa (muitas saíam douradas no lugar de azul, verde ou vermelho) e as camadas de profundidade da imagem.
- **Placas e luminárias luminosas:** a cor e a força próprias de cada uma, e o halo da mesma cor.
- **Metal parece metal:** portas, bandejas e armações saíam foscas e claras, como pintadas. Um reflexo aproximado que o Studio somava às peças de metal
  não existe no jogo, e sai de cena quando a luz das sondas está ligada.
- **Halo com a cor da lâmpada:** uma luminária azulada estourava no branco e o halo dela nascia branco; agora guarda o tom.
- **Lâmpada: a unidade não muda o brilho**, como no jogo, que a ignora e usa só o número e o EV.
- **Arestas finas:** some o pontilhado claro nos chanfros sob as lâmpadas. Aqui é aproximação nossa: o jogo consegue isso somando vários quadros.
- **Luz indireta certa em cada lugar:** o jogo guarda uma luz indireta para a rua e outra para os interiores, e usa a de dentro só nos volumes marcados. O
  Studio usava a da rua em todo lugar; agora escolhe a certa, com os volumes do jogo e os do projeto.
- **Luz que rebate nas paredes:** calculada em cada ponto da malha de luz do jogo (um a cada 25 cm, cada um com a sua cor), e não mais em um ponto a cada
  4 metros. Ela vai e volta entre as paredes até assentar, como no jogo: as salas ficam com a claridade e a cor certas longe das lâmpadas.
- **Reflexo dentro dos prédios:** escurece junto com a luz do lugar, até o mínimo que o jogo mantém. Cantos escuros deixam de brilhar de dia, e o metal em sala
  escura não fica preto.
- **Decalques colados nas peças** (emendas, parafusos, textos, sujeira): cor, relevo e brilho têm cada um a sua força, como no jogo. Emendas que
  apareciam como riscos pretos no teto e nas paredes agora são só relevo, e os textos recoloridos ganham a cor certa.
- **1ª abertura:** os shaders são compilados de novo, agora vários ao mesmo tempo.

## 2026-12-23 — Sombra de contato sem ruído

- **Corrigido:** a sombra de contato (Ambient occlusion) mostrava listras no nível médio e manchas que "ferviam" no alto. As partes mais largas dela
  entravam na conta sem filtro; agora cada uma é filtrada antes.
- **Câmera parada:** no nível alto, a sombra vai assentando enquanto a vista não se mexe. Com a câmera andando, responde como antes.

## 2026-12-23 — Luz das sondas mais leve

- **Mesma imagem, bem menos peso:** cada parte da tela consulta só as sondas cuja caixa aparece ali, e não mais as 32 de uma vez, tanto para as
  superfícies quanto para a névoa. A luz continua vindo **desligada**.
- **Medido no render do jogo, com um mapa grande** (RTX 3070 Ti de notebook, 32 sondas, mesma vista com e sem a mudança): de cerca de 15 para 4 ms por
  quadro numa sala, de 21 para 5 ms em outra e de 15 para 5 ms num corredor.
- **Provado:** nenhuma sonda que pesa num pixel fica de fora (300 câmeras e 18.000 pontos sorteados); o shader deu o mesmo que a conta testada em
  40.960 superfícies e 40.960 raios de ar; e no Studio a imagem com e sem a mudança variou menos do que ela já varia sozinha entre duas fotos.
- **1ª abertura:** os shaders de material são compilados de novo (alguns minutos com a tela parada).

## 2026-12-23 — Luz das sondas mais perto do jogo: névoa, céu e brilho

Vale com a "Luz das sondas" ligada (continua vindo **desligada**). Desligada, nada muda.

- **Névoa dentro das salas:** o ar coberto por uma sonda recebe a luz dela, e não mais a do céu aberto. Some o véu claro no fundo das salas e
  corredores; pela janela, o ar da rua continua com a cor do céu. Precisa da névoa do jogo ligada (`game_fog`).
- **Céu que a sonda vê:** abaixo do horizonte segue a cor do horizonte, sem chão escuro, como nos shaders de céu do jogo. O teto de uma sala cuja
  sonda só viu céu deixa de ficar quase preto, e o que vem de cima perde força. A soma das seis direções é a mesma de antes.
- **Reflexo da sonda** com a mesma força da luz ambiente dela: diminuem as manchas claras onde a reflexão na tela falha.
- **Brilho das superfícies que a sonda capturou** (rugosidade e metal) entra nas rebatidas. Muda pouco quando a captura é quase só céu.
- **Provado:** testes automáticos de cada conta; e a névoa do shader deu o mesmo que a conta testada em 40.960 raios sorteados.
- **Ainda diferente do jogo, comparando com fotos de um mapa ao meio-dia:** o teto passou de escuro demais a claro demais em relação à parede
  (cerca de 1 passo, o dobro da luz) e a sala inteira sai mais escura que no jogo. O Studio não tem as nuvens do céu do jogo. Nada foi regulado
  para a foto bater, nem testado dentro do jogo.
- **1ª abertura:** os shaders de material são compilados de novo (alguns minutos com a tela parada).

## 2026-12-23 — A luz de cada sonda na cena, e a forma real dos volumes de GI

- **Novo, "Luz das sondas" (menu de render, coluna Surfaces, abaixo das sondas de reflexo):** cada superfície recebe a luz ambiente da sonda de reflexo em volta dela, como no
  jogo, e não mais um céu único que mudava quando a câmera entrava no prédio. Valem as sondas do projeto e as do jogo, com o que o projeto editou.
  Vem **desligada** até ser comparada com o jogo.
- **O que dá para ver agora no Studio:** `sky_scale` 0 sem lâmpada deixa a sala preta; 0,3 e 0,4 dão claridades diferentes; mover, girar, trocar
  tamanho, borda, prioridade, modo ou canais da sonda muda a parede certa. Mexer numa lâmpada refaz a luz da sonda que a vê.
- **De onde vem a luz:** da captura da própria sonda: sol, lâmpadas e céu que ela viu, com as rebatidas entre as paredes. As contas foram lidas nos
  shaders da 2.5; o que foi suposto está marcado no código.
- **MCP:** `view_settings` com `probe_ambient:true`; a resposta lista cada sonda com a luz que ela dá. `probe_ambient_cost:true` mede o tempo de GPU
  com e sem, na vista parada, e a leitura seguinte traz o resultado.
- **Volumes de GI em forma de malha** (`worldGIShapeNode`) aparecem com a forma verdadeira: um L é um L, um teto inclinado fica inclinado. Antes
  virava a caixa em volta. O clique também segue a forma. Copiar, criar e exportar: ver "Luz da sala".
- **Limites:** lâmpada sem sombra e sem piscar; telas e letreiros não iluminam a sonda; a sala refletida em metal ou vidro liso sai borrada; os reflexos
  nítidos que já existiam continuam só com as sondas do jogo. No modo de trabalho, de dia, as lâmpadas não iluminam a cena nem as sondas.
- **1ª abertura:** os shaders de material mudaram e são compilados de novo (uns 8 a 10 minutos com a tela parada; não é travamento).
- **Provado:** 1.016 testes com tudo junto; os 18 shaders que usam essa luz compilam; e o shader de verdade deu o mesmo que a conta testada em 40.960 pontos sorteados.
  A luz custou de 0,2 ms (8 sondas) a 1,5 ms (32 sondas cobrindo a tela toda) em 1080p numa RTX 3070 Ti de notebook, medida fora do Studio.
  No Studio, com um mapa grande: a força do céu muda a luz na proporção certa, a sala vizinha não muda, e a parede tem a mesma cor vista de fora.
- **Corrigido na leitura da sala (veio com a "Luz da sala"):** com certas alturas de parede, o canto de um cômodo de kit era lido como 3 ou 4 lados
  miúdos e uma passagem que não existe, e a sala virava corredor. Lido certo nas 11 alturas testadas (3 a 7 m); recanto, canto chanfrado e coluna
  de verdade continuam valendo.
- **Pesa no render do jogo:** 8 a 12 ms por quadro nesse mapa (de 27 para 22 fps num corredor, de 21 para 17 numa sala), bem mais que na medida isolada.
  O `probe_ambient_cost` só vale quando o quadro passa de uns 17 ms: abaixo disso ele conta a espera da tela. Falta comparar com o jogo.

## 2026-12-23 — O que cada sonda ilumina, pintado na cena

- **Novo, vista de diagnóstico das sondas de reflexo:** Exibir > Mostrar na cena > "O que cada sonda ilumina". Cada superfície fica com a cor da
  sonda que lhe dá luz ambiente. Listras = duas sondas se misturam ali. Vermelho = nenhuma sonda. Vem desligada.
- **Serve para achar:** parede sem sonda (vermelha), sonda que passa para a sala vizinha (a parede de lá fica com a cor da sala de cá) e duas sondas da
  mesma sala que não se sobrepõem (a cor muda sem listras, ou com uma linha vermelha no meio).
- **Sondas do projeto e do jogo juntas**, com o que o projeto moveu, apagou ou trocou. Mover a sonda ou mudar borda, prioridade, modo e canais
  atualiza a pintura. O ícone e a caixa da sonda selecionada ficam com a mesma cor.
- **A mistura segue a conta do jogo**, lida no shader e no executável da 2.5: borda por eixo (com 1, ainda some no último centésimo da caixa), giro,
  canais, um ponto de prioridade já basta para cobrir a de baixo, e prioridades iguais dividem a superfície.
- **MCP:** `view_settings` com `probe_coverage:true`; a resposta lista cada sonda com a cor, a prioridade, a borda e os canais, e o tempo de GPU.
- **Limites:** mostra só qual sonda ilumina, não o brilho; vidro mostra a pintura do que está atrás dele; sonda no modo "permitir" aparece como se não
  houvesse GI cozido ali; no máximo 32 sondas, as mais próximas até 150 m (o jogo também usa até 32; como ele escolhe não foi lido).
- **Provado:** 595 testes; e o shader de verdade, em 60 cenas sorteadas (15.360 pontos), deu a mesma sonda que a conta testada em todos. Vista no Studio
  com um mapa. Falta comparar com o jogo.

## 2026-12-23 — Consertos do cômodo: mover, acabamento, altura, parede empilhada e corredor em L

- **Corrigido, mover o cômodo:** as colisões soltas (que não seguem peça nenhuma) no lugar das paredes e do piso vão junto; antes ficava uma
  parede invisível onde o cômodo estava. A porta em parede grossa e a tampa de sol por cima do teto também vão, mesmo a tampa escondida. Vale
  para girar, duplicar e apagar. O que não vai (é do vizinho, está travado, escondido, ou passa do cômodo) aparece na barra de estado.
- **Corrigido, trocar o acabamento:** a peça de parede que já vem com porta ou janela na malha não é mais trocada por uma parede lisa. Ela só muda
  se o acabamento novo tiver a mesma peça com o vão no mesmo lugar; senão fica como está, e o Studio avisa quais ficaram.
- **Corrigido, mudar a altura:** pilares e colisões soltas acompanham o teto novo. A peça com porta na malha não é mais achatada nem esticada:
  para baixar, é cortada em cima; para subir, ganha uma peça lisa por cima. Se o vão não couber na altura pedida, nada muda e o Studio diz por quê.
- **Novo, parede empilhada:** peitoril, janela e a peça de cima contam como uma parede só, do piso ao teto: fecham o cômodo, são selecionados e
  puxados juntos, e a altura muda só o que chega ao teto. Uma viga sobre passagem livre continua não fechando o cômodo.
- **Novo, separar corredores:** botão "Separar" na barra do cômodo. Mostra linhas nas quinas internas; clicar numa delas divide o cômodo em dois, e o
  mesmo botão junta de novo. A linha fica gravada no projeto, mas é só do editor: nada é construído nem exportado.
- **MCP, `structure`:** ações `split` (`line`, ou `from` e `to`) e `join`; devolve `along`, `left_behind`, `kept_look`, `splits` e `dividers`.
- **Compatibilidade:** projeto sem linha de separação é salvo igual a antes. Um Studio mais antigo abre o projeto, mas apaga as linhas ao salvar.
- **Tampa de sol marcada à mão** também vai com o cômodo, como a caixa invisível de sombra.
- **Provado:** 947 testes, 171 deles novos daqui (os cinco casos, com a sala em três direções; antes do conserto os cinco falhavam). No Studio
  aberto, 52 conferências pelo canal de automação: mover, girar, duplicar, apagar, altura, acabamento, separar e juntar, com sonda, zona, tampa
  de sol e colisão solta acompanhando. **Não provado:** os botões da barra com o mouse, parede empilhada com peças dos kits, e nada no jogo.

## 2026-12-23 — Luz da sala: o Studio lê a sala, avisa, cria as sondas e a zona de interior e cuida da luz indireta

A ferramenta de construção passa a cuidar da luz da sala: lê, avisa, cria e mantém o conjunto quando a parede muda.

- **Qualquer sala, feita do que for:** paredes de kit, pisos em pé, parede curva, peças soltas e as paredes do próprio jogo. A leitura é pela forma das
  malhas, não pelo nome da peça. Camada Interiores > "Luz da sala" > "Ler a sala em frente à vista".
- **O que não conta como parede:** o que pende encostado nela (duto, viga, braço de máquina) ou atravessa a sala por cima não a corta, e parede com pilares e reentrâncias rasas
  vale como um lado só. Parede curva continua curva.
- **O que ela diz:** contorno, área, altura, espessura de cada parede (também a oca, com o vazio de até 1 m entre as duas faces), o que há do outro lado
  (outra sala ou a rua) e as aberturas: janela, porta e passagem aberta. O desenho mostra a face da parede, o meio dela e cada abertura; janela que vê o
  céu fica amarela.
- **Vidro pelo material:** janela feita de malha de fachada, ou numa malha só com a parede, conta como janela. Persiana e cortina não a tapam.
- **Tipo da sala:** com janela, sem janela ou corredor, pelas aberturas. Sala estreita e comprida com duas passagens é corredor, mesmo com janela, e
  continua através dos arcos largos e altos. A troca manual fica guardada no projeto (um desfazer). Projeto sem escolha manual sai igual ao de antes.
- **Avisos da luz da sala**, no painel, na vista (em vermelho) e em Arquivo > Verificar o projeto:
  - sala sem sonda própria;
  - parede fora da parte cheia das sondas (a caixa vezes a borda), que pode ficar clara numa sala escura;
  - duas sondas da mesma sala que não se encontram;
  - sonda que entra na sala atrás da parede;
  - luzes do jogo sem sombra que entram na sala pelas paredes, pelo piso ou pelo teto, num aviso só, das que mais clareiam a sala para as que menos
    (estimativa do Studio, boa para comparar uma com a outra). Nenhuma luz do jogo é mudada ou apagada.
- **Sondas da sala com um clique:** "Criar as sondas da sala" põe as caixas que cobrem as paredes inteiras e terminam no meio delas, sem entrar no vizinho.
  Sala simples leva uma; em L, duas que se sobrepõem; parede curva, caixas giradas. Janela para a rua leva a caixa até o vidro. A borda (`edge_scale`) é
  0,98, ou 1 onde 0,98 deixaria a parede na faixa que some; na altura, 1. Sala que já tem sonda não é mexida sozinha: o botão vira "Refazer". Um só desfazer.
- **O que as sondas guardam:** céu puro (padrão: força do céu 0,4 com janela, 0,3 em corredor, 0 sem janela), a captura da sonda do jogo mais próxima, ou
  valores seus. Trocar a escolha ou o tipo da sala atualiza as sondas criadas aqui.
- **Zona de interior da sala:** "Criar as sondas e a zona de interior da sala" faz as duas num só desfazer; também há um botão só para a zona. Uma zona basta quando
  ela não entra no vizinho; senão, segue as caixas das sondas. O som segue o tipo e o tamanho da sala; refazer mantém o som que a zona já tinha. Zona em volta do
  prédio inteiro não é tocada.
- **O conjunto acompanha as paredes:** mudar uma parede, uma porta ou o teto refaz as sondas e a zona criadas aqui, também as da sala ao lado, dentro do mesmo
  desfazer da mudança. A sonda continua a mesma, sem girar, e a sala é achada mesmo quando a parede passa por cima do ponto em que foi lida. O que você ajustou à mão fica como está, e o painel avisa. Levar a sala inteira para outro lugar leva junto as escolhas dela. Uma caixa
  no painel desliga isso.
- **Volume de luz indireta do jogo (`worldGIShapeNode`):** agora dá para copiar (Ctrl+D), criar, mover, mudar e exportar, com a forma exata de cada um (metade dos
  do jogo não é uma caixa). Antes a cópia não fazia nada e não avisava. Copiar um nó que o Studio não sabe escrever agora dá um erro claro.
- **Avisos novos:** volume de luz indireta que acaba dentro da sala (deixa uma linha reta de claro e escuro) e volume do projeto por cima de outro (conta em
  dobro). "Levar a luz indireta ao resto da sala" põe só o que falta, encostado no que já existe, com os mesmos valores.
- **Tampas de sol:** peças que só barram o sol ganham marca própria (camada Interiores ▸ Tampas de sol). Ficam ocultas no Studio, mesmo depois do "mostrar tudo"
  (Alt+H), e vão sempre no export. Um botão mostra só elas, com contorno laranja. As caixas invisíveis de sombra do jogo são achadas sozinhas; as outras se marcam
  pela seleção. O Studio ainda não cria tampa.
- **Sala que não fecha:** uma marca vermelha mostra onde está aberta. Passagem aberta até o teto, de até 1,8 m, separa uma sala da outra.
- **MCP:** `room_light`, com `at` (um ponto no piso), `kind` (`auto`, `windowed`, `windowless`, `corridor`), `probes` e `zone` (`make`, `remake`), `look`, `follow` e `indirect` (`fill`); `add_elements` aceita `IndirectLight`; `organize` marca tampas (`sun_cap`, `not_sun_cap`) e `view_settings` as mostra (`sun_caps`); os avisos vêm em `findings`. `project`
  `check` traz os de todas as salas carregadas que têm sonda do projeto.
- **Limites:** um Studio sem esta versão que salvar o projeto perde a escolha manual e não abre projeto com volume de luz indireta. O volume de luz indireta
  não acompanha a parede sozinho, e o Studio não mostra o efeito dele. Luz que vem dentro de
  luminária do jogo (entidade) não é lida. Só dá para conferir sala que está carregada na vista.
- **Provado:** testes automáticos com sala reta, em L, curva, de peças soltas, com móveis, parede oca, janela recuada, corredor com arcos e sala aberta,
  também giradas e longe da origem; e a leitura de 16 pontos de um mapa de verdade, fora do Studio, com o mesmo tipo que o autor tinha dado a cada um.
  As caixas calculadas para esses pontos cobriram as paredes sem entrar no vizinho. 894 volumes de luz indireta do jogo lidos, escritos e relidos sem
  diferença. No Studio, com uma sala de kit: ler, abrir janela e porta, criar sonda e zona, trocar o tipo, puxar a parede, desfazer e refazer, ajuste à mão,
  desligar o acompanhamento, luz indireta (avisar, completar, copiar, contorno), salvar e exportar. E com um mapa grande: ler todas as salas, refazer a
  sonda e a zona de uma e desfazer, completar a luz indireta de um corredor, ver só as tampas e exportar com elas. Falta testar no jogo.


## 2026-12-22 — Como cada porta abre, desenhado na cena

- **A porta selecionada mostra como abre, lida do arquivo dela** (a mesma animação que o jogo toca): a de correr mostra o contorno da folha aberta e
  uma seta para o lado certo; a de abrir, o arco no chão, com a dobradiça no lugar; a que sobe, uma seta para cima. Porta dupla mostra as duas folhas,
  e a que abre para os dois lados mostra os dois arcos. Antes a seta ia sempre para o mesmo lado e a dobradiça podia ficar do lado errado.
- **Vermelho = folha à mostra:** a folha de correr abre onde não há parede para recebê-la (a partir de um quinto da folha, e só onde alguém pode
  pisar). As últimas dezenas de centímetros depois de uma quina não contam: muitas portas do próprio jogo são assim.
- **Todas de uma vez:** Exibir > Sobreposições > "Como as portas abrem" (também nas Configurações). Mostra as portas à vista até 60 m, não as que estão
  atrás de paredes. Vem desligado.
- **MCP:** `view_settings` com `door_openings:true` põe o desenho nas fotos; `get_objects` devolve `opens` (movimento, direção, quanto anda ou gira
  e se a folha fica dentro da parede).
- **Corrigido, folha da porta fechada:** a folha simples aparecia dentro da parede ao lado e as duas da porta dupla apareciam trocadas. Agora ficam
  fechadas no vão, como no jogo.
- **Limites:** persiana e portão que enrola mostram só a seta para cima; algumas portas de missão, com animação própria, não mostram nada. Miniatura
  de porta já guardada continua com a folha antiga até ser refeita.
- Cache de setores renovado (`ncwe-snapshot-v34p2`): a 1ª abertura relê os setores.
- **Provado:** 568 testes; nas 228 portas do jogo, as 2.948 posições fechadas lidas da animação batem com as desenhadas (175 portas têm movimento
  lido); e no Studio com um mapa real, sem perda de quadros por segundo. Falta testar no jogo.

## 2026-12-22 — Portas em parede de camadas e cômodos em casca montada à mão

- **Corrigido, porta e janela:** abrir a parede abria só uma das peças quando ela é feita de camadas (a parede e o forro fino, ou a parede da sala ao
  lado encostada nela). Agora abre todas as camadas encostadas, mesmo com as emendas dos módulos em lugares diferentes. Vale para "Abrir a parede
  aqui", colocar com o cursor, trocar a porta, mover e o MCP. Parede afastada (do outro lado do corredor) e móvel encostado não são cortados.
- **Colisão da porta:** a caixa solta que está no lugar exato da parede passa a acompanhá-la e abre junto. Mover, apagar ou desfazer devolve parede e
  colisão.
- **Aviso do que continua fechado:** a barra de status diz o que ainda fecha o vão. No MCP, `open_wall`, `place_in_wall` e o `exchange` do
  `structure` devolvem `still_closed` (id, nome e motivo). A colisão do próprio jogo não é conferida.
- **Corrigido, cômodo:** parede afinada, engrossada ou cortada curta pela escala agora conta como parede (ao pegar a parede ou o cômodo, puxar e
  desenhar). Antes era ignorada sem aviso, a sala não fechava e o forro fino entrava como objeto dela.
- **Forro na frente de parede cheia:** a parede do cômodo é o forro, que é o que se vê. A de trás vai junto quando o cômodo muda de lugar, mas não
  muda de aparência; se for de outro cômodo, fica com ele.
- **Trocar estilo ou altura** mantém a espessura de parede afinada ou engrossada.
- **MCP `structure`:** quando a sala não fecha, o erro diz onde está aberta, a largura do vão, entre quais peças, e quais peças dali não contam como
  parede e por quê. A resposta ganhou `behind` (paredes atrás do forro) e `left_out` (peças que ficaram de fora).
- **Provado:** 558 testes, e no Studio com mapas reais: portas (raios dos dois lados, mover, trocar, apagar e desfazer), salas que eram recusadas são
  lidas, e a altura muda sem engrossar o forro. Falta testar no jogo.

## 2026-12-22 — Cômodos como objetos, parede a parede, escadas e móveis por cômodo

- **Cômodo e parede são um objeto só:** no modo de construção, clique numa parede e ela vem inteira; clique de novo e vem o cômodo (o clique no
  piso também); mais uma vez, só a peça. Uma barra ao lado gira, duplica, muda a altura e a aparência, copia e cola o acabamento,
  guarda como prefab e apaga. Parede dividida com o vizinho fica quando o cômodo é apagado.
- **Trocar o que já está pronto:** altura, estilo ou cor da parede, do piso e do teto, com portas, janelas, furos e colisão mantidos. Porta e janela
  também se trocam por outra, com o furo no tamanho novo.
- **Alças** no meio de cada lado do cômodo escolhido puxam a parede. Móvel no caminho gera aviso; nada é apagado.
- **Parede a parede** (barra Desenhar): clique canto a canto, em 8 direções, com linhas de alinhamento. **Esc** volta um trecho, **Enter** termina;
  no primeiro canto o cômodo fecha, com piso e teto na forma desenhada (em L, por exemplo).
- **Como a parede inicial:** parede começada em outra herda o estilo e a altura dela (botão com o elo).
- **Ajuda ao lado do cursor:** teclas do momento, medidas e o motivo quando não cabe. O botão (i) da barra liga e desliga.
- **Escadas abrem a laje:** a escada mostra o espaço de quem sobe, abre o piso de cima e a abertura a acompanha se ela mudar de lugar. A colisão é
  uma rampa pelos degraus. Uma que já está no lugar: "Abrir a parede aqui". No catálogo, as que sobem de verdade vêm primeiro.
- **Móveis por cômodo:** quarto, sala, cozinha, banheiro, escritório, lazer, área externa e outros, com cerca de 2.600 peças do jogo e filtro por
  tipo. A busca sugere categorias ("geladeira" leva a Cozinha ▸ Geladeira).
- **MCP:** ferramenta nova `structure`; `open_wall` aceita escadas; `build_catalog` lista móveis por `room` e `kind`.
- **Corrigido:** paredes esticadas para fechar uma medida exata eram ignoradas ao ler o cômodo; uma peça de piso toda dentro de uma abertura
  impediria o export do projeto.
- **Provado:** 449 testes, provas no Studio e um export com cômodo, laje aberta e escada. Falta testar no jogo e com mouse e teclado de verdade.

## 2026-12-22 — Catálogo de construção: categorias, cores e as suas próprias peças

- **Catálogo maior (Adicionar ▸ Construção):** de 387 para 535 estilos de parede, piso e teto, e categorias novas: portas, janelas, escadas,
  colunas, corrimãos e cercas, telhados, acabamentos (cerca de 5 mil peças do jogo). As que abrem sozinhas vêm primeiro em Portas; cantos,
  pontas e pedaços vêm por último em cada categoria.
- **Cores:** quando a peça tem mais de uma aparência no jogo, uma caixa embaixo do catálogo deixa escolher. Vale para a parede, o piso e o
  teto que você desenha e para as peças colocadas, e vai no export.
- **As suas peças:** selecione objetos no mapa (do jogo ou do projeto) e aperte **+** no catálogo, ou botão direito ▸ "Adicionar ao catálogo
  de construção", e escolha a categoria: parede, piso, porta… ou uma nova, com o nome que quiser. Elas aparecem primeiro na categoria e em
  "Todas as minhas peças". Botão direito no cartão renomeia, muda de categoria ou remove. Ficam salvas no computador, para todo projeto.
- Peça sua marcada como parede ou piso também **desenha cômodos**, se a forma permitir: parede reta, que começa no chão e corre no eixo X da
  malha; piso de metros inteiros. Senão, o catálogo avisa e ela se coloca uma a uma. Porta e janela suas abrem a parede.
- **MCP:** ferramenta `build_catalog` (listar, adicionar, remover).
- **Corrigido:** desde o modo de desenhar cômodos, o Studio redesenhava as linhas e caixas da vista a cada quadro, à toa.
- **Limite:** a peça entra no catálogo como é no jogo: recorte, material trocado e escala do objeto escolhido não vão junto.

## 2026-12-22 — Modo de construção: câmera, barra de ferramentas e três vistas de parede

- **Novo:** a tecla **B** (ou World ▸ Modo de construção) agora entra num modo: a câmera vai para cima do piso que você olha, a 60° para
  baixo, e uma barra de ferramentas aparece embaixo da vista. **B** de novo, ou **Esc** sem nada na mão, sai e devolve a câmera ao lugar.
- **Barra:** selecionar, paredes (abre as peças de parede do kit; arraste no chão para desenhar o cômodo), puxar, portas, janelas, móveis,
  apagar, chão, teto, vista das paredes, encaixe e sair. Substitui a barra que ficava no topo do Outliner.
- **Três vistas de parede**, com **Home** e **End** (ou Alt+B, ou a barra): inteiras; frente baixa (as paredes entre cômodos e as de fora
  viradas para a câmera); todas baixas. A escolha fica salva.
- Parede baixa vira um toco de 50 cm, que ainda se clica e se seleciona; antes ela sumia. Porta, janela e quadro somem com a parede deles.
- Qual parede baixa depende só do giro da câmera, em oitavos de volta: andar, subir ou inclinar a câmera não faz parede piscar.
- **Corrigido:** a parede errada sumia quando o centro da tela caía fora do cômodo.
- **MCP:** `construction_view` ganhou `walls` (`full`, `front`, `low`) e `mode` (entra e sai como a tecla B, com a câmera).
  `hide_front_walls` continua aceito.
- **Sem andares:** saíram "andar de cima / de baixo". No lugar, o botão **Chão**: clique no terreno, numa laje ou num patamar, em qualquer
  altura, e os cômodos passam a ser desenhados ali, com uma grade de 1 m mostrando o plano. Page Up e Page Down agora só mudam a altura do
  corte, e o botão **Teto** mostra ou esconde o que está acima.
- **Desenhar paredes com opções à vista:** o botão Paredes já deixa uma parede na mão, e uma segunda barra mostra a forma (cômodo, uma parede,
  em volta de um piso), as larguras que aquele kit tem (misturar ou só uma), a altura e se leva piso e teto. As medidas aparecem na vista.
- **Altura da parede:** qualquer valor de 0,5 a 20 m. Usa a altura mais próxima que o kit tem (o industrial tem 2, 4 e 6 m) e estica só o que
  falta. Janela, porta, teto e puxar parede funcionam na parede esticada.
- **Em volta de um piso:** aponte para um piso colocado no projeto, mesmo em L ou de várias peças; a borda inteira ganha paredes.
- **Catálogo de estilos (Adicionar ▸ Paredes, pisos):** um cartão por estilo do jogo, com foto, em vez de centenas de peças soltas: 300 de
  parede (internas, externas, com janelas), 51 de piso e 36 de teto, com busca. Parede, piso e teto são escolhas separadas e combinam entre
  si. As medidas foram tiradas das malhas do jogo, porque muitos nomes não dizem o tamanho certo.
- **MCP:** no `construction_view` saiu `storey` (use `floor_z`, qualquer altura) e entrou `roof`.
- **Provado:** 332 testes e, no Studio, provas do modo, do desenho, dos estilos, dos furos e de puxar parede, com fotos. Falta: arrastar com o mouse de
  verdade nesta versão, e no jogo.
- Parede muito esticada (mais de 1,5 vez) deforma a textura; a linha de status avisa. "Em volta de um piso" só vale para peças do projeto e
  pode esticar um pouco a largura das peças; parede assim esticada não pode ser puxada depois.
- **Limites:** "Drop to ground" (End) fica sem tecla dentro do modo; o botão da barra lateral continua. Parede solta, que não fecha cômodo,
  só baixa em "todas baixas". Em fachada do jogo com muitos vãos, o lado de dentro é uma estimativa.
- A primeira abertura desta versão recompila os gráficos e demora alguns minutos.

## 2026-12-22 — Batente sem vão, janela na emenda e outros consertos do modo de construção

- **Corrigido:** o furo da parede tinha 3 cm de folga em volta da janela ou da porta, e a luz passava por ali. Agora ele termina 2 mm para
  dentro do batente. Peça colocada antes disto: selecione-a e use "Abrir a parede aqui" para refazer o furo.
- **Corrigido:** janela ou porta movida para cima da emenda de duas peças de parede só abria uma delas. Agora abre as duas, num só desfazer,
  e fecha a que ficou para trás. Vale também para "Abrir a parede aqui" e para o `place_in_wall` (resposta: `beside`).
- **Corrigido:** parede que já teve um furo e foi fechada volta a ser uma parede comum; antes ela segurava o "puxar paredes" (P).
- **MCP:** no `place_in_wall`, `gap` 0,03 traz de volta a folga antiga; ponto fora da face da parede é levado até ela (a peça ficava ao lado).
- **Provado:** com malhas do jogo, 13.440 raios em volta da janela e 10.080 em volta da porta, em 4 paredes: nenhum passa, numa peça só e na emenda,
  nem olhando a 63° de lado; no Studio, 25 conferências.
- **Limites:** o furo é retangular, do tamanho da peça. Persiana ou peça quebrada, de borda irregular, ainda pode mostrar fresta.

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
