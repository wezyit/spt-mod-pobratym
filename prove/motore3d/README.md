# Prova dei motori 3D (da buttare)

Serve solo a scegliere come disegnare il 3D nell'app nuova. Una finestra Avalonia, la stessa M4 letta dalla copia del gioco di chi la apre
(con `models/Pobratym.Models`), gli stessi comandi, due motori:

- `Comune/`: lettura dell'arma, camera, scelta, trascinamento e smontaggio dei pezzi, finestra, misure. Nessun disegno.
- `Leggero/`: motore nostro in OpenGL ES 3 (Silk.NET), che su Windows Avalonia porta su Direct3D 11. Disegna solo quando qualcosa cambia.
- `Godot/`: Godot 4.8 dentro Avalonia con [2dog](https://2dog.dev). Il progetto Godot è vuoto, la scena nasce in C#.

`armi.json` contiene solo nomi e percorsi dei modelli, nessun file del gioco.

- Provare su Linux: `dotnet run --project Leggero -- --spt <cartella di SPT>` oppure `dotnet run --project Godot/Finestra -- --spt <cartella>`.
- Misure da sole: aggiungi `--misura`. Godot più leggero: `--mobile`. OpenGL della scheda al posto di Direct3D: `--wgl`.
- Zip per Windows: `./pubblica.sh <cartella>`.
