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

- Correctly freeze and transfer decoded WPF frame objects across threads; don't assume codecs are all thread safe.
- Cancel outdated requests and use a monotonically increasing selection generation.
- 1:1 maps one *source image pixel* to one *physical display pixel*. WPF uses device-independent pixels; account for each monitor's DPI.
- Handle EXIF orientation, alpha, ICC metadata without accidentally double-transforming in future stages.
- 8K BGRA 7680×4320 uses about 126.6 MiB per fully decoded frame; account for this before prefetch.
- Close source streams promptly and gracefully recover from decoder errors or removed files.
- Benchmark WPF GPU capabilities before arguing for Direct2D; WPF is already hardware accelerated in many scenarios.
- WPF on Server or RDP may differ from local GPU operation: test rather than assume.
