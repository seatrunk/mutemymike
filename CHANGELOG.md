# Changelog

All notable changes to MuteMyMike are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Packaging

- macOS install-ready `.app` ZIP and DMG via `publish-mac.sh` (Apple Silicon)
- GitHub Actions release workflow attaches Windows + macOS packages to version tags

## [1.0.0] — 2026-07-20

First public release.

### Added

#### Windows (`MuteMyMike`)
- System-tray push-to-talk for the default capture (microphone) endpoint
- Hold-to-talk via low-level keyboard hook (supports bare modifiers and chords)
- Status pill overlay (Mic off / Mic on), click-through, always on top
- Settings: remappable hotkey, Chrome/Edge gate, launch at startup, overlay corner
- Fail-closed mute on exit, crash paths, and default-device changes
- Config and logs under `%AppData%\MuteMyMike\`

#### macOS Apple Silicon (`MuteMyMike.Mac`)
- Menu-bar push-to-talk via Core Audio input mute
- Hold-to-talk via CGEvent tap (Accessibility permission required)
- Status pill, settings, Chrome gate, launch-at-login (LaunchAgent)
- Fail-closed mute, device-change rebind, verified mute state reporting
- Config and logs under `~/Library/Application Support/MuteMyMike/`

### Security / reliability
- Mute success only reported after hardware verification (especially on macOS)
- Keyboard hook / event-tap callbacks avoid disk I/O
- Shutdown drains pending PTT callbacks before fail-closed mute
- Process probes for the browser gate are cached and disposed

[1.0.0]: https://github.com/witmondcal-maker/mutemymike/releases/tag/v1.0.0
