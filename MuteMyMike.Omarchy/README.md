# MuteMyMike for Omarchy

Native push-to-talk microphone gate for **Omarchy 4.0.6** (Hyprland + Quickshell).
Hold a key to talk; release to mute. The default microphone starts muted and is
re-muted whenever the shell exits, the key release is lost, or the device changes.

This is a shell plugin, not a tray app. Omarchy runs one long-lived Quickshell
process (`omarchy-shell`), and MuteMyMike lives inside it.

---

## Requirements

| Requirement | Notes |
|-------------|-------|
| Omarchy 4.0.6 | Uses the 4.x Quickshell plugin/IPC API |
| Hyprland | Provides the global key binding; Wayland has no app-level keyboard hook |
| Quickshell 0.3.x | Bundled with Omarchy |
| PipeWire + WirePlumber | Mute is applied with `wpctl` |
| `jq`, `luac` | Used by the installer and keybinding editor |
| `omarchy` CLI | Plugin enable/validate commands |

The installer refuses to run outside a Hyprland session and validates every
prerequisite before changing files.

---

## Install

From this folder:

```bash
cd MuteMyMike.Omarchy
./install.sh
```

The default key is **Right Ctrl**. To choose another key during install:

```bash
./install.sh --key "SUPER + SHIFT + M"
./install.sh --key F9
```

Other options:

| Option | Effect |
|--------|--------|
| `--key "<combo>"` | Install this push-to-talk key instead of the configured one |
| `--no-binding` | Copy files but do not edit `~/.config/hypr/bindings.lua` |
| `--no-enable` | Copy files but leave the plugin disabled |
| `-h`, `--help` | Show help |

### What the installer changes

Everything is user-scoped:

```text
~/.config/omarchy/plugins/mutemymike/   plugin, watchdog, CLI sources
~/.local/bin/mutemymike                 symlink to the CLI
~/.config/mutemymike/config.json        settings
~/.config/hypr/bindings.lua             marked push-to-talk block
~/.config/omarchy/shell.json            plugin enabled entry
```

It backs up every file it edits (and the previous plugin directory, as a
tarball) under:

```text
~/.local/state/mutemymike/backups/
```

It then reloads Hyprland, verifies that both the press and release binds are
loaded, enables the plugin, waits for its IPC target, and mutes the microphone.

> Wayland does not allow an application to install a global keyboard hook.
> The key binding is therefore a normal Hyprland binding that calls
> `omarchy-shell -q shell call mutemymike pttDown/pttUp`.
>
> For a bare modifier (Left Alt, Right Ctrl, …) the press bind stays at
> modmask 0, while the release bind carries the modifier's own mask
> (`ALT + Alt_L`). Hyprland does not match a mod-only release against a bind
> with modmask 0, so without that mask the microphone would stay live.

---

## Use

1. The plugin starts muted. The status pill shows **Mic off** briefly at login.
2. Hold **Right Ctrl** (or your configured key) while you speak.
3. Release. MuteMyMike mutes the default input again.

Open the settings panel:

```bash
mutemymike settings
```

It shows live microphone state, the browser gate, the status pill toggle, the
pill corner/duration, and a button to edit the keybinding file.

### Browser gate

When enabled (default), push-to-talk stays muted unless a Chromium-family
browser is running. The gate checks **process existence**, not whether you are
in a meeting. Recognized process names include:

```text
chrome, chromium, google-chrome, brave, brave-browser, msedge,
microsoft-edge, vivaldi, opera, opera-gx
```

Quit the browser and the next press is ignored; the microphone stays muted.
Disable the gate with `mutemymike gate off`.

### Status pill

A small click-through surface anchored to the configured screen corner:

- **Mic off** after release or at startup
- **Mic on** while push-to-talk is held
- Warnings such as **No Chromium browser**, **Mic re-muted**, or **Fail-safe muted**

The pill follows the focused monitor. Hide it with `mutemymike overlay off`.

---

## CLI

```bash
mutemymike status [--json]   # state, gate, pill, hotkey, errors
mutemymike settings          # open the settings panel
mutemymike mute              # mute now and stop any push-to-talk
mutemymike ptt-down          # unmute (used by the Hyprland binding)
mutemymike ptt-up            # mute (used by the Hyprland binding)
mutemymike gate [on|off]     # show or set the browser gate
mutemymike overlay [on|off]  # show or set the status pill
mutemymike corner [CORNER]   # top-left, top-right, bottom-left, bottom-right
mutemymike duration [MS]     # 400-10000 ms after muting
mutemymike bind "<KEY>"      # change the push-to-talk key
mutemymike unbind            # remove the push-to-talk key
mutemymike doctor            # diagnose the installation
mutemymike version
```

`bind` writes the marked block in `bindings.lua`, reloads Hyprland, and verifies
the binding is live. If Hyprland rejects it, the previous file is restored.

The key binding block is delimited by:

