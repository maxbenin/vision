# Vision no Linux (porte em andamento)

Este repositório é um porte para Linux do [Vision](https://github.com/adamosmanski/Vision),
criado por Adam Osmański e distribuído sob a [GPL-3.0](../LICENSE). O porte segue a mesma
licença. O alvo é o Ubuntu; o app Android (`src/Vision.Mobile`) não muda.

## Onde o porte está

| Fase | O que entrega | Estado |
|---|---|---|
| 0. Base no Linux | protocolo e testes rodando no Linux, CI no GitHub Actions, câmera virtual via v4l2loopback | feita (a câmera virtual é configurada à mão, abaixo) |
| 1. Núcleo separado | `src/Vision.Core` com rede, pipeline, segmentação, fundos, efeitos e o `VisionEngine` | feita |
| 2. Celular até a câmera virtual | app de console `vision-cli` escrevendo no `/dev/video10` | feita no código; falta conferir no Ubuntu com o módulo e o celular (abaixo) |
| 3. Webcam do computador | webcam V4L2 como fonte no `vision-cli`, junto do celular | feita no código; falta conferir com uma webcam de verdade (abaixo) |
| 4. Fundos e efeitos | fundos de imagem e vídeo, segmentação RVM na CPU ou na GPU NVIDIA (CUDA), os 13 teletransportes, tempo por quadro | feita no código; falta conferir na sua máquina, com a RTX (abaixo) |
| 5. Interface Avalonia | app gráfico `vision` no lugar do app WPF, que foi removido | feita no código; falta abrir na sua sessão do Ubuntu (abaixo) |
| 6. Pacote .deb | pacote `vision` (ou `vision-cpu`) com app, `vision-cli`, menu, ícones e v4l2loopback carregado no boot; aviso "em uso"; ajuda do firewall; link de atualizações | feita no código; falta instalar no seu Ubuntu (abaixo) |

## Estrutura

- `src/Vision.Protocol`: protocolo entre celular e PC (JPEG por TCP na porta 5000, descoberta por UDP na 5001). Sem mudanças.
- `src/Vision.Core` (novo): tudo o que não depende de interface nem de Windows.
  - `Engine/VisionEngine`: liga celular ou câmera local ao pipeline e à câmera virtual. Antes isso morava no `MainViewModel` do WPF.
  - `Sources/IVideoSource`: contrato da fonte local (webcam). No Linux vira V4L2 na fase 3.
  - `VirtualCam/IVirtualCamera`: contrato da câmera virtual. No Linux vira v4l2loopback na fase 2.
  - `Segmentation/BackgroundMatter`: o provedor de GPU agora é passado de fora (`ExecutionProviders.Cuda` no Linux); sem GPU, roda na CPU e guarda o motivo em `ProviderError`.
  - `Backgrounds/BackgroundController` (fase 4): liga e troca o fundo e dispara o teletransporte, sem interface. Antes isso morava no `BackgroundsViewModel` do WPF; agora o `vision-cli` e o app gráfico usam.
  - `Backgrounds/BackgroundLibrary`: miniaturas em PNG geradas com OpenCV, sem imagens do WPF.
- `src/Vision.Linux` (novo): o que é só do Linux. Na fase 3, a webcam:
  - `Sources/V4l2CameraFinder`: lista as webcams pelo `/sys/class/video4linux`, só nós de captura (tira o nó de metadados das webcams USB) e sem a câmera virtual do v4l2loopback. O id de cada webcam é o link de `/dev/v4l/by-id`, que não muda ao replugar.
  - `Sources/LinuxCamera`: implementa `IVideoSource` com o `VideoCapture` do OpenCV no backend V4L2, numa thread própria. Escolhe o modo pelos `ioctl` de listagem do V4L2 com a regra do app do Windows (perto de 1280x720, pelo menos 25 fps, MJPG antes de YUYV).
  - Câmera ocupada, sem permissão e desplugada viram as mensagens `Camera.InUse`, `Camera.AccessDenied` e `Camera.Disconnected`, agora com texto para o Linux nos 11 idiomas.

  Na fase 2, a câmera virtual:
  - `VirtualCam/V4l2LoopbackCamera`: abre o `/dev/video10`, define o formato por ioctl (YU12 1280x720) e escreve os quadros.
  - `VirtualCam/FfmpegVirtualCamera`: caminho de reserva que manda os quadros para o ffmpeg escrever no mesmo dispositivo.
  - As duas escrevem 30 quadros por segundo numa thread própria, repetindo o último quadro, como a Softcam faz no Windows.
- `src/Vision.Cli` (novo): app de terminal `vision-cli` (celular ou webcam -> `VisionEngine` com fundo e efeitos -> câmera virtual).
- `src/Vision.App` (fase 5): app gráfico `vision` em Avalonia 12, no lugar do app WPF. Mesma janela (barra de fontes,
  prévia com rotação, espelho e teletransporte, painéis de fundos, teletransporte, ajuda e configurações, barra de
  estado), mesmas cores e os mesmos textos nos 11 idiomas. Os ícones da fonte Segoe, que só existe no Windows, viraram
  caracteres Unicode. A janela usa a moldura do sistema (GNOME, KDE) em vez da moldura desenhada pelo app.
  - `ViewModels/*`: portados do WPF; a lógica de fundos agora fica no `BackgroundController` do núcleo.
  - `Services/AvaloniaFilePickerService`: seletor de arquivos do sistema (portal do desktop quando existe).
- `src/Vision.Linux/Desktop/AutostartEntry` (fase 5): "Iniciar ao entrar na sessão" grava
  `~/.config/autostart/vision.desktop` (padrão freedesktop), no lugar da chave Run do registro do Windows.
- O app WPF (`src/Vision.Desktop`), o instalador do Windows (`installer/vision.iss`) e a DLL da Softcam
  (`third_party/softcam`) foram removidos na fase 5, como combinado (sem app para Windows). Continuam no
  repositório original e no histórico do git (commit anterior à fase 5).
- `src/Vision.Linux/VirtualCam/DeviceReaders` (fase 6): descobre por `/proc/<pid>/fd` se outro programa está com a
  câmera virtual aberta, para o selo "Câmera virtual em uso".
- `packaging/linux` (fase 6): `build-deb.sh`, o lançador `vision.desktop`, os ícones e a configuração do
  v4l2loopback que o pacote instala em `/etc/modprobe.d` e `/etc/modules-load.d`.
- `tests/Vision.Core.Tests` (novo): testes do núcleo que rodam de verdade no Linux, com o OpenCV e o ONNX Runtime nativos.
- `tests/Vision.App.Tests` (fase 5): a janela de verdade aberta sem tela (Avalonia.Headless com Skia), clicando com
  o mouse e conferindo o que aparece.
- `tests/Vision.Linux.Tests` (novo): estruturas e números de ioctl do V4L2 conferidos contra o kernel, conversão para YU12,
  ritmo de 30 fps, o caminho do ffmpeg e o caminho inteiro da fase 2 (rede -> motor -> saída YU12), com um arquivo comum
  no lugar do dispositivo.

## Compilar e testar no Ubuntu

O Ubuntu 24.04 ou mais novo já tem o SDK do .NET 10 nos repositórios oficiais:

```bash
sudo apt update
sudo apt install -y dotnet-sdk-10.0
dotnet --list-sdks   # precisa mostrar 10.0.1xx ou mais novo
```

Na raiz do repositório:

```bash
dotnet build Vision.Linux.slnx
dotnet test Vision.Linux.slnx
```

O `global.json` pede o SDK 10.0.100 com `rollForward: latestFeature`, então tanto o SDK do
Ubuntu (10.0.1xx) quanto o da Microsoft (10.0.4xx) servem.

Os testes gravam um arquivo temporário em `~/.config/Vision/Backgrounds` e o apagam no fim.

## Câmera virtual (v4l2loopback)

A câmera virtual do Linux é um módulo do kernel, então precisa ser instalada e carregada na
sua máquina. Quem escreve nela é o `vision-cli` (seção seguinte).

```bash
sudo apt install -y v4l2loopback-dkms v4l-utils
sudo modprobe v4l2loopback devices=1 video_nr=10 card_label="Vision" exclusive_caps=1
v4l2-ctl --list-devices   # deve listar "Vision (platform:v4l2loopback-000)" em /dev/video10
```

Para conferir no navegador: abra a prévia de câmera do Google Meet, ou qualquer página de teste
de webcam no Chrome, e escolha a câmera "Vision". Com `exclusive_caps=1`, o Chrome só lista a câmera depois que algum
programa escreve nela. Para testar o módulo sozinho, sem o Vision, mande um padrão de teste com o ffmpeg:

```bash
sudo apt install -y ffmpeg
ffmpeg -re -f lavfi -i testsrc=size=1280x720:rate=30 -pix_fmt yuv420p -f v4l2 /dev/video10
```

Para carregar o módulo sozinho a cada boot:

```bash
echo v4l2loopback | sudo tee /etc/modules-load.d/vision.conf
echo 'options v4l2loopback devices=1 video_nr=10 card_label="Vision" exclusive_caps=1' | sudo tee /etc/modprobe.d/vision.conf
```

### Secure Boot

Com Secure Boot ligado, o kernel só carrega módulos assinados. No Ubuntu, a instalação do
`v4l2loopback-dkms` pede uma senha para cadastrar a chave (MOK); no próximo boot aparece uma
tela azul para confirmar com essa senha. Se o `modprobe` responder `Key was rejected by service`,
rode `sudo update-secureboot-policy --enroll-key` e reinicie.

### Rede

O celular acha o PC por broadcast UDP na porta 5001 e manda o vídeo por TCP na 5000. Com o ufw ligado:

```bash
sudo ufw allow 5000/tcp
sudo ufw allow 5001/udp
```

## Fase 2: celular na câmera virtual (`vision-cli`)

O `vision-cli` recebe o vídeo do app Vision do celular, passa pelo `VisionEngine` e escreve na
câmera virtual "Vision". Ele já abre escrevendo um quadro preto, então o Chrome lista a câmera
mesmo antes de o celular conectar, e a imagem volta ao preto quando o celular desconecta.

### Rodar

Com o módulo carregado (seção anterior) e as portas liberadas (seção Rede), na raiz do repositório:

```bash
dotnet run --project src/Vision.Cli
```

Deve aparecer algo assim:

```
[21:10:02] Câmera virtual "Vision" em /dev/video10 (YU12 1280x720 a 30 fps)
[21:10:02] Aguardando o celular (porta 5000)
[21:10:02] Descoberta automática ligada na porta 5001/udp. Abra o Vision no celular, na mesma rede.
```

Abra o app Vision no celular, na mesma rede Wi-Fi, e toque em Conectar. A cada 2 segundos o
terminal mostra os quadros por segundo do celular, o tempo de processamento, os quadros escritos
na câmera virtual e o uso de CPU. Teclas: `r` gira 90°, `m` espelha, `q` sai (Ctrl+C também).

Opções principais (`--help` mostra todas):

| Opção | Para quê |
|---|---|
| `--device /dev/video10` | outro dispositivo do v4l2loopback |
| `--port 5000` | outra porta TCP; o celular recebe a porta certa pela descoberta |
| `--output ffmpeg` | caminho de reserva pelo ffmpeg, se algum app não mostrar a imagem com o padrão |
| `--output none` | não abre câmera virtual; só recebe e mede (teste de rede sem o módulo) |
| `--mirror` | espelha a imagem do celular |
| `--lang pt` | idioma das mensagens do núcleo (o padrão é o do sistema) |

Para não compilar a cada vez: `dotnet publish src/Vision.Cli -c Release -o ~/vision-cli` e depois `~/vision-cli/vision-cli`.

### Testar sem o celular

Em outro terminal, o `Vision.TestSender` faz o papel do celular mandando a mesma foto a uns 30 quadros por segundo:

```bash
dotnet run --project tools/Vision.TestSender -- 127.0.0.1 /caminho/para/uma/foto.jpg
```

### Conferir nos apps

- **Chrome:** abra a prévia de câmera do Google Meet (ou `chrome://settings/content/camera`) e escolha "Vision".
- **Firefox:** numa página de teste de webcam, escolha "Vision" quando ele pedir a câmera. O Firefox do Ubuntu
  vem em Snap; se a câmera não aparecer, rode `snap connections firefox | grep camera` e, se estiver desligada,
  `sudo snap connect firefox:camera`.
- **OBS:** Fontes > + > Dispositivo de captura de vídeo (V4L2) > Dispositivo "Vision". Com `exclusive_caps=1`,
  inicie o `vision-cli` antes de adicionar a fonte.
- **Sem navegador:** `ffplay /dev/video10` mostra o que está saindo, e
  `v4l2-ctl -d /dev/video10 --get-fmt-video` deve mostrar `YU12` e `1280/720` enquanto o `vision-cli` roda.

### Lista para dar a fase 2 como pronta

Feita no seu Ubuntu, com o celular de verdade:

- [ ] O celular acha o PC sozinho e o vídeo aparece no Chrome, no Firefox e no OBS.
- [ ] 10 minutos seguidos perto de 30 fps no terminal (linha `celular: ... fps`), sem a imagem travar.
- [ ] Desconectar e reconectar no celular funciona sem reiniciar o `vision-cli`.
- [ ] Sem celular conectado, a câmera "Vision" mostra preto.
- [ ] Uso de CPU anotado (a linha do terminal mostra; 100% = um núcleo inteiro).

### Se algo der errado

| Sintoma | O que fazer |
|---|---|
| `/dev/video10 não existe` | carregue o módulo com o `modprobe` da seção anterior |
| `Sem permissão para abrir /dev/video10` | `sudo usermod -aG video $USER` e entre de novo na sessão |
| `está em uso com outro formato` | outro programa (um ffmpeg esquecido, o OBS) está usando o dispositivo; feche-o |
| Câmera não aparece no Chrome | confira se o `vision-cli` está rodando; com `exclusive_caps=1` ela só é listada enquanto alguém escreve |
| Imagem preta no Chrome com o celular conectado | veja se a linha `celular:` mostra fps; se mostrar, teste `--output ffmpeg` e me diga qual dos dois funciona |
| Celular não acha o PC | firewall (seção Rede), celular em outra rede ou rede de visitantes que isola aparelhos |
| `A porta 5000/tcp ou 5001/udp já está em uso` | outro `vision-cli` aberto; feche-o |

## Fase 3: webcam do computador como fonte

O `vision-cli` agora usa a webcam do computador, além do celular. A webcam passa pelo mesmo
pipeline (espelho, rotação e, na fase 4, fundos) e sai na câmera virtual "Vision".

### Rodar

```bash
dotnet run --project src/Vision.Cli -- --list-sources
```

Deve listar o celular como `0` e cada webcam com um número, o nó e o link estável, por exemplo:

```
Fontes (use o número, o nome ou o caminho em --source):
  0  phone  Celular (Wi-Fi), app Vision do celular pela rede
  1  HD Pro Webcam C920  /dev/video0  /dev/v4l/by-id/usb-046d_HD_Pro_Webcam_C920_ABC123-video-index0
```

A câmera "Vision" (`/dev/video10`) não deve aparecer. Para abrir já na webcam:

```bash
dotnet run --project src/Vision.Cli -- --source 1
```

`--source` aceita `phone`, o número da lista, `/dev/videoN`, o link do by-id ou parte do nome
(`--source c920`). Sem `--source`, o `vision-cli` abre na última fonte usada, guardada em
`~/.config/Vision/settings.json`. Com o app rodando, a tecla `c` troca para a próxima fonte (e relista as
webcams, então uma webcam plugada depois também entra). Ao abrir a webcam, o terminal mostra o modo
escolhido, por exemplo `Webcam /dev/video0: MJPG 1280x720 a 30 fps`, e a linha de estatísticas passa a
dizer `webcam: 30.0 fps`.

A webcam sai espelhada, como no app do Windows; `--no-mirror-camera` desliga, e a tecla `m` troca na hora.

Para ver os modos que a sua webcam oferece: `v4l2-ctl -d /dev/video0 --list-formats-ext` (pacote `v4l-utils`).

### Lista para dar a fase 3 como pronta

Feita no seu Ubuntu, com o módulo carregado (seção da câmera virtual) e uma webcam:

- [ ] `--list-sources` mostra a webcam e não mostra a câmera "Vision".
- [ ] Com `--source 1` (ou o número da webcam), a webcam aparece no Chrome pela câmera "Vision".
- [ ] A linha `webcam:` fica perto de 30 fps, se a webcam oferece 30 fps no modo mostrado.
- [ ] Com o Chrome usando a webcam direto (não a "Vision"), o `vision-cli` mostra a mensagem de câmera em uso.
- [ ] Desplugar a webcam USB com o app rodando mostra "a câmera foi desconectada" e a "Vision" fica preta, sem fechar o app.
- [ ] A tecla `c` alterna entre celular e webcam com o app rodando, e cada troca passa pelo preto.

### Se algo der errado

| Sintoma | O que fazer |
|---|---|
| A webcam não aparece em `--list-sources` | `v4l2-ctl --list-devices` mostra a webcam? Se não, o sistema não a reconheceu (cabo, porta USB, `dmesg`). |
| `sem permissão para abrir a câmera` | `sudo usermod -aG video $USER` e entre de novo na sessão |
| `outro aplicativo ... está usando a câmera` | feche o app que abriu a webcam direto (Chrome, Zoom, OBS) e use a "Vision" nele |
| Webcam abaixo de 15 fps | veja o modo mostrado ao abrir; se for YUYV em 1280x720, a webcam não tem MJPG nesse tamanho e o limite é do USB. Me mande a saída de `v4l2-ctl -d /dev/video0 --list-formats-ext` |
| Imagem verde, roxa ou listrada | formato que o OpenCV não converteu bem; me mande o modo mostrado ao abrir e a saída do `--list-formats-ext` |

## Fase 4: fundos virtuais e teletransporte

O `vision-cli` agora troca o fundo (imagem ou vídeo em loop) e faz os 13 teletransportes do original.
A pessoa é recortada pelo modelo RVM no ONNX Runtime 1.32, na GPU NVIDIA (CUDA) quando ela está
disponível e na CPU quando não está. Como no app original, o teletransporte só funciona com um fundo
escolhido.

### Rodar

```bash
dotnet run --project src/Vision.Cli -c Release -- --list-backgrounds
dotnet run --project src/Vision.Cli -c Release -- --list-teleports
dotnet run --project src/Vision.Cli -c Release -- --source 1 --background ~/Imagens/praia.jpg --teleport beam --teleport-color blue
```

Use `-c Release`: no Debug a segmentação fica bem mais lenta.

- `--background` aceita o número de `--list-backgrounds`, o nome de um fundo da biblioteca, o caminho de
  qualquer imagem (jpg, png, bmp) ou vídeo (mp4, mov, avi, mkv, webm), ou `none`. Sem a opção, volta o
  último fundo usado.
- Fundos postos em `~/.config/Vision/Backgrounds` entram na biblioteca (é a mesma pasta do app gráfico da fase 5).
- Teclas: `b` passa para o próximo fundo (e depois para "sem fundo"), `t` faz sumir e aparecer, `e` troca
  o estilo do teletransporte.
- Fundo, estilo, cor e a escolha da GPU ficam salvos em `~/.config/Vision/settings.json`.

Ao escolher o fundo, o terminal mostra onde a segmentação está rodando, e a linha de estatísticas
passa a mostrar o tempo dela:

```
[10:02:11] Modelo pronto (GPU)
[10:02:11] Fundo: praia (GPU)
[10:02:14] webcam: 30.0 fps, processamento 9.8 ms | fundo na GPU: segmentação 4.1 ms | ...
```

No ambiente de build, sem GPU (4 núcleos), a segmentação na CPU ficou em uns 30 ms por quadro e o
celular de teste passou a 26 a 27 fps. Uma CPU de desktop deve ficar parecida ou melhor; a RTX deve
ficar bem abaixo de 10 ms.

### GPU NVIDIA (CUDA)

O build padrão do `vision-cli` traz o ONNX Runtime com CUDA (pacote `Microsoft.ML.OnnxRuntime.Gpu.Linux`,
uns 280 MB a mais). Ele roda na CPU quando falta a GPU ou as bibliotecas, então o mesmo build serve
para qualquer máquina. Para um build só de CPU: `dotnet build -p:VisionCuda=false`.

O ONNX Runtime 1.32 precisa de:

1. Driver NVIDIA. A RTX 5070 Ti (Blackwell) precisa do driver com os módulos abertos (`-open`), e o CUDA 13 pede a versão 580 ou mais nova.
   `nvidia-smi` tem que mostrar a placa.
2. CUDA 13 (as bibliotecas `libcudart.so.13`, `libcublas.so.13`, `libcublasLt.so.13` e `libcurand.so.10`).
3. cuDNN 9 para CUDA 13 (`libcudnn.so.9`).

Os passos de instalação do CUDA 13 e do cuDNN 9 no Ubuntu 24.04 estão nas páginas da NVIDIA
(CUDA Toolkit Downloads e cuDNN Downloads, escolhendo Linux, x86_64, Ubuntu 24.04, deb (network)).
Basta a parte de bibliotecas: o pacote `cuda-libraries-13-<versão>` no lugar do `cuda-toolkit` inteiro,
e o `cudnn9-cuda-13`. Não consegui abrir o repositório da NVIDIA daqui, então confira os nomes exatos lá.

Depois de instalar, confira se as bibliotecas estão no caminho do sistema:

```bash
ldconfig -p | grep -E 'libcuda.so.1|libcudart.so.13|libcublasLt.so.13|libcublas.so.13|libcurand.so.10|libcudnn.so.9'
```

Precisa aparecer uma linha para cada uma das seis. Se as do CUDA faltarem, mas existirem em
`/usr/local/cuda-13*/lib64`, registre a pasta e rode de novo:

```bash
echo /usr/local/cuda-13/lib64 | sudo tee /etc/ld.so.conf.d/cuda-13.conf
sudo ldconfig
```

Se alguma ainda faltar, o `vision-cli` avisa qual, por exemplo
`GPU NVIDIA (CUDA) indisponível, usando a CPU: libcudnn.so.9 not found (...)`, e segue na CPU.
Para não tentar a GPU: `--gpu off` (fica salvo; `--gpu auto` volta a tentar).

### Lista para dar a fase 4 como pronta

Feita no seu Ubuntu, com a câmera virtual funcionando (fases 2 e 3):

- [ ] `--background` com uma foto: a pessoa aparece na frente da foto no Chrome, pela câmera "Vision".
- [ ] Com um vídeo mp4 de fundo, o fundo se mexe e volta ao começo no fim.
- [ ] Com o CUDA instalado, aparece `Modelo pronto (GPU)` e a segmentação fica abaixo de 10 ms.
- [ ] Com `--gpu off`, aparece `(CPU)` e a imagem continua igual, só mais lenta.
- [ ] A tecla `t` faz sumir e aparecer; com `e` dá para passar pelos 13 estilos e todos funcionam.
- [ ] `--teleport beam --teleport-color green` muda a cor do Ranger Teleport.
- [ ] Sem fundo, a tecla `t` avisa que precisa de um fundo.
- [ ] Ao abrir de novo sem opções, voltam o fundo e o estilo da última vez.

### Se algo der errado

| Sintoma | O que fazer |
|---|---|
| `GPU NVIDIA (CUDA) indisponível ... libcuda.so.1 not found` | falta o driver NVIDIA, ou ele não carregou: `nvidia-smi` e `sudo ubuntu-drivers list` |
| `... libcudart.so.13` ou `libcublas...` `not found` | falta o CUDA 13, ou a pasta dele não está no `ldconfig` (comandos acima). O CUDA 12 não serve para o ONNX Runtime 1.32. |
| `... libcudnn.so.9 not found` | falta o cuDNN 9 para CUDA 13 |
| As seis bibliotecas existem, mas aparece `(CPU)` com outro erro | me mande a linha vermelha do ONNX Runtime que sai logo antes e a saída de `nvidia-smi` |
| `Pipeline: ...` com erro de CUDA no meio do uso | o fundo é desligado; rode com `--gpu off` e me mande a mensagem |
| Segmentação na CPU acima de 50 ms (fps baixo) | confira se rodou com `-c Release`; senão use a GPU ou me mande o modelo da CPU |
| Fundo de vídeo não abre | o OpenCV usa o FFmpeg embutido; teste o mesmo arquivo com `ffprobe arquivo.mp4` e me mande o codec |
| Bordas da pessoa piscando | é o modelo; conte em que luz e com qual fundo acontece |

## Fase 5: app gráfico (`vision`)

![Janela do Vision no Linux, com uma webcam de teste e o painel de teletransporte](images/vision-app.png)

A imagem acima foi capturada pelo teste da janela, sem tela, com uma webcam de mentira. Os emojis dos estilos
aparecem em preto e branco porque o ambiente de build não usa a fonte colorida; no Ubuntu com interface gráfica,
a fonte Noto Color Emoji já vem instalada.

### Rodar

```bash
dotnet run --project src/Vision.App -c Release
```

Ou, depois de compilar, `src/Vision.App/bin/Release/net10.0/vision`. Sem placa NVIDIA, use `-p:VisionCuda=false`
para não baixar o ONNX Runtime com CUDA. O app usa a mesma câmera virtual (`/dev/video10`, seção do
v4l2loopback), o mesmo `~/.config/Vision/settings.json` e os mesmos fundos do `vision-cli`; não abra os dois juntos,
porque disputam as portas 5000 e 5001 (o app avisa na barra de estado).

### O que mudou em relação ao app do Windows

- Câmera virtual: o selo no alto à direita mostra "Câmera virtual pronta" ou, sem o módulo, "Câmera virtual ausente"
  e o comando para carregá-lo na Ajuda (dá para selecionar e copiar). Desde a fase 6 o selo também mostra
  "em uso" quando um app abre a câmera.
- Início automático: grava ou apaga `~/.config/autostart/vision.desktop`, que abre o app minimizado.
- Atualizações: o atualizador do Windows (baixar e instalar) foi tirado. Na fase 6 virou a versão instalada e
  o botão "Verificar agora", que abre a página de versões.
- O botão do GitHub abre este repositório (o porte); o original está no topo do README.

### Lista para dar a fase 5 como pronta

1. `dotnet run --project src/Vision.App -c Release` abre a janela, com a fonte "Celular (Wi-Fi)" e o selo da câmera virtual.
2. Com o módulo carregado, o selo fica cinza ("pronta"); sem ele, vermelho, e a Ajuda mostra o comando.
3. O celular conecta (bolinha verde na barra de estado) e a imagem aparece na prévia e na câmera "Vision" do Chrome.
4. A webcam aparece na lista de fontes; o botão ⟳ relista depois de plugar outra.
5. Painel de fundos: escolher uma imagem liga o fundo; "Adicionar fundo" abre o seletor de arquivos e copia o arquivo para `~/.config/Vision/Backgrounds`.
6. Com fundo, o botão Teletransporte e a tecla T funcionam; sem fundo, o botão fica apagado com a dica.
7. Configurações: trocar o idioma muda a janela na hora; "Iniciar ao entrar na sessão" cria o arquivo em `~/.config/autostart`; GPU ou CPU troca o provedor (veja a barra de estado).
8. Fechar e abrir de novo lembra fonte, fundo e estilo.

### Se algo der errado

| Sintoma | O que fazer |
|---|---|
| Janela não abre, erro de `libSkiaSharp` ou `libICE`/`libSM` | `sudo apt install -y libice6 libsm6 libfontconfig1` (o Ubuntu com interface já tem) |
| Janela abre no Wayland com borrão ou sem moldura | o Avalonia usa o XWayland; me mande o `echo $XDG_SESSION_TYPE` e uma captura |
| Emojis dos estilos aparecem como quadrados | `sudo apt install -y fonts-noto-color-emoji` |
| "Adicionar fundo" não abre nada | sem o portal do desktop, o Avalonia usa o seletor próprio; me diga o ambiente (GNOME, KDE, outro) |
| Barra de estado diz que a porta 5000 está em uso | feche o `vision-cli` ou outro Vision aberto |

## Fase 6: pacote .deb

O pacote instala o app gráfico e o `vision-cli` em `/opt/vision` (com o .NET embutido, sem precisar do SDK),
os comandos `vision` e `vision-cli`, o Vision no menu de aplicativos com ícone, e configura o v4l2loopback para
carregar no boot como `/dev/video10` "Vision". Ele depende do `v4l2loopback-dkms`, que o apt instala junto.

Há duas variantes, que se substituem:

| Pacote | Tamanho | Para quem |
|---|---|---|
| `vision` | uns 270 MB (.deb), 560 MB instalado | placa NVIDIA; usa CUDA quando o CUDA 13 e o cuDNN 9 estão instalados (seção da fase 4) e cai para a CPU sem eles |
| `vision-cpu` | uns 100 MB (.deb), 290 MB instalado | sem placa NVIDIA |

### Montar e instalar

```bash
git switch linux/fase-6   # ou main, depois do merge
packaging/linux/build-deb.sh          # artifacts/vision_2.1.1_amd64.deb
packaging/linux/build-deb.sh --cpu    # artifacts/vision-cpu_2.1.1_amd64.deb
sudo apt install ./artifacts/vision_2.1.1_amd64.deb
```

O CI também monta os dois pacotes em cada PR (artefato `deb-packages` na execução do workflow "Linux").

Com Secure Boot ligado, a instalação do `v4l2loopback-dkms` pede uma senha para a chave MOK e o módulo só carrega
depois de confirmar no próximo boot (seção Secure Boot). Se o módulo não carregar na hora, o pacote avisa e ele
carrega no boot seguinte.

Se você já carregou o módulo à mão nas fases anteriores, pode apagar os seus arquivos para não repetir opções:

```bash
sudo rm -f /etc/modules-load.d/vision.conf /etc/modprobe.d/vision.conf
```

O pacote usa `/etc/modprobe.d/vision-v4l2loopback.conf` e `/etc/modules-load.d/vision-v4l2loopback.conf`, que o
apt trata como arquivos de configuração (edições suas são preservadas nas atualizações). Se outro programa, como
o OBS, também usar o v4l2loopback, as opções dele e as do Vision se misturam; nesse caso ajuste o
`vision-v4l2loopback.conf` (por exemplo `devices=2 video_nr=10,11 card_label=Vision,OBS`).

### O que mais entrou na fase 6

- Selo "Câmera virtual em uso": o app olha a cada 2 segundos, em `/proc`, se outro programa do seu usuário está
  com o `/dev/video10` aberto. Um `v4l2-ctl --list-devices` pode acender o selo por um instante.
- Ajuda: comando do firewall (`sudo ufw allow 5000/tcp` e `5001/udp`) na parte do celular.
- Configurações > Atualizações: mostra a versão instalada; "Verificar agora" abre a página de versões do
  repositório. Não há download automático: instale o .deb novo com `sudo apt install ./vision_<versão>_amd64.deb`.
  A página ainda não tem versões; publicar uma (com o .deb anexado) é com você.
- No X11 a janela se chama `vision` (WM_CLASS), igual ao `StartupWMClass` do lançador, então o dock junta a janela
  ao ícone do menu.

### Lista para dar a fase 6 como pronta

1. `packaging/linux/build-deb.sh` termina com "Pronto: artifacts/vision_2.1.1_amd64.deb".
2. `sudo apt install ./artifacts/vision_2.1.1_amd64.deb` instala sem erro de dependência.
3. `lsmod | grep v4l2loopback` e `v4l2-ctl --list-devices` mostram a câmera "Vision" em `/dev/video10` (depois de
   reiniciar, se o Secure Boot pediu a chave).
4. O Vision aparece no menu de aplicativos com o ícone e abre pelo menu; o ícone no dock é o mesmo do menu.
5. Abrir a câmera "Vision" no Chrome (ou no Meet) muda o selo para "em uso"; fechar volta para "pronta".
6. Configurações > "Iniciar ao entrar na sessão", sair e entrar de novo: o Vision abre minimizado.
7. `sudo apt remove vision` tira o app e o menu; `sudo apt purge vision` tira também a configuração do módulo.
   O arquivo do início automático fica em `~/.config/autostart/vision.desktop` (é do seu usuário, o apt não mexe).

### Se algo der errado

| Sintoma | O que fazer |
|---|---|
| `apt` não acha `libicu74` ou `libgtk-3-0t64` | o pacote foi feito para o Ubuntu 24.04; me diga a versão (`lsb_release -a`) |
| Aviso `could not load v4l2loopback now` | Secure Boot (seção acima) ou falta do header do kernel: `sudo apt install linux-headers-$(uname -r)` e `sudo dpkg-reconfigure v4l2loopback-dkms` |
| Aviso `v4l2loopback was already loaded with other options` | feche os apps de câmera e rode `sudo modprobe -r v4l2loopback && sudo modprobe v4l2loopback`, ou reinicie |
| Ícone genérico no dock | me mande `xprop WM_CLASS` clicando na janela e o `echo $XDG_SESSION_TYPE` |
| O selo nunca mostra "em uso" | `sudo fuser -v /dev/video10` com o Chrome usando a câmera e me mande a saída |

## Conferido no build do Linux

- O runtime oficial do OpenCvSharp para linux-x64 (4.14.0.20261127) traz FFmpeg e V4L2
  (`Video I/O: FFMPEG: YES`, `v4l/v4l2: YES`). Os fundos em vídeo funcionam, e há teste disso.
- O modelo de segmentação (RVM) roda no ONNX Runtime de CPU no Linux, e um provedor de GPU
  indisponível volta para a CPU sem quebrar. Há testes dos dois casos.
- Fase 2, sem o módulo do kernel (o ambiente de build não tem `/dev/video*`): o `vision-cli --output none`
  recebeu o `Vision.TestSender` a cerca de 28 fps com uns 2 ms de processamento por quadro, respondeu à
  descoberta UDP e voltou a esperar o celular ao desconectar. A escrita em YU12, o ritmo de 30 fps e o caminho
  rede -> motor -> saída têm testes, usando um arquivo comum no lugar do dispositivo. O que só dá para ver na sua
  máquina: o `ioctl` aceito pelo v4l2loopback de verdade e a imagem nos apps.
- Fase 3, sem webcam (o ambiente de build não tem `/dev/video*`): as estruturas e os números dos `ioctl` de
  listagem de modos foram conferidos contra o `linux/videodev2.h` compilando um programa em C, e há testes
  deles. Há testes da escolha de modo, da lista de webcams (com pastas falsas no lugar do `/sys` e do `/dev`,
  incluindo nó de metadados, loopback, link do by-id e webcams repetidas), da leitura de um vídeo de verdade
  pelo OpenCV, da webcam desplugada ou parada e da troca entre webcam e celular no `VisionEngine`. O que só dá
  para ver na sua máquina: o OpenCV abrindo uma webcam real pelo V4L2, o modo que ela aceita e a detecção de
  câmera em uso.

- Fase 4, sem GPU e sem câmera: o `vision-cli` com `--background` recebeu o `Vision.TestSender` a 26 a 27 fps, com
  a segmentação RVM na CPU em uns 30 ms por quadro (4 núcleos), e salvou fundo, estilo e cor. O pacote com CUDA
  carrega e cai para a CPU quando faltam as bibliotecas. Há testes do fundo de imagem e de vídeo de ponta a ponta
  pelo pipeline, de arquivo quebrado, da volta para a CPU com o motivo, de recarregar o modelo, dos 13 estilos
  passando por sumir, escondido e aparecer, e de um ciclo completo de teletransporte pelo compositor com o RVM de
  verdade. O que só dá para ver na sua máquina: o CUDA na RTX 5070 Ti e a qualidade do recorte com uma pessoa real.

- Fase 5, sem tela e sem câmera: os testes abrem a janela com o Avalonia.Headless e o Skia, clicam nos botões da barra
  lateral com o mouse e conferem a câmera virtual ausente e pronta, a troca de idioma na hora (pt), o botão de
  teletransporte apagado sem fundo e aceso com um fundo de verdade (RVM na CPU) e a tecla T, o arquivo do início
  automático, a importação de um fundo com miniatura e a prévia de uma webcam de mentira desenhada na janela. O
  binário `vision` também abriu num X11 virtual (Xvfb) sem o módulo, com o selo de câmera virtual ausente e
  a barra de estado aguardando o celular na porta 5000. O que só dá para ver na sua máquina: a janela no GNOME (Wayland/XWayland),
  o seletor de arquivos do sistema e a imagem real do celular e da webcam.

- Fase 6, sem tela e sem módulo do kernel: os dois pacotes foram montados e instalados com `apt install` num
  Ubuntu 24.04 (contêiner), que puxou `v4l2loopback-dkms` e `dkms`; o `vision-cpu` foi trocado pelo `vision` sem
  conflito e o `purge` tirou tudo, incluindo a configuração do módulo. O lançador passa no `desktop-file-validate`,
  o `vision` instalado abriu no Xvfb com WM_CLASS `vision` e o `vision-cli --help` rodou. O `modprobe` falhou como
  esperado (contêiner sem módulos) e o pacote mostrou o aviso. Há testes do selo "em uso" com um processo de
  verdade abrindo o arquivo e com um `/proc` de mentira, e do botão "Verificar agora". O que só dá para ver na
  sua máquina: a DKMS compilando para o seu kernel, o Secure Boot, o menu e o dock do GNOME.

## Mudanças em relação ao original

Exigido pela GPL-3.0 (seção 5a): arquivos modificados a partir do Vision 2.1.1 (commit 6a6ce0f).

- 2026-12-15, fases 0 e 1: criação do `Vision.Core`, do `VisionEngine` e das interfaces
  `IVideoSource` e `IVirtualCamera`; código portável movido do `Vision.Desktop` para o núcleo,
  com namespaces `Vision.Core.*`; provedor de GPU configurável na segmentação; miniaturas em PNG;
  portas configuráveis no receptor e na descoberta; `global.json` aceitando o SDK do Ubuntu;
  solução `Vision.Linux.slnx`, testes do núcleo e CI no Ubuntu. O `JpegDecoder`, que não era
  usado, foi removido.
- 2026-12-15, fase 2: novos `src/Vision.Linux` (câmera virtual v4l2loopback e reserva via ffmpeg),
  `src/Vision.Cli` (app de terminal) e `tests/Vision.Linux.Tests`; `Vision.TestSender` com a opção
  `--port` e mensagens em português.
- 2026-12-15, fase 3: webcam V4L2 (`src/Vision.Linux/Sources`), fontes no `vision-cli` (`--list-sources`,
  `--source`, `--no-mirror-camera`, tecla `c`); textos de câmera em uso e sem permissão trocados para o Linux
  nos 11 idiomas; `AppPaths.UserData` não depende mais de `~/.config` já existir.
- 2026-12-15, fase 4: `BackgroundController` no núcleo (lógica tirada do `BackgroundsViewModel`); ONNX Runtime 1.32
  com CUDA no Linux, conferência das bibliotecas do CUDA antes de usar e motivo da volta para a CPU
  (`ProviderError`, texto `Backgrounds.GpuFallback` nos 11 idiomas); `BackgroundLibrary.FromFile`; fundos e
  teletransporte no `vision-cli` (`--background`, `--list-backgrounds`, `--teleport`, `--teleport-color`,
  `--list-teleports`, `--gpu`, teclas `b`, `t` e `e`); `--lang` aceita códigos com região (`pt-BR`);
  duas linhas dos sprites do teletransporte trocadas para não gerar aviso do analisador do OpenCvSharp.
- 2026-12-15, fase 5: app gráfico em Avalonia (`src/Vision.App`, ViewModels e janela portados do WPF) e testes
  da janela (`tests/Vision.App.Tests`); início automático pelo `~/.config/autostart` (`AutostartEntry`);
  `BackgroundLibrary.FilePatterns` no lugar do filtro de diálogo do WPF; textos da ajuda e da câmera virtual
  para o Linux, `Settings.StartWithWindows` virou `Settings.StartWithSystem`, novo `Help.VirtualCamModule` e
  `App.PortInUse`, `VirtualCam.CreateFailed` removido (11 idiomas). Removidos o app WPF (`src/Vision.Desktop`),
  o instalador do Windows (`installer/`) e a Softcam (`third_party/softcam`).
- 2026-12-15, fase 6: pacote .deb (`packaging/linux`: `build-deb.sh`, `vision.desktop`, ícones, configuração do
  v4l2loopback, `postinst`, `copyright`) e job `package` no CI; selo "em uso" da câmera virtual por `/proc`
  (`DeviceReaders`, `V4l2LoopbackCamera.IsConnected`); versão instalada e botão "Verificar agora" (página de
  versões) nas Configurações; WM_CLASS `vision` no X11; novos textos `Help.PhoneFirewall` e
  `Settings.UpdatesInfo` (11 idiomas).
