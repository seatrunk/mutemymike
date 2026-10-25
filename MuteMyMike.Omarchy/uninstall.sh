#!/usr/bin/env bash
# Remove MuteMyMike from the running Omarchy shell.
#
# Safe by default: mutes the microphone first, removes the marked keybinding
# block, disables the plugin, and leaves config and backups in place.
# Pass --purge to also delete the plugin directory, CLI, and settings.

set -euo pipefail

SCRIPT_DIR=$(cd -P "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() {
  cat <<EOF
Usage: $0 [--purge] [--keep-binding]

Options:
  --purge         Also delete the installed plugin, CLI, and settings
  --keep-binding  Leave the marked block in bindings.lua (it becomes inert)
  -h, --help      Show this help
EOF
}

purge=0
keep_binding=0
while (( $# > 0 )); do
  case "$1" in
    --purge) purge=1; shift ;;
    --keep-binding) keep_binding=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) mmm_die "unknown option: $1 (try --help)" ;;
  esac
done

printf '%s uninstaller\n' "$MMM_PLUGIN_NAME"

mmm_require_tools jq

# Fail closed before anything is torn down.
mute_ok=0
if mmm_ensure_omarchy_env; then
  if mmm_plugin_ready; then
    mmm_ipc_quiet mute
    mmm_info "microphone muted"
    mute_ok=1
  fi
fi
if mmm_have wpctl; then
  if wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1 >/dev/null 2>&1; then
    mute_ok=1
  else
    mmm_warn "wpctl could not mute the default source; check: wpctl status"
  fi
else
  mmm_warn "wpctl is not installed; could not mute the microphone"
fi

# ------------------------------------------------------------------ binding

if (( ! keep_binding )); then
  if mmm_has_block "$MMM_BINDINGS_FILE"; then
    printf '\nRemoving keybinding\n'
    if mmm_remove_binding_block; then
      if mmm_have hyprctl; then
        mmm_reload_hyprland || mmm_warn "Hyprland reported an error while reloading"
      fi
      mmm_info "removed the MuteMyMike block from $MMM_BINDINGS_FILE"
      [[ -n ${MMM_LAST_BINDING_BACKUP:-} ]] && mmm_info "previous file: $MMM_LAST_BINDING_BACKUP"
    else
      mmm_warn "could not remove the block from $MMM_BINDINGS_FILE; remove it by hand"
    fi
  else
    mmm_info "no keybinding block found"
  fi
fi

# ------------------------------------------------------------------ disable

if mmm_ensure_omarchy_env; then
  printf '\nDisabling plugin\n'
  mmm_backup_file "$MMM_SHELL_CONFIG" >/dev/null || true
  disabled=0
  if omarchy plugin disable "$MMM_PLUGIN_ID" >/dev/null 2>&1; then
    disabled=1
  elif [[ -f $MMM_SHELL_CONFIG ]]; then
    # The registry cannot disable an id it no longer knows about (for example
    # after the plugin directory was deleted by hand). Fall back to editing the
    # entry out of shell.json directly.
    if tmp=$(mktemp "$(dirname "$MMM_SHELL_CONFIG")/.shell.json.mmm.XXXXXX") \
      && jq --arg id "$MMM_PLUGIN_ID" \
        '.plugins = ((.plugins // []) | map(select((.id // "") != $id)))' \
        "$MMM_SHELL_CONFIG" >"$tmp"; then
      chmod 644 "$tmp"
      mv -f "$tmp" "$MMM_SHELL_CONFIG"
      omarchy-shell shell reloadConfig >/dev/null 2>&1 || true
      disabled=1
    else
      if [[ -n ${tmp:-} ]]; then rm -f -- "$tmp"; fi
    fi
  fi
  if (( disabled )); then
    mmm_info "plugin disabled"
  else
    mmm_warn "could not disable the plugin; remove its entry from $MMM_SHELL_CONFIG"
  fi
fi

# ------------------------------------------------------------------ purge

if (( purge )); then
  printf '\nPurging files\n'
  if [[ -d $MMM_PLUGIN_DIR ]]; then
    rm -rf -- "$MMM_PLUGIN_DIR"
    mmm_info "removed $MMM_PLUGIN_DIR"
  fi
  if [[ -L $MMM_CLI_PATH || -f $MMM_CLI_PATH ]]; then
    rm -f -- "$MMM_CLI_PATH"
    mmm_info "removed $MMM_CLI_PATH"
  fi
  if [[ -d $MMM_CONFIG_DIR ]]; then
    rm -rf -- "$MMM_CONFIG_DIR"
    mmm_info "removed $MMM_CONFIG_DIR"
  fi
  mmm_log "Settings and plugin files deleted. Backups remain in $MMM_BACKUP_DIR."
else
  if [[ -f $MMM_CONFIG_FILE ]]; then
    printf '\nKept settings at %s\n' "$MMM_CONFIG_FILE"
  fi
fi

if (( mute_ok )); then
  printf '\n%s is uninstalled. The microphone is muted.\n' "$MMM_PLUGIN_NAME"
else
  printf '\n%s is uninstalled. Mute the microphone manually: wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1\n' "$MMM_PLUGIN_NAME"
fi
