param([Parameter(Mandatory)][string]$Caller,[Parameter(Mandatory)][string]$Owner)
$ErrorActionPreference='Stop'
$Host.UI.RawUI.WindowTitle='Linphone SIP Setup'
if ($Caller -notmatch '^[a-zA-Z0-9_.-]+$' -or $Owner -notmatch '^[a-zA-Z0-9_.-]+$' -or $Caller -eq $Owner) {throw 'Invalid SIP usernames'}
$image=& "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e docker image inspect agent-call-sip-lab:tts --format '{{.Id}}'
if ($LASTEXITCODE -or $image -notmatch '^sha256:[a-f0-9]{64}$') { throw 'Missing local SIP image' }
$labels=& "$env:WINDIR\System32\wsl.exe" -d Ubuntu -e docker image inspect $image --format '{{json .Config.Labels}}'
if ($LASTEXITCODE -or ($labels | ConvertFrom-Json).'agentcall.ack' -ne '1') {throw 'Rebuild the SIP image with keypad acknowledgment before setup'}
$dir=Join-Path $env:LOCALAPPDATA AgentCallSip
[void][IO.Directory]::CreateDirectory($dir)
$acl=New-Object Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true,$false)
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User
$acl.SetOwner($sid)
$acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow')))
[IO.Directory]::SetAccessControl($dir,$acl)
Write-Host "Save for this Windows user only. Caller: $Caller  Recipient: $Owner"
$secret=Read-Host 'Enter caller SIP password to save (no call)' -AsSecureString
try {
 if (!$secret.Length) {throw 'Empty password'}
 $config=@{caller=$Caller;owner=$Owner;image=$image;encrypted=(ConvertFrom-SecureString $secret)}
 $file=Join-Path $dir 'owner.json'
 [IO.File]::WriteAllText($file,($config | ConvertTo-Json))
 Write-Host 'Saved'
} finally { $secret.Dispose() }
