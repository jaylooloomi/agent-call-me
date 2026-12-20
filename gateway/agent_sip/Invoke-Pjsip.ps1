param([Parameter(Mandatory)][ValidateSet('Call','DryRun')][string]$Mode)
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)
$request = @{text=[Console]::In.ReadToEnd(); mode=$Mode; tts='edge'}
if ($env:AGENT_CALL_TTS) { $request.tts = $env:AGENT_CALL_TTS }
if ($Mode -eq 'Call') {
    try {
        $cfg = Get-Content -LiteralPath "$env:LOCALAPPDATA\AgentCallSip\owner.json" -Raw | ConvertFrom-Json
        $secret = ConvertTo-SecureString $cfg.encrypted
        $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
        try {
            $request.profile = @{caller=$cfg.caller; owner=$cfg.owner; password=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)}
        } finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
            $secret.Dispose()
        }
    } catch {
        Write-Output '{"status":"validation_failed","stage":"credentials","retry":false}'
        exit 0
    }
}
$request | ConvertTo-Json -Compress | & "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e /bin/sh -c 'exec ~/.venvs/agent-call-me/bin/python -I -m agent_sip.bridge'
exit $LASTEXITCODE
