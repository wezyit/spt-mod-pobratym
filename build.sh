#!/usr/bin/env bash
# Compila la mod e crea dist/Pobratym-<versione>.zip con l'installer.
set -euo pipefail

# The version is written in four places: the log of the game must tell which package is running
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' server/Pobratym.csproj | head -1)
for file in server/ModMetadata.cs panel/PobratymPannello.csproj client/Pobratym.Client/Plugin.cs; do
    grep -q "$version" "$file" || { echo "$file non ha la versione $version" >&2; exit 1; }
done
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' server/Pobratym.csproj)
dotnet build server -c Release
rm -rf dist
mod=dist/Pobratym/file/mod
mkdir -p $mod/runtimes/win-x64
out=server/bin/Release/net10.0
cp $out/Pobratym.dll $out/Pobratym.Core.dll $out/Pobratym.Team.dll $out/Anthropic.dll $out/Whisper.net.dll $out/sherpa-onnx.dll $out/Microsoft.Extensions.AI.Abstractions.dll $mod/
cp $out/runtimes/win-x64/*whisper.dll $mod/runtimes/win-x64/
cp $out/runtimes/win-x64/native/{onnxruntime,sherpa-onnx-c-api}.dll $mod/runtimes/win-x64/
# Il pannello usa le librerie native e i modelli della mod, quindi qui bastano le sue DLL
dotnet publish panel -c Release -r win-x64 --self-contained false -o dist/pannello
mkdir $mod/pannello
cp dist/pannello/PobratymPannello.{exe,dll,deps.json,runtimeconfig.json} $mod/pannello/
cp dist/pannello/{Pobratym.Core,Pobratym.Team,Pobratym.Models,AssetsTools.NET,Anthropic,Microsoft.Extensions.AI.Abstractions,Whisper.net,sherpa-onnx}.dll $mod/pannello/
cp panel/Components/OFL.txt "$mod/pannello/Licenza dei caratteri.txt"
rm -r dist/pannello
cp -r licenze $mod/
cp "installer/Installa Pobratym.bat" dist/Pobratym/
# Il plugin client si compila sui file del gioco: BEPINEX_DIR è la cartella BepInEx di una SPT 5.0 già avviata
if [ -n "${BEPINEX_DIR:-}" ]; then
  dotnet build client/Pobratym.Client -c Release
  mkdir dist/Pobratym/file/plugin
  cp client/Pobratym.Client/bin/Release/{Pobratym.Client,AssetsTools.NET}.dll dist/Pobratym/file/plugin/
else
  echo "ATTENZIONE: BEPINEX_DIR non impostata, lo zip non contiene il plugin per il gioco." >&2
fi
(cd dist && python3 -m zipfile -c "Pobratym-$version.zip" Pobratym)
echo "Pronto: dist/Pobratym-$version.zip"
