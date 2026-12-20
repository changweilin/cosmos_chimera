---
paths:
  - "Assets/**/*.cs"
---
# Unity / C# Rules

- Keep rule layers (combat, stats, evolution, procgen) as pure C# `sealed class` / `struct` under `Runtime/Model/`. `MonoBehaviour` handles input, presentation, and glue only.
- Avoid GC allocations in `Update` and hot paths (no LINQ, closures, `new List`); reuse preallocated buffers.
- Use `[SerializeField] private` instead of public serialized fields.
- Inject dependencies from the `Bootstrap` composition root; avoid `FindObjectOfType` / `GameObject.Find` at runtime.
- Gravity: set `Rigidbody.useGravity = false` and apply spherical force via `PlanetGravity`.
- RNG: use `Core/Random/Pcg32` for procgen; restrict `UnityEngine.Random` to VFX/presentation.
- Async: prefer Unity 6 `Awaitable`; do not mix coroutines and async in the same flow.
- New packages require an ADR in `docs/decisions/` before modifying `Packages/manifest.json`.
- Formatting and naming are enforced by `.editorconfig` and Roslyn analyzers.
