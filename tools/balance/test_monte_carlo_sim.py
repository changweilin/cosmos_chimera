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
        self.assertEqual(120, sim.damage_compute(60, 100, 100, 100, 100, 25))
        self.assertEqual(30, sim.damage_compute(60, 100, 100, 100, 100, -25))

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
        # Earth hit shatters freeze
        rx, dmg = book.on_elemental_hit("earth", 100, 1000, 100, 100, sim.PPM_ONE, 1500)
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
                self.assertTrue(100 <= val <= 5000, f"{key}.{e} out of range: {val}")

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
        report = sim.run_monte_carlo(seed=20261214, trials_per_pair=25, level=50, stage="adult", catalog=self.catalog)
        bm = report["balance_metrics"]
        self.assertLess(bm["max_win_rate_gap_percent"], 15.0)
        self.assertLess(bm["win_rate_std_dev_percent"], 5.0)


if __name__ == "__main__":
    unittest.main()
