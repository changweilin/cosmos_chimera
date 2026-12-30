---
paths:
  - "Assets/**/*.cs"
---
# Unity / C# Project Invariants

- Rule layers live under `Runtime/Model/` as pure C# `sealed class` / `struct` (zero `MonoBehaviour`); inject dependencies from `Bootstrap`.
- Spherical gravity: set `Rigidbody.useGravity = false` and apply force via `PlanetGravity`.
- Deterministic RNG: use `Core/Random/Pcg32` for procgen; restrict `UnityEngine.Random` to VFX/presentation.
- Async: prefer Unity 6 `Awaitable`; never mix coroutines and async in the same flow.
- New packages require an ADR in `docs/decisions/` before modifying `Packages/manifest.json`.
