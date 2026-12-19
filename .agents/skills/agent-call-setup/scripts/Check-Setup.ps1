# Windows PowerShell 5.1. No installation, network calls to SIP, or credential decryption.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..\..").Path
$wsl = Join-Path $env:WINDIR 'System32\wsl.exe'
$info = [ordered]@{
    project = Test-Path "$root\gateway\asterisk\Save-Linphone.ps1"
    hanhan = $false
    python = $null
    cli = $null
    sipAdapter = $false
    ubuntu = $false
    docker = $false
    image = $false
    profile = 'missing'
}
try {
    Add-Type -AssemblyName System.Speech
    $tts = New-Object System.Speech.Synthesis.SpeechSynthesizer
    try {
        $tts.SelectVoice('Microsoft Hanhan Desktop')
        $info.hanhan = $tts.Voice.Name -eq 'Microsoft Hanhan Desktop'
    } finally { $tts.Dispose() }
} catch { $info.hanhan = $false }
foreach ($exe in @('python.exe','py.exe') + @(Get-ChildItem "$env:SystemDrive\Python3*\python.exe","$env:LOCALAPPDATA\Programs\Python\Python3*\python.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName)) {
    $app = Get-Command $exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$app -or $app.Source -like '*\WindowsApps\python.exe') { continue }
    try {
        $paths = & $app.Source -I -c "import sys,sysconfig; assert sys.version_info >= (3,10); print(sys.executable); print(sysconfig.get_path('scripts','nt_user'))" 2>$null
        if ($LASTEXITCODE -ne 0) { continue }
        $info.python = $paths[0]
        $cli = Join-Path $paths[1] 'agent-call-me.exe'
        if (Test-Path $cli) { $info.cli = $cli }
        & $info.python -c "import sys; sys.path.pop(0); import agent_sip,agent_call" 2>$null
        $info.sipAdapter = $LASTEXITCODE -eq 0
        break
    } catch { continue }
}
if (Test-Path $wsl) {
    try {
        & $wsl -d Ubuntu -e true 2>$null | Out-Null
        $info.ubuntu = $LASTEXITCODE -eq 0
        if ($info.ubuntu) {
            & $wsl -d Ubuntu -e docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
            $info.docker = $LASTEXITCODE -eq 0
            if ($info.docker) {
                $id = & $wsl -d Ubuntu -e docker image inspect agent-call-sip-lab:tts --format '{{.Id}}' 2>$null
                $info.image = $LASTEXITCODE -eq 0 -and $id -match '^sha256:[a-f0-9]{64}$'
                if ($info.image) {
                    $info.image = $false
                    $labels = & $wsl -d Ubuntu -e docker image inspect $id --format '{{json .Config.Labels}}' 2>$null
                    $info.image = $LASTEXITCODE -eq 0 -and ($labels | ConvertFrom-Json).'agentcall.ack' -eq '1'
                }
            }
        }
    } catch { }
}
$file = Join-Path $env:LOCALAPPDATA 'AgentCallSip\owner.json'
if (Test-Path $file) {
    $info.profile = 'invalid'
    try {
        $cfg = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        if ($cfg.encrypted -and $cfg.caller -and $cfg.owner -and $cfg.caller -ne $cfg.owner -and $cfg.image -match '^sha256:[a-f0-9]{64}$') {
            $info.profile = 'image-unchecked'
            if ($info.image) {
                $info.profile = if ($id -eq $cfg.image) { 'image-matched' } else { 'image-changed' }
            }
        }
    } catch { }
}
[pscustomobject]$info | ConvertTo-Json
