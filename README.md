<p align="center"><img src="src/Utilo/Assets/utilo.png" width="96" alt="Utilo"></p>

<h1 align="center">Utilo</h1>
<p align="center">Uma loja de pequenos apps para o Windows 11. Instale só o que usa, tudo num ícone perto do relógio.</p>

<p align="center"><img src="docs/telas/loja.jpg" width="900" alt="Utilo: a Loja com os Recomendados e todos os apps"></p>

## Telas

<table>
<tr>
<td width="50%"><img src="docs/telas/bandeja.jpg" alt="Painel da bandeja"><br><b>Painel da bandeja</b>: um clique no ícone do Utilo e seus apps aparecem, como o menu da setinha do Windows.</td>
<td width="50%"><img src="docs/telas/meus-apps.jpg" alt="Meus Apps"><br><b>Meus Apps</b>: favoritos, atalhos de teclado, atualizar e excluir cada extensão.</td>
</tr>
<tr>
<td width="50%"><img src="docs/telas/microfone.jpg" alt="Microfone na barra de tarefas"><br><b>Microfone</b>: volume, mudo, nível da voz ao vivo e a troca da entrada de áudio.</td>
<td width="50%"><img src="docs/telas/configuracoes.jpg" alt="Configurações"><br><b>Configurações</b>: tema, painel da bandeja, iniciar com o Windows e atualizações.</td>
</tr>
</table>

<sub>Imagens com dados fictícios.</sub>

## Como funciona

O Utilo fica como um ícone ao lado do relógio. Clicando nele, abre o painel com os apps que você instalou; o botão direito abre a Loja, as Configurações ou fecha o Utilo.

Na **Loja** cada app tem capa, vídeo, tamanho e o botão Abrir. Eles são baixados só quando você instala, têm versão própria e se atualizam sozinhos. Em **Meus Apps** você fixa os favoritos na barra lateral, troca o atalho de teclado, atualiza ou exclui.

O Utilo também mostra **quem está usando** um arquivo ou pasta: pelo botão direito no Explorador ou sozinho, quando o Windows avisa "Arquivo em Uso" ao apagar, mover ou renomear. Um clique fecha o programa e o Windows tenta de novo.

| App | O que faz |
|---|---|
| Histórico da área de transferência | Tudo o que você copia fica guardado, com pesquisa e filtros. Atalho: Windows + V. |
| Histórico do PC | O que foi criado, baixado, renomeado, movido ou apagado no PC. Atalho: Windows + H. |
| Prateleira | Guarde arquivos, prints, links e textos para depois. Atalho: Ctrl + Shift + Espaço. |
| Atalhos de texto | Digite um código como /mcd e ele vira o texto que você salvou. |
| Notas em arquivos e pastas | Deixe um recado em qualquer arquivo ou pasta. |
| Cartão do arquivo | Tipo, tamanho, autor, nota e de onde veio ao parar o mouse. |
| Espiar com a barra de espaço | Prévia de qualquer arquivo apertando Espaço no Explorador. Atalho: Espaço. |
| Colar print como arquivo | Ctrl + V numa pasta cria um .png com a imagem copiada. Atalho: Ctrl + V. |
| Cópia confiável | Copie arquivos com pausa, sem parar nos erros e com conferência. Atalho: Ctrl + Shift + V. |
| Microfone na barra de tarefas | Volume, mudo e troca da entrada de áudio perto do relógio. |
| Utilo Sound | Mesa de som: microfones, programas, arquivos ou todo o áudio do computador saindo onde você quiser, com gravador. |
| Utilo Faixas | Separe a voz, a bateria, o baixo e o resto de qualquer música, no próprio PC, e exporte como quiser. |
| Utilo Docs | Endireite fotos de documentos, leia o texto (OCR do Windows), assine e salve em PDF pesquisável, Word ou Excel, sem internet. |
| Utilo PDF | Desenhe, anote e tarje PDFs, monte formulários, assine, proteja com senha, comprima e organize as páginas, sem internet. |
| Utilo Fotos | Edite fotos em camadas sem mexer no original: luz, cor, recorte, texto, censura, filtros, máscaras e IA local baixada só se você quiser. |
| Utilo RGB | Todas as luzes do PC num lugar só: 10 efeitos prontos, efeitos por peça, linha do tempo própria e até 6 perfis. Usa o OpenRGB, que ele mesmo instala com um clique. |
| Utilo Record | Grava a tela, uma janela ou uma região, com webcam, som do PC e microfone. Cenas com transições, desfoque de áreas, replay dos últimos instantes e gravação pela placa de vídeo quando o PC tem uma que grava. |
| Brilho e Tela | Brilho, temperatura de cor e entrada (HDMI, DisplayPort, USB-C) de cada monitor, num clique ou por atalho de teclado. |
| Conta-gotas e paletas | Capture cores da tela e organize em pastas com os códigos prontos. |
| Colagem inteligente | O Ctrl+V se adapta ao programa: texto limpo, formatado ou em colunas na planilha. |
| PiP de qualquer janela | Recorte um pedaço de qualquer programa e deixe flutuando por cima de tudo. |
| Pastas | Pastas na grade de ícones da área de trabalho, com atalhos clicáveis direto. |
| Tempo Reverso | Ctrl+Shift+T em qualquer lugar: reabra o que fechou e desfaça o que mudou. Atalho: Ctrl + Shift + T. |

