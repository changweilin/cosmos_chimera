# AGENTS.md — AI Workflow Protocol

Project overview, commands, hard invariants, and doc routing live in `CLAUDE.md`.

## 1. Onboarding
1. Read `CLAUDE.md` and `docs/roadmap/README.md` ("Now") -> the assigned item row in `demo.md` / `phase-N.md`. Check `git log -- <path>` only when blocked.
2. If `docs/open-questions.answers.json` has unprocessed answers, digest them into design docs and clean both `answers.json` and `open-questions.html` first (see `.claude/rules/docs-and-progress.md`).
3. Load matching `.claude/rules/` by edited path: `Assets/**/*.cs` -> `code-contracts.md`, `unity-csharp.md`, `testing.md` · `Data/**`, `tools/**` -> `data-content.md` · `docs/**` -> `docs-and-progress.md`.

## 2. Boundaries
- The user assigns all tasks and reviewers. Never self-dispatch external CLIs or hardcode model routing.
- Keep diffs minimal and task-scoped. Do not refactor unrelated code or touch items locked with `🔒 <agent>`.
- Ambiguous requirements: check `docs/open-questions.html`. If marked provisional and affecting `Data/` numbers only, follow it and note in the commit; otherwise add the question, stop only that item, and continue unaffected work. Never write silent workarounds or dummy data to bypass blockers.

## 3. Done & Handoff
Done = relevant tests green (EditMode; add PlayMode for scene/physics; add `tools/validate-data` for `Data/`).
1. **Commit message is the handoff**: what changed, why, verification numbers, remaining/next.
2. Set item status to `✅`, or `🟨` for mandatory-review categories (ADR/`Api/` contract, spherical math, gen reproducibility, netcode, save format/migration, security, final balance). Only high-severity findings block; med/low go to `docs/tech-debt.md`. `🟨` does not block downstream work; finalized balance/design requires user confirmation.
3. Update `docs/roadmap/README.md` ("Now") and table statuses when next steps or blockers (`🟦`/`⛔`) change.
4. Register all visual proof / image-pick reviews as `<article id="VP-*">` cards with matching `SPEC` entries in `docs/open-questions.html#visual-proofs` (never only raw `Logs/` links or separate review lists).

## 4. Output
- Code-first; explain only non-obvious decisions.
- Data outputs must be schema-valid JSON matching `Data/schemas/*.schema.json`, not prose tables.
