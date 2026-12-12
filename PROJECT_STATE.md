# PROJECT_STATE — FlowClone Windows

Updated: 2026-12-06

## Milestones
- [x] Recon (Windows/.NET/audio/network/model verification) — see ARCHITECTURE_DECISION.md
- [x] Vertical slice: launch → hotkey → record mic → OpenRouter text → insert/Clipboard fallback
- [x] Device selection/hot-plug polling, settings, overlay, error recovery
- [x] Automated tests green (68 passed)
- [x] Live OpenRouter request (approved): 200 OK, correction handling verified, $0.00083 total
- [x] Insertion harness: Unicode exact match, clipboard restore, focus-change block, overlay focus probe
- [x] Security/QA reviews on changed files; high/medium findings fixed
- [x] Formatting quality: enumeration/list policy, grammar rule, CRLF/list spacing (79 tests, 11 live/text cases; see FORMATTING_REGRESSION.md)
- [x] 30-recording benchmark against Wispr Flow on real Wispr history audio (see BENCHMARK_REPORT.md)
- [x] Round-1 formatting improvements: collection bullets, paragraphs, grammar, correction, glossary, unclear-audio rules (see BENCHMARK_REPORT_V2.md; 115 tests; 30/30 rerun)
- [x] Release ZIP + install/uninstall scripts verified
- [x] USB microphone silent-input fix: detect/repair a selected endpoint whose Windows input volume is 0%, report a muted endpoint
- [x] Insertion after bare Right Alt: wait for modifiers using hook state, then release the suppressed hotkey key before `Ctrl+V` (125 tests)
- [x] Microphone hot-plug recovery: a missing saved endpoint falls back to the Windows default at capture start and is auto-adopted (with a tray notice) after a 2 s settle; settings and pill show the device actually used (128 tests)
- [x] Latency pass: pinned the Google AI Studio endpoint (default routing sometimes used a 2.5–4 s endpoint), warmed the HTTPS connection during recording, added per-stage timing logs; in-app key-up→insert measured 2.53 s (2.14 s model, 135 ms audio, 190 ms paste) for 19.5 s audio
- [x] Insertion failure after Right Alt: the injected hotkey release omitted `KEYEVENTF_EXTENDEDKEY`, leaving Alt logically down so `Ctrl+V` became `Ctrl+Alt+V`; fixed, plus a focused-element password probe and immediate stop on capture errors. A UIA paste-verification trial was removed because rich editors report stale values (137 tests)
- [x] Quiet USB microphone: automatic gain up to +30 dB for inputs that peak below -6 dBFS, a noise-floor-relative speech gate, and dB-scaled level meters. The USB PnP mic measured -34 dBFS and now passes the gate; noise-only clips are still rejected (146 tests; physical retest pending)
- [x] Packaging: per-user MSI (WiX 5, no admin, Start Menu shortcut) and single-file portable EXE; install, uninstall and launch verified (55.9 MiB / 66.7 MiB)
- [ ] Physical hotkey/mic/app matrix (Notepad, browser, Word, messenger; unplug/replug; Hindi; 30 s)

## Decisions locked
- Stack: .NET 10 / WPF / NAudio 3.3.0 / x64, self-contained.
- Model default: `google/gemini-3.1-flash-lite` via chat/completions `input_audio` (wav, base64). Alternative: `google/gemini-3.5-flash-lite`.
- Hotkey: WH_KEYBOARD_LL, bare Right Alt default, Ctrl+Shift+Space fallback, 1 s stuck-key resync.
- Secret storage: Windows Credential Manager (UTF-8 blob, zeroed).
- Audio stays in memory (no temp file), hard-capped at 64 MB raw.
- Device changes detected by 3 s endpoint snapshot poll.
- GitHub repository uses the SHA-256 object format; `Directory.Build.props` disables SourceLink, which only accepts SHA-1 revisions.

## Open items
- Rotate the API key that was stored in `Open router API.txt`.
- Code signing for the MSI/EXE (SmartScreen currently warns on unsigned files).
- Physical keyboard/microphone acceptance matrix (see TEST_RESULTS "Not tested").
- Code signing / MSIX if distribution grows.
