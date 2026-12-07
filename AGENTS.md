# AGENTS.md — FlowClone Windows

## Mission and boundaries
Build a standalone Windows dictation utility. Do not edit or depend on the existing Murmur project. No Android dependency, laptop relay, Tailscale, custom keyboard, driver or backend in v1. Do not add features outside PRODUCT_SPEC.md without approval.

## Roles
One lead owns architecture/integration. One developer is the sole production-code writer. QA, security and independent reviewers are read-only during implementation and return concise findings. Never let multiple agents edit the same production files concurrently.

## Token-efficiency rules
- Read the specs once; keep a concise PROJECT_STATE.md updated at milestones.
- Inspect only relevant files. Use targeted searches and filtered build output.
- Do not print whole files, full logs or narrate routine actions.
- Batch independent file creation; avoid rewriting working modules.
- Keep stable instructions unchanged; use prompt caching only if usage metadata confirms it.
- Do not reduce testing/security to save tokens.
- Report actual input/output/cache tokens and cost only if exposed. Never invent numbers.

## Workflow
1. Reconnaissance only: inspect Windows version, SDKs, build tools, repo state and audio devices.
2. Recommend one stack and record ARCHITECTURE_DECISION.md plus PROJECT_STATE.md.
3. Verify exact OpenRouter model slug, native audio-input support, request/response schema, codec/sample rate, limits and pricing.
4. Build the smallest vertical slice: app launches; hotkey records; selected mic captures; OpenRouter returns text; text inserts into Notepad or clipboard fallback.
5. Add settings, device hot-plug handling, overlay polish and error recovery.
6. Run automated tests, real API test (with user approval), manual app/microphone matrix, and bounded reviews.

## Windows hotkey
- Default hold-to-talk: Right Alt; configurable hotkey and toggle mode.
- A bare modifier is not a normal RegisterHotKey chord. Investigate a low-level keyboard hook or Raw Input and test key-down/up carefully.
- Do not swallow Alt/menu behaviour when not recording. Ignore key repeat; handle stuck key, focus/session changes and shutdown cleanup.
- Provide Ctrl+Shift+Space fallback. No driver or admin privilege for normal use.
- Secure desktop, elevated apps, games and remote sessions may limit hooks/insertion; document this.

## Microphone
- Enumerate Windows capture endpoints; include Windows default.
- Persist selection by stable device ID, show device name and live level.
- Refresh on arrival/removal. Never silently switch devices.
- Handle disabled/unavailable devices, Bluetooth changes, sample-rate conversion and capture errors.

## Text insertion
- Capture target focus at recording start; validate before insertion.
- Unicode-safe clipboard + paste; preserve/restore prior clipboard where reliable.
- If focus changes or insertion is uncertain, do not paste into another window; show text and Copy action.
- Never press Enter or submit. Avoid password/secure fields where detectable.

## Security
- Store API key in Windows Credential Manager or DPAPI-protected storage, never plain text/source/logs.
- HTTPS only. Bound request timeouts and audio size/duration.
- Temporary audio deleted after processing by default. No telemetry/history by default.
- Never log audio, transcripts, API keys, auth headers or full request bodies.

## Definition of done
- Clean build with documented commands; target Windows 10 22H2+ and Windows 11 unless reconnaissance justifies otherwise.
- Hotkey works in at least three unrelated apps.
- User can select between two microphones when available; unplug/replug handled.
- Verified real OpenRouter audio request works.
- Clipboard fallback works; no automatic Enter.
- Automated tests pass; manual test evidence recorded.
- No unresolved critical/high security findings.
- Final report distinguishes tested facts from assumptions/limitations.
