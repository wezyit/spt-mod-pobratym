# Installa la mod Pobratym in SPT 5.0. Va avviato da "Installa Pobratym.bat".
# Funziona con Windows PowerShell 5.1, quella già presente in Windows.
param(
    [string]$Spt,                                         # cartella di SPT; se manca, la cerca
    [ValidateSet('', 'ollama', 'online', 'dopo')][string]$AI = ''   # se manca, la chiede
)
$ErrorActionPreference = 'Stop'
$Model = 'gemma4:e4b'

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
    Write-Host "Scarico il modello $Model (tra 7 e 10 GB, può volerci un po')..."
    & $ollama pull $Model
    if ($LASTEXITCODE -ne 0) { throw "Il modello non si è scaricato. Riprova più tardi con: ollama pull $Model" }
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

    $modFolder = Join-Path $runtime 'user/mods/Pobratym'
    New-Item -ItemType Directory -Path $modFolder -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Pobratym.dll') -Destination $modFolder -Force
    $plugin = Join-Path $PSScriptRoot 'Pobratym.Client.dll'
    if (Test-Path -LiteralPath $plugin) {
        $pluginFolder = Join-Path (Split-Path $runtime -Parent) 'BepInEx/plugins/Pobratym'
        New-Item -ItemType Directory -Path $pluginFolder -Force | Out-Null
        Copy-Item -LiteralPath $plugin -Destination $pluginFolder -Force
    }
    Write-Host 'Mod installata.' -ForegroundColor Green
    Write-Host ''

    if (-not $AI) {
        Write-Host 'Quale AI vuoi usare?'
        Write-Host "  1 = Ollama: gratis, gira sul tuo PC (scarica tra 7 e 10 GB)"
        Write-Host '  2 = Servizio online, con la tua chiave API'
        Write-Host '  3 = Decido dopo, dal pannello della mod'
        do { $answer = Read-Host 'Scrivi 1, 2 o 3' } until ($answer -in '1', '2', '3')
        $AI = @{ '1' = 'ollama'; '2' = 'online'; '3' = 'dopo' }[$answer]
    }

    if ($AI -eq 'ollama') {
        Install-Ollama
        Set-Config @{ Provider = 'Ollama'; Url = 'http://127.0.0.1:11434'; Model = $Model }
    } elseif ($AI -eq 'online') {
        $url = Read-Host 'Indirizzo del servizio (Invio per OpenAI)'
        if (-not $url) { $url = 'https://api.openai.com/v1' }
        $name = Read-Host 'Nome del modello'
        $secret = Read-Host 'Chiave API (non si vede mentre la incolli)' -AsSecureString
        $key = (New-Object System.Net.NetworkCredential('', $secret)).Password
        Set-Config @{ Provider = 'OpenAiCompatible'; Url = $url; Model = $name; ApiKey = $key }
    }

    Write-Host ''
    Write-Host 'Fatto!' -ForegroundColor Green
    Write-Host '1. Avvia il server SPT e il gioco.'
    Write-Host '2. Apri il Messenger e scrivi a Prapor dai contatti.'
    Write-Host 'Pannello della mod, a server acceso: https://127.0.0.1:6969/pobratym'
} catch {
    Write-Host ''
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
