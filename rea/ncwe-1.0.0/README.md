# NCWE Studio 1.0.0: código decompilado (referência)

Engenharia reversa do NCWE Studio 1.0.0 (03/11/2026, jogo 2.5), distribuído pelos autores sob **GPL-3.0-only**
(o `LICENSE.txt` do pacote é o mesmo `LICENSE` da raiz deste repositório). Este repositório público só tinha a
versão 2.31 (commit `fc1c9a5`). A pasta serve de referência para trazer as funções do 1.0 para o fork. **Não é compilada**:
fica fora da solução `NCWE.slnx`.

## Como foi feito (16/12/2026)

- Ferramenta: ILSpy `ilspycmd` 11.3.0.10298, `ilspycmd -p -o <pasta> <assembly>`, um projeto por assembly. Os `.pdb`
  que vêm no pacote dão os nomes reais de variáveis e arquivos. O resultado é o que o ILSpy gerou, sem edição manual.
- Origem: as DLLs do pacote `NCWE-Studio-1.0.0-win-x64`. Os SHA-256 estão em [`SHA256-ORIGEM.txt`](SHA256-ORIGEM.txt).
- `xbf/`: as telas em XAML compilado (`.xbf`), copiadas sem mudança. Ainda falta convertê-las de volta para XAML.

## Limites

- Código decompilado não é a fonte original: comentários se perdem e algumas construções (switch de padrão, `async`,
  lambdas) saem mais longas e com nomes gerados. O comportamento é o do binário.
- `NCWE.Mcp.exe` não está aqui: ele vem empacotado num executável único (bundle .NET de 37 MB), e é preciso extrair o
  bundle antes de decompilar.
- O 1.0 usa o WolvenKit `9.1.1-ncwe25.2`. Pelo `Credits.dependencies.json` do próprio pacote, ele foi gerado do commit
  `95074158ed971aea39fc8abc50c2574381f4aad2` de <https://github.com/WolvenKit/WolvenKit> (MIT). O decompilado do
  WolvenKit não entra aqui.

## Pastas

| Pasta | Assembly |
|---|---|
| `Core` | `NCWE.Core.dll` |
| `Formats` | `NCWE.Formats.dll` |
| `Export` | `NCWE.Export.dll` |
| `Render` | `NCWE.Render.dll` |
| `Collab`, `Collab.Client` | `NCWE.Collab.dll`, `NCWE.Collab.Client.dll` |
| `Studio` | `NCWE.Studio.dll` (inclui as traduções e os créditos/licenças embutidos) |
