# Contributing

Thanks for helping with MuteMyMike.

## Development

### Prerequisites
- .NET 8 SDK
- Windows 10/11 to build/run the WPF app
- macOS 13+ on Apple Silicon to build/run the Avalonia Mac app
- Omarchy 4.0.6 (Hyprland + Quickshell) to run the shell plugin
- `jq`, `luac`, and `qmllint` for the Omarchy checks

### Build

```powershell
dotnet build MuteMyMike.sln -c Release
```

Windows publish:

```powershell
dotnet publish MuteMyMike\MuteMyMike.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

macOS install-ready package (on a Mac):

```bash
./publish-mac.sh
# → publish/MuteMyMike.app
# → publish/dist/MuteMyMike-macos-arm64.zip
# → publish/dist/MuteMyMike-macos-arm64.dmg
```

Omarchy plugin (no build step; static checks only):

```bash
cd MuteMyMike.Omarchy
bash -n install.sh uninstall.sh lib/common.sh bin/mutemymike bin/ptt-watchdog
jq empty manifest.json
omarchy plugin validate .
/usr/lib/qt6/bin/qmllint -I /usr/lib/qt6/qml -I /usr/share/omarchy/shell Main.qml
```

Install locally from a graphical Omarchy session with `./install.sh`.
Uninstall with `./uninstall.sh` (add `--purge` to delete settings).

## Project layout

| Path | Platform |
|------|----------|
| `MuteMyMike/` | Windows WPF tray app |
| `MuteMyMike.Mac/` | macOS Avalonia menu-bar app |
| `MuteMyMike.Omarchy/` | Omarchy Quickshell plugin + CLI |
| `docs/` | Architecture and roadmap |

Windows, Mac, and Omarchy share product behavior but use native audio/hotkey
APIs — keep platform code separate unless you are extracting genuinely shared
models/docs. The Omarchy plugin must fail closed: never leave the default source
live because a QML object, IPC call, or key release was lost.

## Pull requests

1. Keep changes focused and small.
2. Prefer fail-closed microphone behavior (mute on uncertainty/exit).
3. Never do disk I/O or heavy work on keyboard hook / event-tap threads.
4. Update `CHANGELOG.md` under `[Unreleased]` or the next version section.
5. Test PTT with Chrome (or Edge) and confirm the status pill + tray/menu icon match hardware mute.
6. For Omarchy changes, run the static checks above, then `mutemymike doctor`
   after installing. Do not leave a test `PanelWindow` or plugin instance in a
   live session.

## Reporting issues

Include:
- OS + version (for Omarchy: `omarchy-version` and `hyprctl version`)
- MuteMyMike version
- Hotkey binding
- Whether the browser gate is enabled
- Relevant lines from the log file (`mutemymike.log`, or
  `journalctl --user -t omarchy-shell` on Omarchy)
