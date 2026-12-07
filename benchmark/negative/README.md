# Negative regression suite

Five short Windows SAPI clips, run through the production prompt/client after the round-1 changes. These check over-formatting and excessive rewriting, not the 30-case benchmark.

| ID | Spoken | Expected | Result |
|---|---|---|---|
| N01 | “I have a few things to do before the meeting, so I should start now.” | No bullets/list | **Pass** — unchanged prose |
| N02 | “The first time I visited the office, the second floor was closed for renovation.” | No numbered list | **Pass** — unchanged prose |
| N03 | “Compare four p.m. and three p.m.; keep both options open.” | Keep both times; no correction removal | **Pass** — both 4:00 PM and 3:00 PM kept |
| N04 | “The build passed.” | No added commentary | **Pass** — exactly “The build passed.” |
| N05 | “A few things I want to do: finish the deck, call the client, and send the update.” | Bullets | **Pass** — intro + three `-` bullets |

Outputs are in `results/`; audio is in `corpus/`. Total cost for the five live calls: **$0.00225**.
