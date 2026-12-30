---
paths:
  - "Assets/**/*.cs"
---
# Contract & Fence Rules (C#)

- **Design by Contract**: Every `public`/`protected` member and every type in `Api/` requires `<summary>` and `<remarks>` with `Pre:`, `Post:`, and `Side effects:` (`none` if pure). Exempt: `Tests/` and self-evident `enum` members.
- Enforce preconditions via `Contract.Requires(...)` (`Core/Contracts`, stripped in Release), not `Debug.Assert`. Update callers/tests together on contract changes.
- **Chesterton's Fence**: Preserve non-obvious hardware/engine/compat guards and tag with `// FENCE: <why> · <how to verify> · <issue/ADR>`. Flag suspected unmarked fences in commit messages.
- Tag requirement-driven inline comments with `// REQ: <doc#anchor>`.
