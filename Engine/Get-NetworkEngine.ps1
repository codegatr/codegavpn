$ErrorActionPreference = 'Stop'
$version = '1.14.8'
$name = "sing-box-$version-windows-amd64"
$expected = '2d92eebbfe43cba7830eabac506309a97bf7ba6b2e8ba54543dc49baf3fb84f6'
$binaryHash = '3d017d140f8036abbadb1d66da82511a79db26312e46b2df03f19ec89f5cec1f'
$target = Join-Path $PSScriptRoot 'sing-box.exe'
if ((Test-Path -LiteralPath $target -PathType Leaf) -and
    (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ieq $binaryHash) { return }
$stage = Join-Path ([IO.Path]::GetTempPath()) "CodegaSingBox-$([guid]::NewGuid().ToString('N'))"
[void][IO.Directory]::CreateDirectory($stage)
$archive = Join-Path $stage "$name.zip"
Invoke-WebRequest "https://github.com/SagerNet/sing-box/releases/download/v$version/$name.zip" -OutFile $archive
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ine $expected) {
    throw 'The sing-box archive does not match its pinned SHA-256.'
}
Expand-Archive -LiteralPath $archive -DestinationPath $stage
$binary = Join-Path (Join-Path $stage $name) 'sing-box.exe'
if ((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash -ine $binaryHash) {
    throw 'The sing-box executable does not match its pinned SHA-256.'
}
Copy-Item -LiteralPath $binary -Destination $target -Force
