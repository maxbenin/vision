#!/usr/bin/env bash
# Monta o pacote .deb do Vision para Ubuntu (amd64).
#
#   packaging/linux/build-deb.sh            # pacote "vision", com CUDA (ONNX Runtime GPU)
#   packaging/linux/build-deb.sh --cpu      # pacote "vision-cpu", só CPU (uns 280 MB a menos)
#
# Saída: artifacts/vision_<versão>_amd64.deb (ou vision-cpu_...).
# Precisa do SDK .NET de global.json e do dpkg-deb. Não precisa de root.
set -euo pipefail

cuda=true
package=vision
for arg in "$@"; do
    case "$arg" in
        --cpu) cuda=false; package=vision-cpu ;;
        -h|--help) sed -n '2,9p' "$0"; exit 0 ;;
        *) echo "Opção desconhecida: $arg" >&2; exit 2 ;;
    esac
done

here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
version="${VISION_VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/Directory.Build.props" | head -1)}"
maintainer="${DEB_MAINTAINER:-maxbenin <maxbenin@users.noreply.github.com>}"
out="$repo/artifacts"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
root="$work/root"
app="$root/opt/vision"

export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

publish() {
    dotnet publish "$repo/src/$1" -c Release -r linux-x64 --self-contained \
        -p:VisionCuda="$cuda" -p:DebugType=none -p:DebugSymbols=false \
        -o "$app" --nologo -v quiet
}

echo "Publicando o app e o vision-cli ($package $version, CUDA=$cuda)..."
publish Vision.App
publish Vision.Cli
# O Vision só usa o provedor CUDA; o do TensorRT pediria bibliotecas que o pacote não traz.
rm -f "$app/libonnxruntime_providers_tensorrt.so"

mkdir -p "$root/usr/bin" "$root/usr/share/applications" "$root/usr/share/doc/vision" \
         "$root/etc/modprobe.d" "$root/etc/modules-load.d" "$root/DEBIAN"
ln -s /opt/vision/vision "$root/usr/bin/vision"
ln -s /opt/vision/vision-cli "$root/usr/bin/vision-cli"
install -m 644 "$here/vision.desktop" "$root/usr/share/applications/vision.desktop"
for size in 32 48 64 128 256; do
    install -D -m 644 "$here/icons/vision-$size.png" "$root/usr/share/icons/hicolor/${size}x${size}/apps/vision.png"
done
install -m 644 "$here/modprobe-vision.conf" "$root/etc/modprobe.d/vision-v4l2loopback.conf"
install -m 644 "$here/modules-load-vision.conf" "$root/etc/modules-load.d/vision-v4l2loopback.conf"
install -m 644 "$here/debian/copyright" "$root/usr/share/doc/vision/copyright"
install -m 644 "$repo/THIRD-PARTY-NOTICES.md" "$root/usr/share/doc/vision/THIRD-PARTY-NOTICES.md"
install -m 755 "$here/debian/postinst" "$root/DEBIAN/postinst"

# Permissões previsíveis, seja qual for o umask de quem monta.
find "$app" -type d -exec chmod 755 {} +
find "$app" -type f -exec chmod 644 {} +
chmod 755 "$app/vision" "$app/vision-cli" "$app/createdump"

cat > "$root/DEBIAN/conffiles" <<CONF
/etc/modprobe.d/vision-v4l2loopback.conf
/etc/modules-load.d/vision-v4l2loopback.conf
CONF

if [ "$package" = vision ]; then other=vision-cpu; else other=vision; fi
installed_size="$(du -sk --exclude=DEBIAN "$root" | cut -f1)"

cat > "$root/DEBIAN/control" <<CONTROL
Package: $package
Version: $version
Architecture: amd64
Maintainer: $maintainer
Installed-Size: $installed_size
Depends: v4l2loopback-dkms, libc6 (>= 2.35), libgcc-s1, libstdc++6, zlib1g, libicu74 | libicu72 | libicu70, libgtk-3-0t64 | libgtk-3-0, libfontconfig1, libfreetype6, libharfbuzz0b, libx11-6, libice6, libsm6, libxrandr2, libxi6, libxcursor1
Conflicts: $other
Replaces: $other
Section: video
Priority: optional
Homepage: https://github.com/maxbenin/vision
Description: phone or webcam as a virtual camera, with virtual backgrounds
 Vision turns an Android phone (over Wi-Fi) or the computer's own webcam into
 a virtual camera for Chrome, Firefox, Teams, Zoom and other apps, through
 v4l2loopback (/dev/video10, "Vision"). It removes the background with the
 Robust Video Matting model on ONNX Runtime and adds a teleport effect.
 .
 This package includes the graphical app (vision) and the terminal app
 (vision-cli), and loads v4l2loopback at boot.
CONTROL
if [ "$cuda" = true ]; then
    cat >> "$root/DEBIAN/control" <<'CONTROL'
 .
 GPU acceleration needs the NVIDIA driver (580 or newer), CUDA 13 and cuDNN 9;
 without them Vision falls back to the CPU.
CONTROL
fi

mkdir -p "$out"
deb="$out/${package}_${version}_amd64.deb"
dpkg-deb --root-owner-group -Zzstd --build "$root" "$deb" >/dev/null
echo "Pronto: $deb ($(du -h "$deb" | cut -f1))"