Tudo segue o tema claro ou escuro do Windows (ou o que você escolher nas Configurações).

## Baixar

Baixe o instalador mais novo em **[Releases](../../releases/latest)** (`Utilo-Instalador-X.Y.Z.exe`) e abra.
O Utilo abre junto com o Windows e se atualiza sozinho quando sai uma versão nova.

## Notas de atualização

Veja o [CHANGELOG.md](CHANGELOG.md) ou, no Utilo, **Configurações > Notas de atualização**.

## Para quem programa

- C# / WPF, .NET 10 (`src/Utilo` e uma DLL por app em `src/Addons`)
- Catálogo da Loja em `extensoes/catalogo.json`; cada app é publicado como `Utilo-<id>-<versão>.zip` no lançamento `extensoes`
- Instalador com NSIS (`installer/utilo.nsi`)
- `./build.sh` gera `installer/Utilo-Instalador-X.Y.Z.exe` e os pacotes dos apps em `publish/extensoes` (precisa do .NET SDK 10, do `makensis`, do MinGW-w64, do `openssl` e do `osslsigncode`)
- `./build.sh --teste [nome.exe]` põe os apps dentro do instalador e não grava os hashes de teste em `extensoes/catalogo.json`
- O Utilo só instala o pacote cujo SHA-256 está no catálogo. Ao lançar, copie `publish/extensoes/*.zip` para `lancamento/extensoes` e envie junto com o `extensoes/catalogo.json` que o `./build.sh` atualizou; `python3 tools/catalogo.py --conferir lancamento/extensoes` confirma que batem

### Certificado

O pacote do menu do Windows 11 é assinado com um certificado próprio. O `build.sh` lê o caminho e a senha só destas variáveis, sem valor padrão:

| Variável | O que é |
|---|---|
| `UTILO_CERT` | caminho do `.pfx` |
| `UTILO_CERT_PASS` | senha do `.pfx` |

Para criar um novo, fora da pasta do projeto (o nome precisa ser `CN=Utilo`, igual ao `Publisher` de `package/AppxManifest.xml`):

```bash
umask 077 && mkdir -p ~/certificados && cd ~/certificados
read -rsp "Senha nova: " UTILO_CERT_PASS && export UTILO_CERT_PASS
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -subj "/CN=Utilo" \
  -addext "basicConstraints=critical,CA:FALSE" -addext "keyUsage=critical,digitalSignature" \
  -addext "extendedKeyUsage=codeSigning" -keyout utilo.key -out utilo.crt -passout env:UTILO_CERT_PASS
openssl pkcs12 -export -inkey utilo.key -in utilo.crt -out utilo.pfx \
  -passin env:UTILO_CERT_PASS -passout env:UTILO_CERT_PASS
export UTILO_CERT=~/certificados/utilo.pfx
```

