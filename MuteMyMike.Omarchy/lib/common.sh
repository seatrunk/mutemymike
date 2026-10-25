#!/usr/bin/env bash
# Shared helpers for the MuteMyMike Omarchy plugin, CLI, and installer.
#
# Source this file; never execute it. It deliberately avoids `set -e` so the
# CLI can decide which failures are fatal and which are only warnings.

MMM_PLUGIN_ID="mutemymike"
MMM_PLUGIN_NAME="MuteMyMike"
MMM_MARKER_BEGIN="-- >>> mutemymike >>>"
MMM_MARKER_END="-- <<< mutemymike <<<"
MMM_PTT_DESCRIPTION="MuteMyMike: push to talk"
MMM_PTT_RELEASE_DESCRIPTION="MuteMyMike: release to mute"

MMM_HOME="${HOME:-$(getent passwd "$(id -u)" 2>/dev/null | cut -d: -f6)}"
MMM_CONFIG_HOME="${XDG_CONFIG_HOME:-$MMM_HOME/.config}"
MMM_STATE_HOME="${XDG_STATE_HOME:-$MMM_HOME/.local/state}"
MMM_CONFIG_DIR="$MMM_CONFIG_HOME/mutemymike"
MMM_CONFIG_FILE="$MMM_CONFIG_DIR/config.json"
MMM_BACKUP_DIR="$MMM_STATE_HOME/mutemymike/backups"
MMM_PLUGIN_DIR="$MMM_CONFIG_HOME/omarchy/plugins/$MMM_PLUGIN_ID"
MMM_BINDINGS_FILE="$MMM_CONFIG_HOME/hypr/bindings.lua"
MMM_SHELL_CONFIG="$MMM_CONFIG_HOME/omarchy/shell.json"
MMM_CLI_PATH="$MMM_HOME/.local/bin/mutemymike"

MMM_DEFAULT_HOTKEY="Control_R"
MMM_BACKUPS_TO_KEEP=20

# ---------------------------------------------------------------- output

mmm_log() { printf '%s\n' "$*"; }
mmm_info() { printf '  %s\n' "$*"; }

mmm_warn() { printf '%s: %s\n' "warning" "$*" >&2; }
mmm_error() { printf '%s: %s\n' "error" "$*" >&2; }
mmm_die() {
  mmm_error "$*"
  exit 1
}

mmm_have() { command -v "$1" >/dev/null 2>&1; }

mmm_require_tools() {
  local tool
  for tool in "$@"; do
    mmm_have "$tool" || mmm_die "$tool is required but was not found in PATH"
  done
}

# ---------------------------------------------------------------- environment

# omarchy-shell refuses to run without OMARCHY_PATH. Terminals started from an
# Omarchy session already have it; SSH and TTY shells often do not.
mmm_ensure_omarchy_env() {
  [[ -n ${OMARCHY_PATH:-} ]] && return 0
  local candidate
  for candidate in /usr/share/omarchy "$MMM_HOME/.local/share/omarchy"; do
    if [[ -f $candidate/shell/shell.qml ]]; then
      export OMARCHY_PATH="$candidate"
      return 0
    fi
  done
  return 1
}

mmm_require_session() {
  if [[ -z ${HYPRLAND_INSTANCE_SIGNATURE:-} ]]; then
    mmm_die "not running inside a Hyprland session (HYPRLAND_INSTANCE_SIGNATURE is unset)"
  fi
  if ! mmm_have hyprctl; then
    mmm_die "hyprctl is not installed"
  fi
  mmm_ensure_omarchy_env || mmm_die "OMARCHY_PATH is unset and no Omarchy install was found"
  if ! mmm_have omarchy-shell; then
    mmm_die "omarchy-shell is not installed"
  fi
}

# ---------------------------------------------------------------- backups

# Copy a file into the MuteMyMike state directory. Prints the backup path.
mmm_backup_file() {
  local file="$1" name stamp dest n=1
  [[ -e $file ]] || return 0
  mkdir -p "$MMM_BACKUP_DIR" || return 1
  name=$(basename -- "$file")
  stamp=$(date +%Y%m%d-%H%M%S)
  dest="$MMM_BACKUP_DIR/$name.$stamp.bak"
  while [[ -e $dest ]]; do
    dest="$MMM_BACKUP_DIR/$name.$stamp-$n.bak"
    n=$((n + 1))
  done
  cp -p -- "$file" "$dest" || return 1
  mmm_prune_backups "$name"
  printf '%s\n' "$dest"
}

