#!/usr/bin/env bash
# Install MuteMyMike into the running Omarchy shell.
#
# This installer only touches user configuration:
#   ~/.config/omarchy/plugins/mutemymike/   plugin files
#   ~/.local/bin/mutemymike                 CLI
#   ~/.config/mutemymike/config.json        settings
#   ~/.config/hypr/bindings.lua             marked push-to-talk block
#   ~/.config/omarchy/shell.json            plugin enabled entry
#
# Every file it edits is backed up under ~/.local/state/mutemymike/backups/.

set -euo pipefail

SCRIPT_DIR=$(cd -P "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() {
  cat <<EOF
Usage: $0 [options]

Options:
  --key "<combo>"   Push-to-talk key to install (default: the configured key,
                    or Control_R on a fresh install)
  --no-binding      Do not touch ~/.config/hypr/bindings.lua
  --no-enable       Copy files but leave the plugin disabled
  -h, --help        Show this help

Examples:
  $0
  $0 --key "SUPER + SHIFT + M"
EOF
}

combo_arg=""
do_binding=1
do_enable=1

while (( $# > 0 )); do
  case "$1" in
    --key)
      combo_arg="${2:-}"
      [[ -n $combo_arg ]] || mmm_die "--key requires a value"
      shift 2
      ;;
    --no-binding) do_binding=0; shift ;;
    --no-enable) do_enable=0; shift ;;
    -h|--help) usage; exit 0 ;;
    *) mmm_die "unknown option: $1 (try --help)" ;;
  esac
done

printf '%s installer\n' "$MMM_PLUGIN_NAME"

mmm_require_session
mmm_require_tools omarchy jq luac quickshell wpctl

# Fail closed before touching files. If anything below aborts, the microphone
# is already muted rather than left in whatever state the session had.
printf '\nMuting microphone\n'
if wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1 >/dev/null 2>&1; then
  mmm_info "default input muted"
else
  mmm_warn "could not mute the default source; check: wpctl status"
fi

[[ -f $SCRIPT_DIR/manifest.json ]] || mmm_die "manifest.json not found next to $0"
[[ -f $SCRIPT_DIR/Main.qml ]] || mmm_die "Main.qml not found next to $0"

# ------------------------------------------------------------------ validate

printf '\nValidating plugin\n'
omarchy plugin validate "$SCRIPT_DIR" >/dev/null
mmm_info "manifest and entry points are valid"

# ------------------------------------------------------------------ install files

printf '\nInstalling files\n'

if [[ -d $MMM_PLUGIN_DIR/.git ]]; then
  mmm_warn "$MMM_PLUGIN_DIR is a git checkout; updating files in place"
fi

if [[ $SCRIPT_DIR -ef $MMM_PLUGIN_DIR ]]; then
  # Some users install by cloning straight into the plugin directory.
  mmm_info "already running from $MMM_PLUGIN_DIR; skipping the file copy"
else
  # Keep one tarball of the previous install so a bad update is reversible.
  # Check before creating bin/ and lib/, otherwise the glob matches the empty
  # directories this run just made.
  if [[ -d $MMM_PLUGIN_DIR ]] && compgen -G "$MMM_PLUGIN_DIR/*" >/dev/null; then
    mkdir -p "$MMM_BACKUP_DIR"
    archive="$MMM_BACKUP_DIR/plugin-$(date +%Y%m%d-%H%M%S).tar.gz"
    tar -czf "$archive" -C "$(dirname "$MMM_PLUGIN_DIR")" "$MMM_PLUGIN_ID" 2>/dev/null || true
    [[ -f $archive ]] && mmm_info "previous plugin files: $archive"
  fi

  mkdir -p "$MMM_PLUGIN_DIR" "$MMM_PLUGIN_DIR/bin" "$MMM_PLUGIN_DIR/lib"
  install -m 0644 "$SCRIPT_DIR/manifest.json" "$MMM_PLUGIN_DIR/manifest.json"
  install -m 0644 "$SCRIPT_DIR/Main.qml" "$MMM_PLUGIN_DIR/Main.qml"
  install -m 0644 "$SCRIPT_DIR/lib/common.sh" "$MMM_PLUGIN_DIR/lib/common.sh"
  install -m 0755 "$SCRIPT_DIR/bin/ptt-watchdog" "$MMM_PLUGIN_DIR/bin/ptt-watchdog"
  install -m 0755 "$SCRIPT_DIR/bin/mutemymike" "$MMM_PLUGIN_DIR/bin/mutemymike"
  mmm_info "$MMM_PLUGIN_DIR"
fi

mkdir -p "$(dirname "$MMM_CLI_PATH")"
if [[ -e $MMM_CLI_PATH && ! -L $MMM_CLI_PATH ]]; then
  moved=$(mmm_backup_file "$MMM_CLI_PATH" || true)
  [[ -n $moved ]] && mmm_info "existing CLI moved to $moved"
