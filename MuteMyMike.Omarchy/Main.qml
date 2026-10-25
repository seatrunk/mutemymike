import QtQuick
import Quickshell
import Quickshell.Hyprland
import Quickshell.Io
import Quickshell.Services.Pipewire
import Quickshell.Wayland
import qs.Commons
import qs.Commons as Commons

// MuteMyMike for Omarchy.
//
// The shell owns one long-lived panel instance. WirePlumber mutes the default
// source through wpctl; Hyprland sends pttDown/pttUp over IPC because Wayland
// has no application-level global keyboard hook. A small watchdog child mutes
// the source if the shell dies mid-press or a release is lost.
Item {
  id: root

  // Injected by the Omarchy plugin loader.
  property var shell: null
  property var manifest: null

  readonly property string home: Quickshell.env("HOME")
  readonly property string configHome: Quickshell.env("XDG_CONFIG_HOME") || (home + "/.config")
  readonly property string configDir: configHome + "/mutemymike"
  readonly property string configPath: configDir + "/config.json"
  readonly property string pluginId: "mutemymike"
  readonly property string pluginVersion: manifest && manifest.version ? String(manifest.version) : "dev"
  readonly property string pluginDir: manifest && manifest.__sourceDir
    ? String(manifest.__sourceDir)
    : home + "/.config/omarchy/plugins/mutemymike"

  // Settings panel state. The host uses `opened` when routing toggle/hide.
  property bool opened: false
  property bool initialized: false

  property bool pttActive: false
  property bool desiredMuted: true
  property bool micMuted: true
  property bool micKnown: false
  property bool systemMuted: true
  property var lastPttUpMs: 0
  property var lastMuteIssuedMs: 0
  property bool watchdogArmed: false
  property var watchdogStartedMs: 0
  property var watchdogHoldMs: 300000
  property int watchdogRestarts: 0
  readonly property int stalePressWindowMs: 300
  readonly property int muteSettleMs: 400

  property var config: root.defaults()
  property string configError: ""

  property bool overlayVisible: false
  property bool overlayLive: false
  property bool overlayWarning: false
  property string overlayText: "Mic off"

  property bool gateProbeReady: false
  property bool browserRunning: false
  property string detectedBrowser: ""
  property var lastGateProbeMs: 0
  property bool lastGateBlocked: false

  property var lastSource: null
  property string lastError: ""
  property var startedAt: 0

  readonly property var source: Pipewire.defaultAudioSource
  readonly property bool audioReady: !!source
  readonly property string sourceName: source
    ? String(source.description || source.name || "default input")
    : "no input device"
  readonly property string sourceId: source ? String(source.name || "") : ""
  readonly property bool gateAllowed: !config.browserGate || browserRunning

  readonly property bool cornerTop: config.overlayCorner === "top-left" || config.overlayCorner === "top-right"
  readonly property bool cornerLeft: config.overlayCorner === "top-left" || config.overlayCorner === "bottom-left"
  readonly property string barPosition: {
    var barConfig = root.shell && root.shell.barConfig ? root.shell.barConfig : null
    return barConfig && barConfig.position ? String(barConfig.position) : "top"
  }
  readonly property int statusTopGap: Commons.Style.gapsOut
    + (root.barPosition === "top" ? Commons.Style.bar.sizeHorizontal : 0)
  readonly property int statusBottomGap: Commons.Style.gapsOut
    + (root.barPosition === "bottom" ? Commons.Style.bar.sizeHorizontal : 0)

  readonly property var targetScreen: {
    var monitor = Hyprland.focusedMonitor
    var name = monitor ? String(monitor.name || "") : ""
    var screens = Quickshell.screens || []
    for (var i = 0; i < screens.length; i++) {
      if (name && String(screens[i].name || "") === name) return screens[i]
    }
    return screens.length > 0 ? screens[0] : null
  }

  // ---------------------------------------------------------------- config

  function defaults() {
    return {
      hotkey: "Control_R",
      hotkeyDisplay: "Right Ctrl",
      browserGate: true,
      showOverlay: true,
      overlayCorner: "bottom-right",
      overlayDurationMs: 1600,
      failSafeHoldSeconds: 300
    }
  }

  function sanitizeConfig(raw) {
    var fallback = root.defaults()
    var input = raw && typeof raw === "object" && !Array.isArray(raw) ? raw : {}
    var corners = ["top-left", "top-right", "bottom-left", "bottom-right"]
    var duration = Number(input.overlayDurationMs)
    var hold = Number(input.failSafeHoldSeconds)
    return {
      hotkey: typeof input.hotkey === "string" && input.hotkey.trim() !== ""
        ? input.hotkey.trim().slice(0, 96) : fallback.hotkey,
      hotkeyDisplay: typeof input.hotkeyDisplay === "string" && input.hotkeyDisplay.trim() !== ""
        ? input.hotkeyDisplay.trim().slice(0, 48) : fallback.hotkeyDisplay,
      browserGate: input.browserGate === undefined ? fallback.browserGate : input.browserGate === true,
      showOverlay: input.showOverlay === undefined ? fallback.showOverlay : input.showOverlay === true,
      overlayCorner: corners.indexOf(String(input.overlayCorner || "")) !== -1
        ? String(input.overlayCorner) : fallback.overlayCorner,
      overlayDurationMs: isFinite(duration)
        ? Math.max(400, Math.min(10000, Math.round(duration))) : fallback.overlayDurationMs,
      failSafeHoldSeconds: isFinite(hold)
        ? Math.max(10, Math.min(3600, Math.round(hold))) : fallback.failSafeHoldSeconds
    }
  }

  function loadConfig(raw) {
    var text = String(raw || "").trim()
    if (!text) {
      root.config = root.defaults()
      root.configError = ""
      return
    }
    var parsed = null
    try { parsed = JSON.parse(text) } catch (e) {}
    if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
      root.config = root.defaults()
      root.configError = "Config is not valid JSON; using defaults"
      return
    }
    root.config = root.sanitizeConfig(parsed)
    root.configError = ""
  }

  function saveConfig() {
    configFile.setText(JSON.stringify(root.config, null, 2) + "\n")
  }

  function setConfigPatch(patchJson) {
    var patch = null
    try { patch = JSON.parse(String(patchJson || "{}")) } catch (e) {
      return "error: invalid json"
    }
    if (!patch || typeof patch !== "object" || Array.isArray(patch))
      return "error: patch must be an object"

    var merged = {}
    for (var key in root.config) merged[key] = root.config[key]
    for (var patchKey in patch) merged[patchKey] = patch[patchKey]
    root.config = root.sanitizeConfig(merged)
    root.configError = ""
    root.saveConfig()
    return "ok"
  }

  function createDefaultConfig() {
    root.config = root.defaults()
    root.pendingConfigWrite = true
    // FileView can finish loading while later children (mkdirProc) have not
    // been created yet, so defer the write until construction settles.
    Qt.callLater(root.flushDefaultConfig)
  }

  function flushDefaultConfig() {
    if (!root.pendingConfigWrite) return
    mkdirProc.running = true
  }

  property bool pendingConfigWrite: false

  FileView {
    id: configFile
    path: root.configPath
    blockLoading: true
    watchChanges: true
    atomicWrites: true
    printErrors: false
    onLoaded: root.loadConfig(text())
    onLoadFailed: root.createDefaultConfig()
    onFileChanged: reload()
    onSaved: root.configError = ""
    onSaveFailed: function(error) { root.configError = "Could not save config" }
  }

  Process {
    id: mkdirProc
    command: ["mkdir", "-p", root.configDir]
    onExited: function(exitCode) {
      if (!root.pendingConfigWrite) return
      root.pendingConfigWrite = false
      if (exitCode !== 0) {
        root.configError = "Could not create config directory"
        return
      }
      configFile.setText(JSON.stringify(root.config, null, 2) + "\n")
    }
  }

  onConfigChanged: {
    if (!root.initialized) return
    if (!root.config.showOverlay) {
      root.overlayVisible = false
      overlayHideTimer.stop()
    }
  }

  // ---------------------------------------------------------------- audio

  // WirePlumber is the single writer. Quickshell's PwNode model only describes
  // the default source: writes through it are dropped while a node is unbound,
  // and a press must never be lost because the QML object was not ready yet.
  // wpctl is the same local state through a dependency-free path.
  function applyMute(desired) {
    root.desiredMuted = desired
    root.micMuted = desired
    root.enforceMute(desired)
    return true
  }

  Process {
    id: muteEnforcer
    property bool targetMuted: true
    property bool queued: false
    property bool queuedMuted: true
    command: ["wpctl", "set-mute", "@DEFAULT_AUDIO_SOURCE@", muteEnforcer.targetMuted ? "1" : "0"]
    onExited: function(exitCode) {
      if (muteEnforcer.queued) {
        muteEnforcer.queued = false
        muteEnforcer.targetMuted = muteEnforcer.queuedMuted
        muteEnforcer.running = true
        return
      }
      if (exitCode === 0) return
      if (!muteEnforcer.targetMuted) {
        // The unmute never reached WirePlumber. Fail closed instead of showing
        // a live pill while the device is still muted.
        root.pttActive = false
        root.lastPttUpMs = Date.now()
        root.disarmWatchdog()
        root.desiredMuted = true
        root.micMuted = true
        root.lastError = "Could not unmute microphone"
        root.showHint("Unmute failed")
        // Do not start the next process from inside this one's onExited.
        Qt.callLater(function() { root.applyMute(true) })
      } else {
        root.lastError = "Could not mute microphone"
        root.micMuted = root.systemMuted
        root.showHint("Mute failed")
        if (!muteProbe.running) muteProbe.running = true
      }
    }
  }

  function enforceMute(desired) {
    root.lastMuteIssuedMs = Date.now()
    if (muteEnforcer.running) {
      muteEnforcer.queued = true
      muteEnforcer.queuedMuted = desired
      return
    }
    muteEnforcer.targetMuted = desired
    muteEnforcer.running = true
  }

  // The optimistic micMuted keeps the UI instant; this probe is what makes an
  // external unmute fail closed and detects a press whose unmute never landed.
  Process {
    id: muteProbe
    command: ["wpctl", "get-volume", "@DEFAULT_AUDIO_SOURCE@"]
    stdout: StdioCollector {
      waitForEnd: true
      onStreamFinished: root.handleMuteProbe(String(text || ""))
    }
  }

  Timer {
    interval: 1000
    running: true
    repeat: true
    triggeredOnStart: true
    onTriggered: if (!muteProbe.running) muteProbe.running = true
  }

  Timer {
    id: pttMuteGuardTimer
    interval: 700
  }

  function handleMuteProbe(raw) {
    var text = String(raw || "")
    if (!text) return
    var muted = text.indexOf("[MUTED]") !== -1
    root.systemMuted = muted
    root.micKnown = true

    if (root.pttActive) {
      // A probe that started before pttDown can finish after the unmute and
      // still report the old muted state. Ignore it for a moment.
      if (muted && pttMuteGuardTimer.running) return
      if (muted) {
        root.pttActive = false
        root.lastPttUpMs = Date.now()
        root.disarmWatchdog()
        root.desiredMuted = true
        root.micMuted = true
        root.lastError = "Microphone was muted during push-to-talk"
        // Cancel an unmute that may still be in flight so it cannot land after
        // this fail-closed decision.
        root.applyMute(true)
        root.showMuted("Mic off")
      } else {
        root.micMuted = false
        if (root.lastError === "Could not unmute microphone") root.lastError = ""
      }
      return
    }

    if (muted) {
      if (!root.micMuted) root.micMuted = true
      if (root.desiredMuted && root.lastError === "Could not mute microphone") root.lastError = ""
      return
    }

    // Idle and the device is open. Never leave it that way, but give a mute we
    // just issued time to land before reporting the live state.
    if (Date.now() - Number(root.lastMuteIssuedMs || 0) < root.muteSettleMs) return
    if (Date.now() - Number(root.startedAt || 0) > 5000) root.showHint("Mic re-muted")
    root.applyMute(true)
  }

  function muteNow() {
    root.pttActive = false
    root.lastPttUpMs = Date.now()
    root.disarmWatchdog()
    root.applyMute(true)
    root.showMuted("Mic off")
    return "ok"
  }

  function pttDown() {
    if (root.pttActive) return "ok"

    // Hyprland runs the press and release bindings as separate processes. On a
    // very short tap, the release can win the race; a press arriving after it
    // must not unmute with no release left to mute again.
    if (Date.now() - Number(root.lastPttUpMs || 0) < root.stalePressWindowMs) return "ok"

    root.lastGateBlocked = false
    if (root.config.browserGate && !root.browserRunning) {
      root.lastGateBlocked = true
      // Fail closed even if something unmuted the source outside PTT.
      root.applyMute(true)
      root.lastError = "Browser gate: no Chromium browser"
      root.showHint("No Chromium browser")
      return "blocked"
    }

    if (!root.source && !root.micKnown) {
      root.lastError = "No microphone available"
      root.showHint("No microphone")
      return "error"
    }

    root.pttActive = true
    pttMuteGuardTimer.restart()
    root.lastError = ""
    root.applyMute(false)
    root.armWatchdog()
    root.showLive()
    return "ok"
  }

  function pttUp() {
    root.pttActive = false
    root.lastPttUpMs = Date.now()
    root.disarmWatchdog()
    root.applyMute(true)
    root.showMuted("Mic off")
    return "ok"
  }

  function handleSourceChanged() {
    var old = root.lastSource
    if (old && old !== root.source) {
      if (root.pttActive) {
        root.pttActive = false
        root.lastPttUpMs = Date.now()
        root.disarmWatchdog()
        root.showHint("Microphone changed")
      }
      root.micKnown = false
    }
    root.lastSource = root.source

    // Device changes always prefer muted, regardless of the previous state.
    root.pttActive = false
    root.desiredMuted = true
    if (!root.source) {
      root.micMuted = true
      root.lastError = "No microphone available"
      return
    }
    root.applyMute(true)
    if (!muteProbe.running) muteProbe.running = true
  }

  onSourceChanged: {
    if (!root.initialized) {
      root.lastSource = root.source
      return
    }
    root.handleSourceChanged()
  }

  // ------------------------------------------------------- fail-safe watchdog

  // If the shell dies while PTT is held, or a release never arrives, this
  // child mutes the current default source instead of leaving the mic live.
  Process {
    id: watchdog
    command: [
      root.pluginDir + "/bin/ptt-watchdog",
      String(Quickshell.processId),
      String(root.config.failSafeHoldSeconds)
    ]
    onExited: function(exitCode) {
      // disarmWatchdog() clears watchdogArmed before stopping the child, so a
      // normal release never reaches this branch.
      if (!root.pttActive || !root.watchdogArmed) return

      var elapsed = Date.now() - Number(root.watchdogStartedMs || 0)
      if (elapsed >= Number(root.watchdogHoldMs || 300000) - 1000) {
        root.pttActive = false
        root.watchdogArmed = false
        root.watchdogRestarts = 0
        root.lastPttUpMs = Date.now()
        root.desiredMuted = true
        root.micMuted = true
        root.lastError = exitCode === 0
          ? "Microphone released by fail-safe"
          : "Fail-safe could not mute the microphone"
        root.showHint(exitCode === 0 ? "Fail-safe muted" : "Fail-safe mute failed")
        root.applyMute(true)
        return
      }

      // The helper exited before its deadline. Replace it so the press stays
      // guarded, but fail closed if it keeps dying (missing or broken helper).
      if (root.watchdogRestarts < 5) {
        root.watchdogRestarts += 1
        watchdogRestartTimer.restart()
      } else {
        root.pttActive = false
        root.lastPttUpMs = Date.now()
        root.disarmWatchdog()
        root.lastError = "Fail-safe helper is not running"
        root.showHint("Fail-safe unavailable")
        root.applyMute(true)
      }
    }
  }

  Timer {
    id: watchdogRestartTimer
    interval: 80
    onTriggered: {
      if (!root.pttActive || !root.watchdogArmed || watchdog.running) return
      root.watchdogStartedMs = Date.now()
      watchdog.running = true
    }
  }

  function armWatchdog() {
    root.watchdogArmed = true
    root.watchdogRestarts = 0
    root.watchdogStartedMs = Date.now()
    root.watchdogHoldMs = Number(root.config.failSafeHoldSeconds || 300) * 1000
    if (watchdog.running) {
      // A previous child is still winding down. onExited/restartTimer brings
      // up a fresh one; never leave a press without a watchdog.
      watchdog.running = false
      watchdogRestartTimer.restart()
      return
    }
    watchdog.running = true
  }

  function disarmWatchdog() {
    root.watchdogArmed = false
    root.watchdogRestarts = 0
    watchdogRestartTimer.stop()
    if (watchdog.running) watchdog.running = false
  }

  // --------------------------------------------------------------- browser gate

  // Chromium-family process names. Linux comm is capped at 15 characters, so
  // long names are matched by their truncated forms as well.
  Process {
    id: gateProbe
    command: ["bash", "-c", "ps -eo comm= | awk '{ n=$1; if (n ~ /^(brave(-browser)?|brave-browser-b|chrome|chromium(-browse)?|google-chrome(-s)?|msedge|microsoft-edge-?|vivaldi(-bin)?|opera(-gx)?)$/) { print n; exit } }'"]
    stdout: StdioCollector {
      waitForEnd: true
      onStreamFinished: {
        var name = String(text || "").trim()
        root.detectedBrowser = name
        root.browserRunning = name !== ""
        root.gateProbeReady = true
        root.lastGateProbeMs = Date.now()
      }
    }
    onExited: function(exitCode) {
      if (exitCode !== 0 && !root.gateProbeReady) {
        root.detectedBrowser = ""
        root.browserRunning = false
        root.gateProbeReady = true
        root.lastGateProbeMs = Date.now()
      }
    }
  }

  Timer {
    interval: 2000
    running: true
    repeat: true
    triggeredOnStart: true
    onTriggered: if (!gateProbe.running) gateProbe.running = true
  }

  // ---------------------------------------------------------------- overlay

  function showLive() {
    root.overlayLive = true
    root.overlayWarning = false
    root.overlayText = "Mic on"
    overlayHideTimer.stop()
    root.overlayVisible = root.config.showOverlay && !root.opened
  }

  function showMuted(message) {
    root.overlayLive = false
    root.overlayWarning = false
    root.overlayText = message || "Mic off"
    if (!root.config.showOverlay || root.opened) {
      root.overlayVisible = false
      overlayHideTimer.stop()
      return
    }
    root.overlayVisible = true
    overlayHideTimer.restart()
  }

  function showHint(message) {
    root.overlayLive = false
    root.overlayWarning = true
    root.overlayText = message
    if (!root.config.showOverlay || root.opened) {
      root.overlayVisible = false
      overlayHideTimer.stop()
      return
    }
    root.overlayVisible = true
    overlayHideTimer.restart()
  }

  Timer {
    id: overlayHideTimer
    interval: root.config.overlayDurationMs
    onTriggered: if (!root.overlayLive) root.overlayVisible = false
  }

  Timer {
    id: startupOverlayTimer
    interval: 800
    onTriggered: {
      // Never advertise "live" at startup. The product starts muted, and a
      // probe that was in flight may still describe the previous state.
      if (root.pttActive) return
      root.showMuted("Mic off")
    }
  }

  Timer {
    id: sourceStartTimer
    interval: 500
    repeat: true
    onTriggered: {
      root.lastSource = root.source
      root.applyMute(true)
      stop()
    }
  }

  // ---------------------------------------------------------------- actions

  function statusObject() {
    return {
      ok: true,
      plugin: root.pluginId,
      version: root.pluginVersion,
      muted: root.micMuted,
      systemMuted: root.systemMuted,
      micKnown: root.micKnown,
      audioReady: root.audioReady,
      source: root.sourceName,
      sourceId: root.sourceId,
      pttActive: root.pttActive,
      desiredMuted: root.desiredMuted,
      gate: {
        enabled: root.config.browserGate,
        ready: root.gateProbeReady,
        browser: root.detectedBrowser,
        browserRunning: root.browserRunning,
        allowed: root.gateAllowed,
        blocked: root.lastGateBlocked,
        lastProbeMs: root.lastGateProbeMs
      },
      overlay: {
        enabled: root.config.showOverlay,
        visible: root.overlayVisible,
        corner: root.config.overlayCorner,
        durationMs: root.config.overlayDurationMs
      },
      hotkey: root.config.hotkeyDisplay,
      hotkeyCombo: root.config.hotkey,
      failSafeHoldSeconds: root.config.failSafeHoldSeconds,
      error: root.lastError,
      configError: root.configError,
      config: root.config,
      screen: root.targetScreen ? String(root.targetScreen.name || "") : ""
    }
  }

  // `omarchy-shell shell call <id> <method>` resolves methods on this Item
  // (shell.qml callIfLoaded), while direct `omarchy-shell <id> <method>` goes
  // through the IpcHandler below. Keep both entry points working.
  function ping() { return "ok" }

  function status() { return JSON.stringify(root.statusObject()) }

  function mute() { return root.muteNow() }

  function settings() { return JSON.stringify(root.config) }

  function probeGate() {
    if (!gateProbe.running) gateProbe.running = true
    return JSON.stringify({
      ready: root.gateProbeReady,
      browser: root.detectedBrowser,
      running: root.browserRunning
    })
  }

  function showOverlay() {
    if (root.micMuted) root.showMuted("Mic off")
    else root.showLive()
    return "ok"
  }

  function version() { return root.pluginVersion }

  function requestClose() {
    if (root.shell && typeof root.shell.hide === "function") root.shell.hide(root.pluginId)
    else root.opened = false
  }

  function open(payloadJson) {
    root.opened = true
  }

  function close() {
    root.opened = false
  }

  function openSettings() {
    if (root.opened) return "ok"
    if (root.shell && typeof root.shell.summon === "function") {
      if (root.shell.summon(root.pluginId, "{}")) return "ok"
    }
    root.opened = true
    return "ok"
  }

  function closeSettings() {
    if (root.opened) root.requestClose()
    return "ok"
  }

  onOpenedChanged: {
    if (!root.initialized) return
    if (root.opened) {
      root.overlayVisible = false
      overlayHideTimer.stop()
      settingsFocusTimer.restart()
    }
  }

  Component.onCompleted: {
    root.startedAt = Date.now()
    root.initialized = true
    root.lastSource = root.source
    sourceStartTimer.start()
    startupOverlayTimer.start()
    root.applyMute(true)
  }

  Component.onDestruction: {
    // Best-effort fail-closed. The watchdog covers hard kills.
    try { root.disarmWatchdog() } catch (e) {}
    try { Quickshell.execDetached(["wpctl", "set-mute", "@DEFAULT_AUDIO_SOURCE@", "1"]) } catch (e) {}
  }

  IpcHandler {
    target: "mutemymike"

    function ping(): string { return root.ping() }

    function status(): string { return root.status() }

    function pttDown(): string { return root.pttDown() }

    function pttUp(): string { return root.pttUp() }

    function mute(): string { return root.mute() }

    function setConfig(patchJson: string): string { return root.setConfigPatch(patchJson) }

    function settings(): string { return root.settings() }

    function openSettings(): string { return root.openSettings() }

    function closeSettings(): string { return root.closeSettings() }

    function probeGate(): string { return root.probeGate() }

    function showOverlay(): string { return root.showOverlay() }

    function version(): string { return root.version() }
  }

  // ------------------------------------------------------------ status pill

  // A small surface anchored to one corner. The window itself is exactly the
  // size of the pill, so Quickshell never creates a full-screen overlay (and
  // the empty input mask keeps the whole surface click-through).
  PanelWindow {
    id: statusWindow
    visible: root.overlayVisible && root.config.showOverlay
    screen: root.targetScreen
    anchors {
      top: root.cornerTop
      bottom: !root.cornerTop
      left: root.cornerLeft
      right: !root.cornerLeft
    }
    margins {
      top: root.cornerTop ? root.statusTopGap : 0
      bottom: root.cornerTop ? 0 : root.statusBottomGap
      left: root.cornerLeft ? Commons.Style.gapsOut : 0
      right: root.cornerLeft ? 0 : Commons.Style.gapsOut
    }
    implicitWidth: pillRow.implicitWidth + Commons.Style.space(34)
    implicitHeight: pillRow.implicitHeight + Commons.Style.space(20)
    color: "transparent"
    WlrLayershell.namespace: "mutemymike-status"
    WlrLayershell.layer: WlrLayer.Overlay
    WlrLayershell.keyboardFocus: WlrKeyboardFocus.None
    exclusionMode: ExclusionMode.Ignore
    mask: Region {}

    Rectangle {
      id: pill
      anchors.fill: parent
      radius: height / 2
      color: root.overlayLive ? Commons.Color.accent : Commons.Color.popups.background
      border.width: 1
      border.color: root.overlayLive ? Commons.Color.accent : Commons.Color.popups.border

      Row {
        id: pillRow
        anchors.centerIn: parent
        spacing: Commons.Style.space(9)
        Rectangle {
          width: Commons.Style.space(10)
          height: width
          radius: width / 2
          anchors.verticalCenter: parent.verticalCenter
          color: root.overlayLive
            ? Commons.Color.background
            : (root.overlayWarning ? Commons.Color.urgent : Commons.Color.muted)
        }
        Text {
          anchors.verticalCenter: parent.verticalCenter
          text: root.overlayText
          textFormat: Text.PlainText
          font.family: Commons.Style.font.family
          font.pixelSize: Commons.Style.font.subtitle
          font.bold: true
          color: root.overlayLive ? Commons.Color.background : Commons.Color.popups.text
        }
      }
    }
  }

  // -------------------------------------------------------------- settings

  PanelWindow {
    id: settingsWindow
    visible: root.opened
    screen: root.targetScreen
    anchors { top: true; bottom: true; left: true; right: true }
    color: "transparent"
    WlrLayershell.namespace: "mutemymike-settings"
    WlrLayershell.layer: WlrLayer.Overlay
    WlrLayershell.keyboardFocus: WlrKeyboardFocus.Exclusive
    exclusionMode: ExclusionMode.Ignore

    Rectangle {
      anchors.fill: parent
      color: Commons.Color.menu.scrim
    }

    MouseArea {
      anchors.fill: parent
      onClicked: root.requestClose()
    }

    Rectangle {
      id: settingsCard
      width: Math.min(Commons.Style.space(460), settingsWindow.width - Commons.Style.space(48))
      height: settingsColumn.implicitHeight + Commons.Style.space(44)
      anchors.centerIn: parent
      radius: Commons.Style.cornerRadius
      color: Commons.Color.popups.background
      border.width: 1
      border.color: Commons.Color.popups.border

      MouseArea { anchors.fill: parent; onClicked: {} }

      Column {
        id: settingsColumn
        width: parent.width - Commons.Style.space(44)
        anchors.horizontalCenter: parent.horizontalCenter
        anchors.top: parent.top
        anchors.topMargin: Commons.Style.space(22)
        spacing: Commons.Style.space(12)

        // Header
        Item {
          width: parent.width
          height: headerColumn.implicitHeight
          Column {
            id: headerColumn
            width: parent.width - headerClose.width - Commons.Style.space(16)
            spacing: Commons.Style.space(2)
            Text {
              text: "MuteMyMike"
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.heading
              font.bold: true
              color: Commons.Color.popups.text
            }
            Text {
              text: "Hold " + root.config.hotkeyDisplay + " to talk. Release to mute."
              width: parent.width
              wrapMode: Text.Wrap
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.bodySmall
              color: Commons.Color.muted
            }
          }
          ActionButton {
            id: headerClose
            anchors.right: parent.right
            anchors.top: parent.top
            label: "Close"
            onClicked: root.requestClose()
          }
        }

        // Live status
        Rectangle {
          width: parent.width
          height: statusRow.implicitHeight + Commons.Style.space(20)
          radius: Commons.Style.cornerRadius
          color: Commons.Util.alpha(Commons.Color.foreground, 0.04)
          border.width: 1
          border.color: Commons.Util.alpha(Commons.Color.foreground, 0.08)

          Row {
            id: statusRow
            anchors.left: parent.left
            anchors.right: parent.right
            anchors.verticalCenter: parent.verticalCenter
            anchors.leftMargin: Commons.Style.space(12)
            anchors.rightMargin: Commons.Style.space(12)
            spacing: Commons.Style.space(10)

            Rectangle {
              width: Commons.Style.space(10)
              height: width
              radius: width / 2
              anchors.verticalCenter: parent.verticalCenter
              color: root.micMuted
                ? Commons.Color.muted
                : (root.lastError ? Commons.Color.urgent : Commons.Color.accent)
            }

            Column {
              width: parent.width - Commons.Style.space(10) - Commons.Style.space(10)
              anchors.verticalCenter: parent.verticalCenter
              spacing: Commons.Style.space(1)
              Text {
                text: root.micMuted
                  ? "Microphone muted"
                  : (root.pttActive ? "Microphone live — talking" : "Microphone live")
                font.family: Commons.Style.font.family
                font.pixelSize: Commons.Style.font.subtitle
                font.bold: true
                color: Commons.Color.popups.text
              }
              Text {
                width: parent.width
                text: root.audioReady ? root.sourceName : "No input device"
                elide: Text.ElideRight
                font.family: Commons.Style.font.family
                font.pixelSize: Commons.Style.font.caption
                color: Commons.Color.muted
              }
            }
          }
        }

        // Browser gate
        Item {
          width: parent.width
          height: Math.max(gateText.implicitHeight, gateToggle.height)
          Column {
            id: gateText
            width: parent.width - gateToggle.width - Commons.Style.space(16)
            spacing: Commons.Style.space(2)
            Text {
              text: "Browser gate"
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.subtitle
              font.bold: true
              color: Commons.Color.popups.text
            }
            Text {
              width: parent.width
              text: "Only unmute while Chrome, Chromium, Brave, Edge, Vivaldi, or Opera is running."
              wrapMode: Text.Wrap
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.caption
              color: Commons.Color.muted
            }
          }
          ToggleSwitch {
            id: gateToggle
            anchors.right: parent.right
            anchors.verticalCenter: parent.verticalCenter
            checked: root.config.browserGate
            onToggled: root.setConfigPatch(JSON.stringify({ browserGate: !root.config.browserGate }))
          }
        }

        // Status pill
        Item {
          width: parent.width
          height: Math.max(overlayText.implicitHeight, overlayToggle.height)
          Column {
            id: overlayText
            width: parent.width - overlayToggle.width - Commons.Style.space(16)
            spacing: Commons.Style.space(2)
            Text {
              text: "Status pill"
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.subtitle
              font.bold: true
              color: Commons.Color.popups.text
            }
            Text {
              width: parent.width
              text: "Show the muted / live indicator while the gate is active."
              wrapMode: Text.Wrap
              font.family: Commons.Style.font.family
              font.pixelSize: Commons.Style.font.caption
              color: Commons.Color.muted
            }
          }
          ToggleSwitch {
            id: overlayToggle
            anchors.right: parent.right
            anchors.verticalCenter: parent.verticalCenter
            checked: root.config.showOverlay
            onToggled: root.setConfigPatch(JSON.stringify({ showOverlay: !root.config.showOverlay }))
          }
        }

        // Pill corner
        Column {
          width: parent.width
          visible: root.config.showOverlay
          spacing: Commons.Style.space(7)
          Text {
            text: "Pill corner"
            font.family: Commons.Style.font.family
            font.pixelSize: Commons.Style.font.bodySmall
            color: Commons.Color.muted
          }
          Row {
            spacing: Commons.Style.space(6)
            ChoiceChip {
              label: "Top left"
              selected: root.config.overlayCorner === "top-left"
              onClicked: root.setConfigPatch(JSON.stringify({ overlayCorner: "top-left" }))
            }
            ChoiceChip {
              label: "Top right"
              selected: root.config.overlayCorner === "top-right"
              onClicked: root.setConfigPatch(JSON.stringify({ overlayCorner: "top-right" }))
            }
            ChoiceChip {
              label: "Bottom left"
              selected: root.config.overlayCorner === "bottom-left"
              onClicked: root.setConfigPatch(JSON.stringify({ overlayCorner: "bottom-left" }))
            }
            ChoiceChip {
              label: "Bottom right"
              selected: root.config.overlayCorner === "bottom-right"
              onClicked: root.setConfigPatch(JSON.stringify({ overlayCorner: "bottom-right" }))
            }
          }
        }

        // Pill duration
        Column {
          width: parent.width
          visible: root.config.showOverlay
          spacing: Commons.Style.space(7)
          Text {
            text: "Pill duration after muting"
            font.family: Commons.Style.font.family
            font.pixelSize: Commons.Style.font.bodySmall
            color: Commons.Color.muted
          }
          Row {
            spacing: Commons.Style.space(6)
            ChoiceChip {
              label: "1s"
              selected: root.config.overlayDurationMs === 1000
              onClicked: root.setConfigPatch(JSON.stringify({ overlayDurationMs: 1000 }))
            }
            ChoiceChip {
              label: "1.6s"
              selected: root.config.overlayDurationMs === 1600
              onClicked: root.setConfigPatch(JSON.stringify({ overlayDurationMs: 1600 }))
            }
            ChoiceChip {
              label: "2.5s"
              selected: root.config.overlayDurationMs === 2500
              onClicked: root.setConfigPatch(JSON.stringify({ overlayDurationMs: 2500 }))
            }
            ChoiceChip {
              label: "4s"
              selected: root.config.overlayDurationMs === 4000
              onClicked: root.setConfigPatch(JSON.stringify({ overlayDurationMs: 4000 }))
            }
          }
        }

        Text {
          width: parent.width
          visible: root.configError !== ""
          text: root.configError
          wrapMode: Text.Wrap
          font.family: Commons.Style.font.family
          font.pixelSize: Commons.Style.font.caption
          color: Commons.Color.urgent
        }

        // Footer
        Item {
          width: parent.width
          height: footerRow.height
          Row {
            id: footerRow
            anchors.right: parent.right
            spacing: Commons.Style.space(8)
            ActionButton {
              visible: !root.micMuted
              label: "Mute now"
              primary: true
              onClicked: root.muteNow()
            }
            ActionButton {
              label: "Edit keybinding"
              onClicked: {
                root.requestClose()
                Quickshell.execDetached(["omarchy-launch-editor", root.configHome + "/hypr/bindings.lua"])
              }
            }
            ActionButton {
              label: "Close"
              onClicked: root.requestClose()
            }
          }
        }

        Text {
          width: parent.width
          text: "Change the key from a terminal: mutemymike bind \"SUPER + SHIFT + M\". Settings are saved to ~/.config/mutemymike/config.json."
          wrapMode: Text.Wrap
          font.family: Commons.Style.font.family
          font.pixelSize: Commons.Style.font.caption
          color: Commons.Color.muted
        }

        Text {
          width: parent.width
          text: "MuteMyMike " + root.pluginVersion + " · local only · no network"
          font.family: Commons.Style.font.family
          font.pixelSize: Commons.Style.font.caption
          color: Commons.Util.alpha(Commons.Color.foreground, 0.45)
        }
      }
    }

    Item {
      id: settingsKeyCatcher
      anchors.fill: parent
      focus: root.opened
      Keys.onPressed: function(event) {
        if (event.key === Qt.Key_Escape) {
          root.requestClose()
          event.accepted = true
        }
      }
    }

    Timer {
      id: settingsFocusTimer
      interval: 80
      onTriggered: settingsKeyCatcher.forceActiveFocus()
    }
  }

  // ---------------------------------------------------------- small controls

  component ActionButton: Rectangle {
    id: button
    property string label: ""
    property bool primary: false
    signal clicked()

    implicitWidth: buttonLabel.implicitWidth + Commons.Style.space(26)
    implicitHeight: Commons.Style.space(34)
    radius: Commons.Style.cornerRadius
    color: button.primary
      ? (buttonMouse.containsMouse ? Qt.lighter(Commons.Color.accent, 1.12) : Commons.Color.accent)
      : (buttonMouse.containsMouse ? Commons.Util.alpha(Commons.Color.foreground, 0.08) : "transparent")
    border.width: button.primary ? 0 : 1
    border.color: Commons.Color.popups.border

    Text {
      id: buttonLabel
      anchors.centerIn: parent
      text: button.label
      textFormat: Text.PlainText
      font.family: Commons.Style.font.family
      font.pixelSize: Commons.Style.font.bodySmall
      font.bold: button.primary
      color: button.primary ? Commons.Color.background : Commons.Color.popups.text
    }

    MouseArea {
      id: buttonMouse
      anchors.fill: parent
      hoverEnabled: true
      cursorShape: Qt.PointingHandCursor
      onClicked: button.clicked()
    }
  }

  component ToggleSwitch: Rectangle {
    id: toggle
    property bool checked: false
    signal toggled()

    implicitWidth: Commons.Style.space(44)
    implicitHeight: Commons.Style.space(24)
    radius: height / 2
    color: toggle.checked ? Commons.Color.accent : "transparent"
    border.width: 1
    border.color: toggle.checked ? Commons.Color.accent : Commons.Util.alpha(Commons.Color.foreground, 0.35)

    Rectangle {
      width: Commons.Style.space(16)
      height: width
      radius: width / 2
      y: (toggle.height - height) / 2
      x: toggle.checked ? toggle.width - width - Commons.Style.space(4) : Commons.Style.space(4)
      color: toggle.checked ? Commons.Color.background : Commons.Util.alpha(Commons.Color.foreground, 0.55)
      Behavior on x { NumberAnimation { duration: 120; easing.type: Easing.OutCubic } }
    }

    MouseArea {
      anchors.fill: parent
      cursorShape: Qt.PointingHandCursor
      onClicked: toggle.toggled()
    }
  }

  component ChoiceChip: Rectangle {
    id: chip
    property string label: ""
    property bool selected: false
    signal clicked()

    implicitWidth: chipLabel.implicitWidth + Commons.Style.space(18)
    implicitHeight: Commons.Style.space(28)
    radius: Commons.Style.cornerRadius
    color: chip.selected
      ? Commons.Util.alpha(Commons.Color.accent, 0.16)
      : (chipMouse.containsMouse ? Commons.Util.alpha(Commons.Color.foreground, 0.06) : "transparent")
    border.width: 1
    border.color: chip.selected
      ? Commons.Color.accent
      : Commons.Util.alpha(Commons.Color.foreground, 0.16)

    Text {
      id: chipLabel
      anchors.centerIn: parent
      text: chip.label
      textFormat: Text.PlainText
      font.family: Commons.Style.font.family
      font.pixelSize: Commons.Style.font.caption
      color: chip.selected ? Commons.Color.accent : Commons.Color.popups.text
    }

    MouseArea {
      id: chipMouse
      anchors.fill: parent
      hoverEnabled: true
      cursorShape: Qt.PointingHandCursor
      onClicked: chip.clicked()
    }
  }
}
