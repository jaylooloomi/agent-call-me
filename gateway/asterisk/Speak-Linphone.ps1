param(
    [string]$Text,
    [switch]$Stored,
    [switch]$Prepared,
    [string]$Caller,
    [string]$Owner,
    [switch]$Call
)
$ErrorActionPreference='Stop'
$image='agent-call-sip-lab:tts'
if ($Prepared) {
    $prompt=[Console]::ReadLine()
    $body=[Console]::ReadLine()
    foreach ($line in @($prompt,$body)) {
        $size=[Convert]::FromBase64String($line).Length
        if ($size -lt 320 -or $size -gt 560000 -or $size % 2) {throw 'Invalid PCM'}
    }
    $clip=$prompt+"`n"+$body
} elseif ($Stored) {
    $Text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()))
}
if ($Stored -and $Call) {
    $config=Get-Content (Join-Path $env:LOCALAPPDATA 'AgentCallSip/owner.json') -Raw | ConvertFrom-Json
    $Caller=$config.caller
    $Owner=$config.owner
    $image=$config.image
    if ($image -notmatch '^sha256:[a-f0-9]{64}$') {throw 'Invalid image ID'}
}
$version=& "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e docker image inspect $image --format '{{json .Config.Labels}}'
if ($LASTEXITCODE -or ($version | ConvertFrom-Json).'agentcall.ack' -ne '1') {throw 'Rebuild the SIP image and update the saved image binding before dialing'}
if (-not $Prepared) {
if (-not $Text -or -not $Text.Trim()) {throw 'Empty message'}
Add-Type -AssemblyName System.Speech
$voice=New-Object System.Speech.Synthesis.SpeechSynthesizer
$stream=New-Object IO.MemoryStream
try {
    $voice.SelectVoice('Microsoft Hanhan Desktop')
    $format=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(8000,16,1)
    $voice.SetOutputToAudioStream($stream,$format)
    $voice.Speak($Text)
    $voice.SetOutputToNull()
    if ($stream.Length -lt 320 -or $stream.Length -gt 560000) {throw 'Speech must be within 35 seconds'}
    $clip=[Convert]::ToBase64String($stream.ToArray())
    $duration=$stream.Length/16000
    $stream.SetLength(0)
    $stream.Position=0
    $voice.SetOutputToAudioStream($stream,$format)
    $voice.Speak('收到通知，請按一確認。')
    $voice.SetOutputToNull()
    $clip=[Convert]::ToBase64String($stream.ToArray())+"`n"+$clip
    Write-Host ('Chinese speech ready: {0:N2} seconds' -f $duration)
} finally {
    $voice.Dispose()
    $stream.Dispose()
}
}
$mode='local'
$payload=$clip
if ($Call) {
    if ($Caller -notmatch '^[a-zA-Z0-9_.-]+$' -or $Owner -notmatch '^[a-zA-Z0-9_.-]+$' -or $Caller -eq $Owner) {throw 'Invalid SIP usernames'}
    if ($Stored) {
        $secret=ConvertTo-SecureString $config.encrypted
    } else {
        Write-Host "One call from $Caller to $Owner@sip.linphone.org. Lock the iPhone before pressing Enter."
        $secret=Read-Host "Caller SIP password for $Caller (Enter to dial)" -AsSecureString
    }
    $ptr=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    try {
        $password=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        if ($password -notmatch '^[A-Za-z0-9._+/@%=-]+$') {throw 'Unsupported password characters'}
        $payload=$Caller+"`n"+$Owner+"`n"+$password+"`n"+$clip
        $mode='ring'
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
        $secret.Dispose()
        $password=$null
    }
}
try {
    $OutputEncoding=New-Object Text.ASCIIEncoding
    $payload+"`n" | & "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e docker run --rm -i --tmpfs /tmp --tmpfs /etc/asterisk --pull=never $image $mode speech
    if ($LASTEXITCODE) {throw 'Test incomplete. Do not redial automatically.'}
} finally {
    $payload=$null
}
