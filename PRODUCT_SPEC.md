# Product Specification — FlowClone Windows

## Product
A lightweight Windows dictation utility. The user holds a configurable global hotkey, speaks into a selected mic, releases to stop, and receives cleaned text in the focused application.

## Primary journey
1. App runs in the system tray.
2. User focuses a normal text field in another app.
3. User holds Right Alt; a compact recording pill appears without stealing focus.
4. User speaks; release stops recording.
5. App sends audio to a verified OpenRouter audio-capable model for transcription and conservative formatting.
6. Text is inserted at the caret. If unsafe/unsupported, display text with Copy action.

## Functional requirements
### Hotkey
- Default Right Alt hold-to-talk; configurable.
- Toggle mode: press to start, press again to stop.
- Ctrl+Shift+Space fallback; conflict detection and clear settings.
- Works while another ordinary desktop app is focused.
- Safe key-up, key-repeat, focus-change and shutdown handling.

### Microphone
- List all Windows input endpoints plus Windows default.
- Persist chosen device; show active device and live level meter.
- Include Test button.
- Refresh on device arrival/removal.
- If selected mic disappears, stop safely and ask user; do not silently switch.

### Recording
- Fast start/stop, timer, cancel, silence/duration/file-size limits.
- States: idle, recording, processing, success, error.
- Never block UI thread.

### Transcription/formatting
- One OpenRouter request per recording where possible; no second cleanup call by default.
- Preserve meaning, names, numbers, technical terms, language and code-switching.
- Remove non-semantic fillers/abandoned fragments conservatively.
- Resolve clear self-corrections using final intended wording.
- Add punctuation, paragraphs and lists when warranted.
- Never summarise, invent or guess unclear audio.
- Return only final dictated text.

### Insertion
- Unicode-safe insertion at intended caret.
- Clipboard/paste with restoration where reliable.
- If focus changed or insertion fails, show text and Copy.
- Never press Enter or submit.

### Settings
- OpenRouter key entry and connection test.
- Only verified model choices.
- Mic selector/test, hotkey and hold/toggle mode.
- Formatting modes may include Natural, Professional, Email, Notes, Verbatim; Natural first.
- Launch at startup deferred and opt-in.

## Non-functional
Low idle resource use; responsive UI; no admin requirement; secure key storage; temporary audio deleted after processing; no telemetry by default; useful recoverable errors.

## Out of scope v1
Offline STT, local Whisper, Android companion, cross-device sync, meeting/system-audio recording, speaker diarisation, accounts/backend, auto-send, custom keyboard/driver.

## Acceptance criteria
1. Hotkey works while another app is focused.
2. Right Alt hold/release starts/stops reliably.
3. User selects a mic and sees its input meter.
4. Mic unplug produces recoverable error, not silent switching.
5. A 30-second recording succeeds with verified model.
6. Formatting preserves meaning and handles corrections/lists.
7. Insertion tested in Notepad, browser field and one rich editor/messenger.
8. Copy fallback always available.
9. No automatic Enter/submit.
10. Key absent from logs/plain settings.
11. Automated tests pass and manual test matrix is recorded.
