# FlowClone vs Wispr Flow — 30 real-recording benchmark

Date: 2026-11-04. FlowClone model: `google/gemini-3.1-flash-lite`, Natural mode. Prompt and source code unchanged for this benchmark.

## Method and honesty statement

- **Corpus:** 30 real human dictations taken from the local Wispr Flow history (read-only), totaling **19.4 minutes / 1,906 words**, 16 kHz mono WAV, 2.6–120 s. The exact “three things” example is case C01.
- **Wispr Flow side:** the transcript Wispr Flow actually produced and pasted for each recording (`pastedText`; `formattedText` was HTML internally). It was **not re-run live**; it is the stored output from the same audio. 23/30 records also have a user `editedText` field, so some Wispr outputs may include manual edits — a fairness caveat in Wispr's favour.
- **FlowClone side:** a fresh run of the production `OpenRouterClient` on exactly the same extracted WAV files, one request each, Natural mode, current prompt.
- **Reference:** Wispr's stored ASR (`asrText`), not a human transcript. WER is normalized and approximate; formatting changes inflate it. The exact example and manual review validate the method, but this is not human-verified ground truth.
- **Corpus gaps:** the history contains **no Hindi-English speech** (only English audio that mentions speaking Hindi) and **no email-app recordings**. “Professional” cases are work/technical planning dictations. These categories are missing, not synthesized.

## Corpus

| Category | n | What it covers |
|---|---|---|
| Numbered lists | 3 | Three-item explanation, four-item to-do, long economic argument with a list |
| Unnumbered collections | 2 | “A few things…” lifestyle/activity collections |
| Professional / work | 3 | Deep-research agent, messaging setup, AI product-manager notes |
| Self-corrections | 4 | Mid-sentence “sorry / I mean”, model choices, architecture changes |
| Long paragraphs | 4 | 40–70 s technical/product dictations |
| Conversation | 4 | Short requests, UI feedback, model questions |
| Technical | 4 | App bugs, screen timeout, model allow-list, UI feedback |
| Short commands | 3 | 3–14 word commands/notes |
| Indian English | 3 | Cost/model questions, article/video plan |

## Automated agreement

| Metric | Mean |
|---|---|
| WER vs Wispr ASR (normalized) | **9.8%** |
| WER vs Wispr final text (normalized) | **11.6%** |
| Wispr formatting change vs its own ASR | 11.0% |
| Near-exact cases (WER vs Wispr ≤ 6%) | **11 / 30** |

WER is a relative agreement metric, not an accuracy verdict: list formatting, number style and legitimate cleanup all count as differences. C01 is a perfect content/format match despite a 10% WER vs ASR because the ASR contains “First one / Secondly / Thirdly”.

## Manual rubric (FlowClone, 1–5; 5 best)

| Category | Accuracy | Meaning | Grammar | Formatting | Minimal rewriting |
|---|---|---|---|---|---|
| Numbered (3) | 4.67 | 4.33 | 4.33 | 4.67 | 4.33 |
| Conversation (4) | 4.50 | 4.75 | 4.25 | 5.00 | 4.75 |
| Technical (4) | 4.50 | 5.00 | 4.00 | 5.00 | 5.00 |
| Short (3) | 5.00 | 5.00 | 4.67 | 5.00 | 5.00 |
| Professional (3) | 4.67 | 5.00 | 3.67 | 4.33 | 4.67 |
| Indian English (3) | 4.33 | 5.00 | 3.00 | 5.00 | 5.00 |
| Long (4) | 4.00 | 4.25 | 3.50 | 3.75 | 3.75 |
| Correction (4) | 4.25 | 4.50 | 2.50 | 3.25 | 4.25 |
| Collection (2) | 4.00 | 3.50 | 3.00 | **2.00** | 3.00 |
| **Overall** | **4.43** | **4.63** | **3.67** | **4.30** | **4.47** |

Per-case scores are in `benchmark/scores.csv`. The scores are my manual judgments, not an independent panel.

## Where FlowClone matches Wispr

- **Exact example (C01):** both produced the same colon + three numbered points; “till” → “to”.
- **Numbered lists (C01–C03):** 3/3 correct structure, including a four-item to-do and a list embedded in a long economic argument.
- **Short/clear dictation:** C07, C19, C20, C24, C25, C26, C27 are exact or near-exact; 11/30 cases are within 6% agreement.
- **FlowClone is more literal:** it preserves detail and rarely adds summaries. That is useful when the user wants their words, but it also preserves disfluency.

## Recurring failure patterns

### 1. Unnumbered collections are not bulleted — 2/2 cases (highest-impact formatting gap)

- C04: speaker announces “a few things…” and describes a sequence of activities. Wispr produced an intro plus four `-` bullets. FlowClone produced two prose paragraphs with no list.
- C05: same — Wispr produced three bullets; FlowClone merged the items into continuous prose and combined two distinct goals.

The current rule only fires for clearly numbered points. The collection category scored **2.0/5 formatting** versus 4.3 overall.

### 2. Long mid-sentence self-corrections are not always resolved — 1/4 correction cases

C11 kept the retraction verbatim:

> “one of the APIs from OpenRouter, sorry, one of the models from OpenRouter API…”

Wispr resolved it to “one of the models from the OpenRouter API”. The correction category scored **2.5/5 grammar** and **3.25/5 formatting**. The other three correction cases were handled.

### 3. Grammar cleanup is inconsistent — 15/30 cases at 3/5 or below

Recurring examples:

