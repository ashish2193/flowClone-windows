# Architecture Decision — FlowClone Windows

Status: accepted (recon: 2026-11-04). Supersedes nothing (new project).

## Environment (measured)
- Windows 11 Home 25H2, build 10.0.26200, x64.
- .NET SDK 10.0.403, WPF templates present. MSBuild 18.9.
- NuGet and `openrouter.ai` reachable. No git installed.
- Audio endpoints present: Intel Smart Sound mic array, two USB PnP Sound Devices, USB 2.0 Camera mic, Jabra EVOLVE 20 (headset + mic), plus several disconnected endpoints.
- `Open router API.txt` contains a key (`sk-or-v1-…`, 73 chars). `/api/v1/key` accepted it (limit $3.00, $0.0206 used at recon). The key is treated as a secret: it is never read into app code, settings, tests or logs.

## Decision
**C# / .NET 10 (net10.0-windows) + WPF + NAudio 3.3.0 (WASAPI)**, x64, self-contained publish, portable ZIP with install script.

Rationale:
- Native Win32 access needed for low-level keyboard hook, foreground/caret capture, SendInput, Credential Manager — all first-class in .NET.
- WPF gives a composited, DPI-aware UI with cheap always-on-top, non-activating windows.
- NAudio wraps WASAPI endpoint enumeration, shared-mode capture, resampling and device notifications; no driver, no admin.
- Avoids Electron/Tauri runtime weight and Rust-specific hook/audio risk.

Rejected: WinUI 3 (packaging/runtime friction, no gain for a tray utility), Electron (size/memory), Tauri (needs two runtimes for hook + audio, higher risk), local Whisper (out of scope v1).

## Components
`HotkeyManager` (LowLevelKeyboardHook + HotkeyStateMachine) · `AudioDeviceService` (MMDeviceEnumerator + IMMNotificationClient) · `AudioRecorder` (WASAPI) · `OpenRouterClient` · `DictationPrompts` · `TextInsertionService` · `SettingsStore` · `SecretStore` (Credential Manager) · `TrayService` (WinForms NotifyIcon) · `OverlayWindow` · `SettingsWindow`.

## Hotkey
- Single global `WH_KEYBOARD_LL` hook, filters injected events, tracks key-down state to ignore auto-repeat.
- Default hotkey is **bare Right Alt**. Because it is a modifier, `RegisterHotKey` cannot express it. The hook consumes Right Alt down/up while it is the configured hotkey so the app menu bar is not triggered; Left Alt is never touched.
- If another non-modifier key is pressed while Right Alt is held, the gesture is reclassified as an Alt chord: recording is cancelled instead of producing a stray clip. Limitation: Right-Alt menu chords are consumed while Right Alt is the hotkey (Left Alt still works). Documented in README.
- Chords (e.g. Ctrl+Shift+Space fallback) are matched by the same hook with exact modifier equality; a temporary `RegisterHotKey` probe reports conflicts in settings.
- Tap (<250 ms) is discarded: accidental Alt taps never upload audio. Toggle mode starts on press and stops on the next press. Shutdown, stuck keys and focus loss cancel cleanly.

## Audio
- Endpoints enumerated through Core Audio (`MMDeviceEnumerator`) and persisted by endpoint ID, never by display name. "System default" resolves `Role.Console` at capture time and is stored as a null ID.
- Capture is shared-mode WASAPI at the device mix format, held in memory, downmixed/resampled to 16 kHz mono PCM16 in a WAV container (`WdlResamplingSampleProvider` managed path). No temp audio file is ever written.
- Device arrival/removal/default-change notifications refresh the list. If the active endpoint disappears mid-recording, capture stops with an error; the app never switches device silently.
- Silence gate (peak < -45 dBFS) and 120 s / 12 MB caps bound requests.

