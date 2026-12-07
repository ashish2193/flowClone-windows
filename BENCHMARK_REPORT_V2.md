# FlowClone vs Wispr Flow — Round 1 Results (V2)

Date: 2026-11-05. Windows FlowClone, `google/gemini-3.1-flash-lite`, Natural mode. The original `BENCHMARK_REPORT.md`, the 30 audio files, the baseline outputs and `benchmark/scores-baseline.csv` are preserved unchanged.

## What was implemented

### Prompt (`DictationPrompts.cs`)

- **Unnumbered collections:** clearly announced collections (“a few things”, “some things I want to do”, “here is what I want to cover”, “the following”) become a colon introduction plus `-` bullets. A sequence of actions joined by “then”, a single comma-separated series, or an unannounced narrative must stay prose.
- **Paragraphs:** a new paragraph at a clear topic change/new idea; for three or more distinct ideas, two or more paragraphs; do not split one idea.
- **Grammar:** local, meaning-preserving fixes for articles, prepositions, countability and verb forms; examples for “a AI”, “most of the times”, “on a video”, “did workout”, “found out a big bug”, “a transcribe”, “one of the difference”, “I think screen should”.
- **Self-corrections:** “sorry”, “I mean”, “no, wait” explicitly included; mid-sentence retractions replaced by the final phrase; false starts such as “I could not, I’m not getting” collapse to the final version. Both values remain only when the speaker is comparing options.
- **Unclear audio:** transcribe only defensible fragments; do not complete sentences or infer missing words; an incomplete sentence is allowed; empty response if nothing is intelligible.
- **Vocabulary guard:** preferred glossary spellings are used only when the audio clearly refers to them; never substitute an unrelated word.

### Glossary

- Small built-in product/technical vocabulary: **FlowClone, Wispr Flow, OpenRouter, DeepSeek, Tailscale, Gemini**. No personal terms are hardcoded.
- Optional user vocabulary in **Settings → OpenRouter → Vocabulary**, one term per line. Terms are stored locally and sent to OpenRouter with each request as spelling hints; the UI states this.
- Prompt injection uses `Glossary.BuildEffectiveTerms` (built-ins + user terms, deduplicated, capped at 60).
- Conservative post-processing (`GlossaryCorrector`) only fixes unique product aliases and only with context:
  - “WhisperFlow / Whisper Flow” → “Wispr Flow”;
  - “Flow Cone / FlowCone / Flow Clone” → “FlowClone” only in app/product context;
  - “Open Router” → “OpenRouter” only with API/model/provider context;
  - “Deep Seek” → “DeepSeek” only with model/API context.
- **Not** replaced: “tailgate”, “flow control”, “an open router on the shelf”. User terms are never auto-replaced.

### Deterministic post-processing

`CleanText` now runs, in order: list spacing/CRLF → glossary aliases → `GrammarPolish` → `CorrectionPolish` → `ParagraphPolish`.

- `GrammarPolish`: narrow patterns such as “did workout my” → “worked out my”, “a transcribe” → “a transcription”, “one of the difference” → “one of the differences”, “on a video” → “in a video”, “I think screen should” → “I think the screen should”, “waveform in waveform” → “waveform”.
- `CorrectionPolish`: handles comma-introduced “sorry / I mean / no wait” when a common verb/connector precedes the retracted phrase; does not touch an apology such as “I am sorry, I forgot”.
- `ParagraphPolish`: only when there is no existing blank line and at least three sentences; inserts a paragraph break before strong markers (For example, Currently, I’m thinking, What do you think, Can you also, Instead of, The idea here, However). It never changes words.

No model, audio, hotkey or insertion changes. No second LLM call.

## Results

### Overall rubric (FlowClone, 1–5)

| Dimension | Baseline | Round 1 | Δ |
|---|---|---|---|
| Accuracy | 4.43 | **4.47** | +0.04 |
| Meaning preservation | 4.63 | **4.67** | +0.04 |
| Grammar | 3.67 | **4.00** | **+0.33** |
| Formatting | 4.30 | **4.57** | **+0.27** |
| Minimal unnecessary rewriting | 4.47 | **4.50** | +0.03 |

