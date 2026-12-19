param([Parameter(Position=0)][string]$Text,[switch]$Call,[switch]$Probe,[switch]$EncodedInput)
$ErrorActionPreference='Stop'
if ($EncodedInput) {
    $Text=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()))
}
if (-not $Text -or -not $Text.Trim()) {throw 'Empty message'}
Add-Type -AssemblyName System.Speech
$voice=New-Object System.Speech.Synthesis.SpeechSynthesizer
$stream=New-Object IO.MemoryStream
try {
    $voice.SelectVoice('Microsoft Hanhan Desktop')
    $format=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050,16,1)
    $voice.SetOutputToAudioStream($stream,$format)
    $voice.Speak($Text)
    $voice.SetOutputToNull()
    $audio=[Convert]::ToBase64String($stream.ToArray())
} finally {
    $voice.Dispose()
    $stream.Dispose()
}
$scriptPath=& "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e wslpath -a "$PSScriptRoot\owner_call.py"
if ($LASTEXITCODE) {throw 'WSL path unavailable'}
$mode=if ($Probe) {'probe'} elseif ($Call) {'call'} else {'check'}
$audio | & "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e python3 "$scriptPath" "$mode"
if ($LASTEXITCODE) {throw 'Check failed or call outcome uncertain. Do not retry automatically.'}
