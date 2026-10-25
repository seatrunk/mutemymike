# Architecture

MuteMyMike is a **local, offline** push-to-talk utility. It mutes the OS default microphone input endpoint and unmutes only while a configured key is held.

```text
Key down  -->  unmute capture endpoint  -->  Chrome / Meet hears you
Key up    -->  mute capture endpoint    -->  silence
Tray/menu/shell + status pill reflect mute state
```

## Why three implementations?

| Concern | Windows | macOS | Omarchy (Hyprland) |
|---------|---------|-------|---------------------|
| UI | WPF + WPF-UI + NotifyIcon | Avalonia tray / menu bar | Quickshell plugin in `omarchy-shell` |
| Mic mute | WASAPI `IAudioEndpointVolume` (NAudio) | Core Audio `kAudioDevicePropertyMute` | WirePlumber via `wpctl set-mute` |
| Global PTT | `WH_KEYBOARD_LL` | `CGEventTap` (+ Accessibility) | Hyprland `o.bind` -> shell IPC |
| Startup | Startup folder `.lnk` | LaunchAgent plist + `launchctl` | Plugin `keepLoaded` + Hyprland reload |
| Fail-safe | Mute on process exit | Mute on process exit | Mute on exit + release watchdog child |

There is no clean public API to mute only `chrome.exe` / Google Chrome capture. Device-level mute is intentional for Meet-in-browser.

Wayland also forbids application-level global keyboard hooks. On Omarchy the
push-to-talk key is a normal Hyprland binding; press and release are separate
bindings, so a very short tap can race. The plugin rejects a press that arrives
within 300 ms of the last release.

## Shared product rules

1. **Start muted** (safe for meetings).
2. **Fail closed** — exit, crash, and device changes prefer muted.
3. **Never block the input callback** — log/UI work is marshaled to the UI thread.
4. **Single instance** — one mute controller at a time.
5. **Browser gate** (optional) — unmute only if a Chromium-family browser process exists (not “in a call”).

## Components (all platforms)

- `AudioMuteService` — bind default input, set mute, rebind on device change
- `HotkeyService` — detect hold/release for the configured key
- `ChromeGateService` — cached process probe
- `ConfigService` — JSON in user AppData / Application Support / XDG config
- `StartupService` — login autostart
- Tray/menu/shell + `StatusOverlay` + Settings window

## macOS notes

- Input mute is Core Audio: resolve the default input with
  `kAudioHardwarePropertyDefaultInputDevice` (`'dIn '`), then set
  `kAudioDevicePropertyMute` on the input scope. Both selectors are
  four-character codes encoded from their `AudioHardware.h` literals in
  `CoreAudioNative`; a startup check rejects a mistyped value instead of
  silently failing to bind.
- A property listener on the system object rebinds and re-mutes when the
  default input changes.
- Push-to-talk needs Accessibility. If the grant lands after launch, a
  2-second retry arms the event tap without restarting the app.

## Omarchy data flow

```text
Hyprland press bind   --> omarchy-shell -q shell call mutemymike pttDown
                             |
                             v
Quickshell IpcHandler --> wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 0

Hyprland release bind --> omarchy-shell -q shell call mutemymike pttUp
                             |
                             v
                       wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1
```

- **Audio authority** is WirePlumber (`wpctl`). Quickshell's `PwNode` only
  describes the default source for the UI; it is not used to write mute state.
- **Device changes**: switching the default source always re-mutes.
- **Drift detection**: a 1-second `wpctl get-volume` probe re-mutes if the
  source is live while idle. A probe that lands during a press is ignored for a
  700 ms guard window so a stale reading cannot cancel a new press.
- **Release watchdog**: `bin/ptt-watchdog` is a short-lived child started on
  every press. It mutes and exits if the shell dies or the press exceeds
  `failSafeHoldSeconds`.
- **Bare modifiers**: Hyprland fires a modifier's press bind at modmask 0 but
  only matches its release bind when the modifier's own mask is present, so
  the release line is generated as `ALT + Alt_L` (or the equivalent). This is
  what guarantees `pttUp` runs when Left Alt or Right Ctrl is released.
- **UI**: a small corner-anchored `PanelWindow` for the pill and a full-screen
  `PanelWindow` with exclusive keyboard focus for settings. Both are
  layer-shell surfaces; the pill's input region is empty (click-through).

The installer owns three integration points: the marked block in
`~/.config/hypr/bindings.lua`, the plugin entry in `~/.config/omarchy/shell.json`,
and the plugin directory itself. See [MuteMyMike.Omarchy/README.md](../MuteMyMike.Omarchy/README.md).

## Trust / privacy surface

- No network I/O, accounts, or telemetry
- Global keyboard monitoring (Windows/macOS) or two Hyprland bindings (Omarchy), required for PTT while the browser is focused
- System microphone mute (affects all apps on that input device)
- Local config + log files only
