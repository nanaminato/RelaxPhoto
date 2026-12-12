param(
    [string]$Configuration = 'Release',
    [string]$Destination
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/RelaxPhoto/RelaxPhoto.csproj'
if (!$Destination) { $Destination = Join-Path $root 'artifacts/publish/win-x64/framework-dependent' }

& dotnet publish $project -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=false -p:CopyOutputSymbolsToPublishDirectory=false -o $Destination
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Write-Host "Published framework-dependent package to $Destination"
