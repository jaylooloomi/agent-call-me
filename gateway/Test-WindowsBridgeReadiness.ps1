# Read-only Windows preflight for the existing Hermes bridge. Never dials.
[CmdletBinding()]
param([switch]$SelfTest)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-RelayEvidence {
    param([AllowNull()][object]$HttpStatus, [AllowNull()][string]$Body)
    $state = [ordered]@{
        http_status = $HttpStatus
        relay = 'unknown'
        hermes = 'unknown'
        kokoro = 'unknown'
    }
    if ($HttpStatus -in @(200, 503) -and $Body) {
        try {
            $data = ConvertFrom-Json -InputObject $Body -AsHashtable
            if ($data -is [System.Collections.IDictionary]) {
                foreach ($key in @('relay','hermes','kokoro')) {
                    if ($data[$key] -is [bool]) {
                        $state[$key] = if ($data[$key]) { 'reported_up' } else { 'reported_unready' }
                    }
                }
            }
        } catch {
            # An invalid response is unknown; never echo provider text.
        }
    }
    return $state
}

if ($SelfTest) {
    $degraded = Get-RelayEvidence 503 '{"ok":false,"relay":true,"hermes":false,"kokoro":false}'
    $spoof = Get-RelayEvidence 200 '{"relay":"true"}'
    $malformed = Get-RelayEvidence 200 '<html>error</html>'
    $redirect = Get-RelayEvidence 302 '{"relay":true}'
    if ($degraded.relay -ne 'reported_up' -or $degraded.hermes -ne 'reported_unready' -or
        $degraded.kokoro -ne 'reported_unready' -or $spoof.relay -ne 'unknown' -or
        $malformed.relay -ne 'unknown' -or $redirect.relay -ne 'unknown') {
        throw 'Non-dial readiness evidence check failed.'
    }
    'PASS: degraded service, invalid JSON, untyped values and redirects'
    return
}

if ($PSVersionTable.PSVersion.Major -lt 7 -or -not $IsWindows) {
    throw 'Run on the authorized Windows host with PowerShell 7 or later.'
}

# The last verified existing bridge address. Do not discover or follow other targets.
try {
    $response = Invoke-WebRequest -Uri 'http://127.0.0.1:18765/healthz' -Method Get `
        -NoProxy -MaximumRedirection 0 -SkipHttpErrorCheck -TimeoutSec 4
    $evidence = Get-RelayEvidence ([int]$response.StatusCode) $response.Content
} catch {
    $evidence = Get-RelayEvidence $null $null
}

# A present file does NOT establish ACLs, credentials, provenance, or live pairing.
$path = Join-Path $env:LOCALAPPDATA 'AgentCallGateway\deployment.json'
try {
    $item = Get-Item -LiteralPath $path
    $evidence.deployment = if ($item.PSIsContainer) { 'unexpected_type' } else { 'present_not_validated' }
} catch {
    $evidence.deployment = if ($_.CategoryInfo.Category -eq 'ObjectNotFound') {
        'missing_in_current_profile'
    } else {
        'unknown'
    }
}
$evidence.ring_credential = 'unverified'
$evidence.existing_pairing = 'unverified'
$evidence.locked_iphone_ring = 'not_tested'
$evidence | ConvertTo-Json -Compress
