# Run only inside a disposable Windows Sandbox. Refuse an existing installation.
param([Parameter(Mandatory)][string]$Previous, [Parameter(Mandatory)][string]$Candidate, [Parameter(Mandatory)][string]$RollbackFixture)
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') { throw 'Requires Windows Sandbox' }
$exe = Join-Path $env:LOCALAPPDATA 'Stark Control\StarkControl.exe'
$marker = 'HKCU:\Software\StarkControl'
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Stark Control.lnk'
if ((Test-Path $exe) -or (Test-Path $link) -or (Test-Path $marker)) { throw 'Use a fresh Sandbox' }
function Invoke-StarkInstaller($action, $path, $phase) {
    $file = (Resolve-Path -LiteralPath $path).Path
    $log = Join-Path $env:TEMP "stark-$phase.log"
    $run = Start-Process msiexec.exe -Wait -PassThru -ArgumentList "$action `"$file`" /qn /norestart /l*v `"$log`""
    if ($phase -eq 'rollback') {
        if ($run.ExitCode -ne 1603 -or !(Select-String -LiteralPath $log -SimpleMatch 'STARK_TEST_ROLLBACK_ONLY' -Quiet)) {
            throw "Unexpected rollback result. See $log"
        }
        return
    }
    if ($run.ExitCode -ne 0) { throw "$phase failed ($($run.ExitCode)). See $log" }
}
function Confirm-StarkVersion($version) {
    if (!(Test-Path $link) -or (Get-ItemPropertyValue $marker Installed) -ne 1 -or
        ([version](Get-Item $exe).VersionInfo.FileVersion).ToString(3) -ne $version) { throw "Invalid install $version" }
}
foreach ($file in $Previous,$Candidate,$RollbackFixture) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
}
$homeDir = Join-Path $env:LOCALAPPDATA 'StarkControl'
if (Test-Path $homeDir) { throw 'Existing user data. Use a fresh Sandbox' }
New-Item -ItemType Directory -Path $homeDir | Out-Null
$catalog = Join-Path $homeDir 'projects.json'
'[{"Name":"fixture","Folder":"C:\\fixture","Domain":"fixture.test"}]' | Set-Content $catalog -Encoding UTF8
$baseline = (Get-FileHash $catalog).Hash
function Confirm-StarkData {
    if ((Get-FileHash $catalog).Hash -ne $baseline) { throw 'Test catalog changed' }
}
Invoke-StarkInstaller /i $Previous install
Confirm-StarkVersion '0.10.1'
Confirm-StarkData
$original = (Get-FileHash $exe).Hash
Invoke-StarkInstaller /i $RollbackFixture rollback
Confirm-StarkVersion '0.10.1'
if ((Get-FileHash $exe).Hash -ne $original) { throw 'Rollback did not restore original executable' }
Confirm-StarkData
Invoke-StarkInstaller /i $Candidate upgrade
Confirm-StarkVersion '0.10.2'
Confirm-StarkData
Invoke-StarkInstaller /x $Candidate uninstall
if ((Test-Path $exe) -or (Test-Path $link) -or ($null -ne (Get-ItemPropertyValue $marker Installed -ErrorAction SilentlyContinue))) { throw 'Uninstall incomplete' }
Confirm-StarkData
Invoke-StarkInstaller /i $Candidate clean
Confirm-StarkVersion '0.10.2'
Confirm-StarkData
Invoke-StarkInstaller /x $Candidate cleanup
if ((Test-Path $exe) -or (Test-Path $link)) { throw 'Clean install cleanup failed' }
Confirm-StarkData
'PASS clean install / rollback / upgrade / uninstall / user data'
