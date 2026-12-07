# Technical Specification — FlowClone Windows

## Stack
Recon first. Prefer a small native Windows stack:
- C#/.NET 8+ with WPF or WinUI 3; NAudio or Windows Core Audio APIs are reasonable for endpoint enumeration/capture.
- Tauri 2 + Rust only if the team can implement hooks/audio reliably.
- Avoid Electron without a concrete reason.
Choose one stack and record trade-offs in ARCHITECTURE_DECISION.md.

## Components
HotkeyManager; AudioDeviceService; AudioRecorder; OpenRouterClient; DictationFormatter; TextInsertionService; SettingsStore; SecretStore; TrayService; RecordingOverlay; SettingsWindow.

## Hotkey
RegisterHotKey normally expects modifier combinations; bare Right Alt needs a carefully implemented low-level keyboard hook or Raw Input. Do not consume Alt when idle. Ignore key-repeat; handle key-up, stuck-key recovery, cancellation, focus/session changes and shutdown cleanup. Provide Ctrl+Shift+Space fallback. No keyboard driver.

## Audio
Use Windows Core Audio endpoint IDs, not display names alone. Handle default endpoint changes, unplug/replug, disabled devices, Bluetooth changes and sample-rate/channel conversion. Show the actual active mic; never silently switch.

## OpenRouter
Before coding, verify from current official docs/model page: exact model slug; native audio input; exact chat/completions payload; codec/container/sample rate; duration/size limits; response schema; pricing/provider availability. Do not assume `input_audio` or any JSON shape without checking. Use documented endpoint (commonly https://openrouter.ai/api/v1/chat/completions) only after verification.
One request per recording if possible; concise stable system prompt; no conversation history by default; bounded timeout/cancellation; limited transient retries; redact errors. One known-good default model; no multi-model cascade in v1.

## Formatting policy
Preserve meaning/facts. Correct grammar/punctuation without summarising. Remove non-semantic fillers and abandoned fragments; keep meaningful discourse markers/repetition. For “4 pm, actually 3 pm”, use 3 pm. Preserve names, acronyms, numbers, technical terms, code and code-switching. Interpret spoken punctuation only when clearly a command. Convert explicit sequences to lists only when distinct items exist. Never invent unclear words. Output only final text.

## Insertion
Capture foreground target at recording start; validate before insertion. Clipboard + paste is broad but not universal. Use Unicode; preserve/restore clipboard when reliable; handle contention. If focus changes, do not paste elsewhere—show Copy. Never press Enter. Avoid secure/password fields where detectable.

## Security/data
Credential Manager or DPAPI for API key. Settings contain no secrets. Audio temporary and deleted after processing. No history/telemetry by default. HTTPS, timeouts, size limits. Never log raw audio, transcripts, auth headers or request bodies.

## Packaging
Select MSIX/MSI/installer/portable after stack decision. Clean install/uninstall, versioning, documented supported OS and permissions. Normal use should not require admin.
