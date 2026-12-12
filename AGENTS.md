# Codex Instructions — RelaxPhoto

Read README.md and all documents in docs/ before writing code.

Goal: build a lightweight Windows-only image viewer similar in *experience* to Microsoft Photos, but independently implemented. Windows Server Desktop Experience is a first-class supported target.

## Non-negotiable constraints

- C# / .NET 10 / **WPF**, Windows-only.
- No Avalonia, Electron, WinUI 3, WebView2, SkiaSharp, or third-party UI libraries unless backed by evidence and explicitly approved.
- Use native WIC for initial decoding; don't assume system codecs support every format.
- No account, network, telemetry, background daemon, cloud sync, gallery database or general-purpose editing suite.
- Windows Server 2022/2025 Desktop Experience support; no Microsoft Store dependency or admin permission to view photos.
- Optimize for responsiveness, 4K/8K quality, correct 1:1 physical pixel mapping, minimal package size.
- No false claims: if you cannot test Windows Server or HDR hardware, document that clearly.
- Do not overwrite user images, force OS file associations, or silently enable invasive integration.
- Prefer simple classes over elaborate extensibility architecture; document measurable tradeoffs.

## Execute rather than plan-only

1. Implement **V1** in docs/V1-SPEC.md end-to-end with tests and Windows CI. This repository initially contains only a bootable WPF placeholder.
2. Verify V1 gate in docs/ROADMAP.md. Provide real benchmarks and real publishing results.
3. **Immediately after V1, begin V1.1**: ICC profile handling, true HDR pipeline and optional Direct2D acceleration. Treat these as active subsequent implementation stages, not distant wishlist items. Split into independent PRs or sequential, reviewable milestones. Respect dependencies and keep SDR fallback.
4. Update docs and tests with each milestone. Build/test before declaring completion; cite actual metrics not estimates.
5. When on a non-Windows host, don't claim WPF build or UI success; use Windows GitHub Actions and label hardware testing unverified.

Acceptance criteria and technical pitfalls are defined in docs/TESTING.md and docs/ADVANCED-IMAGING.md.

## 发布规则

除非用户明确要求自包含版本，本地、CI、正式发布均只打包依赖系统 x64 .NET 10 Desktop Runtime 的 win-x64 版本。使用 scripts/package-win-x64.ps1 生成 RelaxPack 安装包和便携 ZIP，详见 docs/PACKAGING.md。
