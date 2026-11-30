# Implementation roadmap

## Stage 0 — repository bootstrap

- [x] Minimal .NET 10 WPF skeleton and solution
- [x] Agent instructions, requirements and advanced imaging plan
- [x] Windows CI and publish script
- [ ] Windows CI actually executed (not yet verified)

## Stage 1 — V1 image viewer (P0)

- [ ] Open local files by command-line, Open dialog, drag/drop
- [ ] JPEG, PNG, BMP, GIF, TIFF via WIC; detect WebP codec instead of assuming
- [ ] First-image display, EXIF orientation, invalid/corrupt/large-file handling
- [ ] Fit-window, true physical 1:1, cursor-anchored wheel zoom, drag pan, rotate and fullscreen
- [ ] Keyboard commands, same-directory next/previous images, predictable ordering
- [ ] Asynchronous loading, cancellation and stale-result prevention; bounded neighbor cache
- [ ] Display basic filename, dimensions, zoom, and dark/light theme
- [ ] High DPI and multi-monitor handling, no prolonged source file locks
- [ ] Optional OS-respecting file association guidance, not forced registration
- [ ] Automated tests, Windows CI, Server Desktop Experience verification
- [ ] Publish framework-dependent and self-contained win-x64 builds; measure sizes/startup/memory

**V1 gate:** core flows work, 4K/8K tested, responsive and correct SDR rendering, CI passes and artifacts produced; any unavailable server/manual tests clearly marked.

## Stage 2 — V1.1 (start immediately after V1 gate)

- [ ] ICC: source profile extraction; monitor-aware output; color conversion & reference tests
- [ ] HDR: HDR source/decode and real extended-range display output; SDR tone mapping and hardware tests
- [ ] Direct2D: prototype accelerated viewer only where profiling proves improvements; WPF fallback
- [ ] Validate multi-monitor, mixed SDR/HDR, DPI changes, GPU/device loss and Windows Server/RDP scenarios
- [ ] Include before/after performance and image-correctness comparisons for each PR

**V1.1 gate:** measured correctness and graceful fallback. Do not equate HDR tone mapping with true HDR display, nor claim Direct2D performance without measurements.

## Outside initial scope

No gallery, cloud storage, account, AI features, installer dependency, or complex photo editor.
