---
paths:
  - "Assets/**/*.cs"
---
# Comment & Contract Rules (C#)

## 1. Design by Contract
Every `public` / `protected` member and every type in a feature's `Api/` requires XML docs with `<summary>` (promise, not implementation) and `<remarks>` containing `Pre:`, `Post:`, and `Side effects:` (`none` if pure).
- Exempt: `Tests/` fixtures and `[Test]` methods; self-evident `enum` members (covered by the enum type's contract).
- Enforce preconditions in Editor / Development builds via `Contract.Requires(...)` (`Core/Contracts`, stripped in Release), not `Debug.Assert`.
- Contract changes are breaking: update all callers and tests together, and note the break in the commit message.

## 2. Why, Not What
- Inline comments explain non-obvious tradeoffs, math derivations, platform quirks, performance reasons, or requirement origins (`// REQ: <doc#anchor>`).
- Omit comments that restate syntax or method names.

## 3. Chesterton's Fence
- Do not refactor or remove code that looks redundant/odd if it guards hardware, performance, engine bugs, or legacy compatibility.
- Mark such workarounds with:
  `// FENCE: <why it exists> · <how to verify still needed> · <issue/ADR/link>`
- Leave suspected unmarked fences intact and flag them in the commit message for human review.
