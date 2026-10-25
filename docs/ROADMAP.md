# Roadmap

Ideas for after **v1.0.0**. Order is a suggestion, not a commitment.

## Near term

- [ ] Signed Windows release (Authenticode) to reduce SmartScreen prompts
- [ ] Notarized / signed macOS `.app` for Gatekeeper (ZIP/DMG packaging already ships)
- [x] GitHub Actions: build Windows on `windows-latest`, macOS arm64 on `macos-14`
- [x] Native Omarchy 4.0.6 plugin (Quickshell + Hyprland binding + watchdog)
- [ ] In-app “Open log folder” / “Copy diagnostics” for support
- [ ] Toggle-mute mode alongside push-to-talk
- [ ] Record the PTT key from the Omarchy settings panel instead of `mutemymike bind`

## Product

- [ ] Per-device picker (non-default mic)
- [ ] Optional mute/unmute sounds
- [ ] Mic level meter on the status pill (privacy-conscious, local only)
- [ ] “Gate on foreground browser” mode (stricter than process-exists)
- [ ] Microsoft Store / winget package
- [ ] PipeWire source picker for Omarchy (non-default mic)
- [ ] Omarchy package/update flow for `omarchy plugin add`

## Harder / Phase 2

- [ ] True multi-app isolation via virtual audio cable (so Discord can stay open-mic while Chrome is gated)
- [ ] Optional Chrome extension bridge for Meet-only control
- [ ] Intel Mac (`osx-x64`) if there is demand
- [ ] Generic Wayland compositor support (would need compositor-specific bindings per desktop)

## Non-goals (for now)

- Cloud sync, accounts, analytics
- Injecting into Chrome or meeting sites
- Replacing Discord/Zoom’s own PTT when those apps already handle it well
