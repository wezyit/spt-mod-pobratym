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
(cd dist && python3 -m zipfile -c "Pobratym-$version.zip" Pobratym)
echo "Pronto: dist/Pobratym-$version.zip"
