# FlowClone for Windows

A lightweight, standalone Windows dictation utility. Hold a global shortcut, speak into a selected microphone, release, and the cleaned text is inserted into the focused app.

Built with .NET 10, WPF and WASAPI (NAudio). No driver, no admin rights, no backend, no telemetry.

## Requirements

- Windows 11 (any edition) or Windows 10 22H2+ on x64.
- A microphone visible to Windows.
- An OpenRouter API key with credit.
- No .NET runtime install is needed for the packaged build (self-contained).

## Install on a new PC

Choose one of these:

### Option A — MSI installer (recommended)

Run `FlowClone-1.0.0-win-x64.msi`. It installs per-user to `%LOCALAPPDATA%\Programs\FlowClone`, adds a Start Menu shortcut and an entry in **Settings → Apps**, and does not ask for admin rights. Build it with `.\scripts\build-msi.ps1` (needs `dotnet tool install --global wix --version 5.*`).

### Option B — portable EXE

Copy `FlowClone-1.0.0-win-x64-portable.exe` anywhere and run it. No installation and no .NET runtime needed. Build it with `.\scripts\publish-portable.ps1`. Settings and logs go to `%LOCALAPPDATA%\FlowClone`.

### Option C — ZIP + install.ps1

1. Unzip `FlowClone-1.0.0-win-x64.zip`.
2. Run `install.ps1` (right-click → *Run with PowerShell*, or `powershell -ExecutionPolicy Bypass -File .\install.ps1`).
   It copies the app to `%LOCALAPPDATA%\Programs\FlowClone`, adds a Start Menu shortcut and launches it. No admin prompt.
3. On first run the Settings window opens on **OpenRouter**. Paste your key and press **Save key**. The key is stored in Windows Credential Manager.
4. Press **Test connection** to confirm the key, then close Settings.

`uninstall.ps1` removes the app, the shortcut, and asks whether to delete local settings, logs and the saved key.

> The MSI and portable EXE are not code-signed yet, so Windows SmartScreen may show “Windows protected your PC”. Choose **More info → Run anyway**. The app itself needs no admin rights.

## Use

- Focus a text field in any normal desktop app.
- **Hold Right Alt**, speak, then release. A compact pill appears without taking focus; the text is inserted at the caret.
- **Press Escape** or click the X on the pill to cancel before upload.
- Change the shortcut or switch to press-to-toggle in **Settings → Dictation**.
- Fallback shortcut: **Ctrl + Shift + Space** (set it by clicking the shortcut field and pressing the chord).
- If insertion is unsafe (target changed, password field, clipboard blocked), a window shows the text with a **Copy** button. FlowClone never presses Enter and never submits.

## Formatting

- Spoken enumerations become lists. Numbered/ordered speech (“first, second, third”, “firstly, secondly”, “first one, second one”, “one, two, three”) becomes a numbered list; an unnumbered collection (“a few things to bring”) becomes `-` bullets.
- The introduction stays a sentence and gets a colon plus a blank line; sequencing lead-ins are removed from the items.
- Ordinary prose that merely contains “first” or “second” stays prose. Self-corrections are resolved. Clear grammar slips are corrected (“goes till my office” → “goes to my office”).
- Formatting never summarises, omits facts or invents content. Verbatim mode preserves the spoken wording and does not create lists.
- Output is plain text with Windows line endings; no Markdown headings, bold or tables.

See `FORMATTING_REGRESSION.md` for the before/after evidence.

## Settings

- **Dictation** — shortcut, hold/toggle mode, reset.
- **Microphone** — Windows capture endpoint by stable id, live level, 3-second test with playback.
- **OpenRouter** — key status/test, verified audio model, formatting mode (Natural, Professional, Email, Notes, Verbatim), and an optional **Vocabulary** list (one term per line; product names, acronyms or technical terms). Vocabulary is sent to OpenRouter with each dictation and used only as spelling hints; built-in product names apply automatically and unrelated words are never replaced.
- **Privacy** — data-flow explanation, limitations, data folder.

