## MuteMyMike v1.0.0

First public release of **MuteMyMike** — Chrome-focused push-to-talk for work calls.

### What's included

**Windows x64** (`MuteMyMike-win-x64.zip`)
- Tray app with hold-to-talk on the system microphone
- Status pill (Mic off / Mic on)
- Settings: hotkey, Chrome/Edge gate, launch at startup
- Requires [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

**macOS Apple Silicon** (`MuteMyMike-macos-arm64.zip` / `.dmg`)
- Menu-bar `.app` — drag to Applications
- Grant **Accessibility** so PTT works while Chrome is focused
- Unsigned ad-hoc build (Gatekeeper: right-click → Open, or `xattr -cr`); Developer ID notarization planned

### Getting started

**Windows:** unzip → run `MuteMyMike.exe` → hold **Right Ctrl**

**macOS:** unzip or open DMG → drag to Applications → open once → enable Accessibility → hold **Right Control**

### Notes

- Mutes the **default input device** (all apps on that mic), not Chrome alone
- Optional browser gate checks process existence, not “in a Meet call”
- Config/logs: `%AppData%\MuteMyMike\` (Windows) or `~/Library/Application Support/MuteMyMike/` (Mac)

### Docs

- [Architecture](https://github.com/witmondcal-maker/mutemymike/blob/main/docs/ARCHITECTURE.md)
- [Roadmap / next steps](https://github.com/witmondcal-maker/mutemymike/blob/main/docs/ROADMAP.md)
- [Changelog](https://github.com/witmondcal-maker/mutemymike/blob/main/CHANGELOG.md)

**Full changelog:** see `CHANGELOG.md` in the repo.
