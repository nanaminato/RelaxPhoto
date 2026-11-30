param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/RelaxPhoto/RelaxPhoto.csproj'
$destination = Join-Path $root 'artifacts/publish/win-x64/framework-dependent'

& dotnet publish $project -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=false -o $destination
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Write-Host "Published framework-dependent package to $destination"
