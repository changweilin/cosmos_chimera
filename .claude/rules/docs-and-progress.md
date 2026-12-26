---
paths:
  - "docs/**"
  - "CLAUDE.md"
  - "AGENTS.md"
---
# Docs & Progress Rules

## Layering (Progressive Disclosure)
- Keep entry files (`CLAUDE.md`, `AGENTS.md`, `docs/roadmap/README.md`) under 80 lines: routing and triggers only.
- Split single docs exceeding 200 lines. Define each concept once and link to it elsewhere.

## Single Source of Truth for Progress
| What | Where |
|---|---|
| Active next steps | `docs/roadmap/README.md` (future only; rewrite/delete when done) |
| Item definitions & status | `docs/roadmap/phase-N.md`, `demo.md` |
| Completed work & verification metrics | Commit messages (`git log -- <path>`) |
| Deferred med/low review debt | `docs/tech-debt.md` |

Never write progress logs into `CLAUDE.md` or `AGENTS.md`.

## Decisions & ADRs
- `docs/design/` holds finalized current specs only (no decision history); ask the user before altering them.
- When `docs/open-questions.answers.json` contains unprocessed answers, write finalized parts into design docs (and add an ADR if needed), remove answered cards/`SPEC` from `docs/open-questions.html`, and delete handled keys from `answers.json` (`{}` when empty). Keep or open follow-up cards for incomplete answers or new ambiguities.
- Visual proof picks (`VP-*`) live under `<section id="visual-proofs">` in `docs/open-questions.html`: optional `../Logs/.../index.html` link, up to 4 visible `.shots` thumbnails + `<details class="shot-fold">` for remaining images, and a matching `SPEC` entry (`R('verdict', ...)`, `T('picks', ...)`). Remove completed `VP-*` cards/`SPEC` and update roadmap links when digesting answers.
- ADR format (`docs/decisions/ADR-XXXX-<slug>.md`): Status / Context / Decision / Consequences / Alternatives.