- article: “become **a AI** product manager” (C08) and “I think **DeepSeek** 4.1…” missing “the” (C29)
- countability: “most of the **times**” (C23)
- preposition: “**on** a video”, “**on** YouTube” (C30)
- verb form: “I did **workout** my chest” (C04), “I **found out** a big bug” (C22)
- tense: “I **used** the Alt key” (C21)
- comma splices / run-ons: C03, C05, C06, C11, C12

Wispr corrected these consistently. FlowClone often preserves the ASR’s grammar while cleaning punctuation.

### 4. Proper nouns are not protected — 3/30 cases

- “Wispr Flow” became **“WhisperFlow”** (C16) and **“Whisper flow”** (C12)
- “FlowClone” became **“FlowCone”**, and “Wispr Flow” became **“WhisperFlow”** (C17)

These are high-visibility errors for a dictation product. FlowClone did correctly recover “DeepSeek” from an ASR “DfC KPI” in C10, so the failure is specific to product names not in the model’s context.

### 5. Disfluency/repetition is retained — 7/30 cases

Examples: “moves to moves to” and “the model is STT model is” (C11/C12), “in this, in building this” (C28), “with more where the money could have been utilized better” (C03), “You know” (C16). The prompt says to remove fillers, but the model is conservative with mid-sentence repetition.

### 6. Long dictations often remain one paragraph — 6/30 cases

C06, C10, C11, C12, C14 and C16 stayed as a single block; Wispr split them into 2–3 topic paragraphs. Formatting scores for long/correction categories are 3.75 and 3.25.

### 7. Meaning risk: one severe hallucination — C14

On a garbled 69-second clip, FlowClone invented content:

> “It should help me tell me that whether I use something in the voice or whether some other word could have been **more precise**. The other word I have used is something that can be **long** and can be **shorter**.”

The ASR only says “whether I use something else, or whether some other word could have been… decide whether…”. This is the only case scored **2/5 meaning** and **1/5 minimal rewriting**. It is a low-frequency but high-severity pattern.

### 8. Literal word-number style

FlowClone keeps “four sets / three, four minutes / 15:25”; Wispr normalizes to “4 sets / 3–4 minutes / 3:25”. This is not a spec violation (preserve as spoken) but is a visible difference. It should be a deliberate setting, not an accident.

### 9. Minor meaning losses

- C03 dropped the leading **“No.”**, which carries disagreement.
- C05 merged “distributing it” with “reviewing whether my communication skills are good”.
- C11 kept the retracted phrase, leaving two competing versions.

## Wispr Flow comparison

- Wispr was stronger on **unnumbered collections, paragraphing, grammar, proper nouns and the long self-correction**.
- FlowClone was equal on **numbered lists, short commands, clear conversational dictation and the exact example**.
- FlowClone’s advantage is lower rewriting and literal preservation; its disadvantage is that it preserves disfluency and ASR grammar.
- The result is not a win/loss score: 11/30 cases are near-exact, and the biggest gaps are concentrated in collections, long-form cleanup and proper nouns.
- Wispr’s stored output may include user edits (23/30 records have an edit field), so its quality may be flattered relative to FlowClone’s raw model output.

## Proposed targeted improvements (not implemented)

No prompt or source change was made after these failures. Proposed order, based on corpus evidence:

1. **Collection trigger for bullets** — when the speaker announces “a few things / some things / things to / here’s what” without numbering, produce `-` bullets. Target C04/C05. Risk: over-listing ordinary prose; test against the prose cases.
2. **Long-clause self-correction** — explicitly resolve “sorry / I mean / no wait” even mid-sentence, removing both the retraction and the duplicate. Target C11.
3. **User dictionary / proper-noun glossary** — preserve and correct known product names (Wispr Flow, FlowClone, OpenRouter, DeepSeek, Tailscale, Gemini). This is a product feature, not only a prompt line; target C12/C16/C17.
4. **Conservative grammar cleanup** — article before vowel sounds (“a AI” → “an AI”), countability (“most of the times” → “most of the time”), prepositions (“on a video” → “in a video”), verb forms (“workout” → “work out”). Target C04/C08/C22/C23/C29/C30; avoid broad rewriting.
5. **Disfluency and paragraph cleanup** — drop sentence-initial “And/So/Basically/You know” when non-semantic, collapse immediate repeats, and split at clear topic changes. Target C03/C06/C11/C12/C16/C28. Test for meaningful discourse markers.
6. **Hallucination guard** — for long or low-confidence audio, prefer a partial literal transcription or an explicit “unclear” outcome; do not invent. C14 shows the current one-request design can fabricate. A second verification pass or a dedicated STT gate would change the one-request architecture and needs a product decision.
7. **Number-style setting** — choose “as spoken” (current) or “normalize numbers/time” (Wispr-like) explicitly.
8. **Close the corpus gaps** — record 3–5 Hindi-English clips and 5 email/message dictations before claiming coverage of those categories.

## Limitations

- 30 recordings, one user, one day, one FlowClone model; not statistically representative.
- Wispr output is stored, not re-run; 23/30 have edit metadata.
- Reference ASR is Wispr’s, not human ground truth; WER is approximate.
- No Hindi-English audio and no email-app recordings in the history.
- The review is not blind; the reviewer saw both outputs.
- FlowClone was exercised through the production client, not the GUI hotkey/insertion path (insertion was verified separately).

## Cost and files

- FlowClone: 30 requests, **$0.02496**, mean latency **2.63 s**, 0 failures.
- Wispr subscription cost not exposed.
- Private corpus/results: `benchmark/` (excluded from git; delete with the commands in `benchmark/README.md`).
- Per-case scores: `benchmark/scores.csv`.
- No prompt or source changes were made for this benchmark.
