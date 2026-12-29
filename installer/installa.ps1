# Installa la mod Pobratym in SPT 5.0. Va avviato da "Installa Pobratym.bat".
# Funziona con Windows PowerShell 5.1, quella già presente in Windows.
param(
    [string]$Spt,                                         # cartella di SPT; se manca, la cerca
    [ValidateSet('', 'ollama', 'online', 'dopo')][string]$AI = '',  # se manca, la chiede
    [ValidateSet('', 'pc', 'groq', 'deepgram', 'dopo')][string]$Ascolto = '',  # chi capisce la voce; se manca, lo chiede
    [ValidateSet('', 'si', 'no')][string]$Voce = ''       # scaricare le voci degli NPC? se manca, lo chiede
)
$ErrorActionPreference = 'Stop'
$Model = 'qwen3.5:4b'
# Gli stessi servizi sono in core/AiService.cs
$Services = @{
    '1' = @{ Provider = 'Claude'; Url = 'https://api.anthropic.com'; Model = 'claude-haiku-5-5'; Keys = 'https://platform.claude.com/settings/keys' }
    '2' = @{ Url = 'https://generativelanguage.googleapis.com/v1beta/openai'; Model = 'gemini-3.5-flash-lite'; Keys = 'https://aistudio.google.com/apikey' }
    '3' = @{ Url = 'https://api.openai.com/v1'; Model = 'gpt-6-luna'; Keys = 'https://platform.openai.com/api-keys' }
    '4' = @{ Url = 'https://api.groq.com/openai/v1'; Model = 'openai/gpt-oss-120b'; Keys = 'https://console.groq.com/keys' }
}
# Gli stessi servizi sono in core/SpeechService.cs
$SpeechServices = @{
    'groq' = @{ Speech = 'Online'; Url = 'https://api.groq.com/openai/v1'; Model = 'whisper-large-v3-turbo'; Keys = 'https://console.groq.com/keys' }
    'deepgram' = @{ Speech = 'Deepgram'; Url = 'https://api.deepgram.com/v1'; Model = 'nova-3'; Keys = 'https://console.deepgram.com' }
}
# Gli stessi valori sono in core/SpeechClient.cs
$SpeechFile = 'ggml-small-q5_1.bin'
$SpeechUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/$SpeechFile"
$SpeechHash = 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'

# Gli stessi indirizzi sono in core/VoiceModel.cs; i file sono elencati in kokoro.txt e supertonic.txt
$VoiceUrls = [ordered]@{
    'kokoro' = 'https://huggingface.co/csukuangfj/kokoro-int8-multi-lang-v1_0/resolve/d384ef19c482b7ada4a247f3441a652c9c3a7c87/'
    'supertonic' = 'https://huggingface.co/csukuangfj2/sherpa-onnx-supertonic-3-tts-int8-2026-05-11/resolve/cca5a0e6c96e1d2c720986bf7e75fcc81dee3ae4/'
}

function Get-SptRuntime([string]$folder) {
    # Accetta sia la cartella del gioco sia SPT_Runtime, ma solo per SPT 5.0
    foreach ($candidate in @($folder, (Join-Path $folder 'SPT_Runtime'))) {
        $core = Join-Path $candidate 'SPTarkov.Server.Core.dll'
        if (Test-Path -LiteralPath $core) {
            $version = (Get-Item -LiteralPath $core).VersionInfo.FileVersion
            if ($version -like '5.0.*') { return $candidate }
        }
    }
}

function Find-Spt {
    $roots = @(Get-PSDrive -PSProvider FileSystem | ForEach-Object { $_.Root })
    foreach ($root in $roots) {
        foreach ($parent in @($root, (Join-Path $root 'Games'), (Join-Path $root 'Giochi'), (Join-Path $root 'game'))) {
            Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match 'spt|tarkov' } |
                ForEach-Object { Get-SptRuntime $_.FullName }
        }
    }
}

function Select-Folder {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = 'Scegli la cartella dove hai installato SPT 5.0'
    if ($dialog.ShowDialog() -eq 'OK') { return $dialog.SelectedPath }
}

function Set-Config([hashtable]$values) {
    # Cambia solo le voci indicate: le altre scelte del giocatore restano
    $path = Join-Path $modFolder 'config.json'
    $config = if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json } else { New-Object PSObject }
    foreach ($name in $values.Keys) { $config | Add-Member -NotePropertyName $name -NotePropertyValue $values[$name] -Force }
    [IO.File]::WriteAllText($path, ($config | ConvertTo-Json))
}

function Read-Key([string]$page) {
    if ($page) { Write-Host "Crea o copia la tua chiave da: $page" }
    $secret = Read-Host 'Chiave API (non si vede mentre la incolli)' -AsSecureString
    return (New-Object System.Net.NetworkCredential('', $secret)).Password.Trim()
}

