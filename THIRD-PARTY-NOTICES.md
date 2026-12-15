# Komponenty zewnętrzne

Vision korzysta z poniższych bibliotek i modeli. Każdy z nich podlega własnej licencji; pełne treści licencji znajdują się w repozytoriach źródłowych podanych niżej.

## Dołączane do aplikacji Windows

| Komponent | Zastosowanie | Licencja | Źródło |
|---|---|---|---|
| Softcam | kamera wirtualna (filtr DirectShow) | MIT | https://github.com/tshino/softcam |
| Robust Video Matting (model `rvm_mobilenetv3_fp32.onnx`) | wycinanie osoby z tła | GPL-3.0 | https://github.com/PeterL1n/RobustVideoMatting |
| ONNX Runtime (DirectML) | uruchamianie modeli AI | MIT | https://github.com/microsoft/onnxruntime |
| OpenCvSharp | obróbka obrazu i wideo | Apache-2.0 | https://github.com/shimat/opencvsharp |
| OpenCV | obróbka obrazu i wideo (biblioteka natywna) | Apache-2.0 | https://github.com/opencv/opencv |
| CommunityToolkit.Mvvm | MVVM | MIT | https://github.com/CommunityToolkit/dotnet |

## Dołączane do aplikacji Android

| Komponent | Zastosowanie | Licencja | Źródło |
|---|---|---|---|
| .NET MAUI | interfejs aplikacji | MIT | https://github.com/dotnet/maui |
| AndroidX CameraX (powiązania .NET) | obsługa aparatu | Apache-2.0 / MIT | https://github.com/dotnet/android-libraries |
| CommunityToolkit.Mvvm | MVVM | MIT | https://github.com/CommunityToolkit/dotnet |

## Uwagi

- Softcam zawiera bibliotekę DirectShow Base Classes z Microsoft Windows Samples (licencja MIT).
- Model Robust Video Matting jest udostępniany na licencji GPL-3.0; z tego powodu cały projekt Vision jest udostępniany na tej samej licencji.

## Porte para Linux

Componentes usados pelo build do Linux (ver [docs/linux.md](docs/linux.md)). Cada um segue a própria licença.

| Componente | Uso | Licença | Fonte |
|---|---|---|---|
| OpenCvSharp4.official.runtime.linux-x64 | OpenCV nativo para Linux | Apache-2.0 | https://github.com/shimat/opencvsharp |
| FFmpeg (dentro do runtime do OpenCV para Linux) | leitura de fundos em vídeo | LGPL-2.1 ou posterior | https://ffmpeg.org |
| ONNX Runtime (CPU; CUDA opcional) | execução do modelo de segmentação | MIT | https://github.com/microsoft/onnxruntime |
| v4l2loopback | câmera virtual (módulo do kernel instalado à parte, não distribuído aqui) | GPL-2.0 | https://github.com/umlaeute/v4l2loopback |
| Avalonia (com SkiaSharp e HarfBuzzSharp) | interface gráfica do app `vision` | MIT | https://github.com/AvaloniaUI/Avalonia |
| Inter (Avalonia.Fonts.Inter) | fonte da interface | OFL-1.1 | https://github.com/rsms/inter |
| CommunityToolkit.Mvvm | MVVM | MIT | https://github.com/CommunityToolkit/dotnet |

O app do Windows (WPF, Softcam/DirectShow, ONNX Runtime DirectML) foi removido deste repositório na fase 5;
as linhas acima, em polonês, descrevem o app original e continuam válidas para ele.
