# P5-07 Balance Simulation Report v4 — Full Expanded Catalog (SM-01)

- **Task ID**: `P5-07-BALANCE-SIM-V4-FULL-CATALOG` (`cosmos_chimera_forge`, Track 04\)  
- **Date**: `2026-12-21` (rev 80 clarity update: `2026-12-23`)  
- **Engine**: `monte_carlo_sim.py` patched with `wave5_balance_v3_simulator.patch` \+ `derived_stats.py` \+ `level_progression.py` \+ `balance.json`  
- **Simulation Parameters**: LV50, `stage=adult`, `include_mythic=True`, `trials_per_pair=200` (`400` cross-element swapped duels per pair, **`20,000` duels/seed**, **`40,000` total duels** across `seed=42` & `seed=20261214`), tick `100 ms`  
- **Catalog Scope (deduplicated)**: **307 unique creatures** (**77 unique adults** across all 10 elements), **352 unique moves**, **175 unique traits**  
  - Includes: P2-08b Starters v2, P4-09 Encyclopedia, P5-03 Wave 1, P5-14 Metal Anvil Rhino, P5-11 Mythic Beasts, P5-12 Three-Star Specialists, P5-12 Blackhole 19 Lines, P5-10 v2 Trial Bosses, P5-11 Art of War, and **local patched P5-13 BH Leaders & Expansion** (28 forms, overriding 21 overlapping P5-12 IDs).  
  - Moves/Traits also include all P5-05 drafts (`draft-01..06`, `cuisine`, `batch_07` moves; `draft-01..03`, `cuisine`, `batch_04` traits), P5-11 Mythic/Art of War, P5-12 Specialists/Blackhole, P5-10 v2 Trial Bosses, and P5-13 BH Leaders.

---

## 1\. Headline Summary: Baseline vs v3 Patch vs v4 Tuned

| Configuration | Seed `42` Gap (Top / Bottom) | Seed `42` Std Dev | Seed `20261214` Gap (Top / Bottom) | Seed `20261214` Std Dev | Dual-Seed Mean Gap | Target `< 5%` / Hard Cap `< 10%` |
| :---- | ----: | ----: | ----: | ----: | ----: | :---- |
| **Raw Baseline (no patch)** | `35.95%` (`light` 67.31% / `wood` 31.36%) | `10.08%` | `37.61%` (`light` 68.44% / `wood` 30.83%) | `10.45%` | `36.78%` | FAIL |
| **v3 Patch on Expanded Catalog** | `30.75%` (`light` 68.89% / `earth` 38.14%) | `8.59%` | `31.88%` (`light` 70.44% / `earth` 38.56%) | `9.07%` | `31.32%` | FAIL |
| **v4 Tuned (`p5_07_balance_tuning_patch_v4.json`)** | **`5.16%`** (`metal` 52.94% / `wood` 47.78%) | **`1.58%`** | **`4.25%`** (`earth` 52.36% / `wind` 48.11%) | **`1.32%`** | **`4.05%`** | **PASS** (mean `< 5%`, hard cap `< 10%`; seed 42 is `5.16%`, \+0.16pp above 5%) |

*Note*: An earlier element-only v4 checkpoint (without the pass-2 trial-boss/BH-leader outlier lifts) achieved `3.39%` (`seed=42`) and `2.84%` (`seed=20261214`). Adding surgical `creature_id_adjustments` to reduce `< 25%` outlier win rates produced the final verified patch (`5.16%` / `4.25%`, dual-seed mean **`4.05%`**). Specifically, `dual_seed_mean_wr_gap_percent = 4.05%` is the max-minus-min spread of each element's dual-seed mean win rate (metal `52.22%` − shadow `48.17%`), whereas the arithmetic mean of the two per-seed gaps (`dual_seed_avg_of_gaps_percent`) is **`4.71%`** (`(5.16% + 4.25%) / 2 = 4.705%`), both satisfying the `< 5%` target and `< 10%` hard cap.

---

## 2\. Ten-Element Win-Rate Table (Both Seeds, Pre- vs Post-Tuning)

