# Benchmark Round 1 — Proposed Changes (written before implementation)

Scope: **Windows FlowClone only**. The 30 real recordings, baseline outputs, manifest and `BENCHMARK_REPORT.md` are preserved unchanged. No model, audio, hotkey or insertion changes. No second LLM call.

## Evidence to address

| Finding | Evidence |
|---|---|
| Unnumbered collections | C05 clearly announces “a few things…” but FlowClone kept prose; C04 is an activity narrative with no announcement (kept as a negative case). |
| Grammar | 15/30 ≤3/5: articles, countability, prepositions, verb forms, run-ons. |
| Long self-correction | C11 kept “one of the APIs from OpenRouter, sorry, one of the models…”. |
| Product names | “Wispr Flow” → “WhisperFlow/Whisper flow” (C12/C16/C17). |
| Paragraphs | Six long items stayed one block. |
| Hallucination | C14 added “more precise / long … shorter” not supported by the audio. |

## A. Prompt changes

1. **Unnumbered collections**
   - Detect clearly announced collections: “a few things”, “some things I want to do”, “here is what I want to cover”, “the following”.
   - Keep the introduction, colon + one blank line, then `-` bullets; each item starts with its content; never number an unnumbered collection.
   - Negative guard: do not bullet ordinary prose, a single comma-separated series, one-item mentions, or an unannounced activity narrative.
2. **Paragraphs**
   - New paragraph at a clear topic change, a new idea, or after an introduction that sets up a list; do not leave long dictation as one block.
   - Negative guard: do not split one idea into fragments.
3. **Grammar**
   - Local, meaning-preserving fixes for articles, prepositions, countability and verb forms; examples: “a AI” → “an AI”, “most of the times” → “most of the time”, “on a video” → “in a video”, “did workout” → “worked out”, “found out a big bug” → “found a big bug”, “a transcribe” → “a transcription”.
   - Do not add articles or formalise correct casual speech.
4. **Self-corrections**
   - Explicitly include “sorry”, “I mean”, “no, wait”, “actually” and “rather”. Replace the retracted phrase with the corrected phrase, removing the marker and duplicate. Keep both only when the speaker is comparing options.
5. **Unclear audio**
   - Transcribe only intelligible fragments; do not complete sentences, guess names/numbers, or add plausible detail. If nothing is reliably intelligible, return an empty response (the app then shows “No speech detected”).
6. **Vocabulary guard**
   - Use glossary spellings only when the audio clearly refers to that term; never replace an unrelated word.

## B. Glossary (configurable, conservative)

- **Built-in product/technical terms:** FlowClone, Wispr Flow, OpenRouter, DeepSeek, Tailscale, Gemini. Small product list, not personal terms.
- **User glossary:** optional, one term per line in Settings, persisted locally, injected as spelling hints into the prompt. Terms are sent to OpenRouter with the request; the UI says so.
- **No blind replacement:** a conservative post-processor only fixes unique product aliases, and only when the sentence has product context:
  - “Whisper Flow / WhisperFlow” → “Wispr Flow” (unique phrase).
  - “Flow Cone / FlowCone / Flow Clone” → “FlowClone” only with app/Wispr/FlowClone context.
  - “Open Router” → “OpenRouter” only with API/model/provider context.
  - “Deep Seek” → “DeepSeek” only with model/API/OpenRouter context.
  - “tailgate”, “flow control”, “open router on a shelf” remain untouched.
- User terms are **not** auto-replaced; the model uses them contextually.

## C. Tests

- Prompt-contract tests for every new rule and negative guard.
- Glossary/corrector unit tests (positive + negative context).
- Settings round-trip tests for the glossary; no secrets.
- Same 30 real recordings rerun with the new prompt; outputs in `benchmark/results/flowclone-v2`; baseline untouched.
- Re-score with the same rubric; category before/after table.
- New negative audio cases: “few things” with no list, incidental “first/second” prose, “compare 4 and 3” (keep both), “The build passed.” (no added content).
- Report cost, latency, failures and regressions.

## Non-goals

No model change, no audio change, no second model call, no unrelated UI, no changes to the original 30 recordings, baseline outputs or `BENCHMARK_REPORT.md`.
