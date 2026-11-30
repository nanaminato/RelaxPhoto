# V1.1: ICC, HDR, Direct2D — active post-V1 work

These stages start **immediately after V1 acceptance**. Separate PRs preserve reviewability. Every stage needs a working SDR fallback and reference comparisons.

## 1 — ICC color management (color accuracy)

- Read embedded ICC/EXIF profiles; define explicit assumed profile for untagged images (e.g. sRGB).
- Obtain target monitor's current display ICC profile and handle window movement among monitors.
- Use Windows WIC / native color-management API to convert source space to target output; preserve alpha and correct orientation.
- Document pipeline to avoid accidental double-conversion by WPF, display driver or compositor.
- Test sRGB, Display P3, Adobe RGB, untagged and malformed profiles against a trusted color-managed reference; include multi-monitor profile change checks.
- Unsupported profile -> documented safe fallback, never crash or claim correct color without verifying.

## 2 — HDR end-to-end

HDR involves **source encoding + high precision processing + actual HDR presentation**. HDR-to-SDR tone mapping is a separate capability, not proof of HDR output.

- Choose and enumerate actual HDR input codecs/formats per installed system capability (HEIF/AVIF/JPEG XL availability varies). Do not assume OS always contains optional codecs.
- Query per-monitor Advanced Color state and HDR output capability.
- Avoid early 8-bit sRGB clipping. Establish extended-range transfer, working space and correct DXGI color spaces.
- Validate real HDR presentation through DXGI/swap-chain/Windows advanced-color interoperability. A normal WPF Image in an SDR window is not by itself true HDR.
- On SDR monitors / unavailable HDR path, tone map safely with a reference pattern; test multi-monitor transitions and HDR state toggling.
- Hardware HDR output must be actually tested and documented; do not claim it based on screenshots.

## 3 — Direct2D rendering acceleration

Direct2D is **optional based on measurement**, but investigation/implementation is part of immediate V1.1 effort.

- Measure decode vs render latency, pan/zoom responsiveness, package/memory overhead, device-loss and RDP performance on 4K/8K inputs.
- Prototype a narrow alternative image presentation renderer with D3D11/DXGI surface integration; plan WPF interop (such as D3DImage) and its cost before committing.
- Correct 1:1, interpolation, profiles and HDR output must be preserved; provide feature flag and automatic fallback.
- Only enable by default if benchmark proves meaningful improvement without accuracy regression. If not, document why retaining WPF is preferable.

### PR approach

Separate PRs: ICC first, HDR second, Direct2D investigation and conditional implementation third. Adjust dependencies explicitly when needed. Each PR documents verified hardware, measurement methods and open limitations.
