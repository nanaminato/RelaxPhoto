# V1.1: ICC, HDR, Direct2D — active post-V1 work

These stages start **immediately after V1 acceptance**. Separate PRs preserve reviewability. Every stage needs a working SDR fallback and reference comparisons.

## 1 — ICC color management (color accuracy)

- Read embedded ICC/EXIF profiles; define explicit assumed profile for untagged images (e.g. sRGB).
- Obtain target monitor's current display ICC profile and handle window movement among monitors.
- Use Windows WIC / native color-management API to convert source space to target output; preserve alpha and correct orientation.
- Document pipeline to avoid accidental double-conversion by WPF, display driver or compositor.
- Test sRGB, Display P3, Adobe RGB, untagged and malformed profiles against a trusted color-managed reference; include multi-monitor profile change checks.
- Unsupported profile -> documented safe fallback, never crash or claim correct color without verifying.

### Implemented SDR color path

WIC reads the frame's embedded color context. Untagged RGB is assumed sRGB. For legacy SDR monitors the viewer obtains the output profile from the active monitor's device context. The window refreshes this profile after movement, activation and display settings messages, invalidates previously converted neighbors, and reloads the current image while retaining its view. WIC converts straight-alpha pixels before EXIF orientation and PBGRA32 materialization. The cached output carries display pixel values. Clipboard copy targets sRGB.

When the display profile is unavailable or unusable, WIC targets sRGB. When the embedded profile cannot be used, the viewer falls back to assumed sRGB. Advanced Color can apply its own compositor transform, and [Windows documents the profile behavior for ICC-aware applications](https://learn.microsoft.com/en-us/windows/win32/wcs/advanced-color-icc-profiles). Physical multi-monitor profile transitions and Advanced Color behavior remain unverified.

The automated test compares Display P3, Adobe RGB, sRGB, untagged, malformed and missing-profile inputs with Little CMS 2.19 reference values. It also tests a P3 destination and exact alpha. The [Compact ICC Profiles](https://github.com/saucecontrol/Compact-ICC-Profiles) fixtures are CC0 and ship only with tests. In the Windows 11 harness, median untagged 4K/8K PNG decode was 13.0/45.1 ms with ICC, against 13.5/49.2 ms on the V1 parent. These separate five-sample runs characterize the untagged fast path and timing variability.

## 2 — HDR end-to-end

HDR involves **source encoding + high precision processing + actual HDR presentation**. HDR-to-SDR tone mapping is a separate capability, not proof of HDR output.

- Choose and enumerate actual HDR input codecs/formats per installed system capability (HEIF/AVIF/JPEG XL availability varies). Do not assume OS always contains optional codecs.
- Query per-monitor Advanced Color state and HDR output capability.
- Avoid early 8-bit sRGB clipping. Establish extended-range transfer, working space and correct DXGI color spaces.
- Validate real HDR presentation through DXGI/swap-chain/Windows advanced-color interoperability. A normal WPF Image in an SDR window is not by itself true HDR.
- On SDR monitors / unavailable HDR path, tone map safely with a reference pattern; test multi-monitor transitions and HDR state toggling.
- Hardware HDR output must be actually tested and documented; do not claim it based on screenshots.

### Implemented experimental HDR path

WIC JPEG XR is the first HDR input, restricted to floating-point scRGB frames. Integer JPEG XR uses the ordinary WIC path. No HEIF, AVIF or JPEG XL HDR support is claimed. The viewer preserves extended-range linear values in premultiplied FP16. Explicit `--hdr` enables a native child surface in the WPF viewport, an R16G16B16A16_FLOAT flip-model swap chain tagged RGB_FULL_G10_NONE_P709 (scRGB), and a Direct2D device context for scaling and placement. The [Windows Advanced Color presentation guide](https://learn.microsoft.com/en-us/windows/win32/direct3darticles/high-dynamic-range) defines scRGB reference white as 80 nits. The viewer checks the swap chain's containing output and requires DXGI to report an active HDR10 output before displaying a photo through this surface.

When HDR is disabled or the native surface or device fails, the WPF preview stays available. Its channel-preserving shoulder compresses highlights into SDR, with the existing monitor ICC output conversion. Copy uses the SDR preview. Monitor and display changes rebind the native path. HDR surfaces are loaded on demand rather than prefetched and carry an extra 8 bytes per source pixel before upload. The regular 40 MP input cap still applies.

The automated test writes and reopens a floating-point JPEG XR ramp and checks that values near 2 and 8 survive FP16 conversion and remain distinct after SDR mapping. The local Windows 11 desktop smoke test submitted a frame to the actual FP16 swap chain and checked automatic SDR fallback. DXGI reported HDR disabled on that output. Physical HDR scanout, mixed HDR/SDR monitor moves, device loss and RDP remain unverified.

## 3 — Direct2D rendering acceleration

Direct2D is **optional based on measurement**, but investigation/implementation is part of immediate V1.1 effort.

- Measure decode vs render latency, pan/zoom responsiveness, package/memory overhead, device-loss and RDP performance on 4K/8K inputs.
- Prototype a narrow alternative image presentation renderer with D3D11/DXGI surface integration; plan WPF interop (such as D3DImage) and its cost before committing.
- Correct 1:1, interpolation, profiles and HDR output must be preserved; provide feature flag and automatic fallback.
- Only enable by default if benchmark proves meaningful improvement without accuracy regression. If not, document why retaining WPF is preferable.

### Measured decision

The opt-in HDR path doubles as the Direct2D prototype. The [4K/8K render replay](TESTING.md#direct2d-render-replay) showed lower process CPU use for Direct2D, with higher setup time and working set in both cases. It had similar 4K callback cadence and slower 8K p95 callback cadence. Keep WPF for SDR. Use the Direct2D viewport for experimental HDR presentation where it enables FP16 output. The review does not establish Direct2D speed or color parity on other GPU, RDP or Server configurations.

### PR approach

Separate PRs: ICC first, HDR second, Direct2D investigation and conditional implementation third. Adjust dependencies explicitly when needed. Each PR documents verified hardware, measurement methods and open limitations.
