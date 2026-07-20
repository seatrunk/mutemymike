# Architecture

MuteMyMike is a **local, offline** push-to-talk utility. It mutes the OS default microphone input endpoint and unmutes only while a configured key is held.

```text
Key down  -->  unmute capture endpoint  -->  Chrome / Meet hears you
Key up    -->  mute capture endpoint    -->  silence
Tray/menu + status pill reflect mute state
```

## Why two apps?

| Concern | Windows | macOS |
|---------|---------|-------|
| UI | WPF + WPF-UI + NotifyIcon | Avalonia tray / menu bar |
| Mic mute | WASAPI `IAudioEndpointVolume` (NAudio) | Core Audio `kAudioDevicePropertyMute` |
| Global PTT | `WH_KEYBOARD_LL` | `CGEventTap` (+ Accessibility) |
| Startup | Startup folder `.lnk` | LaunchAgent plist + `launchctl` |

There is no clean public API to mute only `chrome.exe` / Google Chrome capture. Device-level mute is intentional for Meet-in-browser.

## Shared product rules

1. **Start muted** (safe for meetings).
2. **Fail closed** — exit, crash, and device changes prefer muted.
3. **Never block the input callback** — log/UI work is marshaled to the UI thread.
4. **Single instance** — one mute controller at a time.
5. **Chrome gate** (optional) — unmute only if a Chromium browser process exists (not “in a call”).

## Components (both platforms)

- `AudioMuteService` — bind default input, set mute, rebind on device change
- `HotkeyService` — detect hold/release for the configured key
- `ChromeGateService` — cached process probe
- `ConfigService` — JSON in user AppData / Application Support
- `StartupService` — login autostart
- Tray/menu + `StatusOverlay` + Settings window

## Trust / privacy surface

- No network I/O, accounts, or telemetry
- Global keyboard monitoring (required for PTT while Chrome is focused)
- System microphone mute (affects all apps on that input device)
- Local config + log files only
