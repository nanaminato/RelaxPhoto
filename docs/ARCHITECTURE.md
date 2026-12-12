# Architecture and constraints

```text
Explorer / CLI / drag-drop
        -> WPF shell (window, commands, zoom, pan, navigation)
        -> image load coordinator (cancellation, bounded cache)
        -> WIC decoder -> WPF ImageSource (SDR baseline)
        -> Windows display compositor
```

Keep the initial implementation small. Add a narrower rendering interface only when implementing the optional alternate Direct2D path. Do not introduce a plugin system or unrelated libraries.

### Implementation details

- WIC decodes on a worker. An on-load cached PBGRA32 bitmap is frozen before crossing to the dispatcher. A single decode can run at once for each window.
- Every selection owns a cancellation token. Completion checks that token before presenting a frame or reporting an error. WIC calls already in progress run to completion.
- 1:1 maps one *source image pixel* to one *physical display pixel*. WPF uses device-independent pixels; account for each monitor's DPI.
- Handle EXIF orientation, alpha, ICC metadata without accidentally double-transforming in future stages.
- The current image and one neighbor share a 256 MiB retained decoded-pixel budget. Prefetch waits 180 ms and checks its remaining budget before materializing pixels. The compressed file limit is 256 MiB. The decoded limit is 40 MP and 16,384 pixels per side. WIC and WPF can allocate temporary and render buffers outside the retained pixel budget.
- V1 uses WIC's uncorrected SDR pixel values. V1.1 tracks embedded-to-monitor color management.
- Close source streams promptly and gracefully recover from decoder errors or removed files.
- Benchmark WPF GPU capabilities before arguing for Direct2D; WPF is already hardware accelerated in many scenarios.
- WPF on Server or RDP may differ from local GPU operation: test rather than assume.

See [viewer design](VIEWER-DESIGN.md) for the maximized and fullscreen layout, command surface, animation, background sampling and filmstrip behavior.
