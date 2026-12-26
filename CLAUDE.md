# COSMIMERA

Open-world spherical-planet monster-taming ARPG. Each run generates a procedural cube-sphere planet (landforms, vegetation, roads, settlements); players summon cosmimeras for combat. Single-player primary; optional 1–4P LAN / dedicated server co-op and arena.
Engine: Unity 6 LTS (`6000.3.28f1`), URP toon rendering, C#. Workflow: `AGENTS.md`. Progress only: `docs/roadmap/README.md`.

## Commands
`$UNITY` = `C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe` (batchmode requires Editor closed).
- Open: `unity open .`
- EditMode tests: `unity test . --mode EditMode --output Logs/editmode.xml` or `"$UNITY" -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Logs/editmode.xml -logFile Logs/editmode.log`
- PlayMode tests: same command with `PlayMode`
- Reapply baseline: `"$UNITY" -batchmode -nographics -projectPath . -executeMethod Cosmimera.EditorTools.ProjectBaseline.Apply -quit -logFile Logs/baseline.log`
- Validate data: `tools/validate-data`
- Protagonist Blender/MPFB specs: `../cosmos_chimera_forge/tools/acg-character/specs/README.md` (ADR-0013)

## Architecture & Hard Invariants
- **Feature-first**: `Assets/_Project/Features/<Feature>/` with one `.asmdef` each. Cross-feature imports may only reference `Api/`, never `Internal/`.
- **Rules/presentation split**: Keep combat, stats, and procgen in pure C# (no `MonoBehaviour`) for EditMode tests and server authority.
- **Repo split**: Runtime code, data, imported assets, and test threshold tables live in this repo. External design, prompts, modeling/baking scripts, skills, and drafts live in `../cosmos_chimera_forge`.
- **Data SSoT**: `Data/**/*.json` -> importer -> ScriptableObject. Never hand-edit generated `.asset` files.
- **Spherical world**: Never use `Vector3.up` or `Physics.gravity` for local up/gravity; always use `PlanetFrame`. Use cube-sphere only (not equirectangular). Achieve vista depth via atmosphere and tall landmarks, not zoomed-out cameras.
- **Single radius source**: `PlanetConfig.Radius`. Derive all other dimensions from it.
- **Deterministic procgen**: Same seed + `GeneratorVersion` -> identical output (clients generate locally in multiplayer). Never use `UnityEngine.Random` in generation; use `Core/Random/Pcg32`.
- **Fail loud on ambiguity**: Check/log in `docs/open-questions.html`, stop only that item, and ask. Never invent silent fallback hacks or dummy data (sole exception: provisional items affecting `Data/` numbers only; see `AGENTS.md`).
- **Path-scoped rules**: Auto-load from `.claude/rules/` (`code-contracts`, `unity-csharp`, `testing`, `data-content`, `docs-and-progress`).

## Doc Routing
| Topic | Doc |
|---|---|
| Active work / progress / handoff | `docs/roadmap/README.md` -> `demo.md` / `phase-N.md` |
| Demo run & manual playtest | `docs/demo-runbook.md` |
| Architecture overview | `docs/architecture/overview.md` |
| Spherical planet, gravity, terrain, LOD, horizon | `docs/architecture/planet-tech.md`, `docs/decisions/ADR-0001-cube-sphere.md` |
| Planet generation (landforms, roads, bosses, quests) | `docs/design/planet-world.md` |
| Underwater exploration, oxygen, combat, seabed | `docs/design/underwater.md` |
| Buildings, walls, factories, tunnels, vehicles | `docs/design/settlement-structures.md` |
| Gear, outfits, weapons, shields, paperdoll | `docs/design/gear-looks.md` |
| Everyday objects, tool kits, anachronisms | `docs/design/everyday-objects.md` |
| Creatures, stats, evolution, assistants, relations | `docs/design/creatures.md` |
| Field utility active/passive skills | `docs/design/field-utilities.md` |
| Ingredients, cooking, recipes | `docs/design/cuisine.md` |
| Combat, moves, CD, hit rules, switching | `docs/design/combat.md` |
| Elemental status ailments & reactions | `docs/design/status-ailments.md` |
| Element x weather x environment & gliding | `docs/design/elemental-interactions.md` |
| Combat feel, hitstop, shake, block, dungeon mood | `docs/design/combat-feel.md` |
| Weather, day phases, terrain anomalies | `docs/design/weather.md` |
| Destructibles, materials, physics | `docs/design/destructibles.md`, `docs/decisions/ADR-0009-destructible-physics.md` |
| Beginner quest & onboarding | `docs/design/beginner-quest.md` |
| Terrain trials, battle travelers, trainers | `docs/design/trainer-battles.md` |
| Lobby, star selection, codex, capture/eggs | `docs/design/lobby-meta.md` |
| Creature body plans, egg visuals, hatching | `docs/design/creature-eggs.md` -> `creature-eggs-catalog.md` |
| Multiplayer, sync, save | `docs/design/multiplayer.md`, `docs/architecture/netcode.md` |
| AI batch creature concept pipeline | `docs/design/creature-concept-pipeline.md` |
| Character concepts & locomotion | `docs/design/characters.md` |
| Art outsourcing prompts & `Art/_incoming/<task_id>` | `docs/design/art-asset-pipeline.md` |
| Story outline, character bibles, ASCII maps | `docs/story/STORY_CHAPTER_PLAN.md`, `docs/story/world_maps/WORLD_MAP_ATLAS.md` |
| `cosmos_chimera_forge` asset/data handoff | `docs/forge-handoff.md` |
| Art style, rendering, immersion | `docs/design/vision.md` |
| HUD, journal menu, quests, dialogue UI | `docs/design/ui.md` |
| Ambiguous requirements & visual proof picks | `docs/open-questions.html` |
