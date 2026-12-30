---
paths:
  - "Assets/**/Tests/**"
  - "Assets/**/*.cs"
---
# Testing Rules

- Every feature has `Tests/EditMode/` (pure rules) and `Tests/PlayMode/` only when scenes or physics are required (never mock Unity physics).
- Cover each public rule method's nominal case, every `Pre:` violation (`ContractException`), and every `Post:` boundary; assert balance invariants rather than brittle tuning constants.
- Procgen snapshots live in `Tests/Snapshots/`; update only when `GeneratorVersion` increments.
- Tag multi-seed/stress fixtures with `[Category("Slow")]` so PR EditMode stays fast while Nightly runs the full sweep.
