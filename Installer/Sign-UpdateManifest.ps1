param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Release,
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference='Stop'
$keyFile=Join-Path $env:LOCALAPPDATA 'Codega\ReleaseSigning\update-signing-p256.dpapi'
$package=Get-Item -LiteralPath $Installer
if ($package.Name -ne "CODEGA-VPN-$Release-Setup-win-x64.exe" -or $package.VersionInfo.ProductVersion -ne $Release) {
    throw 'Installer product version and release must match.'
}

$bytes=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyFile),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
$key=[Security.Cryptography.ECDsa]::Create()
try {
    $read=0
    $key.ImportPkcs8PrivateKey($bytes,[ref]$read)
    $pinned=(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'UpdatePublicKey.txt') -Raw).Trim()
    if ([Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) -cne $pinned) { throw 'Release signing key does not match the pinned public key.' }
    $data=[Text.Encoding]::UTF8.GetBytes((@{
        product='CODEGA VPN'
        version=$Release
        size=$package.Length
        sha256=(Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    } | ConvertTo-Json -Compress))
    $signature=$key.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
    @{payload=[Convert]::ToBase64String($data);signature=[Convert]::ToBase64String($signature)} |
        ConvertTo-Json -Compress | Set-Content -LiteralPath $Output -Encoding utf8NoBOM
} finally {
    $key.Dispose()
    [Security.Cryptography.CryptographicOperations]::ZeroMemory($bytes)
}
