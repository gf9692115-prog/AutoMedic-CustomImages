# Auto Medic — Custom Images (English Edition)

A lightweight Windows desktop utility that scans the screen for one or more target icons/buttons in order and automatically clicks them when matched.

- **Online Visual User Guide**: https://gf9692115-prog.github.io/AutoMedic-CustomImages/
- **Direct Download (Windows `.exe`)**: https://github.com/gf9692115-prog/AutoMedic-CustomImages/raw/main/AutoMedic_CustomImages.exe

## Features

- **Multi-Image Rotation Scanning**: Add up to 64 custom target images and cycle through them in list order.
- **Built-in Screen Snip**: Capture any icon or button directly from your screen (`Screen Snip...`) without external tools.
- **Configurable Match Threshold**: Choose between `50%`, `60%`, `70%`, and `80%` match sensitivity.
- **Safety Controls**: Press **F8** at any time or move the mouse cursor to the **top-left corner** of the primary screen to stop immediately.
- **Persistent Configuration**: Saved target images are stored in `%LOCALAPPDATA%\LastZAutoMedic\images-v1.xml` and loaded automatically on next launch.
- **Zero External Dependencies**: Built on .NET Framework 4.0+ (included with Windows 10/11).

## Quick Start

1. Read the [Visual User Guide](https://gf9692115-prog.github.io/AutoMedic-CustomImages/) (or open [`index.html`](./index.html)).
2. Download [`AutoMedic_CustomImages.exe`](./AutoMedic_CustomImages.exe) and run it (recommended on the **base screen**).
3. Click **Manage Images** to add images from files (`Add Images...`), capture a screen region (`Screen Snip...`), reorder, or reset to the default icon, then click **Save & Use**.
4. Select your preferred **Match** threshold (default `50%`) and click **Start**.
5. Switch to your target window during the 3-second countdown. Press **F8** or move the mouse to the top-left corner to stop.

## Build from Source

Requires Windows with .NET Framework 4.x (`csc.exe` is built into Windows).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles `Program.cs` with `app.ico`, `app.manifest`, and `01_HandshakeIcon.png` into `AutoMedic_CustomImages.exe`.

## Files

| File | Description |
| --- | --- |
| `AutoMedic_CustomImages.exe` | Pre-built standalone Windows executable (English UI) |
| `index.html` | Standalone visual HTML User Guide (hosted on GitHub Pages) |
| `Program.cs` | Complete C# WinForms source code |
| `build.ps1` | PowerShell build script using .NET Framework `csc.exe` |
| `app.ico` | Application icon |
| `app.manifest` | Per-Monitor V2 DPI awareness manifest |
| `01_HandshakeIcon.png` | Default embedded target icon |
