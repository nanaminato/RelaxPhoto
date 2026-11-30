# Tests / benchmark protocol

Windows GitHub Actions performs Release build, test and two win-x64 publishes. Actual Windows Server/Desktop and HDR monitor tests are manual and must be marked unverified until run.

| Test | Cases |
| --- | --- |
| Operating systems | Windows 10/11, Server 2022/2025 Desktop Experience |
| Displays | 1080p and 4K at 100/150/200% DPI, multi-monitor |
| Files | JPEG, PNG, BMP, GIF, TIFF; EXIF, alpha, corrupt, Unicode, unsupported |
| Workloads | 3840x2160 and 7680x4320; rapid switching, heavy folders |
| UX | Ctrl+O, Ctrl+C, Ctrl+0/1, zoom at pointer, pan, arrows, F11, drag/drop |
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

Run `./scripts/benchmark-startup.ps1` after both publishes. Startup runs from process launch to discovery of a visible window handle. The first launch and three repeat launches are shown separately. OS file cache state is uncontrolled.

| win-x64 distribution | Uncompressed bytes | First launch | Repeat launches | Idle working set on repeat launches |
| --- | ---: | ---: | ---: | ---: |
| Framework-dependent | 217,577 | 731 ms | 286–302 ms | 137.09–137.38 MB |
| Self-contained | 146,026,280 | 3,608 ms | 302–330 ms | 137.01–137.15 MB |

Unverified on this host: Windows 10, Windows Server 2022/2025 Desktop Experience, RDP, multi-monitor and 150/200% DPI, optional WebP codec, manual clipboard and fullscreen flows, and HDR hardware.
