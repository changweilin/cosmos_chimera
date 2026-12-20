# P5 Content Scale

**Exit Criteria**: >= 60 evolution lines (>= 180 creatures), >= 150 active moves, >= 60 passive traits, connected relation graph; balanced element/region distribution.
Docs: `../design/creature-concept-pipeline.md`, `../design/creatures.md`

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P5-01 | Batch prompt templates (`../cosmos_chimera_forge`) & quota matrix | Outputs pass schema validation directly | ✅ |
| P5-02 | Cultural archetype reference DB with sensitivity flags | >= 15 archetypes per region | ✅ |
| P5-03 | Creature batch drafts (20–50 per batch) | Every batch passes validator | 🟦 |
| ~~P5-04~~ | ~~Concept art prompts & image-to-3D~~ (retired: prompt-to-3D for creatures/VFX, AI Blender 3D for characters) | Retired | ✅ |
| P5-05 | Active move / passive trait batches | No duplicate effects; balanced ranges | ⬜ |
| P5-06 | Relation graph suggestions & connectivity analysis | >= 2 edges per creature; no isolated nodes | ✅ |
| P5-07 | Balance simulation (automated Monte Carlo battles) | Element win-rate spread < 10% | 🟦 |
| P5-08 | Full dataset consistency scan | Zero naming/lore contradictions report | ✅ |
| P5-09 | Art delivery validator (`Art/_incoming/<task_id>/manifest.json` -> `Assets/_Project/Art/`) | Clear errors on invalid; one-command promote for valid | ✅ |
| P5-10 | 10 trial BOSS evolution lines (3 stages + overload, immunity from stage 2; re-emit `draft-02` for juvenile/mid stages) | `validate-data` 0 errors; 1 line per terrain, 3 stages each | 🟦 |
| P5-11 | Promote mythic & 3-star specialist drafts (`p5-11`, `p5-12`) to `Data/_catalog/` with trilingual copy & edges | `validate-data` 0 errors; graph connectivity & P5-07 pass | ⬜ |
| P5-12 | Black Hole 19 villain lines, 22 VFX, `PA-26`, 40 grunts + 5 leaders + 60 battle travelers | `validate-data` 0 errors; encounter PlayMode passes; presentation tables wired | 🟦 |
| P5-13 | Complete Forge 130-line catalog (`line_metal_anvil_rhino`, `line_shadow_needlebat`, locomotion tables) | All 130 lines `validate-data` 0 errors; aligned with Drive handoff | 🟦 |
