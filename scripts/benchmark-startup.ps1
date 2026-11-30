param(
    [ValidateRange(1, 10)]
    [int]$Runs = 4
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
foreach ($mode in @('framework-dependent', 'self-contained')) {
    $directory = Join-Path $root "artifacts/publish/win-x64/$mode"
    $exe = Join-Path $directory 'RelaxPhoto.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw "Publish $mode before benchmarking."
    }
    $bytes = (Get-ChildItem -LiteralPath $directory -Recurse -File | Measure-Object Length -Sum).Sum
    Write-Output "$mode package: $bytes bytes"
    for ($run = 1; $run -le $Runs; $run++) {
        $start = [Diagnostics.Stopwatch]::StartNew()
        $viewer = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
        try {
            do {
                Start-Sleep -Milliseconds 5
                $viewer.Refresh()
                if ($viewer.HasExited -or $start.Elapsed.TotalSeconds -gt 10) {
                    throw "Viewer exited or did not create a window within ten seconds."
                }
            } until ($viewer.MainWindowHandle -ne [IntPtr]::Zero)
            $start.Stop()
            Start-Sleep -Seconds 1
            $viewer.Refresh()
            Write-Output ("Run {0}: visible HWND {1:F1} ms, working set after 1 s {2} bytes, sampled peak {3} bytes" -f
                $run, $start.Elapsed.TotalMilliseconds, $viewer.WorkingSet64, $viewer.PeakWorkingSet64)
        }
        finally {
            if (!$viewer.HasExited) {
                if (!$viewer.CloseMainWindow() -or !$viewer.WaitForExit(2000)) {
                    $viewer.Kill()
                    $viewer.WaitForExit()
                }
            }
            $viewer.Dispose()
        }
    }
}