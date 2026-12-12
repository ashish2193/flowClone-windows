# Test Results — FlowClone Windows

Date: 2026-11-06. Machine: Windows 11 Home 25H2, build 10.0.26200, x64, .NET SDK 10.0.403.

## Automated

| Check | Command | Result |
|---|---|---|
| Release build (solution) | `dotnet build FlowClone.slnx -c Release` | Succeeded, 0 warnings, 0 errors |
| Unit + integration tests | `dotnet test src\FlowClone.Tests\FlowClone.Tests.csproj -c Debug` | **137 passed, 0 failed** (2026-12-07: added extended-key and insertion tests) |
| Round-1 benchmark rerun | `BENCHMARK_REPORT_V2.md` | 30/30 live recordings, 0 failures, $0.02609, 2.72 s mean; 5/5 negative cases pass |
| Formatting regression | `FORMATTING_REGRESSION.md` | 11 cases (10 live audio + 1 text-only), all pass |
| Release package | `.\scripts\publish.ps1` | `dist\FlowClone-1.0.0-win-x64.zip`, 65.1 MB |
| Install / uninstall scripts | `install.ps1`, `uninstall.ps1` from the extracted ZIP | Installed to `%LOCALAPPDATA%\Programs\FlowClone`, Start Menu shortcut created, app started; uninstall removed both and kept local data when asked to |

Coverage includes: hotkey state machine (hold/toggle/repeat/tap/escape/chord/stuck/shutdown), OpenRouter payload and response parsing (success, 401, 500 retry, 429 retry-after, timeout, cancellation, redaction, empty transcript, oversize, unsupported model), settings round-trip/corruption/sanitisation/no secrets, prompt rules, sanitizer, WAV analysis and 48 kHz stereo→16 kHz mono conversion, target matcher policy, Credential Manager round-trip, Core Audio endpoint enumeration/resolution, microphone muted/0%-volume preflight decisions, and the Win32 `INPUT` struct size.

## Live OpenRouter verification (billable, user-approved)

Synthesized speech: “FlowClone live test. The meeting is at 4 pm, actually 3 pm. Ask Priya to send the quarterly report by Friday.” WAV, 486,552 bytes.

| Model | Status | Latency | Prompt / completion / audio tokens | Cost | Output |
|---|---|---|---|---|---|
| `google/gemini-3.1-flash-lite` (first prompt) | 200 | 3.1 s | 580 / 40 / 276 | $0.000274 | Kept **both** “4:00 p.m.” and “3:00 p.m.” |
| `google/gemini-3.1-flash-lite` (revised prompt) | 200 | 2.2 s | 671 / 30 / 276 | $0.000282 | “Flowclone live test. The meeting is at 3:00 p.m. Ask Priya to send the quarterly report by Friday.” |
| `google/gemini-3.5-flash-lite` (revised prompt) | 200 | 2.4 s | 671 / 29 / 276 | $0.000274 | “Flow-clone live test. The meeting is at 3:00 p.m. Ask Priya to send the quarterly report by Friday.” |

The first call exposed a prompt weakness (both sides of the self-correction kept). The correction rule was strengthened and re-verified; both models now reduce “4 pm, actually 3 pm” to 3:00 p.m. Default remains 3.1 Flash Lite (no mandatory reasoning, slightly faster). Total live spend measured: $0.00083.

## Insertion harness (clean WPF target)

Separate test target with a WPF `TextBox`, focus forced to it, inserted text:
`Hello — café ✓ 123 😀\nSecond line: ₹1,000 and नमस्ते`

| Check | Result |
|---|---|
| Insertion | `Inserted` |
| Exact Unicode round-trip in target | `exact match=True`, 52/52 chars |
| Duplicate paste | None |
| Clipboard restored | `SENTINEL` restored after paste |
| Focus changed before insertion | `FocusChanged`; target text unchanged |
| Clipboard-only fallback | `CopyToClipboardAsync` returned true and the clipboard held the exact text |
| Overlay focus theft | Foreground window before and after showing the recording pill was identical (`focus stolen=False`) |
| Previously observed failure | `SendInput` returned 0 because `INPUT` was 28 bytes on x64; fixed with a full union (40 bytes) and covered by a regression test |

