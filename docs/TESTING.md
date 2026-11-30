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
