# Prova dei motori 3D (da buttare)

Serve solo a scegliere come disegnare il 3D nell'app nuova. Una finestra Avalonia, la stessa M4 letta dalla copia del gioco di chi la apre
(con `models/Pobratym.Models`), gli stessi comandi, due motori:

- `Comune/`: lettura dell'arma, camera, scelta, trascinamento e smontaggio dei pezzi, finestra, misure. Nessun disegno.
- `Leggero/`: motore nostro in OpenGL ES 3 (Silk.NET), che su Windows Avalonia porta su Direct3D 11. Disegna solo quando qualcosa cambia.
- `Godot/`: Godot 4.8 dentro Avalonia con [2dog](https://2dog.dev). Il progetto Godot è vuoto, la scena nasce in C#.

`armi.json` contiene solo nomi e percorsi dei modelli, nessun file del gioco.

- Provare su Linux: `dotnet run --project Leggero -- --spt <cartella di SPT>` oppure `dotnet run --project Godot/Finestra -- --spt <cartella>`.
- Misure da sole: aggiungi `--misura`. Godot più leggero: `--mobile`. OpenGL della scheda al posto di Direct3D: `--wgl`.
- Zip per Windows: `./pubblica.sh <cartella>` (solo il motore leggero), `./pubblica.sh <cartella> godot` per averli tutti e due.
- Computer senza scheda video: `--passo 40` fa avanzare il tempo di 40 ms a fotogramma, così lo sparo si vede tutto.

## L'arma che funziona (solo motore leggero)

- `Comune/Gioco.cs` legge dalla copia del gioco le animazioni e i suoni; `Comune/Meccanica.cs` è l'arma vera e propria: otturatore, cane,
  camera, caricatore e quattro inceppamenti, senza grafica. Le corse dei pezzi si misurano sulle animazioni del gioco.
- `Comune/Officina.cs`: comandi sotto il mouse, rinculo, bossoli, fiammata. `Comune/Suoni.cs`: riproduzione, solo su Windows.
- Inceppamenti: passi del manuale dell'esercito USA (SPORTS, poi azione correttiva: blocca indietro, via il caricatore) e delle procedure di
  polizia ("rip, rack, reload"). Non sono uno script: ogni passo cambia lo stato dell'arma, quindi l'ordine sbagliato dà il risultato vero
  (caricatore rimesso col bossolo ancora in canna = di nuovo doppia alimentazione). Manca il "bolt override".
- `Assetto` (in `Meccanica.cs`): cosa c'è di montato, per tipo di pezzo e non per nome. `Banco.Monta` lo calcola dai punti di aggancio, quindi
  vale per altre armi; l'unica regola della famiglia AR-15 è che la molla di recupero sta nel tubo del calcio.
  Senza canna, o senza castello superiore, non spara. Senza presa di gas spara ma si ricarica a mano. Senza tubo l'otturatore non torna.
- `Comune/Qualita.cs`: tre livelli, scelti dal nome della scheda e dalla sua memoria (DXGI).
- Nel modello NON sono pezzi a parte: lo sportellino della finestra di espulsione (disegnato aperto), il cane, l'elevatore. Le cartucce
  si vedono solo nei caricatori con la finestra. La posizione "raffica" del selettore è nostra: il gioco ha solo le altre due.

## Memoria quando la finestra è chiusa

- Chiudere la finestra dentro lo stesso processo NON basta: provato, restano da 470 a 580 MB su 600 (Linux, senza scheda video), anche se
  la finestra e i suoi oggetti .NET non ci sono più. La memoria se la tengono grafica, driver e librerie native.
- Per questo `Comune/Tray.cs` è un processo a parte, senza Avalonia e senza grafica, e quello della finestra finisce: 26 MB in uso su Linux,
  52 MB con Wine (548 con la finestra aperta). Per l'app nuova: il processo che resta nel tray non deve mai aprire la grafica.

## Torce, laser e mirini

- `Comune/Dispositivi.cs` legge dai pacchetti del gioco modi (`mode_00N`), luci, colori, campi visivi delle ottiche e reticoli. `Comune/Mirare.cs`: accendere, mirare, la stanza.
- Il punto rosso è collimato: dipende solo dalla direzione dello sguardo. Il gioco non dice quanto è grande: 2 minuti d'angolo, mai meno di 4 pixel.
- L'ottica **non ridisegna la scena in una seconda immagine**: la stanza è calcolata per ogni pixel (`stanza.glsl`), quindi la lente chiede direttamente cosa c'è in quella direzione. Costa come una lente dipinta e resta nitida. Vale solo perché la stanza è così semplice: con una scena vera servirebbe un secondo disegno, con risoluzione ridotta nella qualità Leggera. L'arma stessa non si vede attraverso l'ottica.
- L'occhio dietro l'ottica sta dove la lente è larga quanto il campo a 1x: 7 cm.
- La torcia non fa ombre. Il motore Godot non conosce i modi: disegnerebbe tutte le posizioni degli interruttori insieme.

## Direct3D without a Windows PC

On Windows the engine goes through ANGLE, which turns our shaders into Direct3D's language only when they are first drawn: a shader that compiles and links can
still be refused there, and nothing of that pass appears. It happened with whole numbers inside a constructor (`vec3(-x, 0, 0)`, error X3067): always write `0.0`.

`ProvaLeggera.exe --senza-finestra <folder> --spt <folder>` draws the main views without a window and leaves them as raw RGBA pictures (1200x680, upside down).
Under Wine it needs Microsoft's own `d3dcompiler_47.dll` next to the program (it is in the NuGet package `microsoft.windowsdesktop.app.runtime.win-x64`, as
`D3DCompiler_47_cor3.dll`) and `WINEDLLOVERRIDES="d3dcompiler_47=n"`. With `WINEDEBUG=err+all` the compiler's errors appear in the terminal. Wine offers no antialiasing
and can't hand the picture to Avalonia's window, so those two stay to be seen on Windows.

## Parts that move

- Bipods: the ones in `weapons/animated_mods/bipods` carry their own open and close animations and sounds; those in `items/mods/bipods` are still models. `Arma.Aperture` keeps the poses, `Banco.Apri` plays them. They hang the right way up only through their adapter (`mount_all_kac_mws_bipod_adapter`), not straight on the rail.
- Stocks: a tube has one mount per notch (`mod_stock_000`...); `Arma.Scatti` keeps those on the same line, `Banco.Allunga` slides the stock and what hangs on it. The game has no sound for it: the magazine button's is used.
