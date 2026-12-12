#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not ('RelaxPhotoWizardTest' -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class RelaxPhotoWizardTest {
    [DllImport("user32")] public static extern IntPtr GetDlgItem(IntPtr window, int id);
    [DllImport("user32")] public static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr w, IntPtr l);
}
"@
}

$process = Start-Process -FilePath (Resolve-Path -LiteralPath $Setup).Path -ArgumentList '--preview','--language','zh-CN' -PassThru
try {
    for ($i = 0; $i -lt 100; $i++) {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
        if ($process.HasExited) { throw "Preview exited with $($process.ExitCode)" }
        $window = $process.MainWindowHandle
        if ($window -ne 0) { break }
    }
    if ($window -eq 0) { throw 'No preview window' }
    $combo = [RelaxPhotoWizardTest]::GetDlgItem($window, 205)
    if ($combo -eq 0 -or [RelaxPhotoWizardTest]::SendMessageW($window, 0x007F, 0, 0) -eq 0) {
        throw 'Missing installer caption icon or language field'
    }
    $before = $process.MainWindowTitle
    [void][RelaxPhotoWizardTest]::SendMessageW($window, 0x0028, $combo, 1) # WM_NEXTDLGCTL
    [void][RelaxPhotoWizardTest]::SendMessageW($combo, 0x0100, 0x28, 0) # VK_DOWN
    Start-Sleep -Milliseconds 300
    $process.Refresh()
    if ($process.HasExited -or !$process.MainWindowTitle -or $before -eq $process.MainWindowTitle) {
        throw 'Preview did not switch languages'
    }
    Write-Host "$before -> $($process.MainWindowTitle)"
} finally {
    if (!$process.HasExited) {
        [void]$process.CloseMainWindow()
        if (!$process.WaitForExit(5000)) { throw 'Preview did not close' }
    }
}
