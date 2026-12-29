#!/usr/bin/env bash
# Compila la mod e crea dist/Pobratym-<versione>.zip con l'installer.
set -euo pipefail
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' server/Pobratym.csproj)
dotnet build server -c Release
rm -rf dist
mod=dist/Pobratym/file/mod
mkdir -p $mod/runtimes/win-x64
out=server/bin/Release/net10.0
cp $out/Pobratym.dll $out/Anthropic.dll $out/Whisper.net.dll $out/sherpa-onnx.dll $out/Microsoft.Extensions.AI.Abstractions.dll $mod/
cp $out/runtimes/win-x64/*whisper.dll $mod/runtimes/win-x64/
cp $out/runtimes/win-x64/native/{onnxruntime,sherpa-onnx-c-api}.dll $mod/runtimes/win-x64/
cp server/Ai/kokoro.txt installer/installa.ps1 dist/Pobratym/file/
cp "installer/Installa Pobratym.bat" dist/Pobratym/
(cd dist && python3 -m zipfile -c "Pobratym-$version.zip" Pobratym)
echo "Pronto: dist/Pobratym-$version.zip"
