# Vision no Linux (porte em andamento)

Este repositório é um porte para Linux do [Vision](https://github.com/adamosmanski/Vision),
criado por Adam Osmański e distribuído sob a [GPL-3.0](../LICENSE). O porte segue a mesma
licença. O alvo é o Ubuntu; o app Android (`src/Vision.Mobile`) não muda.

## Onde o porte está

| Fase | O que entrega | Estado |
|---|---|---|
| 0. Base no Linux | protocolo e testes rodando no Linux, CI no GitHub Actions, câmera virtual via v4l2loopback | feita (a câmera virtual é configurada à mão, abaixo) |
| 1. Núcleo separado | `src/Vision.Core` com rede, pipeline, segmentação, fundos, efeitos e o `VisionEngine` | feita |
| 2. Celular até a câmera virtual | app de console `Vision.Cli` escrevendo no `/dev/video10` | próxima |
| 3. Webcam do computador | fonte V4L2 implementando `IVideoSource` | a fazer |
| 4. Fundos e efeitos | CUDA opcional na RTX, medição de tempo por quadro | a fazer |
| 5. Interface Avalonia | app gráfico | a fazer |
| 6. Pacote .deb | instalação e câmera virtual automáticas | a fazer |

## Estrutura

- `src/Vision.Protocol`: protocolo entre celular e PC (JPEG por TCP na porta 5000, descoberta por UDP na 5001). Sem mudanças.
- `src/Vision.Core` (novo): tudo o que não depende de interface nem de Windows.
  - `Engine/VisionEngine`: liga celular ou câmera local ao pipeline e à câmera virtual. Antes isso morava no `MainViewModel` do WPF.
  - `Sources/IVideoSource`: contrato da fonte local (webcam). No Linux vira V4L2 na fase 3.
  - `VirtualCam/IVirtualCamera`: contrato da câmera virtual. No Linux vira v4l2loopback na fase 2.
  - `Segmentation/BackgroundMatter`: o provedor de GPU agora é passado de fora (DirectML no Windows, `ExecutionProviders.Cuda` no Linux); sem GPU, roda na CPU.
  - `Backgrounds/BackgroundLibrary`: miniaturas em PNG geradas com OpenCV, sem imagens do WPF.
- `src/Vision.Desktop`: app WPF original, mantido só como referência para a interface da fase 5. Ele usa o `Vision.Core` e ainda compila (no Linux, com `EnableWindowsTargeting`), mas não faz parte do build do Linux.
- `tests/Vision.Core.Tests` (novo): testes do núcleo que rodam de verdade no Linux, com o OpenCV e o ONNX Runtime nativos.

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
sua máquina. Nesta fase ninguém escreve nela ainda: ela aparece preta. Isso muda na fase 2.

```bash
sudo apt install -y v4l2loopback-dkms v4l-utils
sudo modprobe v4l2loopback devices=1 video_nr=10 card_label="Vision" exclusive_caps=1
v4l2-ctl --list-devices   # deve listar "Vision (platform:v4l2loopback-000)" em /dev/video10
```

Para conferir no navegador: abra a prévia de câmera do Google Meet, ou qualquer página de teste
de webcam no Chrome, e escolha a câmera "Vision". Com `exclusive_caps=1`, o Chrome só lista a câmera depois que algum
programa escreve nela. Para testar antes da fase 2, mande um padrão de teste com o ffmpeg:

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

## Conferido no build do Linux

- O runtime oficial do OpenCvSharp para linux-x64 (4.14.0.20261127) traz FFmpeg e V4L2
  (`Video I/O: FFMPEG: YES`, `v4l/v4l2: YES`). Os fundos em vídeo funcionam, e há teste disso.
- O modelo de segmentação (RVM) roda no ONNX Runtime de CPU no Linux, e um provedor de GPU
  indisponível volta para a CPU sem quebrar. Há testes dos dois casos.

## Mudanças em relação ao original

Exigido pela GPL-3.0 (seção 5a): arquivos modificados a partir do Vision 2.1.1 (commit 6a6ce0f).

- 2026-12-15, fases 0 e 1: criação do `Vision.Core`, do `VisionEngine` e das interfaces
  `IVideoSource` e `IVirtualCamera`; código portável movido do `Vision.Desktop` para o núcleo,
  com namespaces `Vision.Core.*`; provedor de GPU configurável na segmentação; miniaturas em PNG;
  portas configuráveis no receptor e na descoberta; `global.json` aceitando o SDK do Ubuntu;
  solução `Vision.Linux.slnx`, testes do núcleo e CI no Ubuntu. O `JpegDecoder`, que não era
  usado, foi removido.