## Microphone capture

- Settings → Microphone → Test microphone on the Windows default endpoint: 3.0 s captured, peak −29 dBFS, playback reached “Playing back…”.
- Device enumeration integration test found active capture endpoints and the default endpoint.
- **USB endpoint silent at 0% Windows input volume — fixed and verified.** The active USB PnP capture endpoint (`{0.0.1...ab0}`, “Microphone (USB PnP Sound Device)”) was selected while the laptop array (`{0.0.1...cd8}`) was the fallback. FlowClone opened the USB endpoint, but Windows reported its input volume as 0.00 with mute off, so the captured stream was digital silence (peak about −46 dBFS). After forcing the endpoint back to 0%, the new preflight raised it to 100%; the same capture then produced audio at about −23 dBFS. A genuinely muted endpoint is left muted and reported to the user.
- **Insertion fell back to the popup after a bare Right Alt dictation — fixed.** The log showed `Insertion did not complete: PasteFailed` about 5.2 s after stop, matching the 3 s modifier timeout plus transcription. The insertion wait was using `GetAsyncKeyState`; the hook suppresses the Right Alt key-up, so Windows could still report it as down. `TextInsertionService` now asks `HotkeyManager` for the hook-tracked modifier state; the fallback path still uses `GetAsyncKeyState` only when no provider is available. Added tests for bare-modifier and chord modifier state.
- **Insertion reported success but the target stayed empty — fixed.** After the wait was corrected, `SendPaste()` returned success but the text box did not receive the paste. The suppressed Right Alt key-up was still leaving Alt logically down in Windows, so the injected `Ctrl+V` became `Ctrl+Alt+V`. `HotkeyManager.ReleaseHotkey()` now injects the matching key-up before the paste; the target receives a clean `Ctrl+V`. The installed build includes this change; physical end-to-end retest is pending.
- No real speech was transcribed through the app (no physical microphone dictation was performed in this session).

## Microphone hot-plug recovery (2026-12-06)

Reported bug: after connecting a different microphone, pressing Right Alt showed a microphone error instead of recording.

Cause: the saved Core Audio endpoint id was resolved strictly. When Windows re-enumerated or removed that endpoint, `GetDevice` failed and dictation stopped with “The selected microphone is not available”, even though other capture endpoints were active.

Fix (installed build verified):

- `AudioDeviceService.OpenCaptureEndpoint` falls back to the Windows default (then the first active endpoint) when the saved endpoint is missing/disabled, and reports the substitution.
- `AudioRecorder.Start` resolves once, runs the volume preflight on the resolved endpoint, and returns the endpoint actually used.
- `DictationController` updates the recording pill with that endpoint, saves it, and raises a tray notice. The device watcher adopts the default after a 2 s settle when the saved endpoint disappears while idle.

Evidence on this machine (installed `%LOCALAPPDATA%\Programs\FlowClone`):

| Step | Result |
|---|---|
| Saved endpoint active | startup warmed `{0.0.9cb}`; no switch |
| Saved id replaced with a non-existent id, app restarted | log: `Microphone fallback: Your saved microphone is not connected. Using Microphone (2- USB PnP Sound Device)`; 2 s later `Saved microphone was unavailable; switched to another active endpoint` |
| Missing id + Right Alt pressed before the settle timer | `Microphone fallback …` immediately before `Recording started on endpoint {0.0.9cb}`; no error overlay; adoption saved the endpoint |
| `settings.json` after adoption | `microphoneDeviceId` rewritten to the real active endpoint |
| Tests | `MissingSavedEndpoint_FallsBackInsteadOfFailing`, `ActiveSavedEndpoint_IsUsedWithoutFallback`, `WindowsDefault_IsUsedWithoutFallback` pass |

The hotkey press was generated with `keybd_event` against a Debug build (`FLOWCLONE_DEBUG_INJECTED=1`); Release installs ignore injected input by design, and the Release installer was re-run and restarted normally afterwards.

