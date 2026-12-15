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
| 3. Webcam do computador | fonte V4L2 implementando `IVideoSource` | próxima |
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
- `src/Vision.Linux` (novo): o que é só do Linux. Na fase 2, a câmera virtual:
  - `VirtualCam/V4l2LoopbackCamera`: abre o `/dev/video10`, define o formato por ioctl (YU12 1280x720) e escreve os quadros.
  - `VirtualCam/FfmpegVirtualCamera`: caminho de reserva que manda os quadros para o ffmpeg escrever no mesmo dispositivo.
  - As duas escrevem 30 quadros por segundo numa thread própria, repetindo o último quadro, como a Softcam faz no Windows.
- `src/Vision.Cli` (novo): app de terminal `vision-cli` (celular -> `VisionEngine` -> câmera virtual).
- `src/Vision.Desktop`: app WPF original, mantido só como referência para a interface da fase 5. Ele usa o `Vision.Core` e ainda compila (no Linux, com `EnableWindowsTargeting`), mas não faz parte do build do Linux.
- `tests/Vision.Core.Tests` (novo): testes do núcleo que rodam de verdade no Linux, com o OpenCV e o ONNX Runtime nativos.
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
