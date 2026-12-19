param(
    [Parameter(Mandatory)][string]$Text,
    [string]$Caller,
    [string]$Owner,
    [switch]$Call
)
$ErrorActionPreference='Stop'
if (-not $Text.Trim()) {throw 'Empty message'}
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
    Write-Host ('Chinese speech ready: {0:N2} seconds' -f ($stream.Length/16000))
} finally {
    $voice.Dispose()
    $stream.Dispose()
}
$mode='local'
$payload=$clip
if ($Call) {
    if ($Caller -notmatch '^[a-zA-Z0-9_.-]+$' -or $Owner -notmatch '^[a-zA-Z0-9_.-]+$' -or $Caller -eq $Owner) {throw 'Invalid SIP usernames'}
    Write-Host "One call from $Caller to $Owner@sip.linphone.org. Lock the iPhone before pressing Enter."
    $secret=Read-Host "Caller SIP password for $Caller (Enter to dial)" -AsSecureString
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
    $payload+"`n" | & "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e docker run --rm -i --tmpfs /tmp --tmpfs /etc/asterisk agent-call-sip-lab:tts $mode speech
    if ($LASTEXITCODE) {throw 'Test incomplete. Do not redial automatically.'}
} finally {
    $payload=$null
}
