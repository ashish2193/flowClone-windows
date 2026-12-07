# Private benchmark corpus

This folder contains **real dictation recordings from the local Wispr Flow history**. Treat it as private user data.

- `corpus/` — 30 WAV files extracted read-only from `%APPDATA%\Wispr Flow\flow.sqlite` (`History.audio`).
- `results/wispr/` — the text Wispr Flow stored for each recording (`pastedText`, falling back to HTML-stripped `formattedText`).
- `results/wispr-asr/` — Wispr's raw ASR text for the same recording (`asrText`), used as the accuracy reference.
- `results/flowclone/` — FlowClone's new output from the same WAV via the production `OpenRouterClient`, model `google/gemini-3.1-flash-lite`, Natural mode, prompt unchanged.
- `private/manifest.json` — full mapping between case IDs, source row IDs, audio and transcripts. **Do not share.**
- `private/comparison.txt` — full side-by-side text. **Do not share.**
- `scores.csv` — case IDs, categories, metrics and manual rubric scores (no transcript text).

## Method

1. Selected 30 real recordings covering nine categories; excluded medical, financial, credential and personal-confidential content.
2. Extracted the paired audio and Wispr output from the local database in read-only mode.
3. Ran FlowClone on exactly the same WAV files.
4. Normalized text for approximate WER (lowercase, punctuation removed, digits/number words collapsed).
5. Manually scored each pair on a 1–5 rubric: accuracy, meaning, grammar, formatting, minimal rewriting.

## Delete

To remove the private audio/transcripts:

```powershell
Remove-Item .\benchmark\corpus -Recurse -Force
Remove-Item .\benchmark\private -Recurse -Force
Remove-Item .\benchmark\results -Recurse -Force
```

The redacted report (`BENCHMARK_REPORT.md`) and `scores.csv` remain.
