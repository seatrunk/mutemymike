# Changelog

All notable changes to MuteMyMike are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

#### Omarchy 4.0.6 (`MuteMyMike.Omarchy`)
- Native Quickshell shell plugin (no .NET or Python daemon) with `keepLoaded` panel
- Push-to-talk through Hyprland press/release bindings and `omarchy-shell` IPC
- WirePlumber `wpctl` as the single mute authority; fail-closed on external unmute,
  device changes, shell exit, and lost key release
- Short-lived watchdog child that mutes if the shell dies mid-press or a press
  exceeds `failSafeHoldSeconds`
- Browser gate for Chromium-family processes, corner status pill, settings panel
- `mutemymike` CLI: status, settings, mute, gate, overlay, corner, duration,
  bind/unbind, doctor, and version
- Installer/uninstaller with backups, Lua syntax validation, Hyprland bind
  verification, and plugin enable/disable

### Fixed

#### Omarchy 4.0.6 (`MuteMyMike.Omarchy`)
- Push-to-talk with a bare modifier (Left Alt, Right Ctrl, …) no longer leaves
  the microphone live after release. The press bind stays at modmask 0, while
  the release bind now carries the modifier's own mask (`ALT + Alt_L`); Hyprland
  does not match a mod-only release against a bind with modmask 0.

#### macOS (`MuteMyMike.Mac`)
- Fixed the default-input CoreAudio selector: 1.0.0 used `0x64696E53` (`'dinS'`)
  instead of `'dIn '` (`0x64496E20`), so no input device was ever bound and the
  microphone never muted. Selectors are now encoded from their four-character
  codes and verified when the audio service starts.
- Fixed Boolean marshalling for `AudioObjectHasProperty`,
  `AXIsProcessTrustedWithOptions`, and `CGEventTapEnable`, and marked the native
  callbacks `cdecl`.
- Accessibility grants are detected automatically (2-second retry); no app
  restart is needed after enabling MuteMyMike in System Settings.
- The “already running” dialog now stays visible until it is dismissed.
- Launch at login no longer starts a second copy when enabled, no longer quits
  the running app when disabled, and refreshes its path if the app is moved.
- The status pill is now placed correctly on Retina displays.

### Packaging

- CI uses the macOS 15 arm64 image, reuses NuGet packages on each platform
  and installs Linux validation tools only when missing.
- Build the ZIP and DMG in parallel from the signed app. Reserve space for
  disk image metadata and verify both archives in CI.
- macOS install-ready `.app` ZIP and DMG via `publish-mac.sh` (Apple Silicon)
- macOS bundle version now follows the project version (`Info.plist` was static)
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
