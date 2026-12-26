# P4 Meta Loop

**Exit Criteria**: Earth lobby -> star select -> run -> capture/egg -> lobby hatch/evolve/party -> relaunch; full save/load loop.
Docs: `../design/lobby-meta.md`, `../design/creatures.md`

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P4-01 | Earth lobby scene (9 settlements, 1200-star skybox, rift portal). Pending: immersion review | Passes immersion review | 🟨 |
| P4-02 | Star select UI (10 constellations, 3D preview, custom seed) | Star select to load < 15 s (mandatory review) | 🟨 |
| P4-03 | Capture flow & egg drops | Triggered by quests and BOSS kills | ✅ |
| P4-04 | Codex, move/trait tables, relation graph visualization | Auto-generated from `Data/` | ✅ |
| P4-05 | Egg hatchery (BOSS drops, auto/manual hatch, legacy save migration, inheritance) | Matches data tables (mandatory review: save format) | 🟨 |
| P4-06 | Save format, versioning & migration (`LobbySave` v1–v29, retired ID sanitizer) | Old saves migrate cleanly; retired IDs never corrupt | 🟨 |
| P4-07 | Party UI: 6 main, 4 active pool, assistant pair validation | Clear rejection reasons for invalid pairs | ✅ |
| P4-08 | Trilingual localization (`zh-TW`/`en`/`ja`), CJK glyph scan, Deck 800p truncation check | All strings externalized; 0 coverage/layout errors | ✅ |
| P4-09 | Character/creature/move codex with tiered unlocks & Forge/Drive traceability | Encounter/talk/sight and capture/quest/acquire tiers work | 🟨 |
| P4-10 | Traveler job codex & trial stamps (`LobbySave` v15, abandoned runs excluded) | Cross-run counts persist; migrations tested | 🟨 |
| P4-11 | Quest-gated field utilities (80 skills: 60 side, 10 trial, 10 main) | Locked skills inert outside combat; unlock persists (mandatory review: save) | 🟨 |
| P4-12 | Part 1 main story (settlements 1–9) & NG+ 7-mythic chain (`BlackHoleMainStoryArcRules`, `NgPlusMythicEventRules`) | PlayMode passes all 10 arcs & mythic roaming/branching (mandatory review: save) | 🟨 |
| P4-13 | NG+ homestead planet (build/GPU instancing/64-collider cap/4-tier ACL/confirm lock) | Max homestead hits target fps; save cap & ACL tests pass (mandatory review) | 🟨 |
| P4-14 | Save reliability & 3-slot management (`SaveSlotStore`, atomic write, `.bak1..3`, `.corrupt` quarantine, Auto-Cloud spec) | Interrupted/truncated write auto-recovers; slot isolation tested (mandatory review) | 🟨 |
