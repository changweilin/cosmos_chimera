"""Finalized D0-B1 capture probability curve and Monte Carlo verifier; Python 3.11+, stdlib only.

REQ: SM-19 / Data/balance.json#capture / docs/tech-debt.md#D0-B1 / docs/design/creatures.md.
Uses exact integer permille arithmetic (matching DerivedStats and DamageModel conventions)
with zero floating-point drift and 100% integer leaf values in Data/balance.json.
"""

from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
from pathlib import Path
import random
from typing import Any, Iterable

PERMILLE = 1000
REPO = Path(__file__).resolve().parents[2]
DEFAULT_BALANCE_PATH = REPO / "Data" / "balance.json"

VALID_STAGES: tuple[str, ...] = ("juvenile", "adolescent", "adult", "overload")
VALID_STARS: tuple[int, ...] = (1, 2, 3)
VALID_ROLES: tuple[str, ...] = ("normal", "elite", "boss")
VALID_AILMENTS: tuple[str, ...] = (
    "sunder",
    "toxin",
    "soaked",
    "burn",
    "weighted",
    "frostbite",
    "turbulent",
    "shock",
    "dazzle",
    "eclipse",
)


def _round_div(num: int, den: int) -> int:
    """Half-up integer division for non-negative numerator and positive denominator."""
    if den <= 0:
        raise ValueError(f"denominator must be positive: {den}")
    if num < 0:
        raise ValueError(f"numerator must be non-negative: {num}")
    return (num + den // 2) // den


def _assert_pure_int_leaves(obj: Any, path: str = "capture") -> None:
    if isinstance(obj, dict):
        for k, v in obj.items():
            _assert_pure_int_leaves(v, f"{path}.{k}")
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            _assert_pure_int_leaves(v, f"{path}[{i}]")
    elif type(obj) is not int or obj < 0 or obj > 1_000_000:
        raise TypeError(f"{path} must be an integer in [0, 1000000] (not bool/float/str): {obj!r}")


@dataclass(frozen=True)
class CaptureScenario:
    """Input parameters describing a single capture attempt."""

    hp_ratio_permille: int = 500  # 0..1000 (0 = fainted/1HP floor, 1000 = full HP)
    ailments: tuple[str, ...] = ()
    stage: str = "adolescent"
    star: int = 1
    role: str = "normal"  # normal | elite | boss
    vessel: str = "standard"  # standard | crafted_basic | advanced | advanced_element_match | master
    is_mythic: bool = False
    is_defeated_egg: bool = False  # True when defeated BOSS or Mythic fades into capture egg
    is_friendly: bool = False
    stage_delta: int = 0  # >0: player main stage > target; <0: player main stage < target


class CaptureCurveModel:
    """Exact integer permille capture probability evaluator backed by Data/balance.json#capture."""

    def __init__(self, config: dict[str, Any]):
        _assert_pure_int_leaves(config, "capture")
        self.config = dict(config)
        self.model_version: int = config["model_version"]
        self.base_rate_permille: int = config["base_rate_permille"]
        self.min_rate_permille: int = config["min_rate_permille"]
        self.max_rate_permille: int = config["max_rate_permille"]
        self.boss_percent: int = config["boss_percent"]
        self.boss_in_combat_rate_permille: int = config["boss_in_combat_rate_permille"]
        self.mythic_percent: int = config["mythic_percent"]
        self.mythic_wild_multiplier_permille: int = config["mythic_wild_multiplier_permille"]
        self.hp_factor_full_permille: int = config["hp_factor_full_permille"]
        self.hp_factor_low_permille: int = config["hp_factor_low_permille"]

        self.ailment_none_permille: int = config["ailment_none_permille"]
        self.ailment_mult: dict[str, int] = dict(config["ailment_multiplier_permille"])
        self.multi_ailment_extra_permille: int = config["multi_ailment_extra_permille"]
        self.ailment_max_permille: int = config["ailment_max_permille"]

        self.stage_mult: dict[str, int] = dict(config["stage_multiplier_permille"])
        self.star_mult: dict[int, int] = {int(k): v for k, v in config["star_multiplier_permille"].items()}
        self.role_mult: dict[str, int] = dict(config["role_multiplier_permille"])
        self.vessel_mult: dict[str, int] = dict(config["vessel_multiplier_permille"])

        self.friendly_bonus_permille: int = config["friendly_bonus_percent"] * 10
        self.stage_higher_bonus_permille: int = config["stage_higher_bonus_percent"] * 10
        self.stage_lower_penalty_permille: int = config["stage_lower_penalty_percent"] * 10

        self._validate_config()

    def _validate_config(self) -> None:
        if not (0 < self.min_rate_permille <= self.base_rate_permille <= self.max_rate_permille < PERMILLE):
            raise ValueError("capture rate bounds violate 0 < min <= base <= max < 1000")
        if not (0 < self.hp_factor_full_permille < self.hp_factor_low_permille):
            raise ValueError("hp_factor_full_permille must be strictly less than hp_factor_low_permille")
        if set(self.ailment_mult.keys()) != set(VALID_AILMENTS):
            raise ValueError(f"ailment_multiplier_permille keys mismatch: {sorted(self.ailment_mult)}")
        if set(self.stage_mult.keys()) != set(VALID_STAGES):
            raise ValueError(f"stage_multiplier_permille keys mismatch: {sorted(self.stage_mult)}")
        if set(self.star_mult.keys()) != set(VALID_STARS):
            raise ValueError(f"star_multiplier_permille keys mismatch: {sorted(self.star_mult)}")
        if not {"normal", "elite"}.issubset(self.role_mult.keys()):
            raise ValueError("role_multiplier_permille must define normal and elite")
        if not {"standard", "crafted_basic", "advanced", "advanced_element_match", "master"}.issubset(
            self.vessel_mult.keys()
        ):
            raise ValueError("vessel_multiplier_permille missing required vessel tiers")

    @classmethod
    def from_balance_file(cls, path: Path | None = None) -> "CaptureCurveModel":
        balance_path = Path(path) if path is not None else DEFAULT_BALANCE_PATH
        raw = json.loads(balance_path.read_text(encoding="utf-8"))
        if "capture" not in raw:
            raise KeyError(f"missing 'capture' section in {balance_path}")
        return cls(raw["capture"])

    def hp_factor_permille(self, hp_ratio_permille: int) -> int:
        """Linear HP weakening factor in permille: 1500 at 0% HP down to 500 at 100% HP."""
        if not (0 <= hp_ratio_permille <= PERMILLE):
            raise ValueError(f"hp_ratio_permille outside [0, {PERMILLE}]: {hp_ratio_permille}")
        span = self.hp_factor_low_permille - self.hp_factor_full_permille
        return self.hp_factor_low_permille - _round_div(span * hp_ratio_permille, PERMILLE)

    def ailment_factor_permille(self, ailments: Iterable[str]) -> int:
        """Compute ailment capture multiplier in permille with multi-ailment cap."""
        unique = tuple(dict.fromkeys(ailments))
        for a in unique:
            if a not in self.ailment_mult:
                raise ValueError(f"unknown ailment: {a}")
        if not unique:
            return self.ailment_none_permille
        best = max(self.ailment_mult[a] for a in unique)
        if len(unique) >= 2:
            best = min(self.ailment_max_permille, best + self.multi_ailment_extra_permille)
        return min(self.ailment_max_permille, best)

    def compute_rate_permille(self, scenario: CaptureScenario) -> int:
        """Compute final capture probability in permille (0..1000).

        Pre: scenario fields within valid domains.
        Post: returns integer in [0, 1000]; 0 for uncapturable active BOSS,
              1000 for defeated BOSS / Mythic Egg / master vessel,
              else clamped to [min_rate_permille, max_rate_permille].
        """
        if scenario.stage not in self.stage_mult:
            raise ValueError(f"invalid stage: {scenario.stage}")
        if scenario.star not in self.star_mult:
            raise ValueError(f"invalid star: {scenario.star}")
        if scenario.role not in VALID_ROLES:
            raise ValueError(f"invalid role: {scenario.role}")
        if scenario.vessel not in self.vessel_mult:
            raise ValueError(f"invalid vessel: {scenario.vessel}")

        # Validate HP and ailments even on guaranteed/uncapturable branches.
        hp_f = self.hp_factor_permille(scenario.hp_ratio_permille)
        ail_f = self.ailment_factor_permille(scenario.ailments)

        # BOSS rules: active BOSS uses boss_in_combat_rate_permille (0 = uncapturable);
        # defeated BOSS egg uses boss_percent * 10 (1000 = 100% guaranteed).
        if scenario.role == "boss":
            if scenario.is_defeated_egg:
                return min(PERMILLE, self.boss_percent * 10)
            if self.boss_in_combat_rate_permille == 0:
                return 0

        # Mythic Egg rule: defeated Mythic fades into egg with 100% guaranteed capture.
        if scenario.is_mythic and scenario.is_defeated_egg:
            return min(PERMILLE, self.mythic_percent * 10)

        # Master vessel guarantees capture on any legal target.
        vessel_f = self.vessel_mult[scenario.vessel]
        if scenario.vessel == "master" or vessel_f >= 10_000:
            return PERMILLE

        stage_f = self.stage_mult[scenario.stage]
        star_f = self.star_mult[scenario.star]
        role_f = self.role_mult.get(scenario.role, PERMILLE)
        mythic_f = self.mythic_wild_multiplier_permille if scenario.is_mythic else PERMILLE

        # Multiplicative chain in exact integer arithmetic (single final rounding avoids drift).
        num = (
            self.base_rate_permille
            * hp_f
            * ail_f
            * stage_f
            * star_f
            * role_f
            * mythic_f
            * vessel_f
        )
        den = PERMILLE ** 7
        rate = _round_div(num, den)

        # Tactical / legacy additive modifiers.
        if scenario.is_friendly:
            rate += self.friendly_bonus_permille
        if scenario.stage_delta > 0:
            rate += self.stage_higher_bonus_permille
        elif scenario.stage_delta < 0:
            rate -= self.stage_lower_penalty_permille

        return max(self.min_rate_permille, min(self.max_rate_permille, rate))

    def expected_attempts(self, scenario: CaptureScenario) -> float | None:
        """Analytical expected number of throws E[N] = 1 / p (None if uncapturable)."""
        rate = self.compute_rate_permille(scenario)
        if rate == 0:
            return None
        return PERMILLE / rate

    def simulate_attempts(
        self,
        scenario: CaptureScenario,
        trials: int = 10_000,
        seed: int = 20261214,
    ) -> dict[str, Any]:
        """Fixed-seed Monte Carlo verification of capture probability and attempt counts."""
        if trials <= 0:
            raise ValueError(f"trials must be positive: {trials}")
        rate = self.compute_rate_permille(scenario)
        if rate == 0:
            return {
                "rate_permille": 0,
                "rate_percent": 0.0,
                "analytical_expected_attempts": None,
                "simulated_mean_attempts": None,
                "simulated_first_throw_rate_percent": 0.0,
                "trials": trials,
                "seed": seed,
            }

        rng = random.Random(seed)
        total_throws = 0
        first_throw_hits = 0
        max_throws = 0
        for _ in range(trials):
            throws = 0
            while True:
                throws += 1
                if rng.randrange(PERMILLE) < rate:
                    break
            total_throws += throws
            if throws == 1:
                first_throw_hits += 1
            if throws > max_throws:
                max_throws = throws

        return {
            "rate_permille": rate,
            "rate_percent": round(rate / 10.0, 2),
            "analytical_expected_attempts": round(PERMILLE / rate, 4),
            "simulated_mean_attempts": round(total_throws / trials, 4),
            "simulated_first_throw_rate_percent": round(100.0 * first_throw_hits / trials, 2),
            "simulated_max_attempts": max_throws,
            "trials": trials,
            "seed": seed,
        }


BENCHMARK_SCENARIOS: tuple[tuple[str, CaptureScenario], ...] = (
    (
        "juvenile_1star_full_hp_standard",
        CaptureScenario(hp_ratio_permille=1000, stage="juvenile", star=1, role="normal", vessel="standard"),
    ),
    (
        "juvenile_1star_20hp_standard",
        CaptureScenario(hp_ratio_permille=200, stage="juvenile", star=1, role="normal", vessel="standard"),
    ),
    (
        "adolescent_1star_50hp_standard_baseline",
        CaptureScenario(hp_ratio_permille=500, stage="adolescent", star=1, role="normal", vessel="standard"),
    ),
    (
        "adult_1star_full_hp_standard",
        CaptureScenario(hp_ratio_permille=1000, stage="adult", star=1, role="normal", vessel="standard"),
    ),
    (
        "adult_1star_20hp_standard",
        CaptureScenario(hp_ratio_permille=200, stage="adult", star=1, role="normal", vessel="standard"),
    ),
    (
        "adult_1star_20hp_burn_standard",
        CaptureScenario(hp_ratio_permille=200, ailments=("burn",), stage="adult", star=1, role="normal", vessel="standard"),
    ),
    (
        "adult_1star_20hp_frostbite_standard",
        CaptureScenario(hp_ratio_permille=200, ailments=("frostbite",), stage="adult", star=1, role="normal", vessel="standard"),
    ),
    (
        "adult_3star_elite_full_hp_standard",
        CaptureScenario(hp_ratio_permille=1000, stage="adult", star=3, role="elite", vessel="standard"),
    ),
    (
        "adult_3star_elite_10hp_frostbite_standard",
        CaptureScenario(hp_ratio_permille=100, ailments=("frostbite",), stage="adult", star=3, role="elite", vessel="standard"),
    ),
    (
        "adult_3star_elite_10hp_frostbite_adv_match",
        CaptureScenario(
            hp_ratio_permille=100,
            ailments=("frostbite",),
            stage="adult",
            star=3,
            role="elite",
            vessel="advanced_element_match",
        ),
    ),
    (
        "overload_3star_elite_10hp_dual_ailment_adv_match",
        CaptureScenario(
            hp_ratio_permille=100,
            ailments=("frostbite", "burn"),
            stage="overload",
            star=3,
            role="elite",
            vessel="advanced_element_match",
        ),
    ),
    (
        "boss_in_combat_uncapturable",
        CaptureScenario(hp_ratio_permille=100, stage="adult", star=3, role="boss", is_defeated_egg=False),
    ),
    (
        "boss_defeated_egg_guaranteed",
        CaptureScenario(hp_ratio_permille=0, stage="adult", star=3, role="boss", is_defeated_egg=True),
    ),
    (
        "mythic_egg_guaranteed",
        CaptureScenario(hp_ratio_permille=0, stage="overload", star=3, role="boss", is_mythic=True, is_defeated_egg=True),
    ),
)


def run_benchmark(
    balance_path: Path | None = None,
    trials: int = 10_000,
    seed: int = 20261214,
) -> dict[str, Any]:
    """Run fixed-seed Monte Carlo validation across all benchmark capture scenarios."""
    model = CaptureCurveModel.from_balance_file(balance_path)
    results = []
    for name, sc in BENCHMARK_SCENARIOS:
        sim = model.simulate_attempts(sc, trials=trials, seed=seed)
        results.append({"scenario": name, **sim})
    return {
        "model_version": model.model_version,
        "seed": seed,
        "trials_per_scenario": trials,
        "scenarios": results,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Verify Data/balance.json#capture curve (D0-B1).")
    parser.add_argument("--balance-path", type=Path, default=None)
    parser.add_argument("--seed", type=int, default=20261214)
    parser.add_argument("--trials", type=int, default=10_000)
    parser.add_argument("--json-out", type=Path, default=None)
    args = parser.parse_args(argv)

    report = run_benchmark(balance_path=args.balance_path, trials=args.trials, seed=args.seed)
    if args.json_out is not None:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    for row in report["scenarios"]:
        print(
            f"{row['scenario']:48s} p={row['rate_percent']:6.2f}% "
            f"E[N]={str(row['analytical_expected_attempts']):>7s} "
            f"sim={str(row['simulated_mean_attempts']):>7s}"
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
