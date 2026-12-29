# Produce a deliberately failing upgrade for disposable environments only.
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $out = New-Item -ItemType Directory -Force -Path 'dist/rollback-test-only'
    $source = Get-Content -Raw installer/StarkControl.wxs
    $injection = @"
<CustomAction Id="ForceRollbackTest" Error="STARK_TEST_ROLLBACK_ONLY"/>
<InstallExecuteSequence>
    <Custom Action="ForceRollbackTest" Before="InstallFinalize" Condition="NOT Installed"/>
</InstallExecuteSequence>
"@
    if (!$source.Contains('</Package>')) { throw 'Missing Package' }
    $source.Replace('</Package>', $injection + '</Package>') | Set-Content "$out/Rollback.wxs" -Encoding UTF8
    & .tools/wix.exe build "$out/Rollback.wxs" -arch x64 -o "$out/FAIL-UPGRADE-TEST-ONLY.msi"
    if ($LASTEXITCODE) { throw 'WiX fixture build failed' }
} finally { Pop-Location }
