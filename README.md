# Pobratym

Mod per SPT 5.0 che dà vita agli NPC con l'AI. Per ora: chat con i trader.

## AI

- **Claude** (predefinito, `claude-haiku-5-5`): serve una chiave da <https://platform.claude.com/settings/keys>.
- **Gemini**, **OpenAI**, **Groq** o un altro servizio compatibile OpenAI, con la propria chiave.
- **Qwen sul PC**, tramite Ollama: gratis e senza chiave, scarica 3-4 GB. Il nome del modello si cambia dal pannello.

## Installare

Estrai lo zip e apri `Installa Pobratym.bat`. Trova SPT da solo e chiede quale AI usare.
Poi, in gioco, scrivi a un trader dai contatti del Messenger.

I trader compaiono come contatti separati dalla loro posta normale, perché il gioco non permette di scrivere in quella.

## Parlare agli scav

In raid, tieni premuto **J** vicino a uno scav e parla nella tua lingua. Puoi chiedere una tregua, dirgli di arrendersi,
farti dare lo zaino o mandarlo via. Valgono anche le frasi del menu del gioco, che non usano l'AI:
"cessate il fuoco" e "collaborazione" per la tregua, "fermo" per la resa.

- Lo scav non dice sempre di sì: contano la distanza, le ferite, i compagni, e se gli hai già sparato.
- Chi si arrende butta le armi e resta accovacciato finché non gli dici di andarsene.
- La tregua vale per tutto il suo gruppo e finisce se ne colpisci uno.
- Riguarda solo gli scav normali e i cecchini, non i boss, le loro guardie e i PMC.

Se hai scaricato le voci, lo scav risponde ad alta voce e muove la bocca, quando non ha il viso coperto. I movimenti
vengono da una testa di prova che è già nei file del gioco: la mod li legge dal tuo PC, non li distribuisce.

Tasto, voce, labiale, microfono sempre attivo, lingua e disponibilità degli scav si cambiano in gioco con F12.

## Impostazioni

Il pannello è un programma a parte: si apre dal collegamento "Pobratym", anche a server spento. Se il server è acceso, le modifiche valgono entro un paio di secondi. Si scelgono servizio AI, modello, chiave e trader attivi.
La chiave resta in `SPT_Runtime/user/mods/Pobratym/config.json`, in chiaro: non condividere quel file.

La voce viene trascritta da Whisper sul PC (predefinito, modello da 190 MB, dal pannello o dall'installer), da Groq o da Deepgram, con una chiave propria.
Gli NPC parlano con Kokoro, sul PC (145 MB, dal pannello o dall'installer): italiano, inglese, spagnolo, francese e portoghese.

## Pannello di controllo

`panel/` è il pannello come programma separato da SPT: `PobratymPannello.exe` apre una finestra sua (Edge o Chrome in modalità app, altrimenti il browser predefinito) e funziona anche a server spento.
Va in `SPT_Runtime/user/mods/Pobratym/pannello/` e legge e scrive `config.json` nella cartella sopra; il server acceso rilegge il file da solo.
Risponde solo su `127.0.0.1:47615` e si chiude poco dopo la sua finestra. Usa il runtime .NET 10 che serve già a SPT.

Per provarlo senza SPT: `dotnet run --project panel -- --resta --mod <cartella con config.json>`, poi apri <http://127.0.0.1:47615>.

## Anteprima 3D

`panel/Preview/viewer.js` disegna nel pannello un'arma con i suoi pezzi o un personaggio vestito, con three.js.
I modelli e le texture li legge `models/` dalla copia del gioco che è già sul PC (`EscapeFromTarkov_Data/StreamingAssets/Windows`)
e dalle mod con un `bundles.json`: niente viene copiato, salvato o distribuito, e non serve né il gioco né il server acceso.
In cima a `viewer.js` c'è come si usa.

Non mostra le mesh compresse da Unity e le texture in formato Crunch, che finora non ho trovato negli oggetti del gioco ma che una mod può contenere.

## Struttura

- `core/`: AI, voce e impostazioni, senza dipendenze da SPT; le usano la mod e il pannello
- `models/`: legge i modelli 3D dai file del gioco e delle mod
- `server/Traders/`: chat con i trader
- `server/Api/`: rotte `POST /pobratym/npc/talk`, `/transcribe` e `/speak` per il plugin client
- `client/`: plugin per il gioco, con i suoi test
- `installer/`: installer per Windows

## Compilare

Serve il .NET 10 SDK. `./build.sh` crea lo zip in `dist/`.

Il server non richiede file del gioco. Il plugin sì: imposta `BEPINEX_DIR` con la cartella `BepInEx` di una SPT 5.0
avviata almeno una volta, altrimenti lo zip non lo contiene. Test: `dotnet test client/Pobratym.Client.Tests`.

## Componenti di terzi

- Kokoro-82M e sherpa-onnx (Apache 2.0), Whisper.net e whisper.cpp (MIT), SDK Anthropic (MIT), AssetsTools.NET (MIT), three.js (MIT).
- eSpeak NG (GPL 3), dentro `sherpa-onnx-c-api.dll`: calcola la pronuncia. Chi distribuisce la mod deve rispettarne la licenza.