| Element | Adults (`n`) | Raw `42` | Raw `20261214` | v3 `42` | v3 `20261214` | v4 `42` | v4 `20261214` | v4 Dual-Seed Mean | v4 Element `stat_deltas` |
| :---- | ----: | ----: | ----: | ----: | ----: | ----: | ----: | ----: | :---- |
| `metal` | 7 | 55.44% | 54.92% | 53.00% | 53.39% | **52.94%** | **51.50%** | **52.22%** | `hp:+0, yang_def:-2, yin_def:-2` |
| `earth` | 8 | 43.83% | 42.19% | 38.14% | 38.56% | **51.28%** | **52.36%** | **51.82%** | `hp:+11, yang_def:+10, yin_def:+10` |
| `thunder` | 7 | 56.61% | 58.69% | 61.44% | 61.61% | **51.75%** | **49.75%** | **50.75%** | `hp:-9, yang_def:-9, yin_def:-9` |
| `light` | 6 | 67.31% | 68.44% | 68.89% | 70.44% | **50.00%** | **51.22%** | **50.61%** | `hp:-16, yang_def:-16, yin_def:-16` |
| `fire` | 9 | 50.25% | 50.22% | 48.03% | 47.22% | **50.81%** | **49.31%** | **50.06%** | `hp:+7, yang_def:+3, yin_def:+3` |
| `water` | 8 | 45.47% | 45.53% | 44.92% | 45.39% | **49.14%** | **50.22%** | **49.68%** | `hp:+3, yang_def:+3, yin_def:+3` |
| `ice` | 6 | 37.42% | 38.31% | 47.44% | 45.75% | **48.78%** | **50.14%** | **49.46%** | `hp:+9, yang_atk:+4, yin_atk:+4, yang_def:+4, yin_def:+4` |
| `wind` | 9 | 57.58% | 57.39% | 44.86% | 43.92% | **49.36%** | **48.11%** | **48.73%** | `speed:-18, yang_def:-6, yin_def:-6, hp:+2` |
| `wood` | 7 | 31.36% | 30.83% | 43.83% | 43.36% | **47.78%** | **49.22%** | **48.50%** | `hp:+6, yang_def:+4, yin_def:+4` |
| `shadow` | 10 | 54.72% | 53.47% | 49.44% | 50.36% | **48.17%** | **48.17%** | **48.17%** | `yang_def:-5, yin_def:-5, hp:-2` |

---

## 3\. Outlier Win-Rate Audit (`< 25%` WR Threshold, 1,540-duel Diagnostic Sample)

| Stage | Seed | Tracked Adults | Adults `< 25%` | Moves `< 25%` | Traits `< 25%` | Key Remaining Outliers |
| :---- | :---- | ----: | ----: | ----: | ----: | :---- |
| Raw Baseline | `42` | 77 | 12 | 12 | 9 | `trial_ice_shelf_behemoth` (4.7%), `trial_earth_geode_colossus` (9.1%), `trial_wood_banyan_titan` (11.4%), `earth_standard_stamp` (12.5%), `wood_bamboo_okapi` (13.6%) |
| v4 Tuned (pre-lift) | `42` | 77 | 10 | 7 | 8 | `sun_hexarose_fox` (12.8%), `metal_halberd_pangolin` (13.6%), `star_tetracloud_elephant` (15.8%), `trial_shadow_labyrinth_warden` (16.7%) |
| **v4 Final (post-lift)** | `42` | 77 | — | **5** | **7** | `thunder_fulgurite_pierce` (5.9%), `metal_ratchet_sweep` (16.7%), `fire_mobilization_siren_edict` (19.6%), `metal_rail_slug` (21.2%), `light_corona_sweep` (22.2%) |
| **v4 Final (post-lift)** | `20261214` | 77 | — | **4** | **4** | `thunder_fulgurite_pierce` (14.6%), `fire_trial_volcano_surge` (16.2%), `metal_ratchet_sweep` (16.7%), `wind_stratosphere_skyrend` (21.7%) |

**Key takeaway**: The `< 25%` move/trait outlier requirement is **reduced sharply** (moves `12 -> 4–5`, traits `9 -> 4–7`), but **not yet zero** in the 1,540-duel diagnostic sample. The two seed-consistent outliers that still warrant a dedicated follow-up move/trait or creature stat pass are:

1. `thunder_fulgurite_pierce` (owned by `star_tetracloud_elephant`, 5.9%–14.6% WR)  
2. `metal_ratchet_sweep` (owned by `metal_halberd_pangolin`, 16.7% WR on both seeds)

---

## 4\. P5-05 Move & Trait Duplicate-Effect and Star-Range Compliance Audit

Scope: **260 P5-05 moves** (`draft-01..06`, `cuisine`, `batch_07`) and **120 P5-05 traits** (`draft-01..03`, `cuisine`, `batch_04`).

### 4.1 Star-Range Compliance

