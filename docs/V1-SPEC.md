# V1 feature contract

## User experience

Launch on Windows 10/11 or Windows Server 2022/2025 with Desktop Experience; view a local image with modern, restrained single-image UI. Use our own assets, not Microsoft proprietary assets.

## Behavior

1. `RelaxPhoto.exe "C:\\Photos\\image.png"` loads directly. Empty launch shows Open/drag-drop empty state; invalid/unsupported image shows recoverable message.
2. Open dialog and drag/drop; support Unicode/spaces in file paths, rapidly changing files, no persistent file locks.
3. Use WIC initially: JPEG, PNG, BMP, GIF (first frame sufficient if documented), TIFF (first page sufficient if documented). WebP is optional where installed codec is supported; do not promise unconditional WebP.
4. Default fit-in-view without crop. Support physical pixel 1:1 at display scaling 100/150/200%, zoom centered at pointer, pan/drag and fullscreen.
5. Keyboard: Ctrl+O Open, F11 Fullscreen, Esc Exit, arrows Previous/Next, Ctrl+0 Fit, Ctrl+1 1:1, +/- Zoom. Toolbars should not obstruct photo.
6. Same-directory browsing with stable natural order and reasonable file filtering; optional explicit command-line list.
7. Decode off UI thread where feasible, freeze WPF frames for UI transfer, cancellation prevents old image replacing newer image, bounded cache/prefetch by number and decoded memory; untrusted images cannot trigger uncontrolled allocations.
8. Show file name, index, dimensions and zoom. Provide dark and light appearances, English and Simplified Chinese language files and DPI-change handling.
9. Entire V1 runs offline and without Microsoft Store or administrator privilege. Do not forcibly set default photo application.
10. Keep release package minimal and provide explicit framework-dependent and self-contained variants.

## Test checklist

- Valid: 4K 3840×2160 and 8K 7680×4320, PNG alpha, EXIF rotations, color tagged input, multi-frame formats documented.
- Invalid: corrupted/unsupported files, deleted path, long Unicode path, zero-byte file.
- UX: zoom center and 1:1, pan bounds, rapid next/previous, DPI change, fullscreen and language switching.
- Resource: no file locks after opening, bounded cache, repeat navigation does not leak handles or memory.
- Platforms: Windows 11, Windows Server Desktop Experience where hardware permits; distinguish CI build from real interactive verification.
