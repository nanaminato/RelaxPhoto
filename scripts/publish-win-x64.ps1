param(
    [ValidateSet('framework-dependent', 'self-contained')]
    [string]$Mode = 'framework-dependent',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/RelaxPhoto/RelaxPhoto.csproj'
$destination = Join-Path $root ("artifacts/publish/win-x64/" + $Mode)
$selfContained = if ($Mode -eq 'self-contained') { 'true' } else { 'false' }

& dotnet publish $project -c $Configuration -r win-x64 --self-contained $selfContained -p:PublishSingleFile=false -o $destination
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Write-Host "Published $Mode to $destination"
