param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(?:-preview\.\d+)?$')]
    [string]$Release,
    [Parameter(Mandatory)]
    [string]$MakeNsis
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\CodegaVpn.csproj'
$root = Split-Path -Parent (Resolve-Path -LiteralPath $project).Path
$dist = Join-Path $root 'dist'
$payload = Join-Path $dist "payload-$Release"
$licenses = Join-Path $payload 'Licenses'
[void][IO.Directory]::CreateDirectory($licenses)
[xml]$projectFile = Get-Content -LiteralPath $project -Raw
$version = [string]$projectFile.Project.PropertyGroup.Version
if (($Release -split '-')[0] -ne $version) { throw 'Release label and the project version do not match.' }
$compilerPath = (Get-Command $MakeNsis -CommandType Application).Source

& (Join-Path $root 'Engine\Get-NetworkEngine.ps1')
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeSourceRevisionInInformationalVersion=false "-p:InformationalVersion=$Release" -o $payload
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }

$config = Get-Content -LiteralPath (Join-Path $root 'obj\project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
$runtimePacks = $config.project.frameworks.Values.downloadDependencies |
    Where-Object { $_.name -in 'Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64' }
foreach ($pack in $runtimePacks) {
    $packVersion = [regex]::Match($pack.version, '\d+\.\d+\.\d+').Value
    $folder = $config.packageFolders.Keys |
        ForEach-Object { Join-Path $_ "$($pack.name.ToLowerInvariant())\$packVersion" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Container } |
        Select-Object -First 1
    if (!$folder) { throw "Missing restored runtime license for $($pack.name)." }
    foreach ($notice in (Get-ChildItem -LiteralPath $folder -Force -File |
            Where-Object Name -Match '^(LICENSE(?:\.TXT)?|THIRD-PARTY-NOTICES\.TXT)$')) {
        $name = if ($notice.Extension) { $notice.Name } else { "$($notice.Name).txt" }
        $output = Join-Path $licenses "$($pack.name)-$name"
        Copy-Item -LiteralPath $notice.FullName -Destination $output -Force
        [IO.File]::SetAttributes($output, [IO.FileAttributes]::Normal)
    }
}

foreach ($notice in 'SHROUDLY-LICENSE.txt','SING-BOX-NOTICE.txt','SING-BOX-GPL-3.0.txt') {
    Copy-Item -LiteralPath (Join-Path $root "Engine\$notice") -Destination $licenses -Force
}
Copy-Item -LiteralPath (Join-Path $root 'Engine\README.md') -Destination (Join-Path $licenses 'NETWORK-SOURCE.txt') -Force

$application = Join-Path $payload 'CODEGA-VPN.exe'
$manifest = Join-Path $payload 'SHA256SUMS.txt'
$checksum = (Get-FileHash -LiteralPath $application -Algorithm SHA256).Hash.ToLowerInvariant()
"$checksum  CODEGA-VPN.exe" | Set-Content -LiteralPath $manifest -Encoding ascii
$portable = Join-Path $dist "CODEGA-VPN-$Release-win-x64.zip"
$installer = Join-Path $dist "CODEGA-VPN-$Release-Setup-win-x64.exe"
Compress-Archive -LiteralPath $application,$manifest,$licenses -DestinationPath $portable -CompressionLevel Fastest -Force

$script = Join-Path $PSScriptRoot 'CodegaVpn.nsi'
$icon = Join-Path $root 'Assets\CodegaVpnMark.ico'
& $compilerPath '/V2' "/DPAYLOAD=$payload" "/DOUTPUT=$installer" "/DAPP_ICON=$icon" "/DAPP_VERSION=$version" "/DRELEASE_LABEL=$Release" $script
if ($LASTEXITCODE -ne 0) { throw 'Windows installer compilation failed.' }

$manifest = Join-Path $dist "CODEGA-VPN-$Release-SHA256SUMS.txt"
Get-FileHash -LiteralPath $portable,$installer -Algorithm SHA256 | ForEach-Object {
    "$($_.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($_.Path))"
} | Set-Content -LiteralPath $manifest -Encoding ascii
Get-Item -LiteralPath $portable,$installer,$manifest | Select-Object Name,Length
