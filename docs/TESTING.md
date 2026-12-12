# Tests / benchmark protocol

The GitHub-hosted Windows Server 2022 and 2025 matrix runs the Release build and noninteractive tests. The Windows Server 2025 job publishes one framework-dependent win-x64 artifact. Interactive Desktop Experience and HDR monitor tests require a separate desktop session.

| Test | Cases |
| --- | --- |
| Operating systems | Windows 10/11, Server 2022/2025 Desktop Experience |
| Displays | 1080p and 4K at 100/150/200% DPI, multi-monitor |
| Files | JPEG, PNG, BMP, GIF, TIFF; EXIF, alpha, corrupt, Unicode, unsupported |
| Workloads | 3840x2160 and 7680x4320; rapid switching, heavy folders |
| UX | Ctrl+O, Ctrl+0/1, zoom at pointer, pan, arrows, F11, drag/drop |
| Correctness | physical 1:1 mapping, memory bounded, no persistent file locks |
| Metrics | cold/warm start, load latency, peak/idle RAM, decoded cache use, package size |
| Advanced | ICC references, HDR hardware, SDR tone mapping, device loss, RDP |

Report OS/CPU/GPU, DPI, codec and image source, runtime mode; measure under reproducible conditions. A successful build is not a substitute for interactive Windows/HDR hardware verification.

## Local V1 baseline

Windows 11 build 26200, Intel Core Ultra 7 265K, Intel Graphics, 96 DPI, WPF tier 2, .NET Desktop Runtime 10.0.8. Release built with SDK 10.0.300.

Run `dotnet run --project tests/RelaxPhoto.Tests -c Release --no-build -- --ui` in a desktop session. The harness generates patterned PNG fixtures and measures five worker decodes per size. The UI portion checks error recovery, rapid replacement of the selected file, fit bounds and physical 1:1 scale. Selection latency ends when the WPF image source updates, before scanout. Harness working sets include WPF, test fixtures and prior decode allocations.

| Fixture | File bytes | Median decode | Selection to WPF image source |
| --- | ---: | ---: | ---: |
| 3840 × 2160 PNG | 61,818 | 13.6 ms | 50.6 ms |
| 7680 × 4320 PNG | 227,303 | 46.8 ms | 68.3 ms |

Startup runs from process launch to discovery of a visible window handle. The historical measurements below covered both package types. The current `./scripts/benchmark-startup.ps1` measures the framework-dependent package. The first launch and three repeat launches are shown separately. OS file cache state is uncontrolled.

| win-x64 distribution | Uncompressed bytes | First launch | Repeat launches | Idle working set on repeat launches |
| --- | ---: | ---: | ---: | ---: |
| Framework-dependent | 217,577 | 731 ms | 286–302 ms | 137.09–137.38 MB |
| Self-contained | 146,026,280 | 3,608 ms | 302–330 ms | 137.01–137.15 MB |

Unverified on this host: Windows 10, Windows Server 2022/2025 Desktop Experience, RDP, multi-monitor and 150/200% DPI, optional WebP codec, HDR hardware.

## Direct2D render replay

On the same Windows 11 system, run the following from the repository root after the Release build:

```powershell
foreach ($size in 3840, 7680) {
    foreach ($renderer in 'wpf', 'direct2d') {
        dotnet run --project tests/RelaxPhoto.Tests -c Release --no-build -- --render-benchmark $renderer $size
    }
}
```

Each run uses a fresh process, a 1084 × 681 physical pixel viewport and the same synthetic pattern and timed pan/zoom sequence. A dispatcher timer targets a 16.67 ms interval. The observed timer cadence is shown below. The benchmark skips 30 callbacks and samples the next 120. Fixture creation and WIC decoding are outside this render replay. WPF uses 8-bit PBGRA and high-quality scaling. Direct2D tests the experimental FP16 path using the same pattern in linear scRGB and linear interpolation. WPF submit time is the time to set its transform. Direct2D submit time includes drawing and swap-chain submission. Frame callback spacing measures dispatcher response and does not measure scanout. Working set growth is sampled against each process's empty viewport and includes fixture and graphics allocations visible in process memory.