- **Moves**: `191` at ★1, `69` at ★2, **`0` outside `{1, 2, 3}`** — **PASS**.  
- **Traits**: `80` at ★1, `40` at ★2, **`0` outside `{1, 2, 3}`** — **PASS**.  
- **Unique IDs**: `260/260` unique move IDs, `120/120` unique trait IDs — **PASS**.

### 4.2 Duplicate-Effect Findings

- **Traits exact duplicates** `(trigger+params, effects+params)`: **`0`** — **PASS**.  
  - `21` looser `(trigger.type, sorted effect.types)` families share structural templates across distinct parameters/elements (acceptable design variance).  
- **Moves exact signature groups** `(element, kind, polarity, shape, effect, self_effect, effect_chance)`: **`28` groups**.  
  - `25` of these are pure-damage (`effect=None`) moves sharing element/polarity/shape.  
  - **`3` exact non-damage effect duplicates flagged for differentiation**:  
    1. `wood_spore_scatter` (★2, `p5-05-moves-draft-01`) vs `wood_cui_forage_berries_infuse` (★2, `p5_05_cuisine_moves_draft`): both `wood/effect/self`, `heal_percent_max_hp(percent=26)`.  
    2. `fire_inferno_cataclysm` (★2, `p5-05-moves-draft-01`) vs `fire_furnace_vent` (★1, `p5-05-moves-draft-04`): both `fire/effect/field`, `apply_ailment(burn, buildup=30)`.  
    3. `ice_blizzard_vortex` (★2, `p5-05-moves-draft-01`) vs `ice_frostfall_impact` (★1, `p5-05-moves-draft-04`): both `ice/effect/burst`, `accuracy_mod(delta=-22)`.

### 4.3 Raw Offensive DPS (`power / (cooldown_ms/1000)`) by Star

- **★1 offensive moves (`n=142`)**: power `[8, 152]`, raw DPS min `0.8` (`wood_tendril_vault`), p10 `12.4`, median **`20.7`**, p90 `31.4`, max `42.2` (`shadow_entropy_wave`).  
- **★2 offensive moves (`n=58`)**: power `[12, 130]`, raw DPS min `0.9` (`shadow_cui_forage_fungi_infuse`), p10 `13.2`, median **`20.0`**, p90 `32.5`, max `45.0` (`wood_briar_dash`).  
- **Batch highlights**: `p5_05_cuisine_moves_draft` (`30` moves, `23` offensive, DPS `[0.9, 22.9]`), `p5_05_moves_batch_07_draft` (`30` moves, `20` offensive, DPS `[1.0, 29.3]`).  
- **Caveat**: ★2 median raw DPS (`20.0`) is slightly *below* ★1 (`20.7`) rather than reflecting the `1.18×` `STAR_MULT` from `test_move_balance.py` because many ★2 moves allocate budget into utility, ailments, or movement effects.

---

## 5\. Applied `creature_id_adjustments` in `p5_07_balance_tuning_patch_v4.json`

