#!/bin/bash
# Builds what goes in the zip for Windows, in the folder given. With "godot" as second word also the other engine
set -e
cd "$(dirname "$0")"
fuori=${1:-../../dist/prova3d}
rm -rf "$fuori"
progetti=("Leggero MotoreLeggero")
if [ "$2" = godot ]; then progetti+=("Godot/Finestra Godot"); fi
for p in "${progetti[@]}"; do
  set -- $p
  dotnet publish $1 -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o "$fuori/$2" -v q
done
find "$fuori" -name '*.pdb' -delete
cp LEGGIMI.txt "$fuori/"
printf '@start "" "%%~dp0MotoreLeggero\\ProvaLeggera.exe" --wgl\r\n' > "$fuori/Se non si vede nulla.bat"
