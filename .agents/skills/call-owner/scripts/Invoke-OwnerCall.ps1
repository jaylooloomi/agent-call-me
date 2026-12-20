[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Message,
    [switch]$Call
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Message)) { throw 'Empty message' }
if ($Call -and !(Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'AgentCallSip\owner.json') -PathType Leaf)) {
    throw 'SIP profile missing. Use agent-call-setup.'
}
$command = Get-Command agent-call-me.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($command) {
    $cli = $command.Source
} else {
    $matchesFound = @(Get-ChildItem -Path "$env:APPDATA\Python\Python*\Scripts\agent-call-me.exe" -File -ErrorAction SilentlyContinue)
    if ($matchesFound.Count -ne 1) { throw 'Cannot identify a unique agent-call-me CLI. Use agent-call-setup.' }
    $cli = $matchesFound[0].FullName
}
$arguments = @('--backend','pjsip')
if (!$Call) { $arguments += '--dry-run' }
$arguments += '-'
# Windows PowerShell 5.1 reads the global encoding for a native pipeline.
$previous = $global:OutputEncoding
try {
    $global:OutputEncoding = New-Object Text.UTF8Encoding($false)
    $Message | & $cli @arguments
    $code = $LASTEXITCODE
} finally {
    $global:OutputEncoding = $previous
}
exit $code