mmm_prune_backups() {
  local name="$1"
  find "$MMM_BACKUP_DIR" -maxdepth 1 -type f -name "$name.*.bak" -printf '%T@ %p\n' 2>/dev/null \
    | sort -rn \
    | tail -n +$((MMM_BACKUPS_TO_KEEP + 1)) \
    | cut -d' ' -f2- \
    | while IFS= read -r old; do
        [[ -n $old ]] && rm -f -- "$old"
      done
}

mmm_restore_backup() {
  local backup="$1" target="$2"
  [[ -f $backup ]] || return 1
  cp -p -- "$backup" "$target"
}

# ---------------------------------------------------------------- key parsing

# Map one token to a Hyprland keysym. Unknown names are passed through so
# advanced keysyms (XF86AudioMute, mouse:..., code:...) still work.
mmm_key_from_token() {
  local token="$1" lower="${1,,}"
  case "$lower" in
    rightctrl|rctrl|control_r|ctrl_r) printf 'Control_R\n' ;;
    leftctrl|lctrl|control_l|ctrl_l|ctrl|control) printf 'Control_L\n' ;;
    rightshift|rshift|shift_r) printf 'Shift_R\n' ;;
    leftshift|lshift|shift_l|shift) printf 'Shift_L\n' ;;
    rightalt|ralt|alt_r|altgr) printf 'Alt_R\n' ;;
    leftalt|lalt|alt_l|alt|option) printf 'Alt_L\n' ;;
    rightsuper|rsuper|super_r|rightmeta|rightwin) printf 'Super_R\n' ;;
    leftsuper|lsuper|super_l|leftmeta|leftwin|super|meta|win) printf 'Super_L\n' ;;
    escape|esc) printf 'Escape\n' ;;
    space|spacebar) printf 'space\n' ;;
    enter|return) printf 'Return\n' ;;
    tab) printf 'Tab\n' ;;
    backspace) printf 'BackSpace\n' ;;
    delete|del) printf 'Delete\n' ;;
    insert|ins) printf 'Insert\n' ;;
    home) printf 'Home\n' ;;
    end) printf 'End\n' ;;
    pageup|pgup) printf 'Prior\n' ;;
    pagedown|pgdn) printf 'Next\n' ;;
    up|arrowup) printf 'Up\n' ;;
    down|arrowdown) printf 'Down\n' ;;
    left|arrowleft) printf 'Left\n' ;;
    right|arrowright) printf 'Right\n' ;;
    capslock|caps) printf 'Caps_Lock\n' ;;
    print|printscreen) printf 'Print\n' ;;
    menu) printf 'Menu\n' ;;
    *)
      if [[ $lower =~ ^f([1-9]|1[0-9]|2[0-4])$ ]]; then
        printf 'F%s\n' "${BASH_REMATCH[1]}"
      elif [[ $lower =~ ^[a-z0-9]$ ]]; then
        printf '%s\n' "${lower^^}"
      else
        printf '%s\n' "$token"
      fi
      ;;
  esac
}

# Pretty label for a keysym.
mmm_key_display() {
  local key="$1"
  case "$key" in
    Control_R) printf 'Right Ctrl\n' ;;
    Control_L) printf 'Left Ctrl\n' ;;
    Shift_R) printf 'Right Shift\n' ;;
    Shift_L) printf 'Left Shift\n' ;;
    Alt_R) printf 'Right Alt\n' ;;
    Alt_L) printf 'Left Alt\n' ;;
    Super_R) printf 'Right Super\n' ;;
    Super_L) printf 'Left Super\n' ;;
    Escape) printf 'Esc\n' ;;
    space) printf 'Space\n' ;;
    Return) printf 'Enter\n' ;;
    BackSpace) printf 'Backspace\n' ;;
    Prior) printf 'Page Up\n' ;;
    Next) printf 'Page Down\n' ;;
    Caps_Lock) printf 'Caps Lock\n' ;;
    Print) printf 'Print Screen\n' ;;
    *)
      if [[ $key =~ ^[a-z]$ ]]; then
        printf '%s\n' "${key^^}"
      else
        printf '%s\n' "$key"
      fi
      ;;
  esac
}