### By category

| Category | Accuracy | Meaning | Grammar | Formatting | Minimal rewrite |
|---|---|---|---|---|---|
| Numbered (3) | 4.67 (same) | 4.33 (same) | 4.33 (same) | 4.67 (same) | 4.33 (same) |
| Collection (2) | 4.00 (same) | 3.50 (same) | 3.50 (+0.50) | **4.00 (+2.00)** | 3.00 (same) |
| Professional (3) | 4.67 (same) | 5.00 (same) | **4.33 (+0.66)** | 4.67 (+0.34) | 4.67 (same) |
| Correction (4) | 4.50 (+0.25) | 4.75 (+0.25) | **3.25 (+0.75)** | **3.75 (+0.50)** | 4.25 (same) |
| Long (4) | 3.75 (−0.25) | 4.25 (same) | 3.25 (−0.25) | 4.00 (+0.25) | 3.75 (same) |
| Conversation (4) | 4.75 (+0.25) | 4.75 (same) | 4.50 (+0.25) | 5.00 (same) | **5.00 (+0.25)** |
| Technical (4) | 4.50 (same) | 5.00 (same) | **4.75 (+0.75)** | 5.00 (same) | 5.00 (same) |
| Short (3) | 5.00 (same) | 5.00 (same) | 4.67 (same) | 5.00 (same) | 5.00 (same) |
| Indian English (3) | 4.33 (same) | 5.00 (same) | 3.33 (+0.33) | 5.00 (same) | 5.00 (same) |

### Automated agreement

| Metric | Baseline | Round 1 |
|---|---|---|
| WER vs Wispr ASR (normalized) | 9.8% | 10.0% |
| WER vs Wispr final (normalized) | 11.6% | **10.6%** |
| Near-exact (WER ≤ 6%) | 11/30 | 11/30 |

WER is relative agreement, not an accuracy verdict; formatting and grammar changes inflate it. The small increase vs ASR is consistent with the deliberate grammar/format changes; agreement with Wispr’s final text improved.

- **Cost:** baseline $0.02496 → **$0.02609** for the 30 requests (longer prompt; +4.5%).
- **Latency:** baseline 2.63 s → **2.72 s** mean (+0.09 s).
- **Failures:** 0/30.
- **Negative suite:** 5/5 passed (see below); cost $0.00225.

## What improved

| Case | Change |
|---|---|
| **C05** | The announced “a few things…” collection is now a colon introduction plus three `-` bullets (baseline: prose). Formatting 2→5. |
| **C06/C10/C16/C30** | Topic shifts now produce two paragraphs (C06, C10, C16, C30); C11 also splits. |
| **C08** | “a AI” → “an AI”. |
| **C09** | The “text-to-speech, sorry, speech-to-text” retraction is resolved to “speech-to-text”; WER 0.15→0.12. |
| **C11** | The first “one of the APIs …, sorry, one of the models …” retraction is resolved; WER 0.20→0.16. The later “or I mean …” remains. |
| **C12/C16/C17** | “Wispr Flow” no longer becomes “WhisperFlow”; C17’s false start is removed; WER 0.25→0.19. |
| **C22** | “found out a big bug” → “found a big bug”. |
| **C23** | “most of the times” → “most of the time”. |
| **C24** | “I think screen” → “I think the screen”. |
| **C30** | “on a video” → “in a video”; “The idea here” starts a new paragraph. |
| **C04** | No longer over-numbered. It is an **unannounced activity narrative**, so prose is the correct negative behaviour; it is not converted to bullets. |

## Remaining failures / regressions

