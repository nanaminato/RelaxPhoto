#Requires -Version 7.0
param(
    [string]$Cli = $env:RELAXPACK_CLI,
    [string]$Engine = $env:RELAXPACK_ENGINE,
    [string]$StagingRoot = $env:RELAXPACK_STAGING_ROOT
)

$ErrorActionPreference = 'Stop'
if (!$Cli) { $Cli = 'RelaxPack.Cli.exe' }
$Cli = (Get-Command $Cli -CommandType Application -ErrorAction Stop).Source
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path $root "artifacts/relaxpack/$([guid]::NewGuid())"
$payload = Join-Path $work 'payload'
$output = Join-Path $work 'win-x64'
& "$PSScriptRoot/publish-win-x64.ps1" -Destination $payload

$config = Get-Content "$payload/RelaxPhoto.runtimeconfig.json" -Raw | ConvertFrom-Json
if ($config.runtimeOptions.frameworks.name -notcontains 'Microsoft.WindowsDesktop.App' -or
    $config.runtimeOptions.includedFrameworks) { throw 'Expected framework-dependent WPF publish' }

$manifest = Get-Content "$PSScriptRoot/relaxpack.json" -Raw | ConvertFrom-Json
Copy-Item -LiteralPath "$root/src/RelaxPhoto/Assets/RelaxPhoto.ico" -Destination "$work/RelaxPhoto.ico"
$manifest.product.version = [Reflection.AssemblyName]::GetAssemblyName("$payload/RelaxPhoto.dll").Version.ToString(3)
$project = Join-Path $work 'project.json'
$manifest | ConvertTo-Json -Depth 10 | Set-Content $project
$arguments = @('compile', $project)
if ($Engine) { $arguments += (Resolve-Path -LiteralPath $Engine).Path }
$compileOutput = if ($StagingRoot) {
    Join-Path (Resolve-Path -LiteralPath $StagingRoot).Path "RelaxPhoto-$([guid]::NewGuid())"
} else { $output }
& $Cli @arguments $compileOutput
if ($LASTEXITCODE) { throw "RelaxPack failed ($LASTEXITCODE)" }

if ($StagingRoot) {
    Copy-Item -LiteralPath $compileOutput -Destination $output -Recurse
    foreach ($file in Get-ChildItem -LiteralPath $compileOutput -File) {
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$output/$($file.Name)").Hash) {
            throw "Copy mismatch for $($file.Name)"
        }
    }
}

$base = "$output/RelaxPhoto-$($manifest.product.version)"
$setup = Get-Item "$base-Setup.exe"
$zip = Get-Item "$base-portable.zip"
$expected = @('RelaxPhoto.exe','RelaxPhoto.dll','RelaxPhoto.deps.json','RelaxPhoto.runtimeconfig.json',
              'Languages/en.json','Languages/zh-Hans.json','Languages/zh-Hant.json','Languages/ja.json','Languages/ko.json')
$archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
try {
    if (Compare-Object $expected $archive.Entries.FullName) { throw 'Unexpected portable ZIP contents' }
    foreach ($entry in $archive.Entries) {
        $stream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash "$payload/$($entry.FullName)").Hash) {
                throw "ZIP content mismatch for $($entry.FullName)"
            }
        } finally { $stream.Dispose() }
    }
} finally { $archive.Dispose() }
Write-Host "Verified packages in $output"
$setup, $zip | Select-Object Name, Length
if ($env:GITHUB_OUTPUT) { "packages=$output" | Add-Content $env:GITHUB_OUTPUT }
