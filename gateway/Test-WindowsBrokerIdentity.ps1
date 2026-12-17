# Synthetic-only broker/client ACL boundary fixture. Run only on hosted Windows CI.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or -not $IsWindows) {
    throw 'This fixture is restricted to disposable GitHub-hosted Windows runners.'
}
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'The disposable fixture requires a runner administrator.'
}

function Invoke-Acl {
    param([Parameter(Mandatory)][string[]]$Options)
    & "$env:SystemRoot\System32\icacls.exe" @Options | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Fixture ACL operation failed.' }
}

function New-FixtureAccount {
    param([string]$Name)
    # An ephemeral machine-local password, neither exported nor logged; no production credentials are used.
    $secret = 'Ci9!' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $password = ConvertTo-SecureString -String $secret -AsPlainText -Force
    $local = New-LocalUser -Name $Name -Password $password -Description 'Ephemeral Agent Call CI fixture'
    $users = Get-LocalGroup -SID 'S-1-5-32-545'
    if (-not (Get-LocalGroupMember -Group $users.Name | Where-Object SID -eq $local.SID)) {
        Add-LocalGroupMember -Group $users.Name -Member $local
    }
    return @{
        Sid = $local.SID.Value
        Credential = [pscredential]::new("$env:COMPUTERNAME\$Name", $password)
    }
}

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 10)
$brokerName = "acb$suffix"
$clientName = "acc$suffix"
$otherName = "acx$suffix"
$root = Join-Path $env:ProgramData "agentcall-ci-$suffix"
$vault = Join-Path $root 'vault'
$probe = Join-Path $root 'probe.ps1'
$localUsers = [Collections.Generic.List[string]]::new()
try {
    $localUsers.Add($brokerName)
    $broker = New-FixtureAccount $brokerName
    $localUsers.Add($clientName)
    $client = New-FixtureAccount $clientName
    $localUsers.Add($otherName)
    $other = New-FixtureAccount $otherName
    $distinct = @($identity.User.Value, $broker.Sid, $client.Sid, $other.Sid) | Sort-Object -Unique
    if ($distinct.Count -ne 4) {
        throw 'Fixture requires distinct OS security principals.'
    }

    $identitySid = $identity.User.Value
    $brokerSid = $broker.Sid
    $clientSid = $client.Sid
    $otherSid = $other.Sid
    New-Item -ItemType Directory -Path $root | Out-Null
    # Parent is traversable and the probe is readable by both fixture accounts;
    # no client write rights here, and no path under the runner's private user profile.
    Invoke-Acl @($root, '/grant:r', "*${brokerSid}:(OI)(CI)(RX)", "*${clientSid}:(OI)(CI)(RX)", "*${otherSid}:(OI)(CI)(RX)")
    Invoke-Acl @($root, '/grant:r', "*${identitySid}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
    Invoke-Acl @($root, '/inheritance:r')

    New-Item -ItemType Directory -Path $vault | Out-Null
    Invoke-Acl @($vault, '/grant:r', "*${brokerSid}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
    Invoke-Acl @($vault, '/inheritance:r')
    Set-Content -LiteralPath (Join-Path $vault 'deployment.json') -Value 'SYNTHETIC-CONFIG' -NoNewline
    Set-Content -LiteralPath (Join-Path $vault 'ledger.json') -Value 'SYNTHETIC-LEDGER' -NoNewline
    foreach ($leaf in @('deployment.json','ledger.json')) {
        $file = Join-Path $vault $leaf
        Invoke-Acl @($file, '/grant:r', "*${brokerSid}:F", '*S-1-5-18:F', '*S-1-5-32-544:F')
        Invoke-Acl @($file, '/inheritance:r')
        Invoke-Acl @($file, '/setowner', "*$brokerSid")
    }
    Invoke-Acl @($vault, '/setowner', "*$brokerSid")

    @'
param([string]$Vault, [string]$ExpectedSid, [ValidateSet('broker','client')][string]$Role)
$ErrorActionPreference = 'Stop'
if ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne $ExpectedSid) { exit 31 }
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 32 }
$config = Join-Path $Vault 'deployment.json'
$ledger = Join-Path $Vault 'ledger.json'
if ($Role -eq 'broker') {
    try {
        if ([IO.File]::ReadAllText($config) -ne 'SYNTHETIC-CONFIG') { exit 33 }
        [IO.File]::WriteAllText($ledger, 'BROKER-WRITE')
        if ([IO.File]::ReadAllText($ledger) -ne 'BROKER-WRITE') { exit 34 }
    } catch { exit 35 }
} else {
    try { [void][IO.File]::ReadAllText($config); exit 36 }
    catch [UnauthorizedAccessException] { }
    catch { exit 37 }
    try { [void][IO.File]::ReadAllText($ledger); exit 38 }
    catch [UnauthorizedAccessException] { }
    catch { exit 39 }
    try { [IO.File]::WriteAllText($ledger, 'CLIENT-WRITE'); exit 40 }
    catch [UnauthorizedAccessException] { }
    catch { exit 41 }
}
exit 0
'@ | Set-Content -LiteralPath $probe

    $windowsPowerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    function Run-Fixture {
        param([pscredential]$Credential, [string]$Sid, [string]$Role)
        $start = Start-Process -Credential $Credential -FilePath $windowsPowerShell -WorkingDirectory $root `
            -ArgumentList @('-NoProfile', '-NonInteractive', '-File', $probe, $vault, $Sid, $Role) `
            -WindowStyle Hidden -PassThru
        try {
            if (-not $start.WaitForExit(90000)) {
                $start.Kill()
                $start.WaitForExit()
                throw "$Role fixture child exceeded 90 seconds."
            }
            if ($start.ExitCode -ne 0) { throw "$Role fixture failed (exit $($start.ExitCode))." }
        } finally {
            $start.Dispose()
        }
    }
    Run-Fixture $broker.Credential $broker.Sid 'broker'
    Run-Fixture $client.Credential $client.Sid 'client'
    if ((Get-Content -LiteralPath (Join-Path $vault 'ledger.json') -Raw) -ne 'BROKER-WRITE') {
        throw 'Unprivileged client changed the broker ledger.'
    }
    'PASS: distinct non-admin broker can use its config and ledger; distinct client cannot read either or write ledger'

    # Use only the already-built synthetic executable; copying does not install anything.
    $assembly = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'AgentCall.Simulator\bin\Debug') `
        -Filter 'AgentCall.Simulator.dll' -File -Recurse | Select-Object -First 1
    if (-not $assembly) { throw 'Build the synthetic simulator before the identity fixture.' }
    $binaryRoot = Join-Path $root 'test-app'
    New-Item -ItemType Directory -Path $binaryRoot | Out-Null
    Get-ChildItem -LiteralPath $assembly.Directory.FullName -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $binaryRoot
    }
    $testAssembly = Join-Path $binaryRoot $assembly.Name
    $dotnet = (Get-Command dotnet -CommandType Application).Source
    $pipe = 'agent-call-crosssid-fixture-' + [guid]::NewGuid().ToString('N')

    function Start-PipeProbe {
        param([pscredential]$Credential, [string]$Sid, [string]$Role)
        $argsList = @(('"' + $testAssembly + '"'), '--broker-cross-sid-fixture', $pipe, $Role, $Sid,
            $clientSid, ('"' + $vault + '"'), $brokerSid)
        Start-Process -Credential $Credential -FilePath $dotnet -WorkingDirectory $root `
            -ArgumentList $argsList `
            -WindowStyle Hidden -PassThru
    }
    function Assert-Exited {
        param([Diagnostics.Process]$Process, [string]$Role)
        if (-not $Process.WaitForExit(90000)) { throw "Cross-SID $Role process timed out." }
        if ($Process.ExitCode -ne 0) { throw "Cross-SID $Role process failed (exit $($Process.ExitCode))." }
    }

    $pipeProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
    try {
        $server = Start-PipeProbe $broker.Credential $brokerSid 'server'
        $pipeProcesses.Add($server)
        $ready = Join-Path $vault 'cross-sid-ready'
        $deadline = [datetime]::UtcNow.AddSeconds(90)
        while (-not (Test-Path -LiteralPath $ready)) {
            if ($server.HasExited) { throw "Cross-SID server exited before READY (exit $($server.ExitCode))." }
            if ([datetime]::UtcNow -ge $deadline) { throw 'Cross-SID server did not become ready.' }
            Start-Sleep -Milliseconds 250
        }
        $denied = Start-PipeProbe $other.Credential $otherSid 'deny'
        $pipeProcesses.Add($denied)
        Assert-Exited $denied 'unauthorized client'
        if (Test-Path -LiteralPath (Join-Path $vault 'cross-sid-ledger.json')) {
            throw 'Denied client reached the synthetic dispatcher.'
        }
        $allowed = Start-PipeProbe $client.Credential $clientSid 'allow'
        $pipeProcesses.Add($allowed)
        Assert-Exited $allowed 'authorized client'
        Assert-Exited $server 'server'
        'PASS: cross-SID pipe refuses unauthorized peer at OS connect; authorized call/status/replay caused one synthetic dispatch'
    } finally {
        foreach ($process in $pipeProcesses) {
            if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
            $process.Dispose()
        }
    }

    # Actual production binary and fixed pipe, but STATUS ONLY on a paused synthetic deployment.
    # The startup command itself never submits, and this test does not run Hermes or use a call endpoint.
    $deploymentRoot = Join-Path $env:ProgramData 'AgentCallGateway'
    if (Test-Path -LiteralPath $deploymentRoot) { throw 'Refusing to touch an existing broker deployment.' }
    $ownedDeployment = $false
    $deployed = $null
    $probes = [Collections.Generic.List[Diagnostics.Process]]::new()
    try {
        New-Item -ItemType Directory -Path $deploymentRoot | Out-Null
        $ownedDeployment = $true
        Invoke-Acl @($deploymentRoot, '/grant:r', "*${brokerSid}:(OI)(CI)F", '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
        Invoke-Acl @($deploymentRoot, '/inheritance:r')

        Invoke-Acl @($deploymentRoot, '/setowner', "*$brokerSid")
        $initializer = Join-Path $PSScriptRoot 'Initialize-WindowsBrokerPaused.ps1'
        $fixtureCredential = ConvertTo-SecureString 'fixture-not-a-live-credential' -AsPlainText -Force
        $init = @{ BrokerSid=$brokerSid; DotSid=$clientSid; PairedDevice='synthetic-iphone'; BridgeCredential=$fixtureCredential }
        if ((& $initializer @init) -ne 'broker_paused_configuration_created') {
            throw 'Protected paused configuration was not created.'
        }
        if ((& $initializer @init) -ne 'broker_paused_configuration_unchanged') {
            throw 'Repeated paused setup was not idempotent.'
        }
        $wrongClient = $init.Clone()
        $wrongClient.DotSid = $otherSid
        $refused = $false
        try { & $initializer @wrongClient | Out-Null }
        catch { $refused = $_.Exception.Message -like 'Existing broker configuration does not match*' }
        if (-not $refused) { throw 'Initializer did not refuse mismatched settings.' }
        'PASS: protected paused provisioning is idempotent and refuses a changed client'


        $deployed = Start-Process -Credential $broker.Credential -FilePath $dotnet -WorkingDirectory $root `
            -ArgumentList @(('"' + $testAssembly + '"'), '--broker-serve') -WindowStyle Hidden -PassThru
        foreach ($ownerToTry in @($brokerSid, $otherSid)) {
            $probeProcess = Start-Process -Credential $client.Credential -FilePath $dotnet -WorkingDirectory $root `
                -ArgumentList @(('"' + $testAssembly + '"'), '--broker-probe', $ownerToTry) -WindowStyle Hidden -PassThru
            $probes.Add($probeProcess)
            if (-not $probeProcess.WaitForExit(90000)) { throw 'Protected production status probe timed out.' }
            $expectedCode = if ($ownerToTry -eq $brokerSid) { 0 } else { 1 }
            if ($probeProcess.ExitCode -ne $expectedCode) {
                $serverState = if ($deployed.HasExited) { "exit $($deployed.ExitCode)" } else { 'running' }
                throw "Unexpected status-only probe exit $($probeProcess.ExitCode), expected $expectedCode; broker $serverState."
            }
        }
        'PASS: real broker starts paused; authorized client verifies pinned pipe owner and STATUS only; wrong owner denied'
    } finally {
        foreach ($probeProcess in $probes) {
            if (-not $probeProcess.HasExited) { $probeProcess.Kill(); $probeProcess.WaitForExit() }
            $probeProcess.Dispose()
        }
        if ($deployed) {
            if (-not $deployed.HasExited) { $deployed.Kill(); $deployed.WaitForExit() }
            $deployed.Dispose()
        }
        if ($ownedDeployment) {
            $item = Get-Item -LiteralPath $deploymentRoot -Force
            $expected = Join-Path (Get-Item -LiteralPath $env:ProgramData -Force).FullName 'AgentCallGateway'
            if ($item.FullName -ne $expected -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unexpected production-fixture cleanup path.'
            }
            Remove-Item -LiteralPath $item.FullName -Recurse -Force
            if (Test-Path -LiteralPath $deploymentRoot) { throw 'Paused production fixture was not removed.' }
        }
    }
} finally {
    try {
        if (Test-Path -LiteralPath $root) {
            $item = Get-Item -LiteralPath $root -Force
            $resolved = $item.FullName
            $expected = Join-Path (Get-Item -LiteralPath $env:ProgramData -Force).FullName "agentcall-ci-$suffix"
            if ($resolved -ne $expected -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unexpected fixture cleanup path.'
            }
            Remove-Item -LiteralPath $resolved -Recurse -Force
            if (Test-Path -LiteralPath $resolved) { throw 'Fixture directory was not removed.' }
        }
    } finally {
        foreach ($name in $localUsers) {
            if (Get-LocalUser -Name $name -ErrorAction SilentlyContinue) {
                Remove-LocalUser -Name $name
                if (Get-LocalUser -Name $name -ErrorAction SilentlyContinue) { throw 'Fixture account was not removed.' }
            }
        }
    }
}