function Install-Models([scriptblock]$download) {
    try {
        & $download
    } catch {
        # La mod funziona anche senza: si riprova dal pannello
        Write-Host "Il download non è riuscito: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host 'Il resto è installato. Puoi riprovare dopo, dal pannello della mod.'
    }
}

function Install-Ollama {
    $ollama = (Get-Command ollama -ErrorAction SilentlyContinue).Source
    if (-not $ollama) {
        Write-Host 'Installo Ollama...'
        & winget install --id Ollama.Ollama -e --accept-source-agreements --accept-package-agreements
        $ollama = Join-Path $env:LOCALAPPDATA 'Programs\Ollama\ollama.exe'
        if (-not (Test-Path -LiteralPath $ollama)) {
            throw 'Ollama non si è installato. Installalo da https://ollama.com e riavvia questo programma.'
        }
    }
    Write-Host "Scarico il modello $Model (3-4 GB, può volerci un po')..."
    & $ollama pull $Model
    if ($LASTEXITCODE -ne 0) { throw "Il modello non si è scaricato. Riprova più tardi con: ollama pull $Model" }
}

function Save-Checked([string]$url, [string]$path, [string]$hash) {
    $ProgressPreference = 'SilentlyContinue'   # la barra di avanzamento rallenta molto PowerShell 5.1
    Invoke-WebRequest -Uri $url -OutFile $path -UseBasicParsing
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash) {
        Remove-Item -LiteralPath $path
        throw 'Il file scaricato è danneggiato.'
    }
}

function Install-Voices([string]$name) {
    $target = Join-Path $modFolder $name
    if (Test-Path -LiteralPath $target) { return }
    $people = @{ 'kokoro' = 'americani'; 'supertonic' = 'russi e ucraini' }[$name]
    Write-Host "Scarico le voci di $people (circa 140 MB)..."
    $partial = "$target.part"
    foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot "$name.txt")) {
        $hash, $file = $line -split ' +', 2
        $path = Join-Path $partial $file
        New-Item -ItemType Directory -Path (Split-Path $path -Parent) -Force | Out-Null
        # Se un tentativo precedente si è interrotto, riparte da dove era arrivato
        if ((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $hash) { continue }
        Save-Checked ($VoiceUrls[$name] + $file) $path $hash
    }
    Move-Item -LiteralPath $partial -Destination $target
}

function Add-Shortcuts {
    $exe = Join-Path $modFolder 'pannello/PobratymPannello.exe'
    try {
        $shell = New-Object -ComObject WScript.Shell
        foreach ($place in 'Desktop', 'Programs') {
            $shortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath($place)) 'Pobratym.lnk'))
            $shortcut.TargetPath = (Get-Item -LiteralPath $exe).FullName
            $shortcut.Description = 'Pannello di Pobratym'
            $shortcut.Save()
        }
        Write-Host 'Il pannello si apre con "Pobratym", sul desktop e nel menu Start, anche a server spento.'
    } catch {
        Write-Host "Non sono riuscito a creare il collegamento. Il pannello si apre da: $exe" -ForegroundColor Yellow
    }
}

function Install-Speech {
    $target = Join-Path $modFolder $SpeechFile
    if (Test-Path -LiteralPath $target) { return }
    Write-Host 'Scarico il modello vocale (190 MB)...'
    $partial = "$target.part"
    Save-Checked $SpeechUrl $partial $SpeechHash
    Move-Item -LiteralPath $partial -Destination $target
}

