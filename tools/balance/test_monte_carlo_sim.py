"""Unit and determinism tests for P5-07 Monte Carlo balance simulator (SM-01).

Compatible with both `pytest` and stdlib `python3 -m unittest`.
"""

from __future__ import annotations

import json
from pathlib import Path
import random
import tempfile
import unittest

import monte_carlo_sim as sim

_CATALOG_CREATURES_DIR = sim.REPO / "Data" / "_catalog" / "creatures"
_HAS_CATALOG = _CATALOG_CREATURES_DIR.is_dir() and any(_CATALOG_CREATURES_DIR.glob("*.json"))


class DamageModelTests(unittest.TestCase):
    def test_zero_power_returns_zero(self):
        self.assertEqual(0, sim.damage_compute(0, 125, 25, 200, 10, 50))

    def test_neutral_stats_return_exact_power(self):
        for power in (1, 20, 45, 80, 120):
            self.assertEqual(power, sim.damage_compute(power, 100, 100, 100, 100, 0))

    def test_exponential_doubling_and_halving_per_50_delta(self):
        base = sim.damage_compute(60, 100, 100, 100, 100, 0)
        self.assertEqual(60, base)
        self.assertEqual(120, sim.damage_compute(60, 150, 100, 100, 100, 0))
        self.assertEqual(30, sim.damage_compute(60, 100, 150, 100, 100, 0))
        self.assertEqual(120, sim.damage_compute(60, 100, 100, 150, 100, 0))
        # GD-01: level_diff no longer double-scales delta; level scaling comes from attacker_level_ppm.
        self.assertEqual(60, sim.damage_compute(60, 100, 100, 100, 100, 25))
        self.assertEqual(60, sim.damage_compute(60, 100, 100, 100, 100, -25))

    def test_resist_clamp_and_floor_of_one(self):
        self.assertEqual(
            sim.damage_compute(50, 100, 300),
            sim.damage_compute(50, 100, 500),
        )
        self.assertEqual(
            sim.damage_compute(50, 100, -300),
            sim.damage_compute(50, 100, -500),
        )
        self.assertEqual(1, sim.damage_compute(1, 0, 300, 0, 500, -50))

    def test_attacker_level_ppm_scales_proportionally(self):
        lv100 = sim.damage_compute(100, 100, 100, 100, 100, 0, sim.PPM_ONE)
        lv1 = sim.damage_compute(100, 100, 100, 100, 100, 0, 100_000)
        self.assertEqual(100, lv100)
        self.assertEqual(10, lv1)

    def test_apply_crit_half_up_rounding(self):
        self.assertEqual(0, sim.apply_crit(0, 150))
        self.assertEqual(15, sim.apply_crit(10, 150))
        self.assertEqual(17, sim.apply_crit(11, 150))  # 16.5 -> 17

    def test_invalid_inputs_raise(self):
        with self.assertRaises(ValueError):
            sim.damage_compute(-1, 100, 100)
        with self.assertRaises(ValueError):
            sim.damage_compute(10, -5, 100)
        with self.assertRaises(ValueError):
            sim.damage_compute(10, 100, 100, -1, 100)
        with self.assertRaises(ValueError):
            sim.damage_compute(10, 100, 100, 100, 100, 0, 0)


class AilmentStateTests(unittest.TestCase):
    def test_threshold_dr_progression_and_cap(self):
        book = sim.AilmentState()
        expected_thresholds = (100, 135, 170, 205, 240, 240)
        now = 1000
        for expected in expected_thresholds:
            self.assertEqual(expected, book.threshold("burn"))
            res = book.apply_buildup("burn", expected, 100, 0, 100, 100, sim.PPM_ONE, 1000, now)
            self.assertTrue(res["triggered"])
            now += 100

    def test_gauge_decays_after_three_seconds(self):
        book = sim.AilmentState()
        book.apply_buildup("burn", 60, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1000)
        self.assertEqual(60, book.gauge["burn"])
        book.step(3000, 1000, 100, 100, 100, 100, 100, 100, 4000)
        self.assertEqual(60, book.gauge["burn"])
        book.step(4000, 1000, 100, 100, 100, 100, 100, 100, 4000)
        self.assertEqual(45, book.gauge["burn"])

    def test_soaked_boosts_shock_and_frostbite_buildup(self):
        book = sim.AilmentState()
        book.apply_buildup("soaked", 100, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1000)
        self.assertTrue(book.is_active("soaked", 1500))
        book.apply_buildup("shock", 40, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1500)
        self.assertEqual(60, book.gauge["shock"])  # 40 * 1.5

    def test_frostbite_freeze_and_shatter_reaction(self):
        book = sim.AilmentState()
        # Phase 1 at >= 50% gauge
        res1 = book.apply_buildup("frostbite", 55, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1000)
        self.assertTrue(res1["triggered"])
        self.assertTrue(book.is_active("frostbite", 1200))
        self.assertFalse(book.is_frozen_at(1200))
        # Phase 2 freeze at >= 100%
        res2 = book.apply_buildup("frostbite", 55, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1200)
        self.assertTrue(res2["triggered"])
        self.assertTrue(book.is_frozen_at(1500))
        # Earth hit does NOT shatter freeze (matches C# Ailments.cs: Metal only); Metal hit shatters.
        rx_earth, _ = book.on_elemental_hit("earth", 100, 1000, 100, 100, sim.PPM_ONE, 1500)
        self.assertIsNone(rx_earth)
        rx, dmg = book.on_elemental_hit("metal", 100, 1000, 100, 100, sim.PPM_ONE, 1500)
        self.assertEqual("shatter", rx)
        self.assertGreater(dmg, 0)
        self.assertFalse(book.is_frozen_at(1600))

    def test_light_shadow_clash_and_toxic_ignition(self):
        book = sim.AilmentState()
        book.apply_buildup("dazzle", 100, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1000)
        clash = book.apply_buildup("eclipse", 100, 100, 0, 100, 100, sim.PPM_ONE, 1000, 1500)
        self.assertEqual("light_shadow_clash", clash["reaction"])
        self.assertEqual(80, clash["bonus_damage"])
        self.assertFalse(book.is_active("dazzle", 1600))
        self.assertFalse(book.is_active("eclipse", 1600))

        book.apply_buildup("toxin", 100, 100, 0, 100, 100, sim.PPM_ONE, 1000, 2000)
        rx, dmg = book.on_elemental_hit("fire", 100, 1000, 100, 100, sim.PPM_ONE, 2500)
        self.assertEqual("toxic_ignition", rx)
        self.assertGreater(dmg, 0)
        self.assertFalse(book.is_active("toxin", 2600))


@unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
class CatalogAndMonteCarloTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.catalog = sim.load_catalog()

    def test_catalog_covers_all_ten_elements_and_excludes_retired(self):
        pools = self.catalog.creatures_by_element(stage="adult")
        for elem in sim.ELEMENTS:
            self.assertGreater(len(pools[elem]), 0, f"missing adult creatures for {elem}")
        for rid in self.catalog.retired_ids:
            self.assertNotIn(rid, self.catalog.creatures)
            self.assertNotIn(rid, self.catalog.moves)

    def test_every_adult_creature_gets_valid_loadout_with_damage_move(self):
        pools = self.catalog.creatures_by_element(stage="adult")
        for elem in sim.ELEMENTS:
            for c in pools[elem]:
                loadout = sim.build_loadout(c, self.catalog.moves)
                self.assertTrue(1 <= len(loadout) <= 4)
                self.assertEqual(len(loadout), len({m.id for m in loadout}))
                self.assertTrue(any(m.power > 0 for m in loadout), f"{c.id} has no damaging move")

    def test_fixed_seed_reproducibility_and_different_seed_variance(self):
        r1 = sim.run_monte_carlo(seed=42, trials_per_pair=6, level=50, stage="adult", catalog=self.catalog)
        r2 = sim.run_monte_carlo(seed=42, trials_per_pair=6, level=50, stage="adult", catalog=self.catalog)
        r3 = sim.run_monte_carlo(seed=99, trials_per_pair=6, level=50, stage="adult", catalog=self.catalog)
        self.assertEqual(
            json.dumps(r1, sort_keys=True, ensure_ascii=False),
            json.dumps(r2, sort_keys=True, ensure_ascii=False),
        )
        self.assertNotEqual(r1["win_rate_matrix"], r3["win_rate_matrix"])

    def test_matrix_symmetry_and_report_invariants(self):
        report = sim.run_monte_carlo(seed=20261214, trials_per_pair=8, level=50, stage="adult", catalog=self.catalog)
        mat = report["win_rate_matrix"]
        self.assertEqual(set(sim.ELEMENTS), set(mat.keys()))
        for a in sim.ELEMENTS:
            self.assertEqual(set(sim.ELEMENTS), set(mat[a].keys()))
            self.assertAlmostEqual(50.0, mat[a][a], places=2)
            for b in sim.ELEMENTS:
                self.assertTrue(0.0 <= mat[a][b] <= 100.0)
                self.assertAlmostEqual(100.0, mat[a][b] + mat[b][a], places=1)

        bm = report["balance_metrics"]
        self.assertEqual(10, len(bm["ranking"]))
        self.assertAlmostEqual(
            bm["top_win_rate_percent"] - bm["bottom_win_rate_percent"],
            bm["max_win_rate_gap_percent"],
            places=2,
        )
        self.assertEqual(
            bm["max_win_rate_gap_percent"] < sim.BALANCE_TARGET_MAX_GAP_PERCENT,
            bm["meets_target_under_10_percent"],
        )
        self.assertGreater(len(report["imbalance_recommendations"]), 0)

        # Markdown rendering succeeds and includes key headers
        md = sim.render_markdown_report(report)
        self.assertIn("10×10 屬性勝率矩陣", md)
        self.assertIn("異常狀態影響統計", md)
        self.assertIn("失衡診斷與調參建議", md)

    def test_cli_writes_json_and_markdown(self):
        with tempfile.TemporaryDirectory() as tmp:
            jpath = Path(tmp) / "out.json"
            mpath = Path(tmp) / "out.md"
            rc = sim.main(["--seed", "7", "--trials", "4", "--level", "35", "--json-out", str(jpath), "--md-out", str(mpath)])
            self.assertEqual(0, rc)
            self.assertTrue(jpath.exists())
            self.assertTrue(mpath.exists())
            parsed = json.loads(jpath.read_text(encoding="utf-8"))
            self.assertEqual(7, parsed["config"]["seed"])
            self.assertEqual(35, parsed["config"]["level"])

    def test_invalid_run_parameters_raise(self):
        with self.assertRaises(ValueError):
            sim.run_monte_carlo(trials_per_pair=0, catalog=self.catalog)
        with self.assertRaises(ValueError):
            sim.run_monte_carlo(level=0, catalog=self.catalog)
        with self.assertRaises(ValueError):
            sim.run_monte_carlo(level=101, catalog=self.catalog)




@unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
class CombatBalanceTuningTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.catalog = sim.load_catalog()

    def test_combat_balance_config_valid_and_fallback_compatible(self):
        balance_path = sim.REPO / "Data/balance.json"
        raw = json.loads(balance_path.read_text(encoding="utf-8"))
        self.assertIn("combat_balance", raw)
        cb = raw["combat_balance"]
        self.assertGreater(cb["hp_base_flat"], 0)
        self.assertGreater(cb["turbulent_all_resist_penalty"], 0)
        for key in ("element_damage_permille", "ailment_buildup_permille"):
            self.assertEqual(set(sim.ELEMENTS), set(cb[key].keys()))
            for e, val in cb[key].items():
                self.assertIs(type(val), int)
                # GD-07: hidden element multipliers converged to 1000 (x1.0).
                self.assertEqual(1000, val, f"{key}.{e} expected 1000 after GD-07, got {val}")

        self.assertEqual(
            {
                "wild_min": 8,
                "wild_max": 15,
                "elite_min": 25,
                "elite_max": 40,
                "boss_min": 90,
                "boss_max": 180,
            },
            cb["ttk_targets_s"],
        )

        # Verify fallback when combat_balance is absent
        with tempfile.TemporaryDirectory() as tmp:
            stripped = {k: v for k, v in raw.items() if k != "combat_balance"}
            stripped_path = Path(tmp) / "balance_v1.json"
            stripped_path.write_text(json.dumps(stripped), encoding="utf-8")
            eng_v1 = sim.BattleEngine(balance_path=stripped_path, catalog=self.catalog)
            eng_v2 = sim.BattleEngine(balance_path=balance_path, catalog=self.catalog)
            spec = self.catalog.creatures_by_element(stage="adult")["wind"][0]
            c1 = eng_v1.spawn_combatant(spec, 50)
            c2 = eng_v2.spawn_combatant(spec, 50)
            self.assertEqual({}, eng_v1.combat_balance)
            self.assertGreater(c2.max_hp, c1.max_hp)

            # Turbulent reduces all_resist under v2 combat_balance
            c2.ailments.active_until_ms["turbulent"] = 5000
            mods_v2 = c2.active_modifiers(1000)
            self.assertLessEqual(mods_v2["all_resist"], -cb["turbulent_all_resist_penalty"])

    def test_tuned_balance_improves_ten_element_parity(self):
        patch_path = sim.REPO / "Data" / "_incoming" / "p5-07-balance-tuning" / "p5_07_balance_tuning_patch_v5_0.json"
        base_report = sim.run_monte_carlo(seed=20261214, trials_per_pair=25, level=50, stage="adult", catalog=self.catalog)
        tuned_report = sim.run_monte_carlo(
            seed=20261214, trials_per_pair=25, level=50, stage="adult", catalog=self.catalog, tuning_patch=patch_path
        )
        bm_base = base_report["balance_metrics"]
        bm_tuned = tuned_report["balance_metrics"]
        self.assertLess(bm_tuned["max_win_rate_gap_percent"], bm_base["max_win_rate_gap_percent"])
        self.assertLess(bm_tuned["win_rate_std_dev_percent"], bm_base["win_rate_std_dev_percent"])