Physical unplug/replug of a second microphone is still part of the pending manual matrix; the no-device case now reports “No microphone is connected…” instead of a raw device error.

## Latency investigation (2026-12-06, user-approved live calls)

Reported symptom: FlowClone takes noticeably longer than Wispr Flow between releasing the key and seeing text.

In-app split for a 19.5 s dictation (installed build, from the log):

| Stage | Time |
|---|---|
| Key-up → 16 kHz mono WAV ready (stop, convert, VAD) | 135 ms |
| WAV → request → transcript (609 KB, 488 audio tokens) | 2137 ms |
| Transcript → Ctrl+V inserted (UIA check, clipboard, paste) | 188 ms |
| **Key-up → text in the target** | **2527 ms** |

Root causes and fixes:

- **Provider routing.** The same model is served by Google Vertex and Google AI Studio. With default routing, 8/8 test requests hit the slower Vertex endpoint at 3.1–5.5 s; `provider.sort = latency` still produced occasional 2.5–3.0 s Vertex requests. Pinning `provider.order = ["google-ai-studio"]` (fallbacks still enabled) gave 1.66–1.77 s across three repeats at the standard price. Before the fix the app therefore paid roughly 1.5–2 s extra per dictation.
- **Cold TLS.** The first request in a new process cost 0.8–1.2 s more than the next one (3.9 s vs 2.7 s on the same clip). FlowClone now warms the HTTPS connection with `GET /api/v1/key` when a recording starts after more than two idle minutes, and keeps pooled connections for five minutes. Measured `Transcription connection warmed.` 19 s before a request.
- **Hidden reasoning is not a factor** for `google/gemini-3.1-flash-lite`: every response reported `reasoning_tokens = 0`; disabling reasoning did not change latency or output.
- **Server-side cost curve** (same clip, AI Studio): text-only prompt 0.8–1.0 s; 3 s audio 1.9–2.5 s; 21.5 s audio 1.7–2.2 s. Most of the floor is the provider's audio ingestion, not local processing or upload.
- **Alternatives trialled on the same 21 s audio:** Gemini 2.5 Flash Lite 3.3–3.7 s; Gemini 3 Flash Preview 2.0–2.6 s; GPT Audio Mini 1.5–1.6 s (different output style, not quality-verified); Qwen3.8 Omni Flash 5.2–8.0 s. Priority service tier (`service_tier: priority`) cost 1.8× with no consistent gain.

Reality check: Wispr Flow streams ASR while the user speaks, so only the final words remain after key-up. FlowClone sends a complete WAV to a chat-completions model after key-up, so ~1.5–2 s of provider processing is unavoidable without a streaming-ASR architecture (explicitly out of v1 scope).

## Insertion failed after Right Alt (2026-12-07)

Reported: three dictations transcribed but nothing appeared in the Firefox text box; the log still said `Insertion Inserted`.

Root cause: the app suppresses the Right Alt key-up, then injects a synthetic key-up so the target does not see a stuck Alt. That injection used `KEYEVENTF_KEYUP` without `KEYEVENTF_EXTENDEDKEY`. A right-hand key is an extended key: without the flag Windows/the target can keep Alt logically down, so the injected `Ctrl+V` is received as `Ctrl+Alt+V` and does nothing. `SendInput` still reports success, which is why the old log claimed insertion.

Reproduced with a local Firefox page and raw `SendInput`:

| Sequence before Ctrl+V | Text inserted |
|---|---|
| RAlt down (extended), RAlt up **without** extended flag | **No** (field value unchanged) |
| RAlt down (extended), RAlt up **with** extended flag | **Yes** |
| Full modifier clear, then Ctrl+V | Yes |

Fixes:

