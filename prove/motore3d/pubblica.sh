#!/bin/bash
# Builds what goes in the zip for Windows, in the folder given
set -e
cd "$(dirname "$0")"
fuori=${1:-../../dist/prova3d}
rm -rf "$fuori"
for p in "Leggero MotoreLeggero" "Godot/Finestra Godot"; do
  set -- $p
  dotnet publish $1 -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o "$fuori/$2" -v q
done
find "$fuori" -name '*.pdb' -delete
cp LEGGIMI.txt "$fuori/"