class TuningPatchV3Tests(unittest.TestCase):
    """Tests for native v3 balance tuning patch support and v1/v2 backward compatibility."""

    @classmethod
    def setUpClass(cls):
        cls.catalog = sim.load_catalog() if _HAS_CATALOG else None

    def _make_mini_catalog(self) -> sim.CatalogData:
        """Build a self-contained deterministic mini catalog covering all v3 patch surfaces."""
        creatures = {
            "thunder_aurora_lynx": sim.CreatureSpec(
                id="thunder_aurora_lynx",
                line_id="line_lynx",
                stage="adult",
                primary_element="thunder",
                stats={"hp": 60, "speed": 90, "yin_atk": 80, "yang_atk": 70, "yin_def": 60, "yang_def": 60},
                resist={e: 100 for e in sim.ELEMENTS},
                mastery={e: (125 if e == "thunder" else 0) for e in sim.ELEMENTS},
                signature_move="thunder_starblaze_charge",
                trait_id="trait_ice_glacial_sightline",
            ),
            "water_lotus_manatee": sim.CreatureSpec(
                id="water_lotus_manatee",
                line_id="line_manatee",
                stage="adult",
                primary_element="water",
                stats={"hp": 90, "speed": 50, "yin_atk": 70, "yang_atk": 80, "yin_def": 95, "yang_def": 95},
                resist={e: 100 for e in sim.ELEMENTS},
                mastery={e: (125 if e == "water" else 0) for e in sim.ELEMENTS},
                signature_move="water_crest_slicer",
                trait_id="trait_wood_verdant_rebirth",
            ),
            "wind_pelagic_soarer": sim.CreatureSpec(
                id="wind_pelagic_soarer",
                line_id="line_soarer",
                stage="adult",
                primary_element="wind",
                stats={"hp": 48, "speed": 120, "yin_atk": 90, "yang_atk": 90, "yin_def": 66, "yang_def": 66},
                resist={e: 100 for e in sim.ELEMENTS},
                mastery={e: (125 if e == "wind" else 0) for e in sim.ELEMENTS},
                signature_move="wind_hurricane_sweep",
                trait_id="trait_thunder_storm_gallop",
            ),
        }
        moves = {
            "thunder_starblaze_charge": sim.MoveSpec(
                id="thunder_starblaze_charge",
                element="thunder",
                kind="damage",
                polarity="yang",
                power=55,
                cooldown_ms=1400,
                windup_ms=200,
                accuracy=95,
                base_range_mm=4000,
                range_class="melee",
                star=2,
                self_cost_hp_percent=10,
            ),
            "water_crest_slicer": sim.MoveSpec(
                id="water_crest_slicer",
                element="water",
                kind="both",
                polarity="yang",
                power=64,
                cooldown_ms=2400,
                windup_ms=250,
                accuracy=80,
                base_range_mm=4000,
                range_class="mid",
                star=2,
                effect={"type": "apply_ailment", "params": {"ailment": "soaked", "buildup": 60}},
                effect_chance=75,
            ),
            "wind_hurricane_sweep": sim.MoveSpec(
                id="wind_hurricane_sweep",
                element="wind",
                kind="damage",
                polarity="yin",
                power=140,
                cooldown_ms=3600,
                windup_ms=300,
                accuracy=100,
                base_range_mm=6000,
                range_class="mid",
                star=1,
            ),
        }
        traits = {
            "trait_ice_glacial_sightline": {
                "id": "trait_ice_glacial_sightline",
                "star": 3,
                "trigger": {"type": "on_hp_above", "params": {"percent": 70}},
                "effects": [
                    {"type": "accuracy_mod", "params": {"delta": 18}},
                    {"type": "crit_damage_mod", "params": {"delta": 28}},
                    {"type": "mastery_mod", "params": {"element": "ice", "delta": 18}},
                ],
            },
            "trait_wood_verdant_rebirth": {
                "id": "trait_wood_verdant_rebirth",
                "star": 3,
                "trigger": {"type": "on_hp_cross_below", "params": {"percent": 55, "duration_ms": 5000}},
                "effects": [
                    {"type": "heal_percent_max_hp", "params": {"percent": 16}},
                    {"type": "resist_mod", "params": {"element": "fire", "delta": 22}},
                    {"type": "resist_mod", "params": {"element": "ice", "delta": 20}},
                ],
            },
            "trait_thunder_storm_gallop": {
                "id": "trait_thunder_storm_gallop",
                "star": 3,
                "trigger": {"type": "on_hit_taken", "params": {"element": "any", "duration_ms": 3000}},
                "effects": [
                    {"type": "mastery_mod", "params": {"element": "thunder", "delta": 24}},
                    {"type": "move_speed_mod_percent", "params": {"delta": 15}},
                ],
            },
        }
        return sim.CatalogData(creatures=creatures, moves=moves, traits=traits, retired_ids=set())

    def test_v3_patch_full_loading_and_immutability(self):
        base = self._make_mini_catalog()
        v3_patch = {
            "schema_version": 3,
            "task_id": "P5-07-BALANCE-SIM-V3",
            "wave": "wave4",
            "creature_element_adjustments": [
                {"element": "thunder", "stages": ["adult"], "stat_deltas": {"hp": 3, "yang_def": 2, "yin_def": 2}},
                {"element": "wind", "stages": ["adult"], "stat_deltas": {"speed": -18, "yang_def": -8, "yin_def": -8}},
            ],
            "creature_id_adjustments": [
                {"id": "thunder_aurora_lynx", "stat_deltas": {"hp": 20, "yin_atk": 14, "yin_def": 14, "yang_def": 14}},
                {"id": "wind_pelagic_soarer", "stat_deltas": {"hp": 28, "yin_def": 14, "yang_def": 14}},
                {"id": "nonexistent_creature_id", "stat_deltas": {"hp": 10}},
            ],
            "move_adjustments": [
                {"id": "thunder_starblaze_charge", "power": 88, "cooldown_ms": 2200, "self_cost_hp_percent": 4},
                {"id": "water_crest_slicer", "power": 76, "cooldown_ms": 2400, "accuracy": 94, "effect_chance": 90},
                {"id": "nonexistent_move_id", "power": 50},
            ],
            "trait_adjustments": [
                {
                    "id": "trait_ice_glacial_sightline",
                    "trigger_param_overrides": {"percent": 45},
                    "effect_param_overrides": {"0": {"delta": 24}, "1": {"delta": 40}, "2": {"delta": 24}},
                },
                {
                    "id": "trait_wood_verdant_rebirth",
                    "trigger_param_overrides": {"percent": 65, "duration_ms": 6000},
                    "effect_param_overrides": {"0": {"percent": 26}, "1": {"delta": 26}, "2": {"delta": 30}},
                },
                {
                    "id": "trait_thunder_storm_gallop",
                    "trigger_param_overrides": {"duration_ms": 5000},
                    "effect_param_overrides": {"0": {"delta": 32}, "1": {"delta": 24}},
                },
                {"id": "nonexistent_trait_id", "trigger_param_overrides": {"percent": 50}},
            ],
        }

        with tempfile.TemporaryDirectory() as tmp:
            ppath = Path(tmp) / "patch_v3.json"
            ppath.write_text(json.dumps(v3_patch), encoding="utf-8")
            patched = sim.apply_tuning_patch(base, ppath)

        # Element + creature_id adjustments stack accurately
        self.assertEqual(83, patched.creatures["thunder_aurora_lynx"].stats["hp"])  # 60 + 3 + 20
        self.assertEqual(94, patched.creatures["thunder_aurora_lynx"].stats["yin_atk"])  # 80 + 14
        self.assertEqual(76, patched.creatures["thunder_aurora_lynx"].stats["yin_def"])  # 60 + 2 + 14
        self.assertEqual(76, patched.creatures["wind_pelagic_soarer"].stats["hp"])  # 48 + 28
        self.assertEqual(102, patched.creatures["wind_pelagic_soarer"].stats["speed"])  # 120 - 18
        self.assertEqual(72, patched.creatures["wind_pelagic_soarer"].stats["yin_def"])  # 66 - 8 + 14

        # Move v3 fields applied
        m_charge = patched.moves["thunder_starblaze_charge"]
        self.assertEqual(88, m_charge.power)
        self.assertEqual(2200, m_charge.cooldown_ms)
        self.assertEqual(4, m_charge.self_cost_hp_percent)

        m_slicer = patched.moves["water_crest_slicer"]
        self.assertEqual(76, m_slicer.power)
        self.assertEqual(94, m_slicer.accuracy)
        self.assertEqual(90, m_slicer.effect_chance)

        # Trait trigger_param_overrides + effect_param_overrides applied
        t_sight = patched.traits["trait_ice_glacial_sightline"]
        self.assertEqual(45, t_sight["trigger"]["params"]["percent"])
        self.assertEqual(40, t_sight["effects"][1]["params"]["delta"])

        t_rebirth = patched.traits["trait_wood_verdant_rebirth"]
        self.assertEqual(65, t_rebirth["trigger"]["params"]["percent"])
        self.assertEqual(6000, t_rebirth["trigger"]["params"]["duration_ms"])
        self.assertEqual(26, t_rebirth["effects"][0]["params"]["percent"])

        t_gallop = patched.traits["trait_thunder_storm_gallop"]
        self.assertEqual(5000, t_gallop["trigger"]["params"]["duration_ms"])
        self.assertEqual(32, t_gallop["effects"][0]["params"]["delta"])

        # Original catalog must remain completely unmutated
        self.assertEqual(60, base.creatures["thunder_aurora_lynx"].stats["hp"])
        self.assertEqual(10, base.moves["thunder_starblaze_charge"].self_cost_hp_percent)
        self.assertEqual(80, base.moves["water_crest_slicer"].accuracy)
        self.assertEqual(75, base.moves["water_crest_slicer"].effect_chance)
        self.assertEqual(70, base.traits["trait_ice_glacial_sightline"]["trigger"]["params"]["percent"])
        self.assertEqual(5000, base.traits["trait_wood_verdant_rebirth"]["trigger"]["params"]["duration_ms"])

    def test_v3_move_fields_affect_combat_runtime(self):
        base = self._make_mini_catalog()
        patched = sim.apply_tuning_patch(
            base,
            {
                "schema_version": 3,
                "move_adjustments": [
                    {"id": "thunder_starblaze_charge", "self_cost_hp_percent": 4},
                    {"id": "water_crest_slicer", "accuracy": 100, "effect_chance": 100},
                ],
            },
        )
        eng_base = sim.BattleEngine(catalog=base)
        eng_v3 = sim.BattleEngine(catalog=patched)

        # 1. self_cost_hp_percent reduces caster HP recoil from 10% to 4%
        a_base = eng_base.spawn_combatant(base.creatures["thunder_aurora_lynx"], 50)
        b_base = eng_base.spawn_combatant(base.creatures["water_lotus_manatee"], 50)
        a_v3 = eng_v3.spawn_combatant(patched.creatures["thunder_aurora_lynx"], 50)
        b_v3 = eng_v3.spawn_combatant(patched.creatures["water_lotus_manatee"], 50)
        dummy_stats = {
            "damage_dealt": [0, 0],
            "dot_damage": [sim.Counter(), sim.Counter()],
            "hits": [0, 0],
            "misses": [0, 0],
            "crits": [0, 0],
            "ailments_triggered": [sim.Counter(), sim.Counter()],
            "reactions": sim.Counter(),
            "reaction_damage": sim.Counter(),
        }
        eng_base._resolve_cast(a_base, b_base, base.moves["thunder_starblaze_charge"], 1000, random.Random(1), dummy_stats, 0)
        eng_v3._resolve_cast(a_v3, b_v3, patched.moves["thunder_starblaze_charge"], 1000, random.Random(1), dummy_stats, 0)
        self.assertGreater(a_v3.hp, a_base.hp)
        self.assertEqual(a_base.max_hp - (a_base.max_hp * 10 // 100), a_base.hp)
        self.assertEqual(a_v3.max_hp - (a_v3.max_hp * 4 // 100), a_v3.hp)

        # 2. accuracy increases _hit_chance_permille
        hit_base = eng_base._hit_chance_permille(base.moves["water_crest_slicer"].accuracy, 0, 100, 0)
        hit_v3 = eng_v3._hit_chance_permille(patched.moves["water_crest_slicer"].accuracy, 0, 100, 0)
        self.assertGreater(hit_v3, hit_base)

        # 3. effect_chance=100 guarantees buildup on every landed hit vs lower chance
        patched_low = sim.apply_tuning_patch(
            base,
            {"schema_version": 3, "move_adjustments": [{"id": "water_crest_slicer", "accuracy": 100, "effect_chance": 1}]},
        )
        eng_low = sim.BattleEngine(catalog=patched_low)
        procs_high = 0
        procs_low = 0
        for seed in range(30):
            atk_h = eng_v3.spawn_combatant(patched.creatures["water_lotus_manatee"], 50)
            def_h = eng_v3.spawn_combatant(patched.creatures["thunder_aurora_lynx"], 50)
            eng_v3._resolve_cast(atk_h, def_h, patched.moves["water_crest_slicer"], 1000, random.Random(seed), dummy_stats, 0)
            if def_h.ailments.gauge["soaked"] > 0:
                procs_high += 1

            atk_l = eng_low.spawn_combatant(patched_low.creatures["water_lotus_manatee"], 50)
            def_l = eng_low.spawn_combatant(patched_low.creatures["thunder_aurora_lynx"], 50)
            eng_low._resolve_cast(atk_l, def_l, patched_low.moves["water_crest_slicer"], 1000, random.Random(seed), dummy_stats, 0)
            if def_l.ailments.gauge["soaked"] > 0:
                procs_low += 1
        self.assertGreater(procs_high, procs_low)

    def test_v3_trigger_param_overrides_affect_combat_runtime(self):
        base = self._make_mini_catalog()
        patched = sim.apply_tuning_patch(
            base,
            {
                "schema_version": 3,
                "trait_adjustments": [
                    {
                        "id": "trait_ice_glacial_sightline",
                        "trigger_param_overrides": {"percent": 45},
                        "effect_param_overrides": {"0": {"delta": 24}},
                    },
                    {
                        "id": "trait_wood_verdant_rebirth",
                        "trigger_param_overrides": {"percent": 65, "duration_ms": 6000},
                        "effect_param_overrides": {"0": {"percent": 26}, "1": {"delta": 26}},
                    },
                    {
                        "id": "trait_thunder_storm_gallop",
                        "trigger_param_overrides": {"duration_ms": 5000},
                        "effect_param_overrides": {"0": {"delta": 32}},
                    },
                ],
            },
        )
        eng_base = sim.BattleEngine(catalog=base)
        eng_v3 = sim.BattleEngine(catalog=patched)

        # 1. on_hp_above threshold lowered 70% -> 45%: active at 55% HP only in v3
        c_base = eng_base.spawn_combatant(base.creatures["thunder_aurora_lynx"], 50)
        c_v3 = eng_v3.spawn_combatant(patched.creatures["thunder_aurora_lynx"], 50)
        c_base.hp = int(c_base.max_hp * 0.55)
        c_v3.hp = int(c_v3.max_hp * 0.55)
        self.assertEqual(0, c_base.active_modifiers(1000)["accuracy_delta"])
        self.assertEqual(24, c_v3.active_modifiers(1000)["accuracy_delta"])

        # 2. on_hp_cross_below threshold 55% -> 65%, duration 5000 -> 6000ms, heal 16% -> 26%
        m_base = eng_base.spawn_combatant(base.creatures["water_lotus_manatee"], 50)
        m_v3 = eng_v3.spawn_combatant(patched.creatures["water_lotus_manatee"], 50)
        prev_b = m_base.hp
        prev_v = m_v3.hp
        m_base.hp = int(m_base.max_hp * 0.60)
        m_v3.hp = int(m_v3.max_hp * 0.60)
        eng_base._check_hp_cross_below_trait(m_base, prev_b, 1000)
        eng_v3._check_hp_cross_below_trait(m_v3, prev_v, 1000)
        self.assertFalse(m_base.trait_cross_below_fired)
        self.assertTrue(m_v3.trait_cross_below_fired)
        self.assertGreater(m_v3.hp, int(m_v3.max_hp * 0.60))
        # Buff active at 6500ms (1000 + 6000 = 7000) and expired at 7000ms
        self.assertEqual(26, m_v3.active_modifiers(6500)["resist"]["fire"])
        self.assertEqual(0, m_v3.active_modifiers(7000)["resist"]["fire"])

        # 3. on_hit_taken duration_ms 3000 -> 5000ms
        w_base = eng_base.spawn_combatant(base.creatures["wind_pelagic_soarer"], 50)
        w_v3 = eng_v3.spawn_combatant(patched.creatures["wind_pelagic_soarer"], 50)
        atk = eng_v3.spawn_combatant(patched.creatures["thunder_aurora_lynx"], 50)
        sure_hit = sim.replace(base.moves["wind_hurricane_sweep"], power=10, accuracy=100)
        dummy_stats = {
            "damage_dealt": [0, 0],
            "dot_damage": [sim.Counter(), sim.Counter()],
            "hits": [0, 0],
            "misses": [0, 0],
            "crits": [0, 0],
            "ailments_triggered": [sim.Counter(), sim.Counter()],
            "reactions": sim.Counter(),
            "reaction_damage": sim.Counter(),
        }
        eng_base._resolve_cast(atk, w_base, sure_hit, 1000, random.Random(1), dummy_stats, 0)
        eng_v3._resolve_cast(atk, w_v3, sure_hit, 1000, random.Random(1), dummy_stats, 0)
        # At t=4500ms: base (1000+3000=4000) expired, v3 (1000+5000=6000) still active
        self.assertEqual(0, w_base.active_modifiers(4500)["mastery"]["thunder"])
        self.assertEqual(32, w_v3.active_modifiers(4500)["mastery"]["thunder"])

    def test_v1_and_v2_patch_backward_compatibility(self):
        base = self._make_mini_catalog()
        v1_patch = {
            "schema_version": 1,
            "task_id": "P5-07-BALANCE-SIM",
            "creature_element_adjustments": [
                {"element": "wind", "stages": ["adult"], "stat_deltas": {"speed": -12, "yang_def": -3}},
            ],
            "creature_id_adjustments": [
                {"id": "wind_pelagic_soarer", "stat_deltas": {"hp": -100}},  # clamped to min_stat=1
            ],
            "move_adjustments": [
                {"id": "wind_hurricane_sweep", "power": 120, "cooldown_ms": 4000},
            ],
            "trait_adjustments": [
                {"id": "trait_thunder_storm_gallop", "effect_param_overrides": {"0": {"delta": 12}}},
            ],
        }
        p1 = sim.apply_tuning_patch(base, v1_patch)
        self.assertEqual(1, p1.creatures["wind_pelagic_soarer"].stats["hp"])
        self.assertEqual(108, p1.creatures["wind_pelagic_soarer"].stats["speed"])
        self.assertEqual(120, p1.moves["wind_hurricane_sweep"].power)
        self.assertEqual(4000, p1.moves["wind_hurricane_sweep"].cooldown_ms)
        self.assertEqual(100, p1.moves["wind_hurricane_sweep"].accuracy)  # untouched
        self.assertEqual(12, p1.traits["trait_thunder_storm_gallop"]["effects"][0]["params"]["delta"])
        self.assertEqual(3000, p1.traits["trait_thunder_storm_gallop"]["trigger"]["params"]["duration_ms"])

        v2_patch = {
            "schema_version": 2,
            "task_id": "P5-07-BALANCE-SIM-V2",
            "wave": "wave3c",
            "move_adjustments": [{"id": "wind_hurricane_sweep", "power": 118, "cooldown_ms": 4000}],
        }
        p2 = sim.apply_tuning_patch(base, v2_patch)
        self.assertEqual(118, p2.moves["wind_hurricane_sweep"].power)

        # Minimal legacy dict without schema_version or optional sections
        p_min = sim.apply_tuning_patch(base, {"move_adjustments": [{"id": "wind_hurricane_sweep", "power": 110}]})
        self.assertEqual(110, p_min.moves["wind_hurricane_sweep"].power)

    def test_tuning_patch_schema_boundary_validation(self):
        base = self._make_mini_catalog()
        invalid_patches = [
            {"move_adjustments": [{"id": "water_crest_slicer", "accuracy": 101}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect_chance": 0}]},
            {"move_adjustments": [{"id": "thunder_starblaze_charge", "self_cost_hp_percent": 51}]},
            {"trait_adjustments": [{"id": "trait_ice_glacial_sightline", "trigger_param_overrides": {"percent": 0}}]},
            {"trait_adjustments": [{"id": "trait_thunder_storm_gallop", "trigger_param_overrides": {"duration_ms": 600001}}]},
            {"trait_adjustments": [{"id": "trait_thunder_storm_gallop", "effect_param_overrides": {"0": {"delta": 101}}}]},
            {"creature_id_adjustments": [{"id": "wind_pelagic_soarer", "stat_deltas": {"unknown_stat": 5}}]},
        ]
        for bad in invalid_patches:
            with self.assertRaises(ValueError, msg=f"expected ValueError for {bad}"):
                sim.apply_tuning_patch(base, bad)

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_cli_and_run_monte_carlo_with_v3_tuning_patch_deterministic(self):
        patch_v3 = {
            "schema_version": 3,
            "task_id": "P5-07-BALANCE-SIM-V3",
            "creature_element_adjustments": [
                {"element": "wood", "stages": ["adult"], "stat_deltas": {"hp": 2, "yang_def": 1, "yin_def": 1}},
            ],
            "creature_id_adjustments": [
                {"id": "mythic_water_sovereign_kunpeng", "stat_deltas": {"hp": -15, "yang_atk": -15, "yin_atk": -15}},
            ],
            "move_adjustments": [
                {"id": "wind_hurricane_sweep", "power": 118, "cooldown_ms": 4000, "accuracy": 100},
            ],
            "trait_adjustments": [
                {"id": "trait_wood_verdant_rebirth", "trigger_param_overrides": {"percent": 65, "duration_ms": 6000}},
            ],
        }
        with tempfile.TemporaryDirectory() as tmp:
            ppath = Path(tmp) / "v3.json"
            jpath = Path(tmp) / "out.json"
            mpath = Path(tmp) / "out.md"
            ppath.write_text(json.dumps(patch_v3), encoding="utf-8")

            r1 = sim.run_monte_carlo(seed=42, trials_per_pair=4, level=50, stage="adult", catalog=self.catalog, tuning_patch=ppath)
            r2 = sim.run_monte_carlo(seed=42, trials_per_pair=4, level=50, stage="adult", catalog=self.catalog, tuning_patch=patch_v3)
            self.assertEqual(3, r1["config"]["tuning_patch_schema_version"])
            self.assertEqual("P5-07-BALANCE-SIM-V3", r1["config"]["tuning_patch_task_id"])
            self.assertEqual(
                json.dumps(r1, sort_keys=True, ensure_ascii=False),
                json.dumps(r2, sort_keys=True, ensure_ascii=False),
            )

            rc = sim.main(["--seed", "42", "--trials", "4", "--level", "50", "--tuning-patch", str(ppath), "--json-out", str(jpath), "--md-out", str(mpath)])
            self.assertEqual(0, rc)
            parsed = json.loads(jpath.read_text(encoding="utf-8"))
            self.assertEqual(3, parsed["config"]["tuning_patch_schema_version"])

    def test_v4_2_resist_mastery_and_move_effect_overrides(self):
        base = self._make_mini_catalog()
        patch = {
            "schema_version": 4,
            "task_id": "P5-07-V4-2-TEST",
            "creature_element_adjustments": [
                {
                    "element": "wind",
                    "stages": ["adult"],
                    "stat_deltas": {"hp": 2, "yang_def": -2},
                    "resist_deltas": {"fire": 10},
                    "mastery_deltas": {"wind": -3},
                },
            ],
            "creature_id_adjustments": [
                {
                    "id": "thunder_aurora_lynx",
                    "stat_deltas": {"hp": 5},
                    "resist_deltas": {"water": -25},
                    "mastery_deltas": {"ice": 6},
                },
            ],
            "move_adjustments": [
                {
                    "id": "water_crest_slicer",
                    "base_range_mm": 6000,
                    "effect_param_overrides": {"buildup": 48},
                },
                {
                    "id": "thunder_starblaze_charge",
                    "effect": {"type": "resist_mod", "params": {"element": "thunder", "delta": -12}},
                    "self_effects": [{"type": "crit_rate_mod", "params": {"delta": 8}}],
                },
            ],
        }
        patched = sim.apply_tuning_patch(base, patch)

        # Element + creature resist/mastery deltas applied and clamped properly
        self.assertEqual(110, patched.creatures["wind_pelagic_soarer"].resist["fire"])
        self.assertEqual(122, patched.creatures["wind_pelagic_soarer"].mastery["wind"])
        self.assertEqual(75, patched.creatures["thunder_aurora_lynx"].resist["water"])
        self.assertEqual(6, patched.creatures["thunder_aurora_lynx"].mastery["ice"])
        self.assertEqual(65, patched.creatures["thunder_aurora_lynx"].stats["hp"])

        # Move base_range_mm, effect_param_overrides, full effect & self_effects applied
        m_slicer = patched.moves["water_crest_slicer"]
        self.assertEqual(6000, m_slicer.base_range_mm)
        self.assertEqual(48, m_slicer.effect["params"]["buildup"])
        m_charge = patched.moves["thunder_starblaze_charge"]
        self.assertEqual({"type": "resist_mod", "params": {"element": "thunder", "delta": -12}}, m_charge.effect)
        self.assertEqual(({"type": "crit_rate_mod", "params": {"delta": 8}},), m_charge.self_effects)

        # Base catalog untouched
        self.assertEqual(100, base.creatures["wind_pelagic_soarer"].resist["fire"])
        self.assertEqual(125, base.creatures["wind_pelagic_soarer"].mastery["wind"])
        self.assertEqual(100, base.creatures["thunder_aurora_lynx"].resist["water"])
        self.assertEqual(0, base.creatures["thunder_aurora_lynx"].mastery["ice"])
        self.assertEqual(60, base.moves["water_crest_slicer"].effect["params"]["buildup"])
        self.assertEqual(4000, base.moves["water_crest_slicer"].base_range_mm)
        self.assertIsNone(base.moves["thunder_starblaze_charge"].effect)
        self.assertEqual((), base.moves["thunder_starblaze_charge"].self_effects)

    def test_v4_2_override_boundary_validation(self):
        base = self._make_mini_catalog()
        invalid_patches = [
            {"creature_element_adjustments": [{"element": "wind", "resist_deltas": {"bogus": 5}}]},
            {"creature_id_adjustments": [{"id": "thunder_aurora_lynx", "mastery_deltas": {"ice": 1.5}}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "base_range_mm": 100}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect_param_overrides": {"buildup": 201}}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect_param_overrides": {"delta": -101}}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect_param_overrides": {"percent": 0}}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect": "not_a_dict"}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "self_effects": ["bad"]}]},
            {"move_adjustments": [{"id": "water_crest_slicer", "effect_param_overrides": ["bad"]}]},
        ]
        for bad in invalid_patches:
            with self.assertRaises(ValueError, msg=f"expected ValueError for {bad}"):
                sim.apply_tuning_patch(base, bad)

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_v4_2_patch_still_loads_and_applies(self):
        patch_path = sim.REPO / "Data" / "_incoming" / "p5-07-balance-tuning" / "p5_07_balance_tuning_patch_v4_2.json"
        self.assertTrue(patch_path.is_file(), f"missing {patch_path}")
        patched = sim.apply_tuning_patch(self.catalog, patch_path)
        self.assertEqual(len(self.catalog.creatures), len(patched.creatures))

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_v5_0_zero_hidden_multiplier_patch_meets_hard_cap_parity(self):
        patch_path = sim.REPO / "Data" / "_incoming" / "p5-07-balance-tuning" / "p5_07_balance_tuning_patch_v5_0.json"
        self.assertTrue(patch_path.is_file(), f"missing {patch_path}")
        raw_patch = json.loads(patch_path.read_text(encoding="utf-8"))
        for entry in raw_patch.get("creature_element_adjustments", ()):
            self.assertEqual(0, sum(entry.get("stat_deltas", {}).values()), f"non-zero-sum entry: {entry}")
        for seed in (20261214, 20270102):
            report = sim.run_monte_carlo(
                seed=seed,
                trials_per_pair=25,
                level=50,
                stage="adult",
                catalog=self.catalog,
                tuning_patch=patch_path,
            )
            bm = report["balance_metrics"]
            self.assertLess(bm["max_win_rate_gap_percent"], 10.0, f"LV50 seed={seed}")
            self.assertLess(bm["win_rate_std_dev_percent"], 3.5, f"LV50 seed={seed}")
        r15 = sim.run_monte_carlo(
            seed=20261214,
            trials_per_pair=25,
            level=15,
            stage="juvenile",
            catalog=self.catalog,
            tuning_patch=patch_path,
        )
        self.assertLess(r15["balance_metrics"]["max_win_rate_gap_percent"], 10.0, "LV15 juvenile parity")


class ThreeSliceAndTtkTests(unittest.TestCase):
    """Tests for GD-07 C#-parity mechanics (graze, soft synergy, gear, BOSS enrage) and three-slice benchmark."""

    def _make_pair_specs(self):
        a = sim.CreatureSpec(
            id="unit_a",
            line_id="line_a",
            stage="adult",
            primary_element="fire",
            stats={"hp": 100, "speed": 100, "yin_atk": 100, "yang_atk": 120, "yin_def": 90, "yang_def": 90},
            resist={e: 100 for e in sim.ELEMENTS},
            mastery={e: (120 if e == "fire" else 0) for e in sim.ELEMENTS},
            signature_move="m_fire",
            trait_id="",
            ai_style="charge",
        )
        b = sim.CreatureSpec(
            id="unit_b",
            line_id="line_b",
            stage="adult",
            primary_element="water",
            stats={"hp": 100, "speed": 90, "yin_atk": 110, "yang_atk": 90, "yin_def": 95, "yang_def": 95},
            resist={e: 100 for e in sim.ELEMENTS},
            mastery={e: (120 if e == "water" else 0) for e in sim.ELEMENTS},
            signature_move="m_water",
            trait_id="",
            ai_style="keep_distance",
        )
        moves = {
            "m_fire": sim.MoveSpec(
                id="m_fire",
                element="fire",
                kind="both",
                polarity="yang",
                power=100,
                cooldown_ms=2000,
                windup_ms=200,
                accuracy=100,
                base_range_mm=3000,
                range_class="melee",
                effect={"type": "apply_ailment", "params": {"ailment": "burn", "buildup": 60}},
                effect_chance=100,
            ),
            "m_water": sim.MoveSpec(
                id="m_water",
                element="water",
                kind="damage",
                polarity="yin",
                power=80,
                cooldown_ms=2000,
                windup_ms=200,
                accuracy=100,
                base_range_mm=10000,
                range_class="mid",
            ),
        }
        return sim.CatalogData(creatures={"unit_a": a, "unit_b": b}, moves=moves, traits={}, retired_ids=set()), a, b

    def test_gear_soft_synergy_and_unscaled_atk_def(self):
        cat, a, _ = self._make_pair_specs()
        eng = sim.BattleEngine(catalog=cat)
        bare = eng.spawn_combatant(a, 50)
        geared = eng.spawn_combatant(a, 50, gear=sim.GEAR_LATE_3STAR)
        # C# CreatureStats.AtLevel parity: atk/def stay unscaled by level.
        self.assertEqual(a.stats["yang_atk"], bare.yang_atk)
        self.assertEqual(a.stats["yin_def"], bare.yin_def)
        self.assertGreater(geared.max_hp, bare.max_hp)
        # 3-star weapon (1.15x) + melee range synergy (+10%) + yang polarity synergy (+8%)
        base_pwr = eng._effective_move_power(cat.moves["m_fire"], bare.gear)
        geared_pwr = eng._effective_move_power(cat.moves["m_fire"], geared.gear)
        self.assertEqual(100, base_pwr)
        self.assertEqual(136, geared_pwr)  # 100 * 1.15 = 115; 115 * 1.18 = 135.7 -> 136

    def test_graze_deals_partial_damage_without_ailment(self):
        cat, a, b = self._make_pair_specs()
        eng = sim.BattleEngine(catalog=cat)
        actor = eng.spawn_combatant(a, 100)
        target = eng.spawn_combatant(b, 100)
        low_acc = sim.replace(cat.moves["m_fire"], accuracy=0)
        stats = {
            "damage_dealt": [0, 0],
            "dot_damage": [sim.Counter(), sim.Counter()],
            "hits": [0, 0],
            "misses": [0, 0],
            "grazes": [0, 0],
            "crits": [0, 0],
            "ailments_triggered": [sim.Counter(), sim.Counter()],
            "reactions": sim.Counter(),
            "reaction_damage": sim.Counter(),
        }
        eng._resolve_cast(actor, target, low_acc, 1000, random.Random(1), stats, 0)
        self.assertEqual(1, stats["grazes"][0])
        self.assertEqual(0, stats["hits"][0])
        self.assertGreater(stats["damage_dealt"][0], 0)
        self.assertEqual(0, target.ailments.gauge["burn"])

    def test_team_battle_boss_enrage_and_waves(self):
        cat, a, b = self._make_pair_specs()
        eng = sim.BattleEngine(catalog=cat)
        p1 = eng.spawn_combatant(a, 75, gear=sim.GEAR_LATE_3STAR)
        p2 = eng.spawn_combatant(a, 75, gear=sim.GEAR_LATE_3STAR)
        boss = eng.spawn_combatant(
            b,
            75,
            is_boss=True,
            hp_multiplier=3,
            windup_permille=eng.boss_windup_permille,
            enrage_stages=eng.boss_enrage_stages,
        )
        wave1 = [eng.spawn_combatant(b, 70)]
        a_reserve = [eng.spawn_combatant(a, 75, gear=sim.GEAR_LATE_3STAR)]
        res = eng.simulate_team_battle(
            [p1, p2], [boss], random.Random(7), team_a_waves=[a_reserve], team_b_waves=[wave1], max_battle_ms=60_000
        )
        self.assertIn(res["winner"], ("A", "B", "draw"))
        self.assertGreaterEqual(res["boss_max_enrage_stage"], 1)
        self.assertEqual(0, res["waves_remaining"])

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_v5_0_three_slice_ttk_bands_pass(self):
        patch_path = sim.REPO / "Data" / "_incoming" / "p5-07-balance-tuning" / "p5_07_balance_tuning_patch_v5_0.json"
        cat = sim.load_catalog()
        report = sim.run_three_slice_benchmark(seed=20261214, trials_per_slice=12, catalog=cat, tuning_patch=patch_path)
        self.assertTrue(report["slices"]["lv15_1v1"]["ttk"]["in_target_band"], report["slices"]["lv15_1v1"]["ttk"])
        self.assertTrue(report["slices"]["lv50_elite_ref"]["ttk"]["in_target_band"], report["slices"]["lv50_elite_ref"]["ttk"])
        self.assertTrue(report["slices"]["lv75_boss"]["ttk"]["in_target_band"], report["slices"]["lv75_boss"]["ttk"])
        self.assertGreaterEqual(report["slices"]["lv75_boss"]["player_clear_rate_percent"], 50.0)

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_three_slice_benchmark_deterministic_and_cli(self):
        cat = sim.load_catalog()
        r1 = sim.run_three_slice_benchmark(seed=1337, trials_per_slice=2, catalog=cat)
        r2 = sim.run_three_slice_benchmark(seed=1337, trials_per_slice=2, catalog=cat)
        self.assertEqual(json.dumps(r1, sort_keys=True), json.dumps(r2, sort_keys=True))
        for key in ("lv15_1v1", "lv50_2v2_gear", "lv50_elite_ref", "lv75_boss"):
            self.assertIn(key, r1["slices"])
        md = sim.render_three_slice_markdown(r1)
        self.assertIn("GD-07 三切面模擬與 TTK 基準報告", md)
        self.assertIn("LV75 BOSS", md)
        with tempfile.TemporaryDirectory() as tmp:
            jpath = Path(tmp) / "ts.json"
            mpath = Path(tmp) / "ts.md"
            rc = sim.main(["--mode", "three-slice", "--seed", "1337", "--trials", "2", "--json-out", str(jpath), "--md-out", str(mpath)])
            self.assertEqual(0, rc)
            self.assertTrue(jpath.is_file())
            self.assertTrue(mpath.is_file())

    @unittest.skipUnless(_HAS_CATALOG, "Data/_catalog not synced (gitignored)")
    def test_cs_python_parity_fixes(self):
        # 1. LightShadowClash on BOSS normalizes by boss_hp_multiplier (14), not // 2.
        book = sim.AilmentState(is_boss=True, combat_balance={"boss_hp_multiplier": 14})
        book.active_until_ms["dazzle"] = 10000
        res = book.apply_buildup("eclipse", 200, 100, 0, 100, 100, sim.PPM_ONE, 14000, 1000)
        self.assertEqual("light_shadow_clash", res["reaction"])
        self.assertEqual((14000 // 14) * 8 // 100, res["bonus_damage"])

        # 2. Shatter triggers on BOSS active triggered Frostbite and ONLY on Metal (not Earth).
        book2 = sim.AilmentState(is_boss=True, combat_balance={"boss_hp_multiplier": 14})
        book2.trigger_count["frostbite"] = 1
        book2.active_until_ms["frostbite"] = 10000
        r_earth, _ = book2.on_elemental_hit("earth", 100, 14000, 100, 100, sim.PPM_ONE, 1000)
        self.assertIsNone(r_earth)
        r_metal, dmg_metal = book2.on_elemental_hit("metal", 100, 14000, 100, 100, sim.PPM_ONE, 1000)
        self.assertEqual("shatter", r_metal)
        self.assertGreater(dmg_metal, 0)

        # 3 & 4. speed_crit uses level-scaled speed (exact permille), and gear hp_bonus adds AFTER scaled_hp.
        cat = sim.load_catalog()
        eng = sim.BattleEngine(catalog=cat)
        spec = cat.creatures_by_element(stage="adult")["wind"][0]
        c_no_gear = eng.spawn_combatant(spec, 50, gear=sim.GEAR_NONE)
        c_gear = eng.spawn_combatant(spec, 50, gear=sim.GEAR_MID_2STAR)
        expected_hp_diff = sim.resolve_gear_for_spec(sim.GEAR_MID_2STAR, spec).hp_bonus * eng.hp_per_point
        self.assertEqual(expected_hp_diff, c_gear.max_hp - c_no_gear.max_hp)
        c_no_gear.speed = 150
        mods = c_no_gear.active_modifiers(0)
        expected_permille = (150 - sim.NEUTRAL_STAT) * int(eng.combat_balance["speed_crit_permille_per_100"]) // 100
        self.assertEqual(expected_permille, mods["crit_rate_permille_delta"])
        self.assertEqual(0, mods["crit_rate_delta"])


if __name__ == "__main__":
    unittest.main()
