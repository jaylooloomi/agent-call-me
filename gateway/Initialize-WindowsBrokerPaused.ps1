# Run locally in an authorized Administrator PowerShell 7 session. This does not launch anything.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BrokerSid,
    [Parameter(Mandatory)][string]$DotSid,
    [Parameter(Mandatory)][string]$PairedDevice,
    [Parameter(Mandatory)][SecureString]$BridgeCredential
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $IsWindows) { throw 'Windows is required.' }
$caller = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not [Security.Principal.WindowsPrincipal]::new($caller).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'An authorized Administrator session is required.'
}
$broker = [Security.Principal.SecurityIdentifier]::new($BrokerSid)
$client = [Security.Principal.SecurityIdentifier]::new($DotSid)
if ($broker.Value -cne $BrokerSid -or $client.Value -cne $DotSid -or
    $BrokerSid -eq $DotSid -or $BrokerSid -eq $caller.User.Value -or
    $BrokerSid -notmatch '^S-1-5-21-\d+-\d+-\d+-\d+$' -or
    $DotSid -notmatch '^S-1-5-21-\d+-\d+-\d+-\d+$' -or
    $PairedDevice -cnotmatch '^[A-Za-z0-9_-]{1,128}$' -or $PairedDevice -ieq 'all') {
    throw 'Expected distinct account SIDs and one existing local paired device.'
}
$local = Get-LocalUser -SID $broker
if (-not $local.Enabled) { throw 'Broker local account must be enabled.' }
$administrators = Get-LocalGroup -SID 'S-1-5-32-544'
if (Get-LocalGroupMember -Group $administrators.Name | Where-Object SID -eq $broker) {
    throw 'Broker local account must not be an administrator.'
}
$systemSid = 'S-1-5-18'
$adminSid = 'S-1-5-32-544'
$where = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'AgentCallGateway'
$allowed = @($BrokerSid,$systemSid,$adminSid)

function Assert-Protected {
    param([string]$Path, [bool]$Directory)
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -ne $Directory -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected protected broker path type.'
    }
    $acl = Get-Acl -LiteralPath $Path
    if (-not $acl.AreAccessRulesProtected -or
        $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $BrokerSid) {
        throw 'Broker owner/inheritance does not match.'
    }
    $rules = $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])
    if ($rules | Where-Object {
        $_.AccessControlType -ne 'Allow' -or $_.IdentityReference.Value -notin $allowed
    }) { throw 'Unexpected rule on broker files.' }
    if ($Directory -and -not ($rules | Where-Object {
        $_.IdentityReference.Value -eq $BrokerSid -and
        ($_.InheritanceFlags -band [Security.AccessControl.InheritanceFlags]::ObjectInherit) -and
        ($_.FileSystemRights -band [Security.AccessControl.FileSystemRights]::Modify) -eq
            [Security.AccessControl.FileSystemRights]::Modify
    })) { throw 'Broker folder must grant the broker modify and child inheritance.' }
}

Assert-Protected $where $true
$identityPath = Join-Path $where 'broker-identity.json'
$deploymentPath = Join-Path $where 'deployment.json'
$hasIdentity = Test-Path -LiteralPath $identityPath
$hasDeployment = Test-Path -LiteralPath $deploymentPath
if ($hasIdentity -xor $hasDeployment) { throw 'Partial broker configuration; refusing to overwrite.' }
$token = [Net.NetworkCredential]::new('', $BridgeCredential).Password
try {
    if ([string]::IsNullOrWhiteSpace($token) -or $token.Length -gt 256 -or $token -match '[\s\p{Cc}]') {
        throw 'Invalid bridge credential shape.'
    }
    if ($hasIdentity) {
        Assert-Protected $identityPath $false
        Assert-Protected $deploymentPath $false
        try {
            $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json -AsHashtable
            $deployment = Get-Content -LiteralPath $deploymentPath -Raw | ConvertFrom-Json -AsHashtable
            if ($identity.broker_sid -cne $BrokerSid -or $identity.clients.Count -ne 1 -or
                $identity.clients.dot -cne $DotSid -or $deployment.paused -isnot [bool] -or -not $deployment.paused -or
                $deployment.bridge_port -ne 18765 -or $deployment.device_id -cne $PairedDevice -or
                $deployment.ring_token -cne $token -or $deployment.sources.Count -ne 1 -or
                $deployment.sources.dot.enabled -isnot [bool] -or -not $deployment.sources.dot.enabled) {
                throw 'mismatch'
            }
        } catch { throw 'Existing broker configuration does not match the requested paused setup; untouched.' }
        'broker_paused_configuration_unchanged'
        return
    }
    $placeholder = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $identityJson = [ordered]@{broker_sid=$BrokerSid; clients=@{dot=$DotSid}} | ConvertTo-Json -Compress
    $deploymentJson = [ordered]@{
        paused=$true; bridge_port=18765; device_id=$PairedDevice; ring_token=$token
        sources=@{dot=@{key_sha256=$placeholder; enabled=$true}}
    } | ConvertTo-Json -Compress -Depth 6
    $temporary = [Collections.Generic.List[string]]::new()
    $published = [Collections.Generic.List[string]]::new()
    try {
        foreach ($entry in @(@{Path=$identityPath; Json=$identityJson}, @{Path=$deploymentPath; Json=$deploymentJson})) {
            $stage = Join-Path $where ('.stage-' + [Guid]::NewGuid().ToString('N') + '.json')
            $file = [IO.File]::Open($stage, [IO.FileMode]::CreateNew)
            $temporary.Add($stage)
            try {
                $data = [Text.Encoding]::UTF8.GetBytes($entry.Json)
                try { $file.Write($data); $file.Flush($true) }
                finally { [Array]::Clear($data) }
            } finally { $file.Dispose() }
            $acl = Get-Acl -LiteralPath $stage
            $acl.SetAccessRuleProtection($true,$false)
            $actual = Get-Acl -LiteralPath $stage
            foreach ($rule in $actual.GetAccessRules($true,$false,[Security.Principal.SecurityIdentifier])) {
                $acl.RemoveAccessRuleSpecific($rule)
            }
            foreach ($sid in $allowed) {
                $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
                    [Security.Principal.SecurityIdentifier]::new($sid), 'FullControl', 'Allow'))
            }
            Set-Acl -LiteralPath $stage -AclObject $acl
            & "$env:SystemRoot\System32\icacls.exe" $stage '/setowner' "*$BrokerSid" | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Unable to set protected broker file owner.' }
            Assert-Protected $stage $false
            [IO.File]::Move($stage, $entry.Path, $false)
            $published.Add($entry.Path)
        }
        'broker_paused_configuration_created'
    } catch {
        foreach ($path in $published) { Remove-Item -LiteralPath $path -Force -ErrorAction Stop }
        throw 'Paused provisioning failed; existing service was not touched.'
    } finally {
        foreach ($path in $temporary) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -ErrorAction Stop }
        }
    }
} finally { $token = $null }
