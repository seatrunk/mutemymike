# Contributing

Thanks for helping with MuteMyMike.

## Development

### Prerequisites
- .NET 8 SDK
- Windows 10/11 to build/run the WPF app
- macOS 13+ on Apple Silicon to build/run the Avalonia Mac app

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

## Project layout

| Path | Platform |
|------|----------|
| `MuteMyMike/` | Windows WPF tray app |
| `MuteMyMike.Mac/` | macOS Avalonia menu-bar app |
| `docs/` | Architecture and roadmap |

Windows and Mac share product behavior but use native audio/hotkey APIs — keep platform code separate unless you are extracting genuinely shared models/docs.

## Pull requests

1. Keep changes focused and small.
2. Prefer fail-closed microphone behavior (mute on uncertainty/exit).
3. Never do disk I/O or heavy work on keyboard hook / event-tap threads.
4. Update `CHANGELOG.md` under `[Unreleased]` or the next version section.
5. Test PTT with Chrome (or Edge) and confirm the status pill + tray/menu icon match hardware mute.

## Reporting issues

Include:
- OS + version
- MuteMyMike version
- Hotkey binding
- Whether Chrome gate is enabled
- Relevant lines from the log file (`mutemymike.log`)
