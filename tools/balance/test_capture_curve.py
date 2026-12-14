"""Unit tests for finalized D0-B1 capture probability curve (SM-19).

Compatible with both `pytest` and stdlib `python3 -m unittest`.
"""

from __future__ import annotations

import json
import unittest

import capture_curve as cc


class CaptureCurveModelTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.model = cc.CaptureCurveModel.from_balance_file()

    def test_balance_json_capture_config_is_integer_only_and_v2(self):
        raw = json.loads(cc.DEFAULT_BALANCE_PATH.read_text(encoding="utf-8"))
        cap = raw["capture"]
        self.assertEqual(2, cap["model_version"])
        self.assertEqual(45, cap["base_percent"])
        self.assertEqual(450, cap["base_rate_permille"])
        self.assertEqual(100, cap["boss_percent"])
        self.assertEqual(100, cap["mythic_percent"])
        # Ensure zero float values anywhere in capture section
        cc._assert_pure_int_leaves(cap)

    def test_hp_factor_is_monotonically_decreasing_with_hp_ratio(self):
        self.assertEqual(1500, self.model.hp_factor_permille(0))
        self.assertEqual(1000, self.model.hp_factor_permille(500))
        self.assertEqual(500, self.model.hp_factor_permille(1000))
        prev = self.model.hp_factor_permille(0)
        for hp in range(100, 1001, 100):
            cur = self.model.hp_factor_permille(hp)
            self.assertLess(cur, prev)
            prev = cur

    def test_ailment_bonuses_and_multi_ailment_cap(self):
        self.assertEqual(1000, self.model.ailment_factor_permille(()))
        self.assertEqual(1200, self.model.ailment_factor_permille(("burn",)))
        self.assertEqual(1400, self.model.ailment_factor_permille(("frostbite",)))
        self.assertEqual(1400, self.model.ailment_factor_permille(("shock",)))
        # Two standard ailments: 1200 + 100 = 1300
        self.assertEqual(1300, self.model.ailment_factor_permille(("burn", "toxin")))
        # Hard control + standard: capped at 1500
        self.assertEqual(1500, self.model.ailment_factor_permille(("frostbite", "burn")))
        # Duplicate ailment names do not stack as multi-ailment
        self.assertEqual(1200, self.model.ailment_factor_permille(("burn", "burn")))

    def test_baseline_reference_point(self):
        sc = cc.CaptureScenario(
            hp_ratio_permille=500,
            ailments=(),
            stage="adolescent",
            star=1,
            role="normal",
            vessel="standard",
        )
        self.assertEqual(450, self.model.compute_rate_permille(sc))
        self.assertAlmostEqual(1000 / 450, self.model.expected_attempts(sc), places=6)

    def test_stage_star_role_and_vessel_monotonicity(self):
        # Stage ordering: juvenile > adolescent > adult > overload
        stage_rates = [
            self.model.compute_rate_permille(cc.CaptureScenario(stage=s))
            for s in ("juvenile", "adolescent", "adult", "overload")
        ]
        self.assertEqual(stage_rates, sorted(stage_rates, reverse=True))
        self.assertGreater(stage_rates[0], stage_rates[-1])

        # Star ordering: 1★ > 2★ > 3★
        star_rates = [
            self.model.compute_rate_permille(cc.CaptureScenario(star=st))
            for st in (1, 2, 3)
        ]
        self.assertEqual(star_rates, sorted(star_rates, reverse=True))
        self.assertGreater(star_rates[0], star_rates[-1])

        # Role ordering: normal > elite
        normal_r = self.model.compute_rate_permille(cc.CaptureScenario(role="normal"))
        elite_r = self.model.compute_rate_permille(cc.CaptureScenario(role="elite"))
        self.assertGreater(normal_r, elite_r)

        # Vessel ordering: standard < crafted_basic < advanced < advanced_element_match < master
        vessel_rates = [
            self.model.compute_rate_permille(cc.CaptureScenario(stage="adult", star=2, vessel=v))
            for v in ("standard", "crafted_basic", "advanced", "advanced_element_match", "master")
        ]
        self.assertEqual(vessel_rates, sorted(vessel_rates))
        self.assertEqual(1000, vessel_rates[-1])

    def test_boss_and_mythic_rules(self):
        # Active in-combat BOSS is uncapturable (0%)
        boss_live = cc.CaptureScenario(hp_ratio_permille=100, role="boss", is_defeated_egg=False)
        self.assertEqual(0, self.model.compute_rate_permille(boss_live))
        self.assertIsNone(self.model.expected_attempts(boss_live))

        # Defeated BOSS egg is 100% guaranteed with any vessel
        boss_egg = cc.CaptureScenario(hp_ratio_permille=0, role="boss", is_defeated_egg=True, vessel="standard")
        self.assertEqual(1000, self.model.compute_rate_permille(boss_egg))
        self.assertEqual(1.0, self.model.expected_attempts(boss_egg))

        # Defeated Mythic egg is 100% guaranteed
        mythic_egg = cc.CaptureScenario(
            hp_ratio_permille=0, stage="overload", star=3, role="boss", is_mythic=True, is_defeated_egg=True
        )
        self.assertEqual(1000, self.model.compute_rate_permille(mythic_egg))

        # Non-egg wild mythic is heavily penalized but still respects 5% floor
        mythic_wild = cc.CaptureScenario(
            hp_ratio_permille=1000, stage="overload", star=3, role="elite", is_mythic=True, is_defeated_egg=False
        )
        self.assertEqual(self.model.min_rate_permille, self.model.compute_rate_permille(mythic_wild))

    def test_clamp_floor_and_ceiling_and_tactical_modifiers(self):
        # Extreme high bonus still clamps at max_rate_permille (950) for non-master wild capture
        easy = cc.CaptureScenario(
            hp_ratio_permille=0,
            ailments=("frostbite", "burn"),
            stage="juvenile",
            star=1,
            role="normal",
            vessel="advanced_element_match",
            is_friendly=True,
            stage_delta=1,
        )
        self.assertEqual(950, self.model.compute_rate_permille(easy))

        # Extreme penalty still clamps at min_rate_permille (50)
        hard = cc.CaptureScenario(
            hp_ratio_permille=1000,
            ailments=(),
            stage="overload",
            star=3,
            role="elite",
            vessel="standard",
            stage_delta=-1,
        )
        self.assertEqual(50, self.model.compute_rate_permille(hard))

        # Friendly bonus and stage delta shift rate in expected directions
        base = cc.CaptureScenario(hp_ratio_permille=500, stage="adult", star=1)
        r_base = self.model.compute_rate_permille(base)
        r_friendly = self.model.compute_rate_permille(
            cc.CaptureScenario(hp_ratio_permille=500, stage="adult", star=1, is_friendly=True)
        )
        r_higher = self.model.compute_rate_permille(
            cc.CaptureScenario(hp_ratio_permille=500, stage="adult", star=1, stage_delta=1)
        )
        r_lower = self.model.compute_rate_permille(
            cc.CaptureScenario(hp_ratio_permille=500, stage="adult", star=1, stage_delta=-1)
        )
        self.assertEqual(r_base + 250, r_friendly)
        self.assertEqual(r_base + 150, r_higher)
        self.assertEqual(r_base - 250, r_lower)

    def test_fixed_seed_monte_carlo_matches_analytical_expectation(self):
        # Deterministic repeatability
        sc = cc.CaptureScenario(hp_ratio_permille=200, ailments=("frostbite",), stage="adult", star=2, vessel="advanced")
        s1 = self.model.simulate_attempts(sc, trials=5000, seed=20261214)
        s2 = self.model.simulate_attempts(sc, trials=5000, seed=20261214)
        self.assertEqual(s1, s2)
        # Simulated mean attempts within 5% of analytical E[N] = 1/p
        rel_err = abs(s1["simulated_mean_attempts"] - s1["analytical_expected_attempts"]) / s1["analytical_expected_attempts"]
        self.assertLess(rel_err, 0.05)

        # Full benchmark suite runs cleanly
        bench = cc.run_benchmark(trials=2000, seed=20261214)
        self.assertEqual(len(cc.BENCHMARK_SCENARIOS), len(bench["scenarios"]))
        for row in bench["scenarios"]:
            if row["analytical_expected_attempts"] is not None:
                rel = abs(row["simulated_mean_attempts"] - row["analytical_expected_attempts"]) / row["analytical_expected_attempts"]
                self.assertLess(rel, 0.08, f"scenario {row['scenario']} drifted: {row}")

    def test_invalid_inputs_raise(self):
        with self.assertRaises(ValueError):
            self.model.hp_factor_permille(-1)
        with self.assertRaises(ValueError):
            self.model.hp_factor_permille(1001)
        with self.assertRaises(ValueError):
            self.model.ailment_factor_permille(("unknown_ailment",))
        with self.assertRaises(ValueError):
            self.model.compute_rate_permille(cc.CaptureScenario(stage="mega"))
        with self.assertRaises(ValueError):
            self.model.compute_rate_permille(cc.CaptureScenario(star=4))
        with self.assertRaises(ValueError):
            self.model.compute_rate_permille(cc.CaptureScenario(vessel="pokeball"))


if __name__ == "__main__":
    unittest.main()