- `HotkeyManager.ReleaseHotkey` now adds `KEYEVENTF_EXTENDEDKEY` for extended keys (Right Alt, Right Ctrl, Right Win, arrows, Ins/Del/Home/End, PgUp/PgDn, NumLock, Divide, Apps); unit-tested.
- A UIA paste-verification check was trialled but removed. ChatGPT's contenteditable reports `ControlType.Edit` with a stale ValuePattern, so the check raised a false “Text wasn't inserted” window even though the text had landed. The focused-element probe is kept for password detection and diagnostics only; insertion again trusts `SendInput` plus the existing focus/window guards.
- `AudioRecorder` raises `CaptureFailed`; `DictationController` stops immediately with “The microphone disconnected or was reconfigured” instead of waiting for the hotkey release after the device error.

In-app retest (Firefox text box, previously failing): two consecutive dictations inserted correctly, 1.79 s and 1.89 s from key-up. A later ChatGPT dictation inserted correctly as well; the temporary false “Text wasn't inserted” window from the trial verification was removed.

## Quiet USB microphone (2026-12-08)

Reported: the USB PnP microphone records very quietly; the Settings test playback is much fainter than a browser test, and dictation says “No speech detected”.

Measured on the real device at 100% Windows input volume (8 s and 20 s recordings):

| Clip | Peak | Frame peak / mean | ZCR | Old gate |
|---|---|---|---|---|
| USB speech | -34.4 dBFS | -42.5 / -51.7 dB | 0.017 | **rejected** (`framePeak > -38` failed) |
| USB noise only | -44.5 dBFS | -48.3 / -51.6 dB | 0.007 | rejected (correct) |
| Laptop array (field) | -4 to -19 dBFS | -12 to -24 / -25 to -30 dB | 0.01–0.05 | accepted |

Fixes:

- `AudioConversion.ApplySpeechGain`: raises inputs that peak below -6 dBFS to -6 dBFS, capped at +30 dB; no gain for loud audio, digital silence, or peaks below -70 dBFS. Applied to the uploaded WAV and the Settings test playback, after the speech decision.
- `Analyze`: the fixed `framePeak > -38 dBFS` gate is replaced by a noise-floor-relative test — 20th-percentile frame level, peak at least 8 dB above it, at least five frames above floor+6 dB, frame peak > mean+2 dB, ZCR < 0.35. This keeps quiet speech and still rejects hum/noise/clicks.
- Level meters map -60…0 dBFS instead of linear amplitude, so a -34 dBFS mic visibly moves the bar; the Settings test reports “very quiet input, boosted N dB”.
- `Directory.Build.props` disables SourceLink for the SHA-256 GitHub repository (SourceLink accepts only SHA-1 and failed the build).

Offline verification on the real USB recording: **+28.4 dB**, peak **-6.0 dBFS**, `speech=True`; the noise-only part of the same recording remains `speech=False`. Laptop-mic field logs show +0…+13 dB with `speech=True`. Tests: 146 passed. Physical USB retest in the installed app is pending.

## Packaging: MSI and portable EXE (2026-12-12)

| Artifact | Build | Size | Verification |
|---|---|---|---|
| `dist\FlowClone-1.0.0-win-x64.msi` | `scripts\build-msi.ps1` (WiX 5.0.2, per-user) | 55.9 MiB | Admin extract `/a` exit 0, `FlowClone.exe` present; per-user install to a temp `INSTALLFOLDER` exit 0; uninstall exit 0 and the folder was removed |
| `dist\FlowClone-1.0.0-win-x64-portable.exe` | `scripts\publish-portable.ps1` (self-contained single file, compressed) | 66.7 MiB | Launched; log showed startup, keyboard hook, microphone prepare and warm-up; stopped afterwards |

Both are unsigned, so Windows SmartScreen may require **More info → Run anyway**. The MSI installs under `%LOCALAPPDATA%\Programs\FlowClone`, adds a Start Menu shortcut and an uninstall entry, and needs no admin rights.

## UI smoke checks (screenshots reviewed)

- Settings window: Dictation, Microphone, OpenRouter and Privacy tabs; light and dark themes; verified model display; key-missing warning.
- Recording pill: mic icon, animated level bars, elapsed time, microphone name, cancel; error state with Retry/Settings/Dismiss.
- Overlay is a `WS_EX_NOACTIVATE` tool window; no focus theft was observed when showing it.

## Not tested (manual matrix pending)