fi
ln -sfn "$MMM_PLUGIN_DIR/bin/mutemymike" "$MMM_CLI_PATH"
mmm_info "$MMM_CLI_PATH -> $MMM_PLUGIN_DIR/bin/mutemymike"

case ":$PATH:" in
  *":$(dirname "$MMM_CLI_PATH"):"*) ;;
  *) mmm_warn "$(dirname "$MMM_CLI_PATH") is not on PATH; run the CLI by full path" ;;
esac

# ------------------------------------------------------------------ config

printf '\nConfiguring\n'
if [[ -f $MMM_CONFIG_FILE ]]; then
  if ! mmm_config_valid; then
    mmm_die "$MMM_CONFIG_FILE is not valid JSON; fix or remove it, then rerun"
  fi
  mmm_info "kept $MMM_CONFIG_FILE"
else
  mmm_ensure_config
  mmm_info "created $MMM_CONFIG_FILE"
fi

# ------------------------------------------------------------------ keybinding

combo=""
if (( do_binding )); then
  if [[ -n $combo_arg ]]; then
    combo="$combo_arg"
  else
    combo=$(mmm_config_get hotkey)
    [[ -n $combo ]] || combo="$MMM_DEFAULT_HOTKEY"
  fi

  mmm_parse_combo "$combo" || mmm_die "invalid key combination: $combo"

  printf '\nInstalling keybinding\n'
  mmm_write_binding_block "$MMM_COMBO"
  if ! mmm_reload_hyprland; then
    mmm_warn "Hyprland reload reported an error; checking the loaded binds anyway"
  fi
  if ! mmm_binding_active "$MMM_COMBO"; then
    [[ -n ${MMM_LAST_BINDING_BACKUP:-} ]] && mmm_restore_backup "$MMM_LAST_BINDING_BACKUP" "$MMM_BINDINGS_FILE"
    mmm_reload_hyprland >/dev/null 2>&1 || true
    mmm_die "Hyprland did not load the $MMM_COMBO_DISPLAY binding; restored the previous file"
  fi
  mmm_info "$MMM_COMBO_DISPLAY -> $MMM_BINDINGS_FILE"

  config_backup=$(mmm_backup_file "$MMM_CONFIG_FILE" || true)
  [[ -n $config_backup ]] && mmm_info "previous config.json: $config_backup"
  mmm_config_merge "$(jq -cn --arg hotkey "$MMM_COMBO" --arg display "$MMM_COMBO_DISPLAY" \
    '{hotkey: $hotkey, hotkeyDisplay: $display}')" >/dev/null
fi

# ------------------------------------------------------------------ enable

if (( do_enable )); then
  printf '\nEnabling plugin\n'
  shell_backup=$(mmm_backup_file "$MMM_SHELL_CONFIG" || true)
  [[ -n $shell_backup ]] && mmm_info "previous shell.json: $shell_backup"
  omarchy-shell shell rescanPlugins >/dev/null
  sleep 0.3
  omarchy plugin enable "$MMM_PLUGIN_ID" >/dev/null
  mmm_info "enabled in shell.json"

  if ! mmm_wait_for_plugin 20; then
    mmm_warn "the plugin did not answer within 20s"
    mmm_warn "check: omarchy-shell shell ping; logs: journalctl --user -t omarchy-shell -n 100"
    exit 1
  fi
  mmm_info "plugin IPC is responding"

  # Enforce the product's start-muted rule even if this install replaced a
  # running instance that had PTT held.
  mmm_ipc_quiet mute
  if mmm_have wpctl; then
    if wpctl get-volume @DEFAULT_AUDIO_SOURCE@ 2>/dev/null | grep -q '\[MUTED\]'; then
      mmm_info "default microphone is muted"
    elif wpctl set-mute @DEFAULT_AUDIO_SOURCE@ 1 >/dev/null 2>&1; then
      mmm_info "default microphone is muted"
    else
      mmm_warn "could not mute the default source; check: wpctl status"
    fi
  fi
fi

# ------------------------------------------------------------------ summary

printf '\n%s is installed.\n' "$MMM_PLUGIN_NAME"
if (( do_binding )); then
  printf '  Hold %s to talk, release to mute.\n' "$MMM_COMBO_DISPLAY"
fi
if (( ! do_enable )); then
  printf '  The plugin is disabled; enable it with: omarchy plugin enable %s\n' "$MMM_PLUGIN_ID"
fi
printf '\nCommands:\n'
printf '  mutemymike status     check state\n'
printf '  mutemymike settings   open the settings panel\n'
printf '  mutemymike doctor     diagnose problems\n'
printf '  mutemymike bind "SUPER + SHIFT + M"   change the key\n'
printf '\nBackups: %s\n' "$MMM_BACKUP_DIR"
