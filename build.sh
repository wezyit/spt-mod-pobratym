#!/usr/bin/env bash
# Compila la mod e crea dist/Pobratym-<versione>.zip con l'installer.
set -euo pipefail
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' server/Pobratym.csproj)
dotnet build server -c Release
rm -rf dist
mkdir -p dist/Pobratym/file
cp server/bin/Release/net10.0/Pobratym.dll installer/installa.ps1 dist/Pobratym/file/
cp "installer/Installa Pobratym.bat" dist/Pobratym/
# Il plugin client si compila sui file del gioco: BEPINEX_DIR è la cartella BepInEx di una SPT 5.0 già avviata
if [ -n "${BEPINEX_DIR:-}" ]; then
  dotnet build client/Pobratym.Client -c Release
  cp client/Pobratym.Client/bin/Release/Pobratym.Client.dll dist/Pobratym/file/
else
  echo "ATTENZIONE: BEPINEX_DIR non impostata, lo zip non contiene il plugin per il gioco." >&2
fi
(cd dist && python3 -m zipfile -c "Pobratym-$version.zip" Pobratym)
echo "Pronto: dist/Pobratym-$version.zip"