- Physical Right Alt hold/release through the global hook, including Alt menu suppression and chord reclassification.
- End-to-end dictation with real microphone speech and a live OpenRouter request from the app.
- Notepad / browser field / Word / messaging-app insertion matrix.
- Microphone unplug/replug during capture and Bluetooth switching.
- Hindi/English code-switched dictation (no Hindi TTS voice installed; prompt supports it).
- Elevated apps, secure desktop, games, remote sessions.
- 30-second recording, maximum duration auto-stop, long-session resource use.
- Signed installer (portable ZIP + install script only).

## Installed-app hotkey regression (found after first hand-off)

The first installed run produced no pill when Right Alt was held. The log showed no hotkey events. Root causes and fixes:

1. **Windows sends a synthetic LeftCtrl down before Right Alt (AltGr).** `HotkeyStateMachine` treated any second key-down as "the user is typing" and silently refused to start. It now ignores modifier-only companions and still refuses when a real (non-modifier) key is held. Regression test added.
2. **The stuck-key watchdog cancelled live holds.** `GetAsyncKeyState` does not reflect a key whose events the hook suppresses, so the hotkey looked released. The watchdog no longer uses `GetAsyncKeyState` for the hotkey; it only reconciles helper keys and clears a stale gesture when idle. Regression tests added.
3. **The pill was delayed by first-use WASAPI initialisation (~300–650 ms).** The overlay is preloaded at startup, the WASAPI client is prepared and warmed once at startup, and the pill is shown before capture starts. First start measured ~270 ms, subsequent starts ~25 ms.
4. **Silence/noise produced invented text.** Direct tests with pure silence and low noise returned “The meeting is scheduled for 2:00 PM…” / “00” from both Gemini models, despite explicit empty-response instructions. A local voice-activity gate (frame peak above −38 dBFS, ≥100 ms active, frame peak − mean > 2 dB, ZCR < 0.35) now rejects silence, hum and uniform noise before any request. Verified in-app: a 1.0 s ambient clip reported `speech=False`, made no request and inserted nothing.
5. **Prompt examples were removable.** The model echoed example sentences from the prompt; examples were removed and an explicit “never copy text from these instructions” rule was added, then re-verified live.

## Review findings addressed

Bounded security and QA reviews were run on the changed files. Fixed before release:

- Key auto-repeat leaked to the focused app (spaces from a held chord / Alt menu). Repeats are now suppressed while the gesture is active; tests added.
- Missed key-up after secure desktop/session switch could disable the hotkey. A 1-second resync now reconciles hook and state-machine key state and cancels a stranded recording.
- `Marshal.ZeroFreeGlobalAllocUnicode` was used on a UTF-8 credential blob; replaced with zeroing + `FreeHGlobal`.
- A cancelled or superseded request could insert into a later dictation, and cancel during recording conversion could still upload. Added a session generation guard.
- A rejected start desynchronised toggle mode. `StartRejected`/`RejectRecording` now restores the state machine.
- Entering hotkey capture could leave a toggle recording running. Cancel is now forwarded before triggers are silenced.
- Capture buffer is hard-capped (64 MB raw), with a dispatcher-independent max-duration backstop.
- Device enumeration failure no longer looks like every microphone was unplugged.
- Secure-field check added at recording start (fast Win32 style check) in addition to insertion time.
- Partial `SendInput` now releases Ctrl; clipboard restore keeps user data when no snapshot exists; response/error sizes are bounded; secret buffers are zeroed.
- Settings refreshes microphones on reopen and shows a disconnected placeholder instead of pretending the system default was selected.

## Security checks

- API key is not present in source, settings or logs; only the pre-existing `Open router API.txt` (not read by the app, excluded from the release ZIP) contains it. The key was used for live tests and should be rotated.
- `settings.json` contains no secret; unit test asserts no `sk-`, `apiKey` or `Bearer`.
- Log redaction tests cover `sk-or-*`, `sk-*`, Bearer headers and JSON `authorization` fields.
- Key stored and deleted through Windows Credential Manager in an integration test.
- Audio is memory-only; no temp WAV is written anywhere in the app.