mmm_mod_mask() {
  case "$1" in
    SHIFT) printf '1\n' ;;
    CAPS) printf '2\n' ;;
    CTRL) printf '4\n' ;;
    ALT) printf '8\n' ;;
    MOD2) printf '16\n' ;;
    MOD3) printf '32\n' ;;
    SUPER) printf '64\n' ;;
    MOD5) printf '128\n' ;;
    *) return 1 ;;
  esac
}

# Modifier token owned by a modifier keysym, if it is one. Hyprland needs this
# on release binds for bare modifiers: with modmask 0 the press fires but the
# release never matches. See "Modifiers only" in the Hyprland binds docs.
mmm_key_modifier() {
  case "$1" in
    Alt_L|Alt_R) printf 'ALT\n' ;;
    Control_L|Control_R) printf 'CTRL\n' ;;
    Shift_L|Shift_R) printf 'SHIFT\n' ;;
    Super_L|Super_R) printf 'SUPER\n' ;;
    *) return 1 ;;
  esac
}

mmm_mod_display() {
  case "$1" in
    SHIFT) printf 'Shift\n' ;;
    CAPS) printf 'Caps\n' ;;
    CTRL) printf 'Ctrl\n' ;;
    ALT) printf 'Alt\n' ;;
    SUPER) printf 'Super\n' ;;
    MOD2|MOD3|MOD5) printf '%s\n' "$1" ;;
    *) return 1 ;;
  esac
}

# Parse "SUPER + SHIFT + M" (or a bare keysym such as Control_R) into:
#   MMM_COMBO                 canonical Hyprland string for the press bind
#   MMM_COMBO_DISPLAY         human label
#   MMM_COMBO_MODMASK         integer modifier mask for the press bind
#   MMM_COMBO_KEY             keysym name
#   MMM_COMBO_RELEASE         Hyprland string for the release bind
#   MMM_COMBO_RELEASE_MODMASK integer modifier mask for the release bind
#
# For a bare modifier the release combo carries the modifier's own mask
# (e.g. "ALT + Alt_L"), because Hyprland does not match a mod-only release
# against a bind with modmask 0. The press bind keeps modmask 0 so it fires
# before the modifier is registered.
mmm_parse_combo() {
  local raw="${1:-}"
  raw="${raw//[[:space:]]/}"
  [[ -n $raw ]] || { mmm_error "key combination is empty"; return 1; }
  if [[ $raw == +* || $raw == *+ ]]; then
    mmm_error "key combination has a leading or trailing '+': $1"
    return 1
  fi

  local IFS='+'
  local -a tokens
  read -r -a tokens <<<"$raw"

  local -a mods=()
  local token lower key="" i mod="" existing
  local count=${#tokens[@]}
  local mask=0

  if (( count == 0 )); then
    mmm_error "key combination is empty"
    return 1
  fi

  for ((i = 0; i < count; i++)); do
    token="${tokens[i]}"
    [[ -n $token ]] || { mmm_error "key combination contains an empty part: $1"; return 1; }
    if (( i < count - 1 )); then
      lower="${token,,}"
      case "$lower" in
        super|win|meta|cmd|command|mod4) mod="SUPER" ;;
        ctrl|control) mod="CTRL" ;;
        alt|option|mod1) mod="ALT" ;;
        shift) mod="SHIFT" ;;
        caps|capslock) mod="CAPS" ;;
        mod2) mod="MOD2" ;;
        mod3) mod="MOD3" ;;
        mod5) mod="MOD5" ;;
        *)
          mmm_error "unknown modifier '$token' in '$1' (use Super, Ctrl, Alt, or Shift)"
          return 1
          ;;
      esac
      for existing in "${mods[@]}"; do
        if [[ $existing == "$mod" ]]; then
          mmm_error "duplicate modifier '$token' in '$1'"
          return 1
        fi
      done
      mods+=("$mod")
    else
      key=$(mmm_key_from_token "$token") || return 1
    fi
  done

  [[ -n $key ]] || { mmm_error "no key in combination '$1'"; return 1; }

  local mod display="" combo=""
  local -a display_parts=()
  for mod in "${mods[@]}"; do
    mask=$((mask + $(mmm_mod_mask "$mod")))
    display=$(mmm_mod_display "$mod")
    display_parts+=("$display")
    if [[ -n $combo ]]; then combo+=" + "; fi
    combo+="$mod"
  done
  if [[ -n $combo ]]; then combo+=" + "; fi
  combo+="$key"
  display_parts+=("$(mmm_key_display "$key")")
  MMM_COMBO_DISPLAY=$(printf '%s + ' "${display_parts[@]}")
  MMM_COMBO_DISPLAY="${MMM_COMBO_DISPLAY% + }"

  MMM_COMBO="$combo"
  MMM_COMBO_MODMASK="$mask"
  MMM_COMBO_KEY="$key"

  MMM_COMBO_RELEASE="$combo"
  MMM_COMBO_RELEASE_MODMASK="$mask"
  local key_mod key_mod_in_combo=0
  if key_mod=$(mmm_key_modifier "$key"); then
    for mod in "${mods[@]}"; do
      if [[ $mod == "$key_mod" ]]; then
        key_mod_in_combo=1
        break
      fi
    done
    if (( ! key_mod_in_combo )); then
      MMM_COMBO_RELEASE="$key_mod + $combo"
      MMM_COMBO_RELEASE_MODMASK=$((mask + $(mmm_mod_mask "$key_mod")))
    fi
  fi
  return 0
}