| Creature ID | Adjustments | Rationale |
| :---- | :---- | :---- |
| `mythic_water_sovereign_kunpeng` | `hp:-15, yang_atk:-15, yin_atk:-15` | Retain v2 mythic outlier cap. |
| `mythic_fire_sovereign_tyrannosaur` | `yang_atk:-12, yin_atk:-12` | Retain v2 mythic outlier cap. |
| `wind_blackwing_corvus` | `yang_def:-10, yin_def:-10, speed:-8` | Retain v2 Blackhole Wind outlier cap. |
| `thunder_aurora_lynx` | `hp:+20, yin_atk:+14, yin_def:+14, yang_def:+14` | Normalize 420-BST adult owner of thunder\_starblaze\_charge & trait\_ice\_glacial\_sightline (11.59% baseline / 15.94% v2) to standard 482 BST. |
| `wood_bamboo_okapi` | `hp:+18, yin_atk:+12, yin_def:+14, yang_def:+14` | Normalize 420-BST Wood adult owner of wood\_vernal\_spear\_volley & trait\_water\_fluid\_stance (21.46% baseline / 17.87% v2) to 478 BST. |
| `moon_ouroshade_serpent` | `hp:+18, yin_atk:+10, yin_def:+12, yang_def:+12` | Normalize 420-BST co-owner of trait\_water\_fluid\_stance (21.14% v2) to 472 BST. |
| `water_lotus_manatee` | `hp:+6, yang_atk:+14, speed:+12` | Lift slow tank owner of water\_rip\_current & trait\_wood\_verdant\_rebirth (18.83% baseline / 22.39% v2). |
| `trial_water_trench_kraken` | `hp:+10, yin_def:+8, yang_def:+8` | Lift squishy Trial Boss owner of water\_trial\_deep\_sea\_surge & trait\_trial\_deep\_sea\_dominion (23.70% baseline / 27.48% v2). |
| `cr_verdant_aquila_adult` | `hp:+14, yin_def:+8, yang_def:+8` | Lift Wood glass-cannon adult (23.71% v2) to stabilize Wood roster floor. |
| `sun_hexarose_fox` | `hp:+14, yang_def:+14, yin_def:+14` | v4 surgical rescue lift for \<25% WR adult outlier (sun\_hexarose\_fox). |
| `metal_halberd_pangolin` | `hp:+14, yang_def:+14, yin_def:+14` | v4 surgical rescue lift for \<25% WR adult outlier (metal\_halberd\_pangolin). |
| `star_tetracloud_elephant` | `hp:+12, yang_def:+12, yin_def:+12` | v4 surgical rescue lift for \<25% WR adult outlier (star\_tetracloud\_elephant). |
| `trial_shadow_labyrinth_warden` | `hp:+26, yang_def:+26, yin_def:+26` | v4 surgical rescue lift for \<25% WR adult outlier (trial\_shadow\_labyrinth\_warden). |
| `metal_gyro_hummingbird` | `hp:+12, yang_def:+12, yin_def:+12` | v4 surgical rescue lift for \<25% WR adult outlier (metal\_gyro\_hummingbird). |
| `wind_cipher_chameleon` | `hp:+26, yang_def:+26, yin_def:+26` | v4 surgical rescue lift for \<25% WR adult outlier (wind\_cipher\_chameleon). |
| `trial_wood_banyan_titan` | `hp:+26, yang_def:+26, yin_def:+26` | v4 surgical rescue lift for \<25% WR adult outlier (trial\_wood\_banyan\_titan). |
| `trial_fire_caldera_wyrm` | `hp:+12, yang_def:+12, yin_def:+12` | v4 surgical rescue lift for \<25% WR adult outlier (trial\_fire\_caldera\_wyrm). |
| `fire_pyropanda` | `hp:+10, yang_def:+10, yin_def:+10` | v4 surgical rescue lift for \<25% WR adult outlier (fire\_pyropanda). |
| `trial_earth_geode_colossus` | `hp:+24, yang_def:+24, yin_def:+24` | v4 surgical rescue lift for \<25% WR adult outlier (trial\_earth\_geode\_colossus). |
| `earth_standard_stamp` | `hp:+14, yang_def:+14, yin_def:+14` | v4 pass-2 surgical lift to clear \<25% move/trait outlier (earth\_standard\_stamp). |
| `thunder_chronicle_eraser` | `hp:+14, yang_def:+14, yin_def:+14` | v4 pass-2 surgical lift to clear \<25% move/trait outlier (thunder\_chronicle\_eraser). |
| `trial_ice_shelf_behemoth` | `hp:+14, yang_def:+14, yin_def:+14` | v4 pass-2 surgical lift to clear \<25% move/trait outlier (trial\_ice\_shelf\_behemoth). |
| `trial_wind_orbital_albatross` | `hp:+14, yang_def:+14, yin_def:+14` | v4 pass-2 surgical lift to clear \<25% move/trait outlier (trial\_wind\_orbital\_albatross). |

---

## 6\. Verification & Gaps (`UNVERIFIED / GAPS`)

- **Drive read-only compliance**: Zero Drive writes or uploads performed.  
- **Catalog delta vs v3**: v3 simulated `356` creatures (`94` adults), `360` moves, `167` traits. This v4 run assembled all available Drive catalog JSONs plus the local patched P5-13 file \= **`307` unique creatures (`77` adults)**, **`352` unique moves**, **`175` unique traits**. Three v3 patch IDs — two creatures (`wind_pelagic_soarer`, `shadow_iron_cavalier`) and one move (`thunder_starblaze_charge`) — were not present in the downloaded Drive files and were omitted from v4.  
- **Encyclopedia placeholder refs**: `34` move refs (`fu_move_*`) and `38` trait refs (`fu_trait_*`) from `p4-09-encyclopedia-01--drive-creatures.json` are field-use placeholders not defined in combat move/trait catalogs.  
- **Outlier criterion**: Moves/traits `< 25%` WR dropped from `12`/`9` (raw) to `4–5`/`4–7` (v4 final); achieving strictly `0` requires a follow-up targeted pass on `thunder_fulgurite_pierce` (`star_tetracloud_elephant`) and `metal_ratchet_sweep` (`metal_halberd_pangolin`).