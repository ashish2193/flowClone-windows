# Build Prompt — copy/paste into your coding agent

You are the lead engineer building **FlowClone for Windows**, a new standalone Windows voice-dictation application. Read AGENTS.md, PRODUCT_SPEC.md, TECHNICAL_SPEC.md, UI_SPEC.md and TEST_PLAN.md; treat them as the source of truth.

## Product
User holds a configurable global hotkey (default Right Alt), speaks into a selected microphone, releases to stop. The app records audio, sends it to a verified audio-capable OpenRouter model for transcription plus conservative formatting, then inserts the text into the focused field. If insertion is unsafe or unavailable, show the text and Copy action.

## Critical constraints
- New standalone project. Do not modify or depend on Murmur.
- Right Alt hold-to-talk by default; configurable hotkey and toggle mode.
- Bare Alt is not a normal RegisterHotKey chord. Choose/test a low-level hook or Raw Input; provide Ctrl+Shift+Space fallback.
- User selects any Windows mic, sees live level and can test it. Handle unplug/replug; never silently switch.
- Modern minimal UI, inspired by quality of Wispr Flow, not a copy.
- Verify exact OpenRouter model native audio support and request schema before coding. Never guess model support or JSON.
- One inference request per recording where possible; no second cleanup call by default.
- Never press Enter or submit.
- Secure key storage; no secrets/audio/transcripts in logs.
- Temporary audio deleted after processing.
- No admin privilege, driver, custom keyboard, Android dependency, local Whisper or backend in v1 unless blocker documented and approved.

## Token discipline
Recon first; don't inspect unrelated repositories. One production-code owner. Keep PROJECT_STATE.md concise. Read only relevant files; filter logs; don't print entire files. Batch independent file creation and avoid rewrites. QA/security/review agents are read-only and return concise findings. Never skip tests. Report token/cost/cache only if measured; don't invent.

## Workflow
1. Recon: inspect Windows version, SDKs, compiler/runtime, repo state and audio devices. Report findings and recommend stack; do not edit yet.
2. Record architecture decision and create PROJECT_STATE.md.
3. Verify OpenRouter model slug, audio support, payload/response schema, codec, limits and pricing from current official sources.
4. Build vertical slice: app launches; hotkey records; selected mic captures; verified API returns text; insert into Notepad or clipboard fallback.
5. Add device selection/hot-plug, settings, polished overlay and error recovery.
6. Run test plan; don't claim physical app/device testing unless performed.
7. Run bounded QA, security and independent review on changed files.
8. Build release package and document installation.

## First response
Before coding, report environment findings, proposed stack, exact audio API verification, hotkey/insertion risks and first vertical slice. Ask only for a genuinely blocking decision; otherwise proceed after reporting recon.

## Final report
Summarise implemented features, changed files, build/test evidence, tested apps/mics, limitations and actual API usage/cost only if measured.