# ------------------------------------------------------- bindings.lua editing

mmm_has_block() {
  [[ -f $1 ]] && grep -Fxq -- "$MMM_MARKER_BEGIN" "$1"
}

mmm_lua_escape() {
  local s="$1"
  s="${s//\\/\\\\}"
  s="${s//\"/\\\"}"
  printf '%s' "$s"
}

mmm_binding_block() {
  local combo="$1" release_combo="${2:-$1}" escaped release_escaped release_note=""
  escaped=$(mmm_lua_escape "$combo")
  release_escaped=$(mmm_lua_escape "$release_combo")
  if [[ $release_combo != "$combo" ]]; then
    release_note="-- A bare modifier needs its own mask on the release bind; Hyprland
-- does not match a mod-only release against modmask 0.
"
  fi
  cat <<EOF
$MMM_MARKER_BEGIN
-- Managed by $MMM_PLUGIN_NAME. Do not edit this block by hand.
-- Change the key with: mutemymike bind "<key>"
-- Remove it with: mutemymike unbind
o.bind("$escaped", "$MMM_PTT_DESCRIPTION", "omarchy-shell -q shell call $MMM_PLUGIN_ID pttDown ''", { ["repeat"] = false })
${release_note}o.bind("$release_escaped", "$MMM_PTT_RELEASE_DESCRIPTION", "omarchy-shell -q shell call $MMM_PLUGIN_ID pttUp ''", { release = true })
$MMM_MARKER_END
EOF
}

# Copy src to dst with the marked block removed. Refuses to touch an
# unterminated block so a broken file is never silently truncated.
mmm_strip_block_file() {
  local src="$1" dst="$2"
  awk -v begin="$MMM_MARKER_BEGIN" -v end="$MMM_MARKER_END" '
    $0 == begin { skip = 1; found = 1; next }
    skip && $0 == end { skip = 0; closed = 1; next }
    skip { next }
    $0 ~ /^[[:space:]]*$/ { blanks++; next }
    { for (i = 0; i < blanks; i++) print ""; blanks = 0; print }
    END { if (found && !closed) exit 3 }
  ' "$src" >"$dst"
}

# Replace (or add) the MuteMyMike block. Leaves the file untouched when the
# result would not parse as Lua.
mmm_write_binding_block() {
  local combo="$1"
  local file="$MMM_BINDINGS_FILE"
  local dir stripped merged

  mmm_have luac || { mmm_error "luac is required to validate bindings.lua"; return 1; }
  mmm_parse_combo "$combo" || return 1
  dir=$(dirname -- "$file")
  mkdir -p "$dir" || return 1
  if [[ ! -f $file ]]; then
    printf '%s\n' "-- Personal Hyprland keybinding overrides." >"$file" || return 1
  fi

  local backup
  backup=$(mmm_backup_file "$file") || { mmm_error "could not back up $file"; return 1; }
  MMM_LAST_BINDING_BACKUP="$backup"

  stripped=$(mktemp "$dir/.bindings.lua.mmm.XXXXXX") || return 1
  if ! mmm_strip_block_file "$file" "$stripped"; then
    rm -f -- "$stripped"
    mmm_error "found an unterminated MuteMyMike block in $file; fix the markers by hand"
    return 1
  fi

  merged=$(mktemp "$dir/.bindings.lua.mmm.XXXXXX") || { rm -f -- "$stripped"; return 1; }
  {
    cat "$stripped"
    printf '\n'
    mmm_binding_block "$MMM_COMBO" "$MMM_COMBO_RELEASE"
  } >"$merged"
  rm -f -- "$stripped"

  if ! luac -p "$merged" >/dev/null 2>&1; then
    rm -f -- "$merged"
    mmm_error "generated bindings.lua failed the Lua syntax check; original left unchanged"
    return 1
  fi

  chmod 644 "$merged"
  mv -f -- "$merged" "$file" || { rm -f -- "$merged"; return 1; }
  return 0
}

