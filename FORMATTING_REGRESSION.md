# Formatting Quality — Diagnosis and Regression Results

Date: 2026-11-04. Model: `google/gemini-3.1-flash-lite`. Audio: Windows SAPI synthesized speech (the exact user example plus nine variants), same audio → OpenRouter → `CleanText` path as the app.

## Task 1 — Diagnosis

| Question | Finding |
|---|---|
| Does the audio model return formatted text directly, or is there a separate formatting step? | **One request.** The audio model returns the final text; there is no separate formatter. |
| Does the prompt explain how to recognise enumerated speech? | **No.** It only said “Use a list only when the speaker explicitly enumerates distinct items” and gave no patterns, no introduction/colon rule, no lead-in removal, and no bullet-vs-number distinction. |
| Is the model told to preserve conversational sequencing words? | Effectively yes: “Transcribe faithfully”, “Keep meaningful discourse markers”, and “Never summarise, shorten, expand” biased the model to verbatim paragraphs, including “First one”, “Secondly”, “And thirdly”. |
| Is the app showing raw transcription instead of a formatted response? | There is only one response; the app correctly shows what the model returns. It was not discarding a formatted response. |
| Is the response altered or stripped by post-processing? | No. `OpenRouterClient.CleanText` only trimmed whitespace and removed an outer code fence. It did not add or remove lists. |

**Root cause:** the model was asked to transcribe and format, but the prompt contained no structural formatting policy. “Transcribe faithfully” and “keep discourse markers” outweighed the single generic list sentence, so the model returned the spoken paragraphs verbatim with sequencing words and the grammar slip (“till my office”).

## Task 2 — Changes

### Prompt (`src/FlowClone/OpenRouter/DictationPrompts.cs`)

- Added a **Structure rules** section:
  - enumerated patterns: first/second/third, firstly/secondly/thirdly, first one/second one/third one, one/two/three, the first thing/the second thing, another point/additionally/finally;
  - introduction stays a separate sentence ending with a colon and one blank line;
  - if speech starts directly with “Firstly”, the list starts at item 1 — never promote item 1 to an intro;
  - remove structural lead-ins (“First one”, “Secondly”, “And thirdly”, “Another point is that”, “Additionally”, “Also”, “Finally”);
  - numbers when the speaker numbers/orders points; `-` bullets for an unnumbered collection;
  - do not list incidental “first/second” in prose, dates, floors, etc.;
  - no Markdown headings/bold/tables/code fences;
  - no invented count, heading or summary.
- Added a **Grammar and meaning** section: correct unambiguous slips (“till” → “to”, “discuss about” → “discuss”) without changing facts, names, numbers, terminology, code or the language mix; restructuring is allowed but summarising/omitting/adding is not.
- Reworked mode rules: Natural/Professional/Email/Notes use lists when the speech clearly enumerates; **Verbatim explicitly overrides** structural formatting (“Do not convert speech into lists”).
- Clarified that sequencing words may be dropped when replaced by list numbers, while semantic markers (however, therefore, but, because) stay.

### Output normalisation (`src/FlowClone/OpenRouter/OpenRouterClient.cs`)

- Ensures one blank line between a colon introduction and a numbered/bulleted list.
- Converts line endings to **CRLF** so Notepad/Word paste each item on its own line. This is not content rewriting; it preserves every character of the model's text.
- Still trims only outer whitespace and strips an outer code fence.

## Before and after — exact user example

Input (synthesized from the user’s text): “There are three things expected to happen today. First one, traffic … goes till my office … Secondly … And thirdly …”

**Before**

```
There are three things expected to happen today.

First one, traffic is expected to increase because the main highway through which traffic goes till my office has been broken. It is under repair.

Secondly, the weather is expected to worsen in AQI terms.

And thirdly, the day is going to be shortened.
```

**After**

```
There are three things expected to happen today:

1. Traffic is expected to increase because the main highway through which traffic goes to my office has been broken; it is under repair.
2. The weather is expected to worsen in AQI terms.
3. The day is going to be shortened.
```

The only stylistic difference from the requested wording is “broken; it is under repair” instead of two sentences. Meaning, facts and terminology are unchanged.

## Regression matrix (live audio)

| # | Case | Output | Result |
|---|---|---|---|
| 1 | Explicit numbered list / intro | “There are three steps:” + 1–3 list | Pass |
| 2 | “Firstly / secondly / thirdly” | Starts at `1.` with no invented intro | Pass |
| 3 | “First one / second one / third one” | Intro colon + 1–3 list | Pass |
| 4 | “One / two / three” | “We need to do three things:” + 1–3 list | Pass |
| 5 | Unnumbered collection | “There are a few things to bring:” + `-` bullets | Pass |
| 6 | Prose with incidental “first/second” | Two prose paragraphs, no list | Pass |
| 7 | Self-corrections inside list | “Sam, no, Sarah” → Sarah; “4 pm, actually 3 pm” → 3:00 p.m. | Pass |
| 8 | Professional work dictation | Intro colon + 3 numbered updates | Pass |
| 9 | Continuous paragraphs | Unchanged prose, no forced list | Pass |
| 10 | “Another point / additionally / finally” | Lead-ins removed; 1–3 list | Pass |
| 11 | Hindi-English mixed (text transcript, no Hindi TTS voice) | “Kal main office jaunga…” preserved; correction resolved; intro + 2-item list | Pass (text-only) |
| 12 | Verbatim mode | Wording preserved: “First one”, “Secondly”, “And thirdly”, “till my office”; no list | Pass |

Example 10 after the final rule fix:

```
A couple of points:

1. The invoice is overdue.
2. The vendor needs a reminder.
3. We should update the tracker.
```

## Meaning preservation

- Facts, numbers, names, dates, technical terms (“AQI”), the language mix and self-corrections were preserved in every case.
- No summarisation observed; the intro’s “a couple of points” was kept even though the speaker listed three (we do not correct the speaker’s count).
- The model merged “It is under repair” with a semicolon. This is the only wording-level deviation from the requested example.

## Automated tests

`dotnet test` — **79 passed, 0 failed**. New tests:

- prompt contains every enumeration pattern, the no-intro-promotion rule, the unnumbered-collection rule, bullet-vs-number guidance, grammar examples, and the Verbatim override;
- numbered and bulleted responses are preserved intact by `CleanText`;
- a colon introduction followed immediately by a list gains one blank line and CRLF endings.

## Verification scope

- **Actual audio:** ten synthesized-speech clips through the real OpenRouter model and the production client/prompt, plus one Verbatim-mode run using the exact example. Not a human microphone recording.
- **Text-only:** Hindi-English code-switching, because no Hindi TTS voice is installed on this machine. The audio model’s Hindi transcription itself was not re-verified here.
- The app inserts the returned text unchanged (aside from the blank-line/CRLF normalisation), verified earlier with the insertion harness.
- Measured live spend for the formatting runs: **about $0.0103** at the key’s pricing.

## Files changed

- `src/FlowClone/OpenRouter/DictationPrompts.cs`
- `src/FlowClone/OpenRouter/OpenRouterClient.cs` (list spacing + CRLF only)
- `src/FlowClone.Tests/DictationPromptsTests.cs`
- `src/FlowClone.Tests/OpenRouterClientTests.cs`
- `TEST_RESULTS.md`, `README.md`, `ARCHITECTURE_DECISION.md`, `PROJECT_STATE.md`
