# P7 Polish & Release

**Exit Criteria**: Steady 60 fps on target hardware; onboarding complete; audio/music integrated; installable release builds.

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P7-01 | Profiling & presets (`RuntimePerformanceMonitor`, PC 60 / Deck 40 / Low 30). Local PC 1080p probe: verdant med 11.82 ms (p95 18.32 ms, 2044 batches), ocean med 10.03 ms (p95 16.09 ms, 1384 batches). Pending: Steam Deck measurement | Min PC 60 fps; Deck 800p 30–40 fps; no GC spikes | 🟦 |
| P7-01a | Parallel planet load gen (`SettlementPlanner` v11+, `LandformSynth.GenerateAll`) | Major R=1280 load speedup; bit-identical synth; green tests | ✅ |
| P7-01b | Shadow rendering and submission on PC ([visual comparison](../open-questions.html#VP-P7-SHADOW)) | Compare standalone 1080p CPU, GPU, draw calls, FPS and P95 on four routes with unchanged shadow settings | ✅ |
| P7-07 | Steam Deck Verified checks (`SteamDeckCompliance`, 14 px text, accessibility). Pending: hardware verification | Passes Valve Deck compatibility checklist | 🟦 |
| P7-02 | Beginner Quest ([beginner-quest.md](../design/beginner-quest.md), P7-02a–i) | New player grasps summon & switch within 10 min | 🟨 |
| P7-02a | Onboarding save & 0–8 state machine (lobby lock, legacy migration) | New saves enter quest; old saves go to lobby; migration tested | 🟨 |
| P7-02b | Cradle Planet (`cradle_planet`, small, clear weather, no advanced dungeons, hidden from star select) | Deterministic; `ReproProbe` covered; no advanced POIs; always `Clear` | 🟨 |
| P7-02c | Character selection (3 presets over live planet) | Trilingual; gamepad usable | ✅ |
| P7-02d | Minimal dialogue box & placeholder friend lines | Gamepad/KBM advance; missing key fails tests | 🟨 |
| P7-02e | Starter choice (Sun/Moon/Star; rival/friend counter assignment) | Allocation matrix tested | ✅ |
| P7-02f | Friend 1v1 combat tutorial (reuses P2-18; move/cast/block/dodge) | Win and loss paths pass PlayMode | 🟨 |
| P7-02g | Teaching quest chain & first 2v2 BOSS (capture/heal, wipe returns to camp) | Quest & 2v2 PlayMode tests pass | 🟨 |
| P7-02h | Completion handoff to lobby & `demo-runbook.md` update | Unlocks random worlds & next main story | ✅ |
| P7-02i | Onboarding copy (friend/rival lines, quest hints) | `validate-data` 0 errors | 🟨 |
| P7-03 | Audio/BGM integration (6-bus mixer, ducking, spherical 3D attenuation, import compression) | 10 elements distinct; bus & memory budgets met (mandatory review) | 🟨 |
| P7-04 | Store page copy, credits & license page (`credits.json`, `THIRD_PARTY_NOTICES.md`, trilingual in-game Credits & License UI) | All license obligations satisfied | ✅ |
| P7-05 | Release build pipeline (`VERSION`, `ReleaseBuild.cs`, `package_release.py`, CI workflows). Local Win64 IL2CPP client build & ZIP/SHA256 verified (`COSMIMERA-0.1.0-win64.zip`, 409.9 MB); server modules not installed locally. Pending: first Nightly/tag artifact run | CI produces installable build artifacts | 🟦 |
| P7-05a | D0 package release rollback on failure | Failed checksum/dir/ZIP retries cleanly; race files preserved | ✅ |
| P7-06 | Repo-wide code review (contracts, `FENCE` tags, coverage) | Zero unmarked workarounds; 100% public API contracts | ⬜ |
| P7-06a | Maintainability cleanup (`NpcMeshes` partial split, dead-rule audit) | Behavior-preserving split; 3 unused rules resolved; tests green | ✅ |
| P7-08 | On-demand LZ4 bundle streaming & shader warmup (GPU verified: 12 cold loads avg 4.47 ms, peak 622.8 MB, cold warmup 19.3 s). Pending: Steam Deck measurement | No OOM on Deck 16 GB; no first-cast/dungeon compile hitch (mandatory review) | 🟨 |
| P7-09 | Provisional asset gate (`ProvisionalGateEvaluator`, [provisional-assets.md](../provisional-assets.md)) | Provisional list cleared or explicitly approved; no stray capsules/cubes | 🟨 |
| P7-10 | System settings UI, first-boot flow, key/gamepad rebinding, spherical unstuck | All settings usable & persisted; unstuck safely exits terrain/walls | ✅ |
| P7-11 | High-impact tech-debt closures (`D0-R1`, `CE-O3`, `CE-O5`, `P3-25-S1/S2`) | Closed with green EditMode/PlayMode regressions (mandatory review) | 🟨 |
| P7-12 | CI PlayMode / release automation & 2–4 hr soak test (`SoakMemoryTracker`). Pending: first CI Nightly & allocator threshold tuning | CI builds/tests pass; soak memory flat with no leaks | 🟦 |
| P7-13 | Steamworks integration (achievements, Steam Input, invites, Deck keyboard) & diagnostic bundle. Done: Achievement & Diagnostic Bundle runtime wiring (`AchievementRuntimeCatalog`, `DiagnosticBundleBuilder`, UI/export hooks). Pending: native Steamworks SDK bindings (ADR/SDK) | Deck keyboard & invites pass; reproducible bundle with no PII | 🟦 |
| P7-14 | Game design review backlog ([game-design-review.md](game-design-review.md), `GD-01`–`GD-10`) | `GD-03/08/09` done (`✅`); remaining 7 code-reviewed (`🟨`), awaiting final balance sign-off & `v5_0` promotion | 🟨 |
