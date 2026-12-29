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

## Impostazioni

A server acceso: <https://127.0.0.1:6969/pobratym>. Si scelgono servizio AI, modello, chiave e trader attivi.
La chiave resta in `SPT_Runtime/user/mods/Pobratym/config.json`, in chiaro: non condividere quel file.

La voce viene trascritta da Whisper sul PC (modello da 190 MB, dal pannello o dall'installer) oppure dal servizio online dell'AI.
Gli NPC parlano con Kokoro, sul PC (145 MB, dal pannello o dall'installer): italiano, inglese, spagnolo, francese e portoghese.

## Struttura

- `server/Ai/`: collegamento all'AI e impostazioni, comuni a tutta la mod
- `server/Traders/`: chat con i trader
- `server/Api/`: rotte `POST /pobratym/npc/talk`, `/transcribe` e `/speak` per il plugin client
- `server/Pages/`: pannello delle impostazioni
- `client/`: plugin per il gioco (in lavorazione)
- `installer/`: installer per Windows

## Compilare

Serve il .NET 10 SDK. `./build.sh` crea lo zip in `dist/`. Non servono file del gioco.

## Componenti di terzi

- Kokoro-82M e sherpa-onnx (Apache 2.0), Whisper.net e whisper.cpp (MIT), SDK Anthropic (MIT).
- eSpeak NG (GPL 3), dentro `sherpa-onnx-c-api.dll`: calcola la pronuncia. Chi distribuisce la mod deve rispettarne la licenza.
