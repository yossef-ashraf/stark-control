# Check compiled MSI tables without installing or executing the packages.
$ErrorActionPreference = 'Stop'
$installer = New-Object -ComObject WindowsInstaller.Installer
function Read-StarkTable($database, $query, $numeric) {
    $view = $database.OpenView($query)
    [void]$view.Execute()
    $map = @{}
    while ($record = $view.Fetch()) {
        $map[$record.StringData(1)] = if ($numeric) { $record.IntegerData(2) } else { $record.StringData(2) }
    }
    [void]$view.Close()
    return $map
}
foreach ($entry in 'StarkControl.msi','candidate-0.10.2/StarkControl.msi','rollback-test-only/FAIL-UPGRADE-TEST-ONLY.msi') {
    $file = (Resolve-Path (Join-Path $PSScriptRoot "../dist/$entry")).Path
    $database = $installer.OpenDatabase($file,0)
    $props = Read-StarkTable $database 'SELECT Property, Value FROM Property' $false
    $seq = Read-StarkTable $database 'SELECT Action, Sequence FROM InstallExecuteSequence' $true
    $expected = if ($entry -eq 'StarkControl.msi') { '0.10.1' } else { '0.10.2' }
    if ($props.ProductVersion -ne $expected -or $props.UpgradeCode -ne '{8911A61D-72F5-4519-94A1-F77F22B315D8}') { throw "Wrong package identity $entry" }
    if ($expected -eq '0.10.2' -and !(0 -lt $seq.InstallInitialize -and $seq.InstallInitialize -lt $seq.RemoveExistingProducts -and $seq.RemoveExistingProducts -lt $seq.InstallFiles -and $seq.InstallFiles -lt $seq.InstallFinalize)) {
        throw "Unsafe upgrade order $entry"
    }
    if ($entry.StartsWith('rollback-test-only')) {
        if (!($seq.InstallFiles -lt $seq.ForceRollbackTest -and $seq.ForceRollbackTest -lt $seq.InstallFinalize)) { throw 'Invalid rollback fixture' }
    } elseif ($seq.ContainsKey('ForceRollbackTest')) { throw 'Test failure action in distribution package' }
    "PASS $entry initialize=$($seq.InstallInitialize) remove=$($seq.RemoveExistingProducts) files=$($seq.InstallFiles) test=$($seq.ForceRollbackTest) finalize=$($seq.InstallFinalize)"
}