try {
    Write-Host 'POBRATYM - installazione' -ForegroundColor Cyan
    Write-Host ''

    if ($Spt) {
        $runtime = Get-SptRuntime $Spt
    } else {
        $found = @(Find-Spt | Select-Object -Unique)
        if ($found.Count -eq 1) {
            $runtime = $found[0]
        } else {
            Write-Host 'Scegli la cartella di SPT 5.0 nella finestra che si apre.'
            $chosen = Select-Folder
            if (-not $chosen) { throw 'Installazione annullata.' }
            $runtime = Get-SptRuntime $chosen
        }
    }
    if (-not $runtime) { throw 'In quella cartella non trovo SPT 5.0. La mod non funziona con la 4.1 e precedenti.' }
    Write-Host "SPT 5.0 trovato in: $runtime"

    if (Get-Process -Name 'SPT.Server' -ErrorAction SilentlyContinue) {
        throw 'Il server SPT è aperto. Chiudilo e avvia di nuovo questo programma.'
    }

    if (Get-Process -Name 'PobratymPannello' -ErrorAction SilentlyContinue) {
        throw 'Il pannello di Pobratym è aperto. Chiudilo e avvia di nuovo questo programma.'
    }

    $modFolder = Join-Path $runtime 'user/mods/Pobratym'
    New-Item -ItemType Directory -Path $modFolder -Force | Out-Null
    Copy-Item -Path (Join-Path $PSScriptRoot 'mod/*') -Destination $modFolder -Recurse -Force
    $plugin = Join-Path $PSScriptRoot 'plugin'
    if (Test-Path -LiteralPath $plugin) {
        $pluginFolder = Join-Path (Split-Path $runtime -Parent) 'BepInEx/plugins/Pobratym'
        New-Item -ItemType Directory -Path $pluginFolder -Force | Out-Null
        Copy-Item -Path (Join-Path $plugin '*') -Destination $pluginFolder -Force
    }
    Write-Host 'Mod installata.' -ForegroundColor Green
    Write-Host ''

    if (-not $AI) {
        Write-Host 'Quale AI vuoi usare?'
        Write-Host '  1 = Online, con la tua chiave (consigliata: non scarica nulla)'
        Write-Host '  2 = Qwen sul tuo PC: gratis e senza chiave, ma scarica 3-4 GB e usa la scheda video'
        Write-Host '  3 = Decido dopo, dal pannello della mod'
        do { $answer = Read-Host 'Scrivi 1, 2 o 3' } until ($answer -in '1', '2', '3')
        $AI = @{ '1' = 'online'; '2' = 'ollama'; '3' = 'dopo' }[$answer]
    }

    if ($AI -eq 'ollama') {
        Install-Ollama
        Set-Config @{ Provider = 'Ollama'; Url = 'http://127.0.0.1:11434'; Model = $Model }
    } elseif ($AI -eq 'online') {
        Write-Host ''
        Write-Host 'Quale servizio?'
        Write-Host '  1 = Claude (consigliato)'
        Write-Host '  2 = Gemini'
        Write-Host '  3 = OpenAI'
        Write-Host '  4 = Groq'
        Write-Host '  5 = Altro compatibile OpenAI'
        do { $answer = Read-Host 'Scrivi un numero da 1 a 5' } until ($answer -in '1', '2', '3', '4', '5')
        $service = $Services[$answer]
        if (-not $service) {
            $service = @{ Url = (Read-Host 'Indirizzo del servizio'); Model = (Read-Host 'Nome del modello') }
        }
        $key = Read-Key $service.Keys
        $provider = if ($service.Provider) { $service.Provider } else { 'OpenAiCompatible' }
        Set-Config @{ Provider = $provider; Url = $service.Url; Model = $service.Model; ApiKey = $key }
    }

    if (-not $Ascolto) {
        Write-Host ''
        Write-Host 'In raid potrai parlare a voce con gli scav. Chi deve capire la tua voce?'
        Write-Host '  1 = Whisper sul tuo PC: gratis, scarica 190 MB (consigliato)'
        Write-Host '  2 = Groq, online con la tua chiave'
        Write-Host '  3 = Deepgram, online con la tua chiave'
        Write-Host '  4 = Decido dopo, dal pannello della mod'
        do { $answer = Read-Host 'Scrivi un numero da 1 a 4' } until ($answer -in '1', '2', '3', '4')
        $Ascolto = @{ '1' = 'pc'; '2' = 'groq'; '3' = 'deepgram'; '4' = 'dopo' }[$answer]
    }
    if ($Ascolto -eq 'pc') {
        Set-Config @{ Speech = 'Local' }
        Install-Models { Install-Speech }
    } elseif ($Ascolto -ne 'dopo') {
        $speech = $SpeechServices[$Ascolto]
        if ($service -and $service.Url -eq $speech.Url) {
            Write-Host 'Uso la stessa chiave Groq che hai appena inserito.'
        } else {
            $key = Read-Key $speech.Keys
        }
        Set-Config @{ Speech = $speech.Speech; SpeechUrl = $speech.Url; SpeechModel = $speech.Model; SpeechApiKey = $key }
    }

    if (-not $Voce) {
        Write-Host ''
        do { $answer = Read-Host 'Scarico le voci degli NPC, generate da una AI? Sono 285 MB (s/n)' } until ($answer -in 's', 'n')
        $Voce = @{ 's' = 'si'; 'n' = 'no' }[$answer]
    }
    if ($Voce -eq 'si') { Install-Models { foreach ($name in $VoiceUrls.Keys) { Install-Voices $name } } }

    Write-Host ''
    Write-Host 'Fatto!' -ForegroundColor Green
    Write-Host 'Gli NPC ti parlano nella lingua di Windows, o in inglese se non la conoscono: si cambia dal pannello.'
    Write-Host '1. Avvia il server SPT e il gioco.'
    Write-Host '2. Apri il Messenger e scrivi a Prapor dai contatti.'
    Add-Shortcuts
} catch {
    Write-Host ''
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
