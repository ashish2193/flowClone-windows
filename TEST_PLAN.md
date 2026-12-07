# Test Plan — FlowClone Windows

## Unit tests
- Hotkey state machine: key-down/up, repeat, toggle, conflict, cancel, shutdown, stuck-key recovery.
- Device selection persistence, endpoint changes and unplug/replug.
- Empty/silent recording, duration/size limits.
- OpenRouter serialization/parsing with mocked HTTP.
- Invalid key, rate limit, timeout, unsupported audio/model, server error.
- Unicode clipboard, restore and contention.

## Integration
- Enumerate two or more mics when available.
- Test built-in, USB and Bluetooth mic where available.
- Unplug active mic during capture.
- Mock request path; real OpenRouter request only with user approval (billable).
- Verify key/transcript/audio absent from logs.
- Verify overlay does not steal focus.

## Manual matrix
Test Notepad, browser text field, Word/rich editor, messaging app, and terminal/editor if supported. Check hotkey, formatting, Unicode, no duplicate paste, clipboard fallback, focus-change safety, no auto-Enter/send.

## Corpus
At least 30 recordings: 10 conversational, 5 professional, 5 self-corrections, 5 lists, 5 Hindi-English/code-switched if relevant. Score meaning preservation, word accuracy, formatting and latency—not only exact string match.

## Metrics
Measure hotkey-to-recording start, stop-to-text-visible, recording failures, insertion success by app, idle/recording CPU and memory. Establish baseline before claiming targets.

## Release gate
Clean build; automated tests pass; real mic selection tested; real OpenRouter request tested; at least three target apps tested; no critical/high security findings; limitations documented.
