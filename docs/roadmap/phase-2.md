# P2 Creatures & Combat Core

**Exit Criteria**: Bring 3 starter lines (3 stages each); summon, switch, assign assistants, cast moves against a dummy and 2 simple enemies; all tuning from `Data/`.
Docs: `../design/creatures.md`, `../design/combat.md`

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P2-01 | Creature/move/trait/relation data models (`Api/` + DbC) & schema | Contract review passed; schema matches C# types | ✅ |
| P2-02 | Base stats -> derived stats (HP, range, CD, speed, evasion) + clamps | Curves and invariant tests pass | ✅ |
| P2-03 | Damage formula (power x mastery x resist; no type chart or ATK/DEF) | EditMode boundary tests (immunity, weakness) | ✅ |
| P2-04 | Two-stage hit check (geometry -> roll, evasion cap, hit floor), 9 move shapes, lunge | < 1% hit-rate error for fixed seed; hitbox matches STR scaling | ✅ |
| P2-05 | Evolution: level + material gates, 3-stage swap, model replacement | Rejects with missing requirements listed | ✅ |
| P2-06 | Party rules: 6 main / 4 active pool / 2 on-field, switch CD, player HP & dodge i-frames | Rule tests cover all caps | ✅ |
| P2-07 | Assistants: warehouse pick, relation-edge check, active/passive choice | Rejects unlinked pairs with UI reason | ✅ |
| P2-08 | Sun/Moon/Star starter concepts & data (9 creatures) | Finalized in `Data/creatures/` | ✅ |
| P2-09 | Data-driven passive traits (triggers + effects) | New passive requires JSON only | ✅ |
| P2-10 | Combat AI & 2-on-field player commands | Sun=kite, Moon=flank, Star=rush; 8 AIs within budget | ✅ |
| P2-11 | Combat HUD (HP, CD, rotation bar, assistant prompts) | 4-slot rotation readable at a glance | ✅ |
| P2-12 | Leveling LV1–100, starter LV10, evolution & overload level gates | Curve/migration/combat wiring verified | ✅ |
| P2-13 | Hit feel presentation (hit tiers, local hitstop, shake, flash, numbers, rumble, BOSS bar/phases, accessibility toggles) | No rule-state changes; tests green | ✅ |
| P2-14 | Guard (stance bar, 150 ms perfect block) & perfect dodge -> attacker stagger | Rules/input/shield wired; mandatory review | 🟨 |
| P2-15 | Stagger gauge + knockback & BOSS phases (HP x3, enrage, stagger +25% dmg, interrupt) | Rules tested; manual feel playtest & mandatory review | 🟨 |
| P2-16 | Move windup (`windup_ms` scheduling, tracking, BOSS x1.5) & ground telegraphs | Tests green; manual rhythm playtest & mandatory review | 🟨 |
| P2-17 | Direct creature control (camera follow, commands, player auto-follow/invuln, capture deferral, BOSS persistence, jump scaling) | Manual feel playtest; PlayMode covers capture timing/return/defeat | 🟨 |
| P2-18 | Shared trainer battle rules (2v2 refill, no flee/capture, post-heal, `XpSource.Trainer`) | Win/loss/refill tests; wild excluded (mandatory review) | 🟨 |
| P2-19 | Z-A move mode (post-cast CD, 4-bar `OverloadGauge`, Plus Move bonuses, free overload cast) | EditMode tests for CD, gauge, Plus Move contracts | 🟨 |
| P2-20 | PLA encounter & anytime capture (3-stage alert, backstab crit+stagger, alpha x1.25, `BattleRing`, BOSS non-capturable) | EditMode tests for alert, backstab, alpha, ring, exceptions | 🟨 |
| P2-21 | BotW chemistry engine (lightning conduction BFS, ice bridges, fire updrafts, wind spread) | EditMode tests for topology, ice walk, updrafts, wind, Metal-only shatter and Earth reactions; PlayMode for mud mass and heavy slam | 🟨 |
| P2-22 | Presentation wiring for Z-A / PLA / BotW fusion | Tests green; manual feel playtest tracked in `README.md` | ✅ |
| P2-23 | GLB creature factory (`PlayableGraph`) & pooled VFX FBX player wired | EditMode & PlayMode table/view tests pass | ✅ |
| P2-24 | Companion follower & 2v2 doubles (`complete` codex unlock, AI follower, swap control, 4-pair cap, save v28, HUD dual HP) | Tests green; mandatory review (rules + save v28) | 🟨 |