Depois, na pasta do projeto, troque a parte pública que vai no instalador (só ela entra no Git):

```bash
openssl x509 -in ~/certificados/utilo.crt -outform der -out installer/utilo.cer
```

Ao trocar de certificado, faça o instalador remover também o anterior (`CERT_ANTIGO` em `installer/utilo.nsi`): senão os PCs que já têm o Utilo continuam confiando nele.

Guarde a senha num gerenciador de senhas. Nunca envie `.pfx`, `.key` ou senha para o Git.

Sem certificado, `./build.sh --teste --sem-assinatura` gera um instalador só para o próprio PC: o Windows recusa o pacote e o Utilo fica apenas em "Mostrar mais opções".

## Licença

[MIT](LICENSE)

O supressor de ruído do Utilo Sound é o [RNNoise](https://github.com/xiph/rnnoise), da Xiph.Org e autores, com licença BSD de 3 cláusulas ([texto](terceiros/rnnoise/LICENCA.txt)). O código original está em `terceiros/rnnoise`.

O Utilo Faixas usa o [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) com DirectML, da Microsoft, e o [SoundTouch.Net](https://github.com/owoudenberg/soundtouch.net) (LGPL 2.1), sem alterações. Os modelos de separação são o [HT-Demucs](https://github.com/facebookresearch/demucs), da Meta (MIT), de quatro e de seis faixas, e o UVR-MDX-NET 9482, do [Ultimate Vocal Remover](https://github.com/Anjok07/ultimatevocalremovergui): não vão no instalador e só baixam quando a pessoa pede. A lista completa está em [LICENCAS.txt](src/Addons/Faixas/LICENCAS.txt).

O Utilo Docs usa o [OpenCvSharp](https://github.com/shimat/opencvsharp) com o [OpenCV](https://opencv.org) (Apache 2.0) e o [Open XML SDK](https://github.com/dotnet/Open-XML-SDK) (MIT). A lista está em [LICENCAS.txt](src/Addons/UtiloDocs/LICENCAS.txt).

O Utilo PDF usa o [PDFium](https://pdfium.googlesource.com/pdfium) (BSD e Apache 2.0) para desenhar e o [PDFsharp](https://github.com/empira/PDFsharp) 6.2.4 (MIT) para gravar. A lista está em [LICENCAS.txt](src/Addons/UtiloPDF/LICENCAS.txt).

O Utilo Fotos usa o [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT) para abrir, gravar e escrever nas imagens e o [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT) com a DirectML para a IA. Os modelos não vão no pacote. A lista está em [LICENCAS.txt](src/Addons/UtiloFotos/LICENCAS.txt).

O Utilo RGB conversa com o [OpenRGB](https://openrgb.org) (GPL 2.0) pela rede local do próprio PC. O OpenRGB é um programa à parte: nenhum pedaço dele vai no Utilo. Com o clique em Instalar, o Utilo RGB baixa a versão oficial dele e, se faltarem, o [PawnIO](https://pawnio.eu) (GPL 2.0) e o Visual C++ da Microsoft, confere cada um e abre o instalador.

O Utilo Record grava com o [FFmpeg](https://ffmpeg.org) 8.1 (LGPL 2.1, sem alterações, em DLLs separadas), pelo [FFmpeg.AutoGen](https://github.com/Ruslan-B/FFmpeg.AutoGen) (LGPL 3.0), e captura com o [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) e o [NAudio](https://github.com/naudio/NAudio) (MIT). O codificador x264 (GPL) não vai no pacote: só baixa quando a pessoa pede. A lista está em [LICENCAS.txt](src/Addons/UtiloRecord/LICENCAS.txt).
