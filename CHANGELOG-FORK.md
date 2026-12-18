# Changelog do fork (NCWE-CE de ygoramaral96)

O que o fork acrescenta ao NCWE Studio do Open2077 (`CHANGELOG.md` é o do upstream). Cada push no `main` gera uma
build: um Release no GitHub com o Studio e o `NCWE.Mcp.exe` numa pasta só, e as notas tiradas da **seção do topo**
deste arquivo, seguidas da lista automática dos PRs. Toda mudança que entra no `main` acrescenta uma seção nova no topo.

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
