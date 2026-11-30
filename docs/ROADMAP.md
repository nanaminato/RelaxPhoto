# Implementation roadmap

## Stage 0 — repository bootstrap

- [x] Minimal .NET 10 WPF skeleton and solution
- [x] Agent instructions, requirements and advanced imaging plan
- [x] Windows CI and publish script
- [x] Windows CI executed with both win-x64 artifacts

## Stage 1 — V1 image viewer (P0)

- [x] Open local files by command-line, Open dialog, drag/drop
- [x] JPEG, PNG, BMP, GIF, TIFF via WIC; detect WebP codec instead of assuming
- [x] First-image display, EXIF orientation, invalid/corrupt/large-file handling
- [x] Fit-window, true physical 1:1, cursor-anchored wheel zoom, drag pan, rotate and fullscreen
- [x] Keyboard commands, same-directory next/previous images, predictable ordering
- [x] Asynchronous loading, cancellation and stale-result prevention; bounded neighbor cache
- [x] Display basic filename, dimensions, zoom, and dark/light theme
- [x] High DPI and multi-monitor handling, no prolonged source file locks
- [x] Optional OS-respecting file association guidance, not forced registration
- [ ] Windows Server 2022/2025 Desktop Experience interactive verification
- [x] Publish framework-dependent and self-contained win-x64 builds; measure sizes/startup/memory
- [x] Automated Windows test harness and CI workflow integration

**V1 gate:** core flows work, 4K/8K tested, responsive and correct SDR rendering, CI passes and artifacts produced; any unavailable server/manual tests clearly marked.

## Stage 2 — V1.1 (start immediately after V1 gate)

- [x] ICC: source profile extraction; monitor-aware output; color conversion & reference tests
- [x] HDR implementation: floating-point JPEG XR, opt-in DXGI scRGB output, and WPF SDR fallback
- [ ] HDR: HDR source/decode and real extended-range display output; SDR tone mapping and hardware tests
- [ ] Direct2D: prototype accelerated viewer only where profiling proves improvements; WPF fallback
- [ ] Validate multi-monitor, mixed SDR/HDR, DPI changes, GPU/device loss and Windows Server/RDP scenarios
- [ ] Include before/after performance and image-correctness comparisons for each PR

**V1.1 gate:** measured correctness and graceful fallback. Do not equate HDR tone mapping with true HDR display, nor claim Direct2D performance without measurements.

## Outside initial scope

No gallery, cloud storage, account, AI features, installer dependency, or complex photo editor.
