# MuteMyMike

**Chrome-focused push-to-talk** for Windows, macOS (Apple Silicon), and Omarchy/Hyprland.

Hold a key to unmute your microphone. Release to mute again. Built for work calls in the browser (Google Meet, etc.).

[![Version](https://img.shields.io/badge/version-1.0.0-teal)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows-x64-0078D4)](docs/ARCHITECTURE.md)
[![macOS](https://img.shields.io/badge/macOS-arm64-black)](docs/ARCHITECTURE.md)
[![Omarchy](https://img.shields.io/badge/Omarchy-4.0.6-teal)](MuteMyMike.Omarchy/README.md)

---

## Download / install (v1.0.0)

See **[Releases](https://github.com/witmondcal-maker/mutemymike/releases/tag/v1.0.0)** for Windows and macOS binaries. The Omarchy plugin installs from source.

| Platform | Artifact | Notes |
|----------|----------|--------|
| Windows 10/11 x64 | `MuteMyMike-win-x64.zip` | Needs [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) |
| macOS 13+ Apple Silicon | `MuteMyMike-macos-arm64.zip` (or `.dmg`) | Drag to Applications; Accessibility permission required |
| Omarchy 4.0.6 (Hyprland) | Source: [`MuteMyMike.Omarchy/`](MuteMyMike.Omarchy/) | Native Quickshell plugin; run `install.sh` |

---

## Features

- **Push-to-talk** — hold to talk, release to mute (starts muted)
- **System mic gate** — works with Chrome Meet and any app using the default input
- **Optional browser gate** — ignore PTT unless Chrome / Edge / Chromium is running
- **Status pill** — Mic off / Mic on, always on top
- **Tray / menu bar / Omarchy shell** — quiet, always available
- **Remappable hotkey** — default Right Ctrl (Windows, Omarchy) / Right Control (Mac)
- **Fail-closed** — prefers muted on exit, errors, and device changes

> Operating systems cannot mute “Chrome only” at the device level. MuteMyMike mutes the **default recording device**, which is the reliable way to silence browser calls.

---

## Quick start

### Windows

1. Install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) if needed.
2. Download `MuteMyMike-win-x64.zip` from the latest release, unzip, run `MuteMyMike.exe`.
3. Find the tray icon. Hold **Right Ctrl** to talk.
4. Right-click tray → Settings to change the key, Chrome gate, or startup.

Config / logs: `%AppData%\MuteMyMike\`

### macOS (Apple Silicon)

1. Download `MuteMyMike-macos-arm64.zip` (or the `.dmg`) from the latest release.
2. Drag **MuteMyMike.app** into **Applications**.
3. Open it. If Gatekeeper blocks the unsigned build: right-click → **Open**, or run `xattr -cr /Applications/MuteMyMike.app`.
4. **System Settings → Privacy & Security → Accessibility → enable MuteMyMike**.
5. Hold **Right Control** to talk (change in Settings from the menu bar icon).

Config / logs: `~/Library/Application Support/MuteMyMike/`

If the mic never mutes or the key does nothing, open
`~/Library/Application Support/MuteMyMike/mutemymike.log`: it records the bound
input device and any CoreAudio status. After you grant Accessibility,
push-to-talk arms within a few seconds — no app restart needed.

> **Updating from v1.0.0?** The 1.0.0 macOS build never bound the microphone.
> Replace the app, then remove MuteMyMike from **Privacy & Security →
> Accessibility** and add it again: the unsigned build changes identity between
> releases, so the old grant does not carry over.

### Omarchy 4.0.6 (Hyprland + Quickshell)

1. Clone this repository and enter the Omarchy folder:

   ```bash
   cd MuteMyMike.Omarchy
   ```

2. Run the installer from your graphical session:

   ```bash
   ./install.sh
   ```

   Use `./install.sh --key "SUPER + SHIFT + M"` to pick a different key.

3. Hold **Right Ctrl** to talk; release to mute. The installer verifies the
   Hyprland binding and leaves the microphone muted.

4. Run `mutemymike settings` for the settings panel, or `mutemymike doctor` to
   diagnose the installation.

Config: `~/.config/mutemymike/config.json`

Full guide: [MuteMyMike.Omarchy/README.md](MuteMyMike.Omarchy/README.md)

---

## Build from source

```bash
dotnet build MuteMyMike.sln -c Release
```

| Target | Command |
|--------|---------|
| Windows publish | `dotnet publish MuteMyMike/MuteMyMike.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish` |
| macOS package | `./publish-mac.sh` (on a Mac) → `publish/dist/MuteMyMike-macos-arm64.zip` |
| Omarchy | `MuteMyMike.Omarchy/install.sh` (no build step) |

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
| [Omarchy guide](MuteMyMike.Omarchy/README.md) | Install, CLI, config, and troubleshooting |
| [Roadmap](docs/ROADMAP.md) | Next possible steps after v1.0 |
| [Changelog](CHANGELOG.md) | Release history |
| [Contributing](CONTRIBUTING.md) | Dev setup and PR expectations |

---

## Security & privacy

- Fully offline — no network, accounts, or telemetry
- Uses a global keyboard hook (Windows), event tap (macOS), or a Hyprland binding (Omarchy) only for the PTT key
- Writes only local config + log files under your user profile
- Prefer **fail-closed** mute behavior

---

## License

[MIT](LICENSE)