mmm_remove_binding_block() {
  local file="$MMM_BINDINGS_FILE"
  local dir stripped
  [[ -f $file ]] || return 0
  mmm_has_block "$file" || return 0
  mmm_have luac || { mmm_error "luac is required to validate bindings.lua"; return 1; }

  local backup
  backup=$(mmm_backup_file "$file") || { mmm_error "could not back up $file"; return 1; }
  MMM_LAST_BINDING_BACKUP="$backup"
  dir=$(dirname -- "$file")
  stripped=$(mktemp "$dir/.bindings.lua.mmm.XXXXXX") || return 1
  if ! mmm_strip_block_file "$file" "$stripped"; then
    rm -f -- "$stripped"
    mmm_error "found an unterminated MuteMyMike block in $file; fix the markers by hand"
    return 1
  fi
  if ! luac -p "$stripped" >/dev/null 2>&1; then
    rm -f -- "$stripped"
    mmm_error "stripped bindings.lua failed the Lua syntax check; original left unchanged"
    return 1
  fi
  chmod 644 "$stripped"
  mv -f -- "$stripped" "$file"
}

# ------------------------------------------------------------ Hyprland reload

mmm_reload_hyprland() {
  mmm_have hyprctl || return 1
  local before after
  before=$(hyprctl configerrors 2>/dev/null || true)
  if ! hyprctl reload >/dev/null 2>&1; then
    mmm_error "hyprctl reload failed"
    return 1
  fi
  after=$(hyprctl configerrors 2>/dev/null || true)
  # A config that already had unrelated errors must not make MuteMyMike look
  # broken. Only a new error set means this reload introduced the problem.
  if [[ -n ${after//[[:space:]]/} && $after != "$before" ]]; then
    mmm_error "Hyprland reported new config errors after reload:"
    printf '%s\n' "$after" >&2
    return 1
  fi
  return 0
}

# True when both the press and release binds are present with the expected
# release flags and masks. The key and modmask checks catch a stale block for
# another key; the release bind may use a different mask for bare modifiers.
mmm_binding_active() {
  mmm_have hyprctl && mmm_have jq || return 1
  mmm_parse_combo "$1" || return 1
  hyprctl -j binds 2>/dev/null | jq -e \
    --arg key "$MMM_COMBO_KEY" \
    --argjson mask "$MMM_COMBO_MODMASK" \
    --argjson releaseMask "$MMM_COMBO_RELEASE_MODMASK" \
    --arg press "$MMM_PTT_DESCRIPTION" \
    --arg release "$MMM_PTT_RELEASE_DESCRIPTION" '
      def matches($description; $isRelease; $mask):
        any(.[];
          (.release == $isRelease)
          and ((.key // "" | ascii_upcase) == ($key | ascii_upcase))
          and (.modmask == $mask)
          and (.description == $description));
      matches($press; false; $mask) and matches($release; true; $releaseMask)
    ' >/dev/null 2>&1
}

# List existing binds on the same key that MuteMyMike would shadow. The
# release bind can carry a different mask for bare modifiers, so check both.
mmm_binding_conflicts() {
  mmm_have hyprctl && mmm_have jq || return 1
  mmm_parse_combo "$1" || return 1
  hyprctl -j binds 2>/dev/null | jq -r \
    --arg key "$MMM_COMBO_KEY" \
    --argjson mask "$MMM_COMBO_MODMASK" \
    --argjson releaseMask "$MMM_COMBO_RELEASE_MODMASK" '
      def hits($mask):
        .[]
        | select(.modmask == $mask)
        | select(((.key // "") | ascii_upcase) == ($key | ascii_upcase))
        | select((.description // "") | startswith("MuteMyMike:") | not)
        | "\(.description // "(no description)")\(if .release then " (release)" else "" end)";
      hits($mask),
      (if $releaseMask != $mask then hits($releaseMask) else empty end)
    ' 2>/dev/null
}

# ---------------------------------------------------------------- config file

mmm_default_config() {
  cat <<'JSON'
{
  "hotkey": "Control_R",
  "hotkeyDisplay": "Right Ctrl",
  "browserGate": true,
  "showOverlay": true,
  "overlayCorner": "bottom-right",
  "overlayDurationMs": 1600,
  "failSafeHoldSeconds": 300
}
JSON
}

mmm_ensure_config() {
  local tmp
  mkdir -p "$MMM_CONFIG_DIR" || return 1
  if [[ ! -f $MMM_CONFIG_FILE ]]; then
    tmp=$(mktemp "$MMM_CONFIG_DIR/.config.json.XXXXXX") || return 1
    # A subshell keeps the umask from leaking into the rest of the installer.
    if ! ( umask 022; mmm_default_config >"$tmp" ); then
      rm -f -- "$tmp"
      return 1
    fi
    chmod 644 "$tmp" || { rm -f -- "$tmp"; return 1; }
    mv -f -- "$tmp" "$MMM_CONFIG_FILE" || { rm -f -- "$tmp"; return 1; }
  fi
  return 0
}

mmm_config_valid() {
  [[ -f $MMM_CONFIG_FILE ]] || return 1
  mmm_have jq || return 1
  jq -e 'type == "object"' "$MMM_CONFIG_FILE" >/dev/null 2>&1
}

# Merge a JSON object into config.json atomically. The running plugin watches
# the file, so this also updates its live state.
mmm_config_merge() {
  local patch="$1" tmp
  mmm_have jq || { mmm_error "jq is required to edit settings"; return 1; }
  mmm_ensure_config || return 1
  if ! mmm_config_valid; then
    mmm_error "$MMM_CONFIG_FILE is not valid JSON; fix or remove it first"
    return 1
  fi
  tmp=$(mktemp "$MMM_CONFIG_DIR/.config.json.XXXXXX") || return 1
  if ! jq --argjson patch "$patch" '. * $patch' "$MMM_CONFIG_FILE" >"$tmp"; then
    rm -f -- "$tmp"
    mmm_error "could not merge settings into $MMM_CONFIG_FILE"
    return 1
  fi
  chmod 644 "$tmp"
  mv -f -- "$tmp" "$MMM_CONFIG_FILE"
}

mmm_config_get() {
  local key="$1"
  mmm_have jq || { mmm_error "jq is required to read settings"; return 1; }
  [[ -f $MMM_CONFIG_FILE ]] || { mmm_default_config | jq -r ".$key"; return; }
  jq -r --arg key "$key" '.[$key] // empty' "$MMM_CONFIG_FILE" 2>/dev/null
}

# ---------------------------------------------------------------- plugin IPC

mmm_plugin_ready() {
  local out
  # Do not use omarchy-shell's -q here: quiet mode swallows the very answer we
  # need to distinguish "plugin is mounted" from "IPC is unreachable".
  out=$(omarchy-shell shell call "$MMM_PLUGIN_ID" ping "" 2>/dev/null) || return 1
  [[ $out == "ok" ]]
}

mmm_wait_for_plugin() {
  local timeout="${1:-15}" waited=0
  while (( waited < timeout * 5 )); do
    if mmm_plugin_ready; then return 0; fi
    sleep 0.2
    waited=$((waited + 1))
  done
  return 1
}

# Best-effort call used from keybindings: never writes to stdout and never
# fails the Hyprland dispatcher.
mmm_ipc_quiet() {
  local method="$1" arg="${2-}"
  omarchy-shell -q shell call "$MMM_PLUGIN_ID" "$method" "$arg" >/dev/null 2>&1 || true
}

# Strict call used by the CLI.
mmm_ipc() {
  local method="$1" arg="${2-}" out
  if ! out=$(omarchy-shell shell call "$MMM_PLUGIN_ID" "$method" "$arg" 2>&1); then
    mmm_error "$out"
    return 1
  fi
  printf '%s' "$out"
}

mmm_require_plugin() {
  mmm_require_session
  if ! mmm_plugin_ready; then
    mmm_die "$MMM_PLUGIN_NAME is not running (the plugin may be disabled or the shell may still be starting)"
  fi
}

# ---------------------------------------------------------------- versions

mmm_manifest_version() {
  local manifest="${1:-$MMM_PLUGIN_DIR/manifest.json}"
  [[ -f $manifest ]] || { printf 'unknown\n'; return 0; }
  mmm_have jq || { printf 'unknown\n'; return 0; }
  jq -r '.version // "unknown"' "$manifest" 2>/dev/null || printf 'unknown\n'
}