```lua
-- >>> mutemymike >>>
...
-- <<< mutemymike <<<
```

Do not edit inside the markers by hand; use `mutemymike bind`.

---

## Configuration

`~/.config/mutemymike/config.json`:

```json
{
  "hotkey": "Control_R",
  "hotkeyDisplay": "Right Ctrl",
  "browserGate": true,
  "showOverlay": true,
  "overlayCorner": "bottom-right",
  "overlayDurationMs": 1600,
  "failSafeHoldSeconds": 300
}
```

| Key | Meaning |
|-----|---------|
| `hotkey` | Hyprland keysym used by `bind` |
| `hotkeyDisplay` | Human label shown in the UI |
| `browserGate` | Require a Chromium-family process before unmuting |
| `showOverlay` | Show the status pill |
| `overlayCorner` | `top-left`, `top-right`, `bottom-left`, `bottom-right` |
| `overlayDurationMs` | How long the muted pill stays after release |
| `failSafeHoldSeconds` | Longest a press may stay live before the watchdog mutes |

The plugin watches the file, so CLI edits apply immediately. Invalid JSON is
reported in `status` and the plugin falls back to safe defaults.

---

## Fail-closed behavior

MuteMyMike prefers muted on uncertainty:

- Starts muted at shell startup and installs itself muted.
- Re-mutes when the default input device changes.
- Re-mutes if something else unmutes the default source while idle.
- Stops push-to-talk and mutes if the source is muted externally mid-press.
- Mutes when the plugin is destroyed or the shell exits.
- A watchdog child mutes the source if the shell dies mid-press or a release
  never arrives. Default limit: 300 seconds (`failSafeHoldSeconds`).
- If the watchdog helper cannot run, the press is ended and muted rather than
  left live.

The mute command is always:

```bash
wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1
```

Quickshell's `PwNode` is used only to display the current source. `wpctl` is
the single writer so a press never depends on the QML audio object being bound.

---

## Troubleshooting

Start with:

```bash
mutemymike doctor
```

It checks the session, tools, plugin installation, IPC, shell.json, WirePlumber
state, config, Lua syntax, the loaded Hyprland binding, and the browser gate.

### The key does nothing

```bash
hyprctl configerrors
hyprctl -j binds | jq -r '.[] | select(.description | startswith("MuteMyMike:"))'
mutemymike doctor
```

If the binds are missing, reinstall the key:

```bash
mutemymike bind "Control_R"
```

### The plugin is not loaded

```bash
omarchy plugin list
omarchy plugin enable mutemymike
omarchy-shell shell ping
```

Shell logs go to the journal:

```bash
journalctl --user -t omarchy-shell -n 100 --no-pager
journalctl --user -t omarchy-shell -f
```

After changing plugin files by hand, restart the shell:

```bash
omarchy-restart-shell
```

### PTT stays muted

```bash
mutemymike gate          # is the browser gate blocking?
ps -eo comm= | grep -Ei 'chrome|chromium|brave|edge|vivaldi|opera'
```

If no supported browser is running, the gate is doing its job. Use
`mutemymike gate off` to disable it.

### The microphone will not mute

```bash
wpctl status
wpctl get-volume @DEFAULT_AUDIO_SOURCE@
wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1
```

`get-volume` prints `[MUTED]` when the source is muted. If `wpctl` works but
the plugin reports an error, check `mutemymike status --json` and the shell log.

### The shell was killed while PTT was held

The watchdog mutes after the press ends or after `failSafeHoldSeconds`. Verify:

```bash
wpctl get-volume @DEFAULT_AUDIO_SOURCE@
```

To shorten the limit, edit `failSafeHoldSeconds` in `config.json`.

---

## Uninstall

```bash
cd MuteMyMike.Omarchy
./uninstall.sh
```

This mutes the microphone, removes the marked binding block, reloads Hyprland,
and disables the plugin. Settings and backups are kept.

Delete everything:

```bash
./uninstall.sh --purge
```

`--keep-binding` leaves the now-inert block in `bindings.lua`; useful if you
want to reinstall later without touching the file again.

---

## Limitations

- **Omarchy/Hyprland only.** The Windows and macOS apps live in the repository
  root and use their own native backends.
- Mutes the **default input device**, not Chrome alone. Every app using that
  microphone is muted, which is the reliable way to silence browser calls.
- The browser gate checks process existence, not meeting participation.
- The status pill and settings panel are Quickshell layer-shell surfaces; they
  follow the focused monitor and do not appear in screenshots of app windows.
- The plugin targets the Omarchy 4.0.6 shell API. A future Omarchy release may
  change the plugin contract.

---

## Security and privacy

- No network I/O, accounts, or telemetry.
- No global input capture: the only key events MuteMyMike sees are the two
  Hyprland bindings it installs.
- Local files only: plugin sources, config, backups, and the marked binding.
- The watchdog is a short-lived child that only calls `wpctl`.
