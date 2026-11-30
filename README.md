# RelaxPhoto

Lightweight, Windows-only photo viewer built with C# / .NET 10 / WPF.

Open an image from Explorer, drop it on the window, or run `RelaxPhoto.exe "C:\Photos\image.png"`. Browse neighboring images with the arrow keys. Use Ctrl+0 to fit, Ctrl+1 for physical 1:1, the wheel to zoom, and drag to pan. See [testing and platform verification](docs/TESTING.md) for measured results.

Use the side arrows or the bottom-left filmstrip to browse the current folder, and drag the zoom slider for finer control. R rotates the view. The details panel includes file and photo metadata, copy path, and Explorer location. For JPEG, TIFF, and PNG, capture time edits use the Windows metadata handler and verify the decoded pixels and updated date before replacing the original file in place. The filesystem modification time is retained.

The toolbar trash icon or Delete key asks for confirmation before sending the current photo to the Windows Recycle Bin.

RelaxPhoto follows the Windows display language and default app color mode. It starts in Simplified Chinese for Chinese display languages and in English for other languages. It uses the light theme if Windows has no app color preference. The title-bar language and sun or moon buttons override the defaults for the current session. Both translations are stored as JSON in the distribution's `Languages` directory.

JPEG, PNG, BMP, GIF and TIFF use Windows WIC. GIF and TIFF display their first frame or page. WebP requires an installed WIC decoder. To associate a format, use Explorer's **Open with** or Windows **Default apps** and select the executable.

Floating-point JPEG XR uses an SDR tone-mapped preview by default. Run `RelaxPhoto.exe --hdr "C:\Photos\image.jxr"` to opt into the experimental scRGB output on a compatible monitor with HDR enabled.

The portable win-x64 build requires the x64 .NET 10 Desktop Runtime. Unzip the entire distribution before running. The app works offline without a Store installation. Windows Server 2022/2025 targets require Desktop Experience.

```powershell
dotnet build -c Release
dotnet run --project tests/RelaxPhoto.Tests -c Release --no-build
./scripts/publish-win-x64.ps1
```
