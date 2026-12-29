param([Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$Thumbprint)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\dist\candidate-0.10.2'
foreach ($file in 'app\StarkControl.exe','StarkControl.msi') {
    $signature = Get-AuthenticodeSignature -LiteralPath (Join-Path $root $file)
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint -or !$signature.TimeStamperCertificate) {
        throw "Release blocked. $file requires a valid timestamped signature from the approved publisher."
    }
}
'PASS release signatures'