## OpenRouter (verified from official sources, 2026-11-04)
- Default model `google/gemini-3.1-flash-lite` (canonical `…‑20260507`). Models API: input modalities `text,image,video,file,audio`, output `text`. Endpoints include `/api/v1/chat/completions` and `/api/v1/responses`.
- Chat Completions audio content part, from the published OpenAPI schema: `{"type":"input_audio","input_audio":{"data":"<base64>","format":"wav"}}`. WAV/MP3 are the documented formats for `/api/v1/responses`; chat completions forwards provider formats such as `wav`.
- Pricing (per token): prompt $0.00000025, completion $0.0000015, audio input $0.0000005. 1M context. Optional reasoning (can be `none`).
- One `POST /v1/chat/completions` per recording: system prompt (formatting mode) + user audio. `temperature: 0`, bounded `max_tokens`, 60 s timeout, one transient retry. No history, no second cleanup call.
- Alternate verified-audio model exposed in settings: `google/gemini-3.5-flash-lite`.
- A billable end-to-end request is only run with explicit user approval. Done 2026-11-04: 200 OK, 2.2 s, 671 prompt / 30 completion / 276 audio tokens, $0.000282. The first attempt kept both sides of "4 pm, actually 3 pm"; the correction rule was strengthened and the fix verified on both Gemini models. 3.1 Flash Lite remains default (no mandatory reasoning, slightly faster).
- Text-only models in the user's OpenRouter allow-list (DeepSeek, GLM, Qwen text) cannot accept audio. Transcription-only models (Whisper, Scribe, Voxtral Transcribe, Qwen ASR, Gemini Transcribe) return raw text and would require a second formatting request, which v1 avoids. They are therefore not listed.
- Live testing showed both Gemini models invent meeting-like sentences for pure silence and low noise, even with an explicit empty-response rule. A local VAD gate is therefore mandatory before upload: frame peak > -38 dBFS, at least 100 ms of active frames, frame peak − mean > 2 dB and zero-crossing rate < 0.35. Prompt examples were removed because the model echoed them. A future v2 can use a dedicated STT model (Scribe/Whisper) as the speech gate plus a text formatter, at the cost of a second request.

## Formatting (added after the formatting-quality review)
- One request still performs transcription + formatting; no second formatter call.
- Prompt now defines enumeration patterns (first/second/third, firstly/secondly, first one/second one, one/two/three, first thing/second thing, another point/additionally/finally), a colon introduction, lead-in removal, numbered-vs-bulleted lists, prose protection and grammar correction.
- Verbatim mode overrides list conversion. Semantic markers (however, but, because) are kept; only structural lead-ins are dropped.
- Output normalisation adds one blank line between a colon introduction and a list, and converts line endings to CRLF. Content is not stripped.
- Evidence: `FORMATTING_REGRESSION.md` (10 live audio cases + 1 text-only Hindi-English case).

## Text insertion
- Capture foreground HWND + UI-thread focus HWND at recording start.
- Before insertion re-check the same foreground/focus; if changed, never paste elsewhere — show the text with Copy.
- Unicode clipboard + `SendInput` Ctrl+V, prior clipboard restored best-effort; UIA `IsPassword` check (bounded) blocks secure fields. Enter is never sent.

## Security
- API key in Windows Credential Manager (`CredWrite`/`CredRead`, generic, per-user), never in settings or logs.
- Settings are plain JSON with no secrets. Logger redacts `sk-or-*`/Bearer values and never records audio, prompts, transcripts or bodies. HTTPS only. No telemetry, no history.

## Packaging
Self-contained `win-x64` publish + ZIP + per-user `install.ps1`/`uninstall.ps1` (Start Menu shortcut, no admin). Installer technology can be revisited once signing is available.

## Risks
- LLM transcription (not a dedicated STT model) may paraphrase; mitigated by strict prompt, temperature 0, and a manual corpus review.
- Bare Right Alt conflicts with AltGr layouts and Right-Alt menu chords; documented, configurable, fallback provided.
- Elevated apps/secure desktop/games may ignore hooks and SendInput; documented as limitation.
