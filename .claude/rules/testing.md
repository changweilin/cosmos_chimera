---
paths:
  - "Assets/**/Tests/**"
  - "Assets/**/*.cs"
---
# Testing Rules

- Every feature has `Tests/EditMode/` (mandatory for pure rules) and `Tests/PlayMode/` when scenes or physics are required.
- For each public rule method, cover at least: one nominal case, every `Pre:` violation (`ContractException`), and every `Post:` boundary.
- Procgen snapshots: store fixed-seed digest hashes in `Tests/Snapshots/`. Update snapshots only when `GeneratorVersion` increments, and explain why in the commit message.
- Test balance invariants (e.g. damage >= 0, CD >= floor), not brittle exact tuning numbers.
- Never mock Unity physics; put physics tests in PlayMode.