The selected microphone is persisted by Core Audio endpoint id. If it disappears, recording stops with an error and FlowClone never switches device silently. Device changes are detected by a 3-second endpoint snapshot poll (NAudio 3 no longer exposes the COM notification interface publicly). Before capture, FlowClone checks the selected endpoint's Windows input volume: a 0% level (common on some USB headsets) is raised to 100%, while a genuinely muted endpoint is reported instead of being silently unmuted. Insertion waits for chord modifiers using the keyboard-hook state rather than `GetAsyncKeyState`, and releases the suppressed hotkey key before sending `Ctrl+V`, so a bare-modifier hotkey such as Right Alt cannot leave a phantom Alt held during the paste.

## Privacy and security

- Audio is captured and resampled **in memory**. No temporary audio file is written.
- One HTTPS request per recording to `https://openrouter.ai/api/v1/chat/completions`, with a 60 s timeout and a 12 MB / 120 s bound.
- The API key lives in **Windows Credential Manager**, never in settings, logs or source.
- Logs (`%LOCALAPPDATA%\FlowClone\logs`) contain operational metadata only. Audio, prompts, transcripts, request bodies, auth headers and keys are never logged. Log lines are redacted defensively.
- No history, no telemetry, no accounts.
- Clipboard text is restored after insertion when Windows allows it.

## Model notes

The default is `google/gemini-3.1-flash-lite` (verified audio input: `text,image,video,file,audio`; one chat-completions request with a base64 WAV `input_audio` part). `google/gemini-3.5-flash-lite` is offered as an alternative.

Only models that (a) accept audio and (b) return formatted text in the same request are listed. Text-only models (e.g. DeepSeek, GLM, Qwen text models) cannot hear the recording. Transcription-only models (Whisper, Scribe, Voxtral Transcribe, Qwen ASR, etc.) return raw text and would need a second formatting/cleanup call, which v1 intentionally avoids.

Measured live test (2026-11-04, synthesized speech): HTTP 200, 2.2 s for ~5 s of audio, 671 prompt tokens (276 audio), 30 completion tokens, **$0.000282**. Self-correction "4 pm, actually 3 pm" correctly reduced to "3:00 p.m." after a prompt revision.

Hindi/English code-switching is supported by the prompt and model, but was not live-tested because no Hindi TTS voice is installed on the build machine.

## Benchmark

A 30-recording comparison against Wispr Flow on real human dictations (same audio, Wispr's stored output, FlowClone re-run) is documented in `BENCHMARK_REPORT.md`. The private corpus is under `benchmark/` and excluded from version control; see `benchmark/README.md` for deletion instructions.

## Build and test

```powershell
dotnet build FlowClone.slnx -c Release
dotnet test src\FlowClone.Tests\FlowClone.Tests.csproj -c Release
.\scripts\publish.ps1
```

The publish script creates `dist\FlowClone-1.0.0-win-x64.zip`.

## Known limitations

- Secure desktop (UAC/lock screen), elevated apps, some games and remote sessions may block global hooks or synthetic paste. The fallback window is used when insertion is refused.
- While Right Alt is the hotkey, Right-Alt menu chords are consumed by the hook. Left Alt still works. On layouts where Right Alt is AltGr, Windows sends a synthetic LeftCtrl before it; FlowClone handles that. Use Settings → Dictation → shortcut field to switch to Left Alt or Ctrl+Shift+Space if preferred.
- A local voice-activity gate rejects silence, hum and uniform noise before upload. Very quiet speech (frame peak below −38 dBFS) may be rejected as “No speech detected”; speak at a normal level near the microphone.
- Insertion uses the clipboard + `Ctrl+V`. A few apps with custom paste handling may need manual Copy.
- Device hot-plug refresh is polled every 3 seconds; there can be a short delay before the list updates.
- No installer signing or auto-update yet.
