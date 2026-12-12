# Build a signed candidate without changing the existing portable download.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$Thumbprint
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$source = Join-Path $root 'source'
$destination = Join-Path $root 'portable\Assistling.exe'
$certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Thumbprint -eq $Thumbprint -and $_.HasPrivateKey }
if (!$certificate -or $certificate.NotAfter -le (Get-Date) -or $certificate.NotBefore -gt (Get-Date)) {
    throw 'A current code-signing certificate with a private key is required in CurrentUser\My.'
}
$tool = (Get-Command signtool.exe -CommandType Application -ErrorAction Stop).Source
$dir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
Get-ChildItem -LiteralPath $source -File | Where-Object {
    $_.Extension -in '.cs','.xaml','.ico','.manifest' -or $_.Name -eq 'build.cmd'
} | Copy-Item -Destination $dir.FullName
& (Join-Path $dir.FullName 'build.cmd')
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$exe = Join-Path $dir.FullName 'Assistling.exe'
$test = Start-Process -FilePath $exe -WorkingDirectory $dir.FullName -ArgumentList '--test' -Wait -PassThru
if ($test.ExitCode -ne 0 -or !(Test-Path (Join-Path $dir.FullName 'tests.txt'))) {
    throw "Self-test failed. Inspect $($dir.FullName)"
}
& $tool sign /s My /sha1 $Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $exe
if ($LASTEXITCODE -ne 0) { throw 'Signing or timestamping failed.' }
& $tool verify /pa /tw $exe
if ($LASTEXITCODE -ne 0) { throw 'Authenticode verification failed.' }
$sig = Get-AuthenticodeSignature -LiteralPath $exe
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $Thumbprint -or !$sig.TimeStamperCertificate) {
    throw 'The signature, publisher or timestamp could not be verified.'
}
Write-Output "Verified candidate for $destination"
Write-Output $exe
(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