- **C14 — hallucination remains (high severity).** The audio is garbled; FlowClone still adds “more precise” and “long and short”, which the ASR does not support. The stronger partial-transcription rule did not fix this single-pass failure. No second call was added. This remains the main product limitation.
- **C11 — partial.** The “sorry” retraction is fixed; the later “or I mean the moves to moves to a DeepSeek API” is still messy. WER improved but the sentence is not clean.
- **C03 — meaning loss.** The leading “No.” is still dropped, and run-on “And” constructions remain. WER 0.16→0.15.
- **C04 — intentional prose.** It is not a clearly announced collection, so bullets are not forced. Compared with Wispr’s bullets it still looks different; this is a deliberate negative guard, not an unaddressed formatting bug.
- **C15 — minor regression.** The duplicate “in waveform” is fixed, but “other than mic for icon” remains and the WER moved 0.07→0.09. Grammar score 5→4.
- **C29/C30 — minor grammar.** “the DeepSeek model” and “upload to YouTube” are still not applied consistently.
- **Long category** accuracy/grammar dropped slightly (4.00→3.75, 3.50→3.25), driven by C14 and C15; this is reported as a real regression, not hidden.

## Negative regression suite

| ID | Check | Result |
|---|---|---|
| N01 | “a few things” with no list → no bullets | Pass |
| N02 | incidental “first/second” prose → no list | Pass |
| N03 | compare 4 and 3 → keep both | Pass |
| N04 | “The build passed.” → no added commentary | Pass |
| N05 | announced “a few things” with 3 items → bullets | Pass |

## Tests and build

- **115 unit/integration tests pass** (`dotnet test`, Release), 0 warnings/0 errors.
- New tests cover prompt rules, glossary normalization/prompt injection, product-alias positives/negatives, grammar patterns, correction patterns, paragraph rules, settings round-trip and no-secret storage.
- **Actual audio:** all 30 original recordings rerun; 0 failures; baseline preserved.
- The negative suite used 5 synthetic Windows SAPI clips (not human dictation), because the 30 real corpus has no negative over-formatting recording. This is labelled accordingly.
- No physical Android/Windows device insertion test was repeated; insertion was not changed.

## Files changed

- `src/FlowClone/OpenRouter/DictationPrompts.cs`
- `src/FlowClone/OpenRouter/Glossary.cs` (new)
- `src/FlowClone/OpenRouter/GlossaryCorrector.cs` (new)
- `src/FlowClone/OpenRouter/GrammarPolish.cs` (new)
- `src/FlowClone/OpenRouter/CorrectionPolish.cs` (new)
- `src/FlowClone/OpenRouter/ParagraphPolish.cs` (new)
- `src/FlowClone/OpenRouter/OpenRouterClient.cs`
- `src/FlowClone/Settings/AppSettings.cs`
- `src/FlowClone/UI/SettingsWindow.xaml`, `SettingsWindow.xaml.cs`
- `src/FlowClone/App.xaml.cs`
- Tests: `DictationPromptsTests.cs`, `GlossaryTests.cs`, `PolishTests.cs`, `SettingsTests.cs`, `OpenRouterClientTests.cs`
- `BENCHMARK_ROUND1_PLAN.md`, `BENCHMARK_REPORT_V2.md`, `benchmark/scores-v4.csv`, `benchmark/negative/*`
- Docs: `README.md`, `TEST_RESULTS.md`, `PROJECT_STATE.md`
- Package: `dist/FlowClone-1.0.0-win-x64.zip` (created with `scripts/publish.ps1`; no installed copy was replaced).

The original `BENCHMARK_REPORT.md`, 30 recordings, baseline outputs and `scores-baseline.csv` are unchanged. Private corpus remains excluded from version control.

## Limitations

- C14 shows a single-pass chat model can invent content on garbled audio; the prompt lowers some risk but cannot guarantee literalness. A second verification call or a dedicated STT model would be required to address it reliably; not added here.
- C11’s second correction and C03’s leading “No.” remain.
- C04 is prose by design; the benchmark’s original 2/2 collection-failure framing should be read as one announced collection (C05, fixed) plus one unannounced narrative (C04, negative guard).
- The corpus still lacks Hindi-English audio and email-app recordings.
- Wispr outputs may include user edits; the original fairness caveat remains.
