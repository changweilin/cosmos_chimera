# D0 Initial Demo (Beginner Quest · Maps to P7-02)

**Role**: Official entry point and Beginner Quest aligned with current systems (6 stats, revised gear slots, gathering/crafting, wild ecology, codex, terrain landmarks).
**Exit Criteria** (per [beginner-quest.md](../design/beginner-quest.md), P7-02a–i): Earth lobby starter selection -> star select (defaults to fixed-seed R=320 m Cradle Planet) -> procedural cube-sphere landing -> region exploration & wild combat (2 active, switching, moves, HUD) -> post-KO capture -> main quest chain -> field-nest BOSS -> results back to lobby with saved captures.

Priority: playable demo -> system completeness -> copy, visuals, and 3D art. Controls prompts and quest guidance are required demo UI.

## Scope Decisions
| Decision | Details | Source |
|---|---|---|
| Out of scope | Dungeon interiors (P3-07); BOSS uses field nest | — |
| Out of scope | Egg hatching (P4-05); eggs display in inventory only | — |
| Placeholder | Toon-shaded primitives + element colors + body scale; keep mesh-swap interfaces | `art-asset-pipeline.md` |
| Finalized | Field capture post-KO; roguelite single-run; steering navigation; procedural landforms (plan A) | Design docs |

## Demo Subset
| Group | Items | Notes |
|---|---|---|
| Terrain | P3-02 landform synth, P3-03 tiling, P3-04 biomes, P3-09 scatter | Standalone Python tool for plan A data |
| Rendering | P1-07 minimal toon shading, P1-08 sky | Excludes P1-09 dense grass |
| Navigation | P1-06 -> steering | No NavMesh prototype |
| World | P3-05 region graph + affixes, P3-06 POI/wild, P3-08 quest chain + BOSS | |
| Combat | P2-05/07/09/10 presentation wiring, P2-11 HUD | Rules complete |
| Meta | P4-01 minimal lobby, P4-02 star select, P4-03 capture, P4-06 lobby-only save, P4-07 minimal party | |
| Copy | Region themes/affixes/quests/BOSS/UI strings (`zh-TW` + `en`) | `Data/_incoming/d0-copy-terra/` |
| Copy | Draft `ja` translations of the above | `Data/_incoming/d0-copy-flash-ja/` |

### Added Demo Items
| ID | Item | Spec | Status |
|---|---|---|---|
| D0-B2 | BOSS stage determines planet radius (320 / 640 / 960 / 1280 m); star card shows stage & size; player level unlocks stages | `planet-world.md`, `level-progression.md` | ✅ |
| D0-W1 | Personality-based wild wandering near spawn | `combat.md` | ✅ |
| D0-W2 | Physical collision for player and creatures | `combat.md` | ✅ |
| D0-W3 | Close interaction: observe / taunt / pet | `combat.md` | ✅ |
| D0-W4 | Target switching and lock-on marker | `combat.md` | ✅ |
| D0-U1 | Adventure journal: assistants, items, field skills, codex & relation web | `creatures.md`, `field-utilities.md`, `lobby-meta.md` | ✅ |
| D0-U2 | Gathering, crafting, equipping, atomic costs, node depletion, save migration | `crafting.md` | ✅ |
| D0-U3 | Revised gear slots (1H/2H weapon, shield/upper/lower, accessory), species grip rules, save migration | `crafting.md` (mandatory review: save format) | 🟨 |
| D0-U4 | Crafting expansion: new-slot items, 3 material tiers, crafting skills, fashion/dye, durability/repair, quality/affixes (`LobbySave` v29) | `crafting.md` (mandatory review: API/save format) | 🟨 |
| D0-S1 | 6 stats & move star-rank rework: schema, `DerivedStats`, damage formula, assistant downgrade, star budgets, gear stats, criticals; mechanical data migration pending review (`Data/_incoming/d0-s1-six-stats/report.md`) | `creatures.md` (mandatory review: schema/formulas) | 🟨 |
| D0-I1 | Input consistency: Legends: Arceus-first layout, conflict removal, menu contexts, device glyph swap | `controls.md` (Deck/controller check in P7-07) | ✅ |