| Renderer / source | Setup and first draw | Callback p50 / p95 | Submit p95 | Process CPU over 120 callbacks | Working set growth |
| --- | ---: | ---: | ---: | ---: | ---: |
| WPF 4K | 3.9 ms | 30.75 / 31.68 ms | 0.062 ms | 359 ms | 208.4 MB |
| Direct2D 4K | 95.4 ms | 30.55 / 31.93 ms | 0.439 ms | 188 ms | 233.2 MB |
| WPF 8K | 3.5 ms | 30.66 / 31.44 ms | 0.056 ms | 250 ms | 722.5 MB |
| Direct2D 8K | 193.0 ms | 30.56 / 45.03 ms | 0.444 ms | 188 ms | 832.7 MB |

The V1.1 framework-dependent and self-contained publishes measured 249,349 and 146,058,052 bytes. Each grew by 31,756 bytes compared with the locally republished V1 commit (217,593 and 146,026,296 bytes). The native path uses Windows system DLLs. The resize smoke test covers swap-chain buffer recreation. GPU device loss and RDP performance require a separate desktop test environment.

## Custom UI and language files

The Windows 11 desktop smoke test covers English and Simplified Chinese, light and dark themes, error recovery, fullscreen chrome restoration and the existing 4K/8K 1:1 checks. The two external JSON files total 1,999 bytes in each release. The win-x64 publishes measured 260,988 bytes framework-dependent and 146,069,691 bytes self-contained before compression. The 145,808,703-byte difference is the bundled .NET and Windows Desktop runtime. For example, System.Private.CoreLib.dll is 16.0 MB, PresentationFramework.dll is 15.8 MB, and PresentationCore.dll is 8.3 MB.

## Viewer controls and capture time

The desktop smoke test also checks side navigation, zoom slider synchronization, temporary rotation, neighboring thumbnails, metadata display, and capture-time updates for JPEG, TIFF, and PNG fixtures. The JPEG test also checks that the file modification time is retained and no extra file remains after saving.

## Modern WPF shell

Run the desktop harness with --ui. It checks that the empty window hides photo commands, the slider collapses at 550 DIPs and returns at 1100, and both panel buttons show the selected color. Set RELAXPHOTO_CAPTURE_HOME=1 for a Chinese home screenshot in artifacts/new-empty.png. Manually check double-click zoom, Ctrl+I, Esc dismissal order, and caption buttons at each target DPI.

## Fullscreen controls

The desktop harness exercises the bottom and side activation zones, two-second idle dismissal, navigation, SDR viewport stability and windowed restoration. Manually verify hovering and dragging the slider, dragging a photo across an edge, and Esc/F11 on multiple displays. The experimental native HDR surface reserves space while controls are visible to avoid covering WPF buttons. Physical HDR output remains unverified.

## Maximized viewer and menus

Run the Release harness with --ui. It checks the centered filename and compact footer, image summary, viewport stability when side arrows appear, the 125% menu command, wheel zoom and snapping, slideshow wraparound, and a seven-item strip in a 550 DIP window. Check custom zoom input at 2%, 100% and 1600%, reduced motion, dark menu contrast, high DPI and HDR manually. Use a disposable clipboard and a test printer for copy/print checks. Check the Windows Open With chooser without changing default associations.

## Language and work area regression checks

The harness checks regional culture mapping and English fallback. The desktop suite uses a temporary preference directory to exercise all five languages, restart and reset, the language submenu, and the maximized footer screen coordinates before and after F11. With RELAXPHOTO_CAPTURE_HOME=1 it also writes artifacts/menu.png. Check taskbar placement and mixed-DPI movement manually on additional displays.

## Viewer dialogs

The --ui harness opens a PNG fixture with a long name, checks the default cancel focus, thumbnail and name, invokes Cancel through UI Automation, then compares the file bytes. It checks out-of-range and fractional zoom input and the single close action on About. RELAXPHOTO_CAPTURE_HOME=1 also captures artifacts/delete-dialog.png. The test does not recycle files or suppress Windows shell safeguards.
