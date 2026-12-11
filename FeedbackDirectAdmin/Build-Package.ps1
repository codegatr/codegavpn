param([string]$Output = (Join-Path $PSScriptRoot '..\dist\CODEGA-Feedback-DirectAdmin.zip'))

$ErrorActionPreference = 'Stop'
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $destination) { throw "Output already exists: $destination" }
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
$temp=Join-Path ([IO.Path]::GetTempPath()) ("CodegaFeedbackDirectAdmin-" + [Guid]::NewGuid().ToString('N'))
$public=Join-Path $temp 'public'
$private=Join-Path $temp 'codega-feedback-private'
$library=Join-Path $private 'lib'
[void][IO.Directory]::CreateDirectory($public)
[void][IO.Directory]::CreateDirectory($library)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'public\feedback.php') -Destination $public
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'codega-feedback-private\config.example.php') -Destination $private
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $temp
$revision = '1e4667f4341d9c084a5ab1f1cb8399f99f5a6741'
foreach ($file in 'src/Exception.php', 'src/SMTP.php', 'src/PHPMailer.php', 'LICENSE') {
    Invoke-WebRequest "https://raw.githubusercontent.com/PHPMailer/PHPMailer/$revision/$file" -OutFile (Join-Path $library ([IO.Path]::GetFileName($file))) -TimeoutSec 20
}
Compress-Archive -LiteralPath $public,$private,(Join-Path $temp 'README.md') -DestinationPath $destination
Get-Item -LiteralPath $destination
