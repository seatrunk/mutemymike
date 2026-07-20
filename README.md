# MuteMyMike

**Chrome-focused push-to-talk** for Windows and macOS (Apple Silicon).

Hold a key to unmute your microphone. Release to mute again. Built for work calls in the browser (Google Meet, etc.).

[![Version](https://img.shields.io/badge/version-1.0.0-teal)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows-x64-0078D4)](docs/ARCHITECTURE.md)
[![macOS](https://img.shields.io/badge/macOS-arm64-black)](docs/ARCHITECTURE.md)

---

## Download (v1.0.0)

See **[Releases](https://github.com/witmondcal-maker/mutemymike/releases/tag/v1.0.0)** for binaries.

| Platform | Artifact | Notes |
|----------|----------|--------|
| Windows 10/11 x64 | `MuteMyMike-win-x64.zip` | Needs [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| macOS Apple Silicon | Build from source (`publish-mac.sh`) | Accessibility permission required; notarized binary planned |

---

## Features

- **Push-to-talk** — hold to talk, release to mute (starts muted)
- **System mic gate** — works with Chrome Meet and any app using the default input
- **Optional browser gate** — ignore PTT unless Chrome / Edge / Chromium is running
- **Status pill** — Mic off / Mic on, always on top
- **Tray / menu bar** — quiet, always available
- **Remappable hotkey** — default Right Ctrl (Windows) / Right Control (Mac)
- **Fail-closed** — prefers muted on exit, errors, and device changes

> Windows cannot mute “Chrome only” at the OS level. MuteMyMike mutes the **default recording device**, which is the reliable way to silence browser calls.

---

## Quick start

### Windows

1. Install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) if needed.
2. Download `MuteMyMike-win-x64.zip` from the latest release, unzip, run `MuteMyMike.exe`.
3. Find the tray icon. Hold **Right Ctrl** to talk.
4. Right-click tray → Settings to change the key, Chrome gate, or startup.

Config / logs: `%AppData%\MuteMyMike\`

### macOS (Apple Silicon)

```bash
git clone https://github.com/witmondcal-maker/mutemymike.git
cd mutemymike
chmod +x publish-mac.sh
./publish-mac.sh
open publish/MuteMyMike.app
```

Then: **System Settings → Privacy & Security → Accessibility → enable MuteMyMike**.

Config / logs: `~/Library/Application Support/MuteMyMike/`

---

## Build from source

```bash
dotnet build MuteMyMike.sln -c Release
```

| Target | Command |
|--------|---------|
| Windows publish | `dotnet publish MuteMyMike/MuteMyMike.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish` |
| macOS publish | `./publish-mac.sh` (on a Mac) |

Details: [CONTRIBUTING.md](CONTRIBUTING.md)

---

## Smoke test

1. Open Chrome Meet or [webcamtests.com](https://webcamtests.com/).
2. Confirm the mic is silent while the pill shows **Mic off**.
3. Hold PTT — you should go live; pill shows **Mic on**.
4. Release — muted again.
5. With the browser gate on, quit Chrome — PTT should stay muted.

---

## Documentation

| Doc | Description |
|-----|-------------|
| [Architecture](docs/ARCHITECTURE.md) | How mute + hotkeys work on each OS |
| [Roadmap](docs/ROADMAP.md) | Next possible steps after v1.0 |
| [Changelog](CHANGELOG.md) | Release history |
| [Contributing](CONTRIBUTING.md) | Dev setup and PR expectations |

---

## Security & privacy

- Fully offline — no network, accounts, or telemetry
- Uses a global keyboard hook (Windows) / event tap (macOS) only for the PTT key
- Writes only local config + log files under your user profile
- Prefer **fail-closed** mute behavior

---

## License

[MIT](LICENSE)
