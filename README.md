# Pobratym

Mod per SPT 5.0 che dà vita agli NPC con l'AI. Per ora: chat con i trader.

## AI

- **Claude** (predefinito, `claude-haiku-5-5`): serve una chiave da <https://platform.claude.com/settings/keys>.
- **Groq**, **OpenAI** o un altro servizio compatibile OpenAI, con la propria chiave.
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

Tasto, microfono sempre attivo, lingua e disponibilità degli scav si cambiano in gioco con F12.

## Impostazioni

A server acceso: <https://127.0.0.1:6969/pobratym>. Si scelgono servizio AI, modello, chiave e trader attivi.
La chiave resta in `SPT_Runtime/user/mods/Pobratym/config.json`, in chiaro: non condividere quel file.

La voce viene trascritta da Whisper sul PC (modello da 190 MB, dal pannello o dall'installer) oppure dal servizio online dell'AI.

## Struttura

- `server/Ai/`: collegamento all'AI e impostazioni, comuni a tutta la mod
- `server/Traders/`: chat con i trader
- `server/Api/`: rotta `POST /pobratym/npc/talk` e `/pobratym/npc/transcribe` per il plugin client
- `server/Pages/`: pannello delle impostazioni
- `client/`: plugin per il gioco, con i suoi test
- `installer/`: installer per Windows

## Compilare

Serve il .NET 10 SDK. `./build.sh` crea lo zip in `dist/`.

Il server non richiede file del gioco. Il plugin sì: imposta `BEPINEX_DIR` con la cartella `BepInEx` di una SPT 5.0
avviata almeno una volta, altrimenti lo zip non lo contiene. Test: `dotnet test client/Pobratym.Client.Tests`.
