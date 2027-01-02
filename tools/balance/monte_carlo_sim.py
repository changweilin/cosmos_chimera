"""P5-07 ten-element auto-battle Monte Carlo balance simulator; Python 3.11+, stdlib only.

REQ: SM-01 / docs/design/combat.md, status-ailments.md, creatures.md, derived-stats.md.
Uses the exact integer fixed-point DamageModel table (Assets/Scripts/Combat/DamageModel.cs),
AilmentBook rules (Assets/Scripts/Combat/Ailments.cs), DerivedStats (derived_stats.py),
and LevelProgression (level_progression.py) with Data/balance.json and Data/_catalog/.

All randomness is isolated to an explicit seeded random.Random instance so repeated runs
with the same seed produce byte-identical JSON and Markdown reports.
"""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
import copy
from dataclasses import dataclass, field, replace
import glob
import json
import math
from pathlib import Path
import random
import statistics
from typing import Any

from derived_stats import DerivedStats, INT32_MAX, PERMILLE, REPO, _ceil_div
from level_progression import LevelProgression


ELEMENTS: tuple[str, ...] = (
    "metal",
    "wood",
    "water",
    "fire",
    "earth",
    "ice",
    "wind",
    "thunder",
    "light",
    "shadow",
)

ELEMENT_NAMES_ZH: dict[str, str] = {
    "metal": "金",
    "wood": "木",
    "water": "水",
    "fire": "火",
    "earth": "土",
    "ice": "冰",
    "wind": "風",
    "thunder": "雷",
    "light": "光",
    "shadow": "影",
}

AILMENT_BY_ELEMENT: dict[str, str] = {
    "metal": "sunder",
    "wood": "toxin",
    "water": "soaked",
    "fire": "burn",
    "earth": "weighted",
    "ice": "frostbite",
    "wind": "turbulent",
    "thunder": "shock",
    "light": "dazzle",
    "shadow": "eclipse",
}

ELEMENT_BY_AILMENT: dict[str, str] = {v: k for k, v in AILMENT_BY_ELEMENT.items()}

AILMENT_BASE_DURATION_MS: dict[str, int] = {
    "sunder": 6000,
    "toxin": 7000,
    "soaked": 8000,
    "burn": 6000,
    "weighted": 6000,
    "frostbite": 5000,
    "turbulent": 5000,
    "shock": 6000,
    "dazzle": 5000,
    "eclipse": 6000,
}

# Exact fixed-point table from Assets/Scripts/Combat/DamageModel.cs:
# round(2^(r / 50) * 2^20) for r = 0..49.
POW2_STEP_TABLE: tuple[int, ...] = (
    1048576, 1063214, 1078055, 1093105, 1108364, 1123836, 1139524, 1155431, 1171560, 1187915,
    1204498, 1221312, 1238361, 1255647, 1273176, 1290948, 1308969, 1327242, 1345770, 1364556,
    1383604, 1402919, 1422503, 1442360, 1462495, 1482910, 1503611, 1524601, 1545883, 1567463,
    1589344, 1611530, 1634027, 1656837, 1679965, 1703417, 1727196, 1751306, 1775754, 1800542,
    1825677, 1851162, 1877004, 1903206, 1929773, 1956712, 1984027, 2011723, 2039805, 2068280,
)

MAX_POWER = 100_000
MAX_MASTERY_PERCENT = 1_000
RESIST_CLAMP = 300
NEUTRAL_STAT = 100
PPM_ONE = 1_000_000

# Ailment tuning constants from Assets/Scripts/Combat/Ailments.cs.
AILMENT_BASE_THRESHOLD = 100
AILMENT_DR_STEP_PERMILLE = 350
AILMENT_DR_CAP_PERMILLE = 2400
AILMENT_DECAY_DELAY_MS = 3000
AILMENT_DECAY_PER_SEC = 15
AILMENT_TICK_STEP_MS = 1000
SHOCK_PULSE_MS = 1500
SHOCK_INTERRUPT_WINDUP_MS = 600
SUNDER_MOVE_TRIGGER_MM = 2000

TICK_MS = 100
MAX_BATTLE_MS = 120_000
MAX_BOSS_BATTLE_MS = 300_000
BALANCE_TARGET_MAX_GAP_PERCENT = 10.0

DEFAULT_TTK_TARGETS_S: dict[str, int] = {
    "wild_min": 8,
    "wild_max": 15,
    "elite_min": 25,
    "elite_max": 40,
    "boss_min": 90,
    "boss_max": 180,
}


@dataclass(frozen=True)
class GearProfile:
    """Simplified player/creature loadout bonus mirroring docs/design/crafting.md.

    Pre: multipliers >= 1; bonuses >= 0; weapon_range in (None, "melee", "ranged");
         weapon_polarity in (None, "yin", "yang").
    Post: immutable gear snapshot applied during BattleEngine.spawn_combatant.
    Side effects: none.
    """

    name: str = "none"
    hp_bonus: int = 0
    speed_bonus: int = 0
    yin_atk_bonus: int = 0
    yang_atk_bonus: int = 0
    yin_def_bonus: int = 0
    yang_def_bonus: int = 0
    weapon_power_permille: int = PERMILLE
    weapon_speed_permille: int = PERMILLE
    primary_mastery_bonus: int = 0
    all_resist_bonus: int = 0
    weapon_range: str | None = None
    weapon_polarity: str | None = None


GEAR_NONE = GearProfile(name="none")

GEAR_MID_2STAR = GearProfile(
    name="mid_2star",
    hp_bonus=50,
    speed_bonus=10,
    yin_atk_bonus=10,
    yang_atk_bonus=10,
    yin_def_bonus=50,
    yang_def_bonus=50,
    weapon_power_permille=1000,
    weapon_speed_permille=1000,
    primary_mastery_bonus=12,
    all_resist_bonus=8,
    weapon_range=None,  # resolved per creature when spawning
    weapon_polarity=None,  # 2-star weapons are Balanced
)

GEAR_LATE_3STAR = GearProfile(
    name="late_3star",
    hp_bonus=75,
    speed_bonus=15,
    yin_atk_bonus=18,
    yang_atk_bonus=18,
    yin_def_bonus=75,
    yang_def_bonus=75,
    weapon_power_permille=1150,
    weapon_speed_permille=1050,
    primary_mastery_bonus=24,
    all_resist_bonus=16,
    weapon_range=None,  # resolved per creature when spawning
    weapon_polarity=None,  # resolved per creature when spawning
)


def resolve_gear_for_spec(gear: GearProfile, spec: CreatureSpec) -> GearProfile:
    """Resolve adaptive weapon range/polarity for a preset gear tier."""
    if gear.name == "none":
        return gear
    if gear.weapon_range is None:
        inferred_range = "melee" if spec.ai_style in ("charge", "flank", "close_in") else "ranged"
    else:
        inferred_range = gear.weapon_range
    inferred_polarity = gear.weapon_polarity
    if gear.name == "late_3star" and inferred_polarity is None:
        inferred_polarity = "yang" if spec.stats["yang_atk"] >= spec.stats["yin_atk"] else "yin"
    return replace(gear, weapon_range=inferred_range, weapon_polarity=inferred_polarity)


def damage_compute(
    power: int,
    mastery_percent: int,
    resist_percent: int,
    attack: int = NEUTRAL_STAT,
    defence: int = NEUTRAL_STAT,
    level_diff: int = 0,
    attacker_level_ppm: int = PPM_ONE,
) -> int:
    """Compute exact integer fixed-point damage mirroring DamageModel.cs (GD-01).

    Level scaling flows exclusively through `attacker_level_ppm` paired with LevelCurve HP;
    `level_diff` is retained for signature compatibility and no longer double-scales delta.

    Pre: 0 <= power <= MAX_POWER; 0 <= mastery_percent <= MAX_MASTERY_PERCENT;
         attack >= 0; defence >= 0; 1 <= attacker_level_ppm <= PPM_ONE.
    Post: 0 iff power == 0, else >= 1 (capped at INT32_MAX).
    Side effects: none.
    """
    if power < 0 or power > MAX_POWER:
        raise ValueError(f"power outside [0, {MAX_POWER}]: {power}")
    if mastery_percent < 0 or mastery_percent > MAX_MASTERY_PERCENT:
        raise ValueError(f"mastery_percent outside [0, {MAX_MASTERY_PERCENT}]: {mastery_percent}")
    if attack < 0 or defence < 0:
        raise ValueError("attack and defence must be non-negative")
    if attacker_level_ppm <= 0 or attacker_level_ppm > PPM_ONE:
        raise ValueError(f"attacker_level_ppm outside [1, {PPM_ONE}]: {attacker_level_ppm}")
    if power == 0:
        return 0

    resist = max(-RESIST_CLAMP, min(RESIST_CLAMP, resist_percent))
    delta = attack - defence + mastery_percent - resist
    # C# integer floor division for negative numbers:
    k = delta // 50
    r = delta - k * 50

    if k >= 20:
        return INT32_MAX
    if k <= -30:
        return 1

    num = power * POW2_STEP_TABLE[r]
    if attacker_level_ppm != PPM_ONE:
        num = (num * attacker_level_ppm + PPM_ONE // 2) // PPM_ONE

    shift = 20 - k
    damage = (num + (1 << (shift - 1))) >> shift
    if damage < 1:
        return 1
    return min(INT32_MAX, damage)


def apply_crit(damage: int, crit_damage_percent: int) -> int:
    """Apply critical hit multiplier with half-up rounding (DamageModel.ApplyCrit)."""
    if damage <= 0:
        return 0
    scaled = (damage * crit_damage_percent + 50) // 100
    return min(INT32_MAX, scaled)


def primary_element_of(creature: dict[str, Any]) -> str:
    """Return a creature's primary element (highest mastery, tie-broken by ELEMENTS order)."""
    mastery = creature.get("mastery", {})
    return max(ELEMENTS, key=lambda e: (int(mastery.get(e, 0)), -ELEMENTS.index(e)))


@dataclass(frozen=True)
class MoveSpec:
    id: str
    element: str
    kind: str  # damage | effect | both
    polarity: str | None  # yin | yang | None
    power: int
    cooldown_ms: int
    windup_ms: int
    accuracy: int
    base_range_mm: int
    range_class: str
    star: int = 1
    effect: dict[str, Any] | None = None
    effect_chance: int = 100
    effect_duration_ms: int = 5000
    self_cost_hp_percent: int = 0
    self_effects: tuple[dict[str, Any], ...] = ()
    self_effect_duration_ms: int = 5000


@dataclass(frozen=True)
class CreatureSpec:
    id: str
    line_id: str
    stage: str
    primary_element: str
    stats: dict[str, int]
    resist: dict[str, int]
    mastery: dict[str, int]
    signature_move: str
    trait_id: str
    mythic: bool = False
    ai_style: str = "close_in"


@dataclass
class CatalogData:
    creatures: dict[str, CreatureSpec]
    moves: dict[str, MoveSpec]
    traits: dict[str, dict[str, Any]]
    retired_ids: set[str]

    def creatures_by_element(
        self,
        stage: str | None = "adult",
        include_mythic: bool = True,
    ) -> dict[str, list[CreatureSpec]]:
        """Group active creatures by primary element, optionally filtered by stage."""
        grouped: dict[str, list[CreatureSpec]] = {e: [] for e in ELEMENTS}
        for c in self.creatures.values():
            if stage is not None and c.stage != stage:
                continue
            if not include_mythic and c.mythic:
                continue
            grouped[c.primary_element].append(c)
        for e in ELEMENTS:
            grouped[e].sort(key=lambda c: c.id)
        return grouped


def load_catalog(
    catalog_dir: Path | None = None,
    retired_path: Path | None = None,
    traits_dir: Path | None = None,
) -> CatalogData:
    """Load creatures, moves, optional traits, and retired IDs from Data/_catalog."""
    data_root = REPO / "Data"
    cat_root = Path(catalog_dir) if catalog_dir is not None else data_root / "_catalog"
    ret_file = Path(retired_path) if retired_path is not None else data_root / "retired-ids.txt"

    retired_ids: set[str] = set()
    if ret_file.exists():
        for line in ret_file.read_text(encoding="utf-8").splitlines():
            s = line.strip()
            if s and not s.startswith("#"):
                retired_ids.add(s.split()[0])

    creatures: dict[str, CreatureSpec] = {}
    creatures_dir = cat_root / "creatures"
    for path in sorted(creatures_dir.glob("*.json")):
        raw = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(raw, list):
            continue
        for item in raw:
            cid = item["id"]
            if cid in retired_ids:
                continue
            creatures[cid] = CreatureSpec(
                id=cid,
                line_id=item.get("line_id", ""),
                stage=item.get("stage", "adult"),
                primary_element=primary_element_of(item),
                stats={k: int(v) for k, v in item["stats"].items()},
                resist={e: int(item["resist"].get(e, NEUTRAL_STAT)) for e in ELEMENTS},
                mastery={e: int(item.get("mastery", {}).get(e, 0)) for e in ELEMENTS},
                signature_move=item.get("signature_move", ""),
                trait_id=item.get("trait", ""),
                mythic=bool(item.get("mythic", False)),
                ai_style=item.get("ai_style", "close_in"),
            )

    moves: dict[str, MoveSpec] = {}
    moves_dir = cat_root / "moves"
    for path in sorted(moves_dir.glob("*.json")):
        raw = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(raw, list):
            continue
        for item in raw:
            mid = item["id"]
            if mid in retired_ids:
                continue
            self_effs = item.get("self_effects") or []
            moves[mid] = MoveSpec(
                id=mid,
                element=item["element"],
                kind=item["kind"],
                polarity=item.get("polarity"),
                power=int(item.get("power", 0)),
                cooldown_ms=int(item.get("cooldown_ms", 2000)),
                windup_ms=int(item.get("windup_ms", 300)),
                accuracy=int(item.get("accuracy", 100)),
                base_range_mm=int(item.get("base_range_mm", 4000)),
                range_class=item.get("range_class", "melee"),
                star=int(item.get("star", 1)),
                effect=item.get("effect"),
                effect_chance=int(item.get("effect_chance") or 100),
                effect_duration_ms=int(item.get("effect_duration_ms") or 5000),
                self_cost_hp_percent=int(item.get("self_cost_hp_percent") or 0),
                self_effects=tuple(self_effs),
                self_effect_duration_ms=int(item.get("self_effect_duration_ms") or 5000),
            )

    traits: dict[str, dict[str, Any]] = {}
    candidate_trait_dirs = []
    if traits_dir is not None:
        candidate_trait_dirs.append(Path(traits_dir))
    else:
        candidate_trait_dirs.extend([cat_root / "traits", data_root / "_demo" / "traits"])
    for tdir in candidate_trait_dirs:
        if tdir.exists():
            for path in sorted(tdir.glob("*.json")):
                raw = json.loads(path.read_text(encoding="utf-8"))
                if isinstance(raw, list):
                    for item in raw:
                        tid = item.get("id")
                        if tid and tid not in retired_ids:
                            traits[tid] = item

    return CatalogData(creatures=creatures, moves=moves, traits=traits, retired_ids=retired_ids)


VALID_STAT_KEYS: tuple[str, ...] = (
    "hp",
    "speed",
    "yin_atk",
    "yang_atk",
    "yin_def",
    "yang_def",
)


def load_tuning_patch(patch_path: Path | str) -> dict[str, Any]:
    """Load and validate the top-level structure of a v1/v2/v3 balance tuning patch JSON."""
    raw = json.loads(Path(patch_path).read_text(encoding="utf-8"))
    if not isinstance(raw, dict):
        raise ValueError("tuning patch must be a JSON object")
    sv = raw.get("schema_version", 1)
    if not isinstance(sv, int) or isinstance(sv, bool) or sv < 1:
        raise ValueError(f"invalid tuning patch schema_version: {sv!r}")
    return raw


def _check_int_range(name: str, val: Any, lo: int, hi: int) -> int:
    if not isinstance(val, int) or isinstance(val, bool):
        raise ValueError(f"{name} must be an integer, got {val!r}")
    if val < lo or val > hi:
        raise ValueError(f"{name} outside [{lo}, {hi}]: {val}")
    return val


def apply_tuning_patch(
    catalog: CatalogData,
    patch: dict[str, Any] | Path | str,
    *,
    min_stat: int = 1,
) -> CatalogData:
    """Return a new CatalogData with a v1/v2/v3 balance tuning patch applied.

    Supports all v1/v2 fields (`creature_element_adjustments`, `creature_id_adjustments`,
    `move_adjustments` power/cooldown_ms, `trait_adjustments` effect_param_overrides)
    as well as v3 fields (`accuracy`, `effect_chance`, `self_cost_hp_percent`,
    `trigger_param_overrides`, plus optional move timing fields).

    Pre: `patch` is a dict or path to a valid JSON object; `min_stat >= 0`.
    Post: original `catalog` is not mutated; unknown IDs are safely skipped.
    """
    if min_stat < 0:
        raise ValueError(f"min_stat must be >= 0, got {min_stat}")
    patch_obj = load_tuning_patch(patch) if isinstance(patch, (str, Path)) else patch
    if not isinstance(patch_obj, dict):
        raise ValueError("tuning patch must be a dict")

    # 1. Clone creatures with mutable stat/resist/mastery dicts, then apply element -> creature_id adjustments
    creature_stats: dict[str, dict[str, int]] = {
        cid: dict(spec.stats) for cid, spec in catalog.creatures.items()
    }
    creature_resists: dict[str, dict[str, int]] = {
        cid: dict(spec.resist) for cid, spec in catalog.creatures.items()
    }
    creature_masteries: dict[str, dict[str, int]] = {
        cid: dict(spec.mastery) for cid, spec in catalog.creatures.items()
    }

    def _validate_elem_deltas(label: str, dmap: dict[str, Any]) -> None:
        for k, d in dmap.items():
            if k not in ELEMENTS:
                raise ValueError(f"unknown element key in {label}: {k!r}")
            if not isinstance(d, int) or isinstance(d, bool):
                raise ValueError(f"delta must be int for {label}.{k}: {d!r}")

    for entry in patch_obj.get("creature_element_adjustments") or []:
        elem = entry.get("element")
        if elem not in ELEMENTS:
            raise ValueError(f"unknown element in creature_element_adjustments: {elem!r}")
        stages = set(entry.get("stages") or ("adult",))
        deltas = entry.get("stat_deltas") or {}
        r_deltas = entry.get("resist_deltas") or {}
        m_deltas = entry.get("mastery_deltas") or {}
        for k, d in deltas.items():
            if k not in VALID_STAT_KEYS:
                raise ValueError(f"unknown stat key in creature_element_adjustments: {k!r}")
            if not isinstance(d, int) or isinstance(d, bool):
                raise ValueError(f"stat delta must be int for {elem}.{k}: {d!r}")
        _validate_elem_deltas(f"creature_element_adjustments[{elem}].resist_deltas", r_deltas)
        _validate_elem_deltas(f"creature_element_adjustments[{elem}].mastery_deltas", m_deltas)
        for cid, spec in catalog.creatures.items():
            if spec.primary_element == elem and spec.stage in stages:
                st = creature_stats[cid]
                for k, d in deltas.items():
                    st[k] = max(min_stat, st[k] + d)
                rs = creature_resists[cid]
                for k, d in r_deltas.items():
                    rs[k] = max(0, min(RESIST_CLAMP, rs[k] + d))
                ms = creature_masteries[cid]
                for k, d in m_deltas.items():
                    ms[k] = max(0, min(MAX_MASTERY_PERCENT, ms[k] + d))

    for entry in patch_obj.get("creature_id_adjustments") or []:
        cid = entry.get("id")
        if not isinstance(cid, str) or not cid:
            raise ValueError(f"invalid id in creature_id_adjustments: {cid!r}")
        deltas = entry.get("stat_deltas") or {}
        r_deltas = entry.get("resist_deltas") or {}
        m_deltas = entry.get("mastery_deltas") or {}
        for k, d in deltas.items():
            if k not in VALID_STAT_KEYS:
                raise ValueError(f"unknown stat key in creature_id_adjustments[{cid}]: {k!r}")
            if not isinstance(d, int) or isinstance(d, bool):
                raise ValueError(f"stat delta must be int for {cid}.{k}: {d!r}")
        _validate_elem_deltas(f"creature_id_adjustments[{cid}].resist_deltas", r_deltas)
        _validate_elem_deltas(f"creature_id_adjustments[{cid}].mastery_deltas", m_deltas)
        if cid in creature_stats:
            st = creature_stats[cid]
            for k, d in deltas.items():
                st[k] = max(min_stat, st[k] + d)
            rs = creature_resists[cid]
            for k, d in r_deltas.items():
                rs[k] = max(0, min(RESIST_CLAMP, rs[k] + d))
            ms = creature_masteries[cid]
            for k, d in m_deltas.items():
                ms[k] = max(0, min(MAX_MASTERY_PERCENT, ms[k] + d))

    patched_creatures: dict[str, CreatureSpec] = {
        cid: replace(
            spec,
            stats=creature_stats[cid],
            resist=creature_resists[cid],
            mastery=creature_masteries[cid],
        )
        for cid, spec in catalog.creatures.items()
    }

    # 2. Clone and patch moves (v1/v2 power/cooldown_ms + v3 accuracy/effect_chance/self_cost_hp_percent + v4.2 effect overrides)
    patched_moves: dict[str, MoveSpec] = dict(catalog.moves)
    move_field_bounds: dict[str, tuple[int, int]] = {
        "power": (0, MAX_POWER),
        "cooldown_ms": (0, INT32_MAX),
        "windup_ms": (0, 10_000),
        "accuracy": (0, 100),
        "base_range_mm": (500, 100_000),
        "effect_chance": (1, 100),
        "self_cost_hp_percent": (0, 50),
        "effect_duration_ms": (1, 600_000),
        "self_effect_duration_ms": (1, 600_000),
    }
    effect_param_bounds: dict[str, tuple[int, int]] = {
        "buildup": (1, 200),
        "delta": (-100, 100),
        "percent": (1, 100),
    }
    for entry in patch_obj.get("move_adjustments") or []:
        mid = entry.get("id")
        if not isinstance(mid, str) or not mid:
            raise ValueError(f"invalid id in move_adjustments: {mid!r}")
        updates: dict[str, Any] = {}
        for field_name, (lo, hi) in move_field_bounds.items():
            if field_name in entry and entry[field_name] is not None:
                updates[field_name] = _check_int_range(f"move[{mid}].{field_name}", entry[field_name], lo, hi)
        if "effect" in entry and entry["effect"] is not None:
            eff_rep = entry["effect"]
            if not isinstance(eff_rep, dict):
                raise ValueError(f"move[{mid}].effect must be an object")
            updates["effect"] = copy.deepcopy(eff_rep)
        eff_overrides = entry.get("effect_param_overrides")
        if eff_overrides is not None:
            if not isinstance(eff_overrides, dict):
                raise ValueError(f"move[{mid}].effect_param_overrides must be an object")
            for pk, pv in eff_overrides.items():
                if pk in effect_param_bounds:
                    lo, hi = effect_param_bounds[pk]
                    _check_int_range(f"move[{mid}].effect.params.{pk}", pv, lo, hi)
            if mid in patched_moves and eff_overrides:
                base_eff = updates.get("effect") if "effect" in updates else patched_moves[mid].effect
                if isinstance(base_eff, dict):
                    new_eff = copy.deepcopy(base_eff)
                    params = new_eff.setdefault("params", {})
                    for pk, pv in eff_overrides.items():
                        params[pk] = pv
                    updates["effect"] = new_eff
        if "self_effects" in entry and entry["self_effects"] is not None:
            se_rep = entry["self_effects"]
            if not isinstance(se_rep, list) or not all(isinstance(x, dict) for x in se_rep):
                raise ValueError(f"move[{mid}].self_effects must be a list of objects")
            updates["self_effects"] = tuple(copy.deepcopy(x) for x in se_rep)
        if mid in patched_moves and updates:
            patched_moves[mid] = replace(patched_moves[mid], **updates)

    # 3. Clone and patch traits (v1/v2 effect_param_overrides + v3 trigger_param_overrides)
    patched_traits: dict[str, dict[str, Any]] = {
        tid: copy.deepcopy(tdef) for tid, tdef in catalog.traits.items()
    }
    for entry in patch_obj.get("trait_adjustments") or []:
        tid = entry.get("id")
        if not isinstance(tid, str) or not tid:
            raise ValueError(f"invalid id in trait_adjustments: {tid!r}")

        trig_overrides = entry.get("trigger_param_overrides") or {}
        if not isinstance(trig_overrides, dict):
            raise ValueError(f"trait[{tid}].trigger_param_overrides must be an object")
        for pk, pv in trig_overrides.items():
            if pk == "percent":
                _check_int_range(f"trait[{tid}].trigger.percent", pv, 1, 100)
            elif pk == "duration_ms":
                _check_int_range(f"trait[{tid}].trigger.duration_ms", pv, 1, 600_000)

        eff_overrides = entry.get("effect_param_overrides") or {}
        if not isinstance(eff_overrides, dict):
            raise ValueError(f"trait[{tid}].effect_param_overrides must be an object")
        for idx_str, overrides in eff_overrides.items():
            try:
                idx = int(idx_str)
            except (TypeError, ValueError) as exc:
                raise ValueError(f"trait[{tid}] invalid effect index: {idx_str!r}") from exc
            if idx < 0:
                raise ValueError(f"trait[{tid}] negative effect index: {idx}")
            if not isinstance(overrides, dict):
                raise ValueError(f"trait[{tid}].effect_param_overrides[{idx_str}] must be an object")
            for pk, pv in overrides.items():
                if pk == "delta":
                    _check_int_range(f"trait[{tid}].effects[{idx}].delta", pv, -100, 100)
                elif pk == "percent":
                    _check_int_range(f"trait[{tid}].effects[{idx}].percent", pv, 1, 100)
                elif pk == "buildup":
                    _check_int_range(f"trait[{tid}].effects[{idx}].buildup", pv, 1, 200)

        if tid not in patched_traits:
            continue
        tdef = patched_traits[tid]
        if trig_overrides:
            trig = tdef.setdefault("trigger", {})
            tparams = trig.setdefault("params", {})
            for pk, pv in trig_overrides.items():
                tparams[pk] = pv
        if eff_overrides:
            effects = tdef.get("effects")
            if isinstance(effects, list):
                for idx_str, overrides in eff_overrides.items():
                    idx = int(idx_str)
                    if 0 <= idx < len(effects):
                        eparams = effects[idx].setdefault("params", {})
                        for pk, pv in overrides.items():
                            eparams[pk] = pv

    return CatalogData(
        creatures=patched_creatures,
        moves=patched_moves,
        traits=patched_traits,
        retired_ids=set(catalog.retired_ids),
    )


def build_loadout(creature: CreatureSpec, moves: dict[str, MoveSpec]) -> list[MoveSpec]:
    """Assemble a deterministic 4-move combat loadout for a creature.

    Includes the creature's signature_move (if present in combat moves) plus top
    primary-element damage and ailment moves matching the creature's dominant attack
    polarity, and a secondary-mastery coverage move if available.
    """
    loadout: list[MoveSpec] = []
    used_ids: set[str] = set()

    def add(m: MoveSpec | None) -> None:
        if m is not None and m.id not in used_ids and len(loadout) < 4:
            loadout.append(m)
            used_ids.add(m.id)

    preferred_pol = "yang" if creature.stats["yang_atk"] >= creature.stats["yin_atk"] else "yin"
    primary = creature.primary_element

    # 1. Signature move if it exists in moves catalog
    sig = moves.get(creature.signature_move)
    if sig is not None:
        add(sig)

    # Candidate pools for primary element
    primary_moves = [m for m in moves.values() if m.element == primary]

    def dmg_score(m: MoveSpec) -> tuple[int, float, str]:
        pol_match = 1 if m.polarity == preferred_pol else 0
        dps = m.power / max(500, m.cooldown_ms)
        return (pol_match, dps, m.id)

    # 2. Best primary-element ailment move (both or effect with apply_ailment)
    ailment_moves = [
        m for m in primary_moves
        if isinstance(m.effect, dict) and m.effect.get("type") == "apply_ailment"
    ]
    if ailment_moves:
        ailment_moves.sort(
            key=lambda m: (
                1 if m.power > 0 else 0,
                1 if m.polarity == preferred_pol else 0,
                int(m.effect["params"].get("buildup", 0)) * m.effect_chance,
                m.power,
                m.id,
            ),
            reverse=True,
        )
        add(ailment_moves[0])

    # 3. Best primary-element pure/high-DPS damage moves
    primary_dmg = [m for m in primary_moves if m.power > 0 and m.id not in used_ids]
    primary_dmg.sort(key=dmg_score, reverse=True)
    for m in primary_dmg:
        if len(loadout) >= 3:
            break
        add(m)

    # 4. Secondary mastery coverage move (mastery >= 80, different element)
    secondary_elems = [
        e for e in ELEMENTS if e != primary and creature.mastery.get(e, 0) >= 80
    ]
    secondary_elems.sort(key=lambda e: (-creature.mastery[e], ELEMENTS.index(e)))
    for sec in secondary_elems:
        sec_dmg = [m for m in moves.values() if m.element == sec and m.power > 0 and m.id not in used_ids]
        if sec_dmg:
            sec_dmg.sort(key=dmg_score, reverse=True)
            add(sec_dmg[0])
            break

    # Fill any remaining slots up to 4 with primary moves
    for m in primary_dmg:
        if len(loadout) >= 4:
            break
        add(m)

    # Fallback: guarantee at least one damaging move
    if not any(m.power > 0 for m in loadout):
        fallback = MoveSpec(
            id=f"_fallback_{primary}",
            element=primary,
            kind="damage",
            polarity=preferred_pol,
            power=45,
            cooldown_ms=2000,
            windup_ms=300,
            accuracy=100,
            base_range_mm=4000,
            range_class="melee",
        )
        loadout.append(fallback)

    return loadout


class AilmentState:
    """Python port of Assets/Scripts/Combat/Ailments.cs AilmentBook."""

    def __init__(self, is_boss: bool = False, combat_balance: dict[str, Any] | None = None):
        self.is_boss = is_boss
        cb = combat_balance or {}
        self.frostbite_phase1_permille: int = int(cb.get("frostbite_phase1_permille", 500))
        self.frostbite_freeze_duration_ms: int = int(cb.get("frostbite_freeze_duration_ms", 1800))
        self.burn_dot_power: int = int(cb.get("burn_dot_power", 18))
        self.boss_hp_multiplier: int = max(1, int(cb.get("boss_hp_multiplier", 3)))
        self.ailment_buildup_permille: dict[str, int] = {
            k: int(v) for k, v in cb.get("ailment_buildup_permille", {}).items()
        }
        self.gauge: dict[str, int] = {a: 0 for a in AILMENT_BASE_DURATION_MS}
        self.last_hit_ms: dict[str, int] = {a: 0 for a in AILMENT_BASE_DURATION_MS}
        self.trigger_count: dict[str, int] = {a: 0 for a in AILMENT_BASE_DURATION_MS}
        self.active_until_ms: dict[str, int] = {a: 0 for a in AILMENT_BASE_DURATION_MS}
        self.is_frozen: bool = False
        self.last_decay_step_ms: int = 0
        self.next_toxin_tick_ms: int = 0
        self.next_burn_tick_ms: int = 0
        self.next_shock_tick_ms: int = 0
        self.sunder_move_accum_mm: int = 0

        # Frozen caster stats for DoTs
        self.burn_mastery = NEUTRAL_STAT
        self.burn_attack = NEUTRAL_STAT
        self.burn_level_ppm = PPM_ONE
        self.shock_mastery = NEUTRAL_STAT
        self.shock_attack = NEUTRAL_STAT
        self.shock_level_ppm = PPM_ONE
        self.sunder_mastery = NEUTRAL_STAT
        self.sunder_attack = NEUTRAL_STAT
        self.sunder_level_ppm = PPM_ONE

    def is_active(self, ailment: str, now_ms: int) -> bool:
        return now_ms < self.active_until_ms[ailment]

    def is_frozen_at(self, now_ms: int) -> bool:
        return (not self.is_boss) and self.is_frozen and now_ms < self.active_until_ms["frostbite"]

    def threshold(self, ailment: str) -> int:
        dr_permille = min(
            AILMENT_DR_CAP_PERMILLE,
            PERMILLE + self.trigger_count[ailment] * AILMENT_DR_STEP_PERMILLE,
        )
        base_t = AILMENT_BASE_THRESHOLD * (2 if self.is_boss else 1)
        return (base_t * dr_permille + 500) // 1000

    def _toxin_tick_damage(self, target_max_hp: int, wood_resist: int) -> int:
        capped_hp = max(1, target_max_hp // self.boss_hp_multiplier) if self.is_boss else target_max_hp
        base_dmg = max(1, min(MAX_POWER, capped_hp * 25 // 1000))
        return damage_compute(base_dmg, NEUTRAL_STAT, wood_resist)

    def apply_buildup(
        self,
        ailment: str,
        base_buildup: int,
        target_element_resist: int,
        target_ailment_resist_delta: int,
        attacker_mastery: int,
        attacker_attack: int,
        attacker_level_ppm: int,
        target_max_hp: int,
        now_ms: int,
    ) -> dict[str, Any]:
        ail_elem = ELEMENT_BY_AILMENT.get(ailment, "")
        buildup_mult = self.ailment_buildup_permille.get(
            ailment, self.ailment_buildup_permille.get(ail_elem, PERMILLE)
        )
        scaled_base_buildup = (base_buildup * buildup_mult + PERMILLE // 2) // PERMILLE if buildup_mult != PERMILLE else base_buildup
        combined_resist = max(-RESIST_CLAMP, min(RESIST_CLAMP, target_element_resist + target_ailment_resist_delta))
        buildup = damage_compute(scaled_base_buildup, NEUTRAL_STAT, combined_resist)
        if self.is_active("soaked", now_ms) and ailment in ("shock", "frostbite"):
            buildup = (buildup * 1500 + 500) // 1000
        if buildup <= 0:
            return {"triggered": False, "reaction": None, "bonus_damage": 0}

        self.gauge[ailment] += buildup
        self.last_hit_ms[ailment] = now_ms
        thresh = self.threshold(ailment)

        triggered = False
        reaction = None
        bonus_damage = 0

        # Frostbite phase 1 at >= 50% gauge
        if (
            ailment == "frostbite"
            and self.gauge[ailment] * PERMILLE >= thresh * self.frostbite_phase1_permille
            and self.gauge[ailment] < thresh
            and not self.is_frozen_at(now_ms)
        ):
            self.is_frozen = False
            self.active_until_ms["frostbite"] = max(
                self.active_until_ms["frostbite"], now_ms + AILMENT_BASE_DURATION_MS["frostbite"]
            )
            triggered = True

        if self.gauge[ailment] >= thresh:
            self.gauge[ailment] = 0
            self.trigger_count[ailment] += 1
            triggered = True

            duration_ms = AILMENT_BASE_DURATION_MS[ailment]
            if ailment == "frostbite":
                if self.is_boss:
                    self.is_frozen = False
                    duration_ms = 3000
                else:
                    self.is_frozen = True
                    duration_ms = self.frostbite_freeze_duration_ms
            self.active_until_ms[ailment] = now_ms + duration_ms

            if ailment == "toxin":
                self.next_toxin_tick_ms = now_ms + AILMENT_TICK_STEP_MS
            elif ailment == "burn":
                self.burn_mastery = attacker_mastery
                self.burn_attack = attacker_attack
                self.burn_level_ppm = attacker_level_ppm
                self.next_burn_tick_ms = now_ms + AILMENT_TICK_STEP_MS
            elif ailment == "shock":
                self.shock_mastery = attacker_mastery
                self.shock_attack = attacker_attack
                self.shock_level_ppm = attacker_level_ppm
                self.next_shock_tick_ms = now_ms + SHOCK_PULSE_MS
            elif ailment == "sunder":
                self.sunder_mastery = attacker_mastery
                self.sunder_attack = attacker_attack
                self.sunder_level_ppm = attacker_level_ppm
                self.sunder_move_accum_mm = 0
            elif ailment == "turbulent":
                reaction = "airflow_spread"

            # Cross-element reactions on trigger
            if ailment == "soaked" and self.is_active("burn", now_ms):
                self.active_until_ms["burn"] = 0
                reaction = "steam_extinguish"
            elif ailment == "burn" and self.is_active("soaked", now_ms):
                self.active_until_ms["burn"] = 0
                reaction = "steam_extinguish"
            elif ailment == "burn" and self.is_active("toxin", now_ms):
                remaining_ms = max(0, self.active_until_ms["toxin"] - now_ms)
                remaining_ticks = (remaining_ms + 999) // 1000
                per_tick = self._toxin_tick_damage(target_max_hp, target_element_resist)
                bonus_damage = (per_tick * remaining_ticks * 13 + 5) // 10
                self.active_until_ms["toxin"] = 0
                self.active_until_ms["burn"] = now_ms + 2000
                reaction = "toxic_ignition"
            elif (ailment == "dazzle" and self.is_active("eclipse", now_ms)) or (
                ailment == "eclipse" and self.is_active("dazzle", now_ms)
            ):
                self.active_until_ms["dazzle"] = 0
                self.active_until_ms["eclipse"] = 0
                eff_hp = max(1, target_max_hp // self.boss_hp_multiplier) if self.is_boss else target_max_hp
                bonus_damage = max(1, eff_hp * 8 // 100)
                reaction = "light_shadow_clash"

        return {"triggered": triggered, "reaction": reaction, "bonus_damage": bonus_damage}

    def on_elemental_hit(
        self,
        element: str,
        target_resist: int,
        target_max_hp: int,
        attacker_mastery: int,
        attacker_attack: int,
        attacker_level_ppm: int,
        now_ms: int,
    ) -> tuple[str | None, int]:
        shatter_eligible = self.is_frozen_at(now_ms) or (
            self.is_boss and self.trigger_count["frostbite"] > 0 and self.is_active("frostbite", now_ms)
        )
        if shatter_eligible and element == "metal":
            self.active_until_ms["frostbite"] = 0
            self.is_frozen = False
            dmg = max(1, damage_compute(65, attacker_mastery, target_resist, attacker_attack, 100, 0, attacker_level_ppm))
            return ("shatter", dmg)
        if shatter_eligible and element == "fire":
            self.active_until_ms["frostbite"] = 0
            self.is_frozen = False
            self.active_until_ms["soaked"] = max(self.active_until_ms["soaked"], now_ms + 3000)
            dmg = max(1, damage_compute(55, attacker_mastery, target_resist, attacker_attack, 100, 0, attacker_level_ppm))
            return ("melt_burst", dmg)
        if self.is_active("turbulent", now_ms) and element == "earth":
            self.active_until_ms["turbulent"] = 0
            dmg = max(1, damage_compute(50, attacker_mastery, target_resist, attacker_attack, 100, 0, attacker_level_ppm))
            return ("heavy_slam", dmg)
        if self.is_active("burn", now_ms) and element == "water":
            self.active_until_ms["burn"] = 0
            return ("steam_extinguish", 0)
        if self.is_active("toxin", now_ms) and element == "fire":
            remaining_ms = max(0, self.active_until_ms["toxin"] - now_ms)
            remaining_ticks = max(1, (remaining_ms + 999) // 1000)
            per_tick = self._toxin_tick_damage(target_max_hp, target_resist)
            dmg = (per_tick * remaining_ticks * 13 + 5) // 10
            self.active_until_ms["toxin"] = 0
            self.active_until_ms["burn"] = max(self.active_until_ms["burn"], now_ms + 2000)
            return ("toxic_ignition", dmg)
        return (None, 0)

    def step(
        self,
        now_ms: int,
        target_max_hp: int,
        wood_resist: int,
        fire_resist: int,
        thunder_resist: int,
        metal_resist: int,
        yang_def: int,
        yin_def: int,
        move_speed_mm_s: int,
    ) -> dict[str, Any]:
        if self.last_decay_step_ms == 0:
            self.last_decay_step_ms = now_ms
        while now_ms - self.last_decay_step_ms >= AILMENT_TICK_STEP_MS:
            self.last_decay_step_ms += AILMENT_TICK_STEP_MS
            for a in AILMENT_BASE_DURATION_MS:
                if self.gauge[a] > 0 and self.last_decay_step_ms - self.last_hit_ms[a] >= AILMENT_DECAY_DELAY_MS:
                    self.gauge[a] = max(0, self.gauge[a] - AILMENT_DECAY_PER_SEC)

        toxin_dmg = 0
        if self.is_active("toxin", now_ms) and self.next_toxin_tick_ms > 0:
            while self.next_toxin_tick_ms <= now_ms and self.next_toxin_tick_ms <= self.active_until_ms["toxin"]:
                toxin_dmg += self._toxin_tick_damage(target_max_hp, wood_resist)
                self.next_toxin_tick_ms += AILMENT_TICK_STEP_MS

        burn_dmg = 0
        if self.is_active("burn", now_ms) and self.next_burn_tick_ms > 0:
            while self.next_burn_tick_ms <= now_ms and self.next_burn_tick_ms <= self.active_until_ms["burn"]:
                burn_dmg += max(
                    1,
                    damage_compute(
                        self.burn_dot_power,
                        self.burn_mastery,
                        fire_resist,
                        self.burn_attack,
                        yang_def,
                        0,
                        self.burn_level_ppm,
                    ),
                )
                self.next_burn_tick_ms += AILMENT_TICK_STEP_MS

        shock_dmg = 0
        shock_pulse = False
        if self.is_active("shock", now_ms) and self.next_shock_tick_ms > 0:
            while self.next_shock_tick_ms <= now_ms and self.next_shock_tick_ms <= self.active_until_ms["shock"]:
                shock_pulse = True
                shock_dmg += max(
                    1,
                    damage_compute(
                        14,
                        self.shock_mastery,
                        thunder_resist,
                        self.shock_attack,
                        yin_def,
                        0,
                        self.shock_level_ppm,
                    ),
                )
                self.next_shock_tick_ms += SHOCK_PULSE_MS

        # Sunder movement laceration: combat repositioning moves at ~35% of base speed
        sunder_dmg = 0
        if self.is_active("sunder", now_ms):
            self.sunder_move_accum_mm += (move_speed_mm_s * TICK_MS * 35) // (1000 * 100)
            while self.sunder_move_accum_mm >= SUNDER_MOVE_TRIGGER_MM:
                self.sunder_move_accum_mm -= SUNDER_MOVE_TRIGGER_MM
                sunder_dmg += max(
                    1,
                    damage_compute(
                        14,
                        self.sunder_mastery,
                        metal_resist,
                        self.sunder_attack,
                        yang_def,
                        0,
                        self.sunder_level_ppm,
                    ),
                )
        else:
            self.sunder_move_accum_mm = 0

        return {
            "toxin": toxin_dmg,
            "burn": burn_dmg,
            "shock": shock_dmg,
            "sunder": sunder_dmg,
            "shock_pulse": shock_pulse,
        }


@dataclass
class Combatant:
    spec: CreatureSpec
    level: int
    max_hp: int
    hp: int
    speed: int
    yin_atk: int
    yang_atk: int
    yin_def: int
    yang_def: int
    level_ppm: int
    loadout: list[MoveSpec]
    trait: dict[str, Any] | None
    combat_balance: dict[str, Any] = field(default_factory=dict)
    gear: GearProfile = field(default_factory=lambda: GEAR_NONE)
    is_boss: bool = False
    windup_permille: int = PERMILLE
    enrage_stages: tuple[dict[str, int], ...] = ()
    max_enrage_stage_reached: int = 0
    ailments: AilmentState = field(default_factory=AilmentState)
    cd_ready_ms: list[int] = field(default_factory=list)
    casting_idx: int | None = None
    cast_finish_ms: int = 0
    cast_windup_ms: int = 0
    temp_effects: list[tuple[int, dict[str, Any]]] = field(default_factory=list)
    trait_cross_below_fired: bool = False

    def __post_init__(self) -> None:
        if not self.cd_ready_ms:
            self.cd_ready_ms = [0 for _ in self.loadout]

    def current_enrage_stage(self) -> int:
        stage = 0
        for idx, entry in enumerate(self.enrage_stages, start=1):
            if self.hp * 100 < int(entry["hp_below_percent"]) * self.max_hp:
                stage = idx
        if stage > self.max_enrage_stage_reached:
            self.max_enrage_stage_reached = stage
        return stage

    def active_modifiers(self, now_ms: int) -> dict[str, Any]:
        """Aggregate active ailment, temporary buff/debuff, and passive trait modifiers."""
        mods: dict[str, Any] = {
            "mastery": defaultdict(int),
            "resist": defaultdict(int),
            "all_resist": 0,
            "cd_percent": 0,
            "evasion_percent": 0,
            "move_speed_percent": 0,
            "accuracy_delta": 0,
            "crit_rate_delta": 0,
            "crit_rate_permille_delta": 0,
            "crit_damage_delta": 0,
            "ailment_resist_delta": 0,
            "attack_delta": 0,
        }

        # Prune expired temp effects
        self.temp_effects = [(exp, eff) for exp, eff in self.temp_effects if now_ms < exp]
        for _, eff in self.temp_effects:
            self._apply_effect_mod(mods, eff)

        # Passive trait: always / on_hp_below / on_hp_above
        if self.trait is not None:
            trig = self.trait.get("trigger", {})
            ttype = trig.get("type")
            tparams = trig.get("params", {})
            hp_pct = (self.hp * 100) // max(1, self.max_hp)
            active = (
                ttype == "always"
                or (ttype == "on_hp_below" and hp_pct <= int(tparams.get("percent", 0)))
                or (ttype == "on_hp_above" and hp_pct >= int(tparams.get("percent", 100)))
            )
            if active:
                for eff in self.trait.get("effects", []):
                    self._apply_effect_mod(mods, eff)

        # Optional combat_balance speed-to-crit scaling (mirrors Cast.cs: level-scaled core Speed, exact permille)
        cb = self.combat_balance
        spd_crit = int(cb.get("speed_crit_permille_per_100", 0))
        if spd_crit > 0 and self.speed > NEUTRAL_STAT:
            bonus_permille = (self.speed - NEUTRAL_STAT) * spd_crit // 100
            mods["crit_rate_permille_delta"] += bonus_permille

        # Active ailment modifiers (mirroring Ailments.cs CollectModifiers + optional combat_balance)
        burn_atk_pen = int(cb.get("burn_attack_penalty", 10))
        frost_cd_pen = int(cb.get("frostbite_cd_penalty_percent", 20))
        turb_res_pen = int(cb.get("turbulent_all_resist_penalty", 0))
        if self.ailments.is_active("burn", now_ms):
            mods["attack_delta"] -= burn_atk_pen
        if self.ailments.is_active("soaked", now_ms):
            mods["move_speed_percent"] -= 15
        if self.ailments.is_active("weighted", now_ms):
            mods["move_speed_percent"] -= 20
        if self.ailments.is_active("frostbite", now_ms) and not self.ailments.is_frozen_at(now_ms):
            mods["move_speed_percent"] -= 20
            mods["cd_percent"] += frost_cd_pen
        if self.ailments.is_active("dazzle", now_ms):
            mods["accuracy_delta"] -= 25
        if self.ailments.is_active("eclipse", now_ms):
            mods["all_resist"] -= 15
        if turb_res_pen > 0 and self.ailments.is_active("turbulent", now_ms):
            mods["all_resist"] -= turb_res_pen

        # BOSS enrage stages (combat.md#BOSS-階段)
        if self.enrage_stages:
            stage = self.current_enrage_stage()
            if stage > 0:
                entry = self.enrage_stages[stage - 1]
                mods["move_speed_percent"] += int(entry.get("move_speed_percent", 0))
                mods["cd_percent"] -= int(entry.get("cd_reduction_percent", 0))

        return mods

    @staticmethod
    def _apply_effect_mod(mods: dict[str, Any], eff: dict[str, Any]) -> None:
        etype = eff.get("type")
        params = eff.get("params", {})
        if etype == "mastery_mod":
            elem = params.get("element")
            delta = int(params.get("delta", 0))
            if elem == "any":
                for e in ELEMENTS:
                    mods["mastery"][e] += delta
            elif elem in ELEMENTS:
                mods["mastery"][elem] += delta
        elif etype == "resist_mod":
            elem = params.get("element")
            delta = int(params.get("delta", 0))
            if elem == "any":
                mods["all_resist"] += delta
            elif elem in ELEMENTS:
                mods["resist"][elem] += delta
        elif etype == "cd_mod_percent":
            mods["cd_percent"] += int(params.get("delta", 0))
        elif etype == "evasion_mod_percent":
            mods["evasion_percent"] += int(params.get("delta", 0))
        elif etype == "move_speed_mod_percent":
            mods["move_speed_percent"] += int(params.get("delta", 0))
        elif etype == "accuracy_mod":
            mods["accuracy_delta"] += int(params.get("delta", 0))
        elif etype == "crit_rate_mod":
            mods["crit_rate_delta"] += int(params.get("delta", 0))
        elif etype == "crit_damage_mod":
            mods["crit_damage_delta"] += int(params.get("delta", 0))
        elif etype == "ailment_resist_mod":
            mods["ailment_resist_delta"] += int(params.get("delta", 0))

    def effective_resist(self, element: str, mods: dict[str, Any]) -> int:
        base = self.spec.resist[element] + self.gear.all_resist_bonus
        return max(-RESIST_CLAMP, min(RESIST_CLAMP, base + mods["all_resist"] + mods["resist"][element]))

    def effective_mastery(self, element: str, mods: dict[str, Any]) -> int:
        gear_bonus = self.gear.primary_mastery_bonus if element == self.spec.primary_element else 0
        return max(0, min(MAX_MASTERY_PERCENT, self.spec.mastery[element] + gear_bonus + mods["mastery"][element]))


class BattleEngine:
    """Deterministic real-time-ticking 1v1 auto-battle engine."""

    def __init__(
        self,
        balance_path: Path | None = None,
        catalog: CatalogData | None = None,
    ):
        self.balance_path = Path(balance_path) if balance_path is not None else REPO / "Data/balance.json"
        self.balance = json.loads(self.balance_path.read_text(encoding="utf-8"))
        self.derived = DerivedStats(self.balance_path)
        self.progression = LevelProgression(self.balance_path)
        self.catalog = catalog if catalog is not None else load_catalog()
        self.hp_per_point = int(self.balance["hp"]["per_point"])
        self.shared_base_stat = int(self.balance.get("shared_base_stat", NEUTRAL_STAT))
        self.graze_damage_permille = int(self.balance.get("hit", {}).get("graze_damage_permille", 0))
        self.crit_base_rate = int(self.balance["crit"]["base_rate_permille"])
        self.crit_base_dmg = int(self.balance["crit"]["base_damage_percent"])
        self.hit_floor = int(self.balance["hit"]["floor_permille"])
        self.cd_floor_ms = int(self.balance["cd"]["floor_ms"])
        equip_cfg = self.balance.get("equipment", {})
        self.range_synergy_percent = int(equip_cfg.get("range_synergy_damage_percent", 10))
        self.polarity_synergy_percent = int(equip_cfg.get("polarity_synergy_damage_percent", 8))
        boss_cfg = self.balance.get("boss", {})
        self.boss_windup_permille = int(boss_cfg.get("windup_permille", 1500))
        self.boss_enrage_stages: tuple[dict[str, int], ...] = tuple(
            {
                "hp_below_percent": int(e["hp_below_percent"]),
                "move_speed_percent": int(e["move_speed_percent"]),
                "cd_reduction_percent": int(e["cd_reduction_percent"]),
            }
            for e in boss_cfg.get("enrage", ())
        )
        self.combat_balance: dict[str, Any] = dict(self.balance.get("combat_balance", {}))
        self.hp_base_flat: int = int(self.combat_balance.get("hp_base_flat", 0))
        self.elite_hp_multiplier: int = max(1, int(self.combat_balance.get("elite_hp_multiplier", 1)))
        self.boss_hp_multiplier: int = max(1, int(self.combat_balance.get("boss_hp_multiplier", 3)))
        self.element_damage_permille: dict[str, int] = {
            e: int(self.combat_balance.get("element_damage_permille", {}).get(e, PERMILLE))
            for e in ELEMENTS
        }
        raw_ttk = self.combat_balance.get("ttk_targets_s", {})
        self.ttk_targets_s: dict[str, int] = {
            k: int(raw_ttk.get(k, v)) for k, v in DEFAULT_TTK_TARGETS_S.items()
        }
        self._loadout_cache: dict[str, list[MoveSpec]] = {}

    def get_loadout(self, spec: CreatureSpec) -> list[MoveSpec]:
        if spec.id not in self._loadout_cache:
            self._loadout_cache[spec.id] = build_loadout(spec, self.catalog.moves)
        return self._loadout_cache[spec.id]

    def spawn_combatant(
        self,
        spec: CreatureSpec,
        level: int,
        *,
        gear: GearProfile | None = None,
        is_boss: bool = False,
        hp_multiplier: int = 1,
        windup_permille: int = PERMILLE,
        enrage_stages: tuple[dict[str, int], ...] = (),
    ) -> Combatant:
        resolved_gear = resolve_gear_for_spec(gear if gear is not None else GEAR_NONE, spec)
        level_ppm = self.progression.level_scale_ppm(level)
        hp_pts = self.progression.scaled_hp(spec.stats["hp"], level) + resolved_gear.hp_bonus
        hp_flat_bonus = (self.hp_base_flat * level_ppm + PPM_ONE // 2) // PPM_ONE if self.hp_base_flat > 0 else 0
        max_hp = max(1, (hp_pts * self.hp_per_point + hp_flat_bonus) * max(1, hp_multiplier))
        return Combatant(
            spec=spec,
            level=level,
            max_hp=max_hp,
            hp=max_hp,
            speed=self.progression.scaled_stat(spec.stats["speed"] + resolved_gear.speed_bonus, level),
            # Mirror CreatureStats.AtLevel (D0-S1 / GD-01): atk/def stay unscaled by level.
            yin_atk=spec.stats["yin_atk"] + resolved_gear.yin_atk_bonus,
            yang_atk=spec.stats["yang_atk"] + resolved_gear.yang_atk_bonus,
            yin_def=spec.stats["yin_def"] + resolved_gear.yin_def_bonus,
            yang_def=spec.stats["yang_def"] + resolved_gear.yang_def_bonus,
            level_ppm=level_ppm,
            loadout=self.get_loadout(spec),
            trait=self.catalog.traits.get(spec.trait_id),
            combat_balance=self.combat_balance,
            gear=resolved_gear,
            is_boss=is_boss,
            windup_permille=windup_permille,
            enrage_stages=enrage_stages,
            ailments=AilmentState(is_boss=is_boss, combat_balance=self.combat_balance),
        )

    def _effective_move_power(self, move: MoveSpec, gear: GearProfile | None = None) -> int:
        if move.power <= 0:
            return 0
        power = move.power
        if gear is not None:
            if gear.weapon_power_permille != PERMILLE:
                power = max(1, min(MAX_POWER, (power * gear.weapon_power_permille + PERMILLE // 2) // PERMILLE))
            synergy_pct = 0
            move_range = "melee" if move.range_class == "melee" else "ranged"
            if gear.weapon_range is not None and gear.weapon_range == move_range:
                synergy_pct += self.range_synergy_percent
            if gear.weapon_polarity is not None and move.polarity is not None and gear.weapon_polarity == move.polarity:
                synergy_pct += self.polarity_synergy_percent
            if synergy_pct > 0:
                power = max(1, min(MAX_POWER, (power * (100 + synergy_pct) + 50) // 100))
        mult = self.element_damage_permille.get(move.element, PERMILLE)
        if mult == PERMILLE:
            return power
        return max(1, min(MAX_POWER, (power * mult + PERMILLE // 2) // PERMILLE))

    def _effective_windup_ms(self, move: MoveSpec, windup_permille: int) -> int:
        if move.windup_ms <= 0 or windup_permille == PERMILLE:
            return move.windup_ms
        return _ceil_div(move.windup_ms * windup_permille, PERMILLE)

    def _effective_cd_ms(self, base_cd_ms: int, speed: int, cd_mod_percent: int, weapon_speed_permille: int = PERMILLE) -> int:
        d = self.derived.derive(0, 100, speed, speed, cooldown_ms=base_cd_ms)
        eff = d["effective_cd_ms"]
        if weapon_speed_permille != PERMILLE and weapon_speed_permille > 0:
            eff = _ceil_div(eff * PERMILLE, weapon_speed_permille)
        if cd_mod_percent != 0:
            mult = max(10, min(300, 100 + cd_mod_percent))
            eff = _ceil_div(eff * mult, 100)
        return max(self.cd_floor_ms, eff)

    def _hit_chance_permille(self, move_acc: int, atk_acc_delta: int, def_speed: int, def_eva_pct: int) -> int:
        # Mirror Cast.cs (D0-S1): base evasion derives from shared_base_stat, not defender speed.
        d = self.derived.derive(0, 100, self.shared_base_stat, self.shared_base_stat, accuracy_percent=100)
        evasion_p = d["evasion_permille"]
        if def_eva_pct != 0:
            evasion_p = max(0, min(900, evasion_p * max(10, min(300, 100 + def_eva_pct)) // 100))
        eff_acc = max(0, min(100, move_acc + atk_acc_delta))
        return max(self.hit_floor, min(PERMILLE, eff_acc * (PERMILLE - evasion_p) // 100))

    def _choose_move(self, actor: Combatant, target: Combatant, now_ms: int, rng: random.Random) -> int | None:
        ready = [i for i, ready_t in enumerate(actor.cd_ready_ms) if now_ms >= ready_t]
        if not ready:
            return None
        actor_mods = actor.active_modifiers(now_ms)
        target_mods = target.active_modifiers(now_ms)
        best_idx = ready[0]
        best_score = -1.0
        for idx in ready:
            m = actor.loadout[idx]
            score = 0.0
            if m.power > 0:
                atk = max(0, (actor.yang_atk if m.polarity == "yang" else actor.yin_atk) + actor_mods["attack_delta"])
                defn = target.yang_def if m.polarity == "yang" else target.yin_def
                mast = actor.effective_mastery(m.element, actor_mods)
                res = target.effective_resist(m.element, target_mods)
                eff_power = self._effective_move_power(m, actor.gear)
                expected_dmg = damage_compute(eff_power, mast, res, atk, defn, actor.level - target.level, actor.level_ppm)
                score += expected_dmg * (m.accuracy / 100.0)
            if isinstance(m.effect, dict):
                etype = m.effect.get("type")
                if etype == "apply_ailment":
                    ail = m.effect["params"]["ailment"]
                    if not target.ailments.is_active(ail, now_ms):
                        buildup = int(m.effect["params"].get("buildup", 45))
                        score += buildup * (m.effect_chance / 100.0) * 1.4
                elif etype == "heal_percent_max_hp":
                    missing_ratio = 1.0 - (actor.hp / max(1, actor.max_hp))
                    if missing_ratio > 0.25:
                        score += actor.max_hp * (int(m.effect["params"].get("percent", 15)) / 100.0) * missing_ratio * 2.0
                else:
                    score += 35.0
            # Tiny jitter for tie-breaking
            score += rng.random() * 0.01
            if score > best_score:
                best_score = score
                best_idx = idx
        return best_idx

    @staticmethod
    def _check_hp_cross_below_trait(unit: Combatant, prev_hp: int, now_ms: int) -> None:
        """Fire one-shot `on_hp_cross_below` passive trait if unit's HP crossed below threshold."""
        if unit.trait is None or unit.trait_cross_below_fired or unit.hp <= 0 or unit.hp >= prev_hp:
            return
        trig = unit.trait.get("trigger", {})
        if trig.get("type") != "on_hp_cross_below":
            return
        tparams = trig.get("params", {})
        threshold_pct = int(tparams.get("percent", 0))
        prev_pct = (prev_hp * 100) // max(1, unit.max_hp)
        cur_pct = (unit.hp * 100) // max(1, unit.max_hp)
        if prev_pct > threshold_pct and cur_pct <= threshold_pct:
            unit.trait_cross_below_fired = True
            dur = int(tparams.get("duration_ms", 5000))
            for eff in unit.trait.get("effects", []):
                if eff.get("type") == "heal_percent_max_hp":
                    pct = int(eff.get("params", {}).get("percent", 0))
                    heal = max(1, unit.max_hp * pct // 100)
                    if unit.ailments.is_active("toxin", now_ms):
                        heal //= 2
                    unit.hp = min(unit.max_hp, unit.hp + heal)
                else:
                    unit.temp_effects.append((now_ms + dur, eff))

    def _resolve_cast(
        self,
        actor: Combatant,
        target: Combatant,
        move: MoveSpec,
        now_ms: int,
        rng: random.Random,
        stats: dict[str, Any],
        side: int,
    ) -> None:
        actor_mods = actor.active_modifiers(now_ms)
        target_mods = target.active_modifiers(now_ms)
        prev_target_hp = target.hp

        # Self HP cost
        if move.self_cost_hp_percent > 0:
            prev_actor_hp = actor.hp
            cost = max(1, actor.max_hp * move.self_cost_hp_percent // 100)
            actor.hp = max(1, actor.hp - cost)
            self._check_hp_cross_below_trait(actor, prev_actor_hp, now_ms)

        # Self effects (buffs / heals)
        for seff in move.self_effects:
            if seff.get("type") == "heal_percent_max_hp":
                pct = int(seff.get("params", {}).get("percent", 0))
                heal = max(1, actor.max_hp * pct // 100)
                if actor.ailments.is_active("toxin", now_ms):
                    heal //= 2
                actor.hp = min(actor.max_hp, actor.hp + heal)
            else:
                actor.temp_effects.append((now_ms + move.self_effect_duration_ms, seff))

        # Pure self-heal effect moves
        if isinstance(move.effect, dict) and move.effect.get("type") == "heal_percent_max_hp" and move.power == 0:
            pct = int(move.effect.get("params", {}).get("percent", 0))
            heal = max(1, actor.max_hp * pct // 100)
            if actor.ailments.is_active("toxin", now_ms):
                heal //= 2
            actor.hp = min(actor.max_hp, actor.hp + heal)
            return

        # Hit check (GD-02: failed evasion roll becomes non-crit Graze when graze_damage_permille > 0)
        hit_p = self._hit_chance_permille(
            move.accuracy,
            actor_mods["accuracy_delta"],
            target.speed,
            target_mods["evasion_percent"],
        )
        if rng.randrange(PERMILLE) >= hit_p:
            if self.graze_damage_permille > 0 and move.power > 0:
                g_atk = max(0, (actor.yang_atk if move.polarity == "yang" else actor.yin_atk) + actor_mods["attack_delta"])
                g_def = target.yang_def if move.polarity == "yang" else target.yin_def
                g_mast = actor.effective_mastery(move.element, actor_mods)
                g_res = target.effective_resist(move.element, target_mods)
                g_power = self._effective_move_power(move, actor.gear)
                full_dmg = damage_compute(g_power, g_mast, g_res, g_atk, g_def, 0, actor.level_ppm)
                graze_dmg = max(1, (full_dmg * self.graze_damage_permille + PERMILLE // 2) // PERMILLE)
                target.hp = max(0, target.hp - graze_dmg)
                stats["damage_dealt"][side] += graze_dmg
                stats.setdefault("grazes", [0, 0])[side] += 1
                self._check_hp_cross_below_trait(target, prev_target_hp, now_ms)
            else:
                stats["misses"][side] += 1
            return

        stats["hits"][side] += 1
        atk_stat = max(0, (actor.yang_atk if move.polarity == "yang" else actor.yin_atk) + actor_mods["attack_delta"])
        def_stat = target.yang_def if move.polarity == "yang" else target.yin_def
        mast = actor.effective_mastery(move.element, actor_mods)
        res = target.effective_resist(move.element, target_mods)

        if move.power > 0:
            eff_power = self._effective_move_power(move, actor.gear)
            dmg = damage_compute(eff_power, mast, res, atk_stat, def_stat, actor.level - target.level, actor.level_ppm)
            crit_rate = max(
                0,
                min(
                    PERMILLE,
                    self.crit_base_rate
                    + actor_mods["crit_rate_delta"] * 10
                    + actor_mods.get("crit_rate_permille_delta", 0),
                ),
            )
            if rng.randrange(PERMILLE) < crit_rate:
                crit_mult = max(100, min(1000, self.crit_base_dmg + actor_mods["crit_damage_delta"]))
                dmg = apply_crit(dmg, crit_mult)
                stats["crits"][side] += 1
            target.hp = max(0, target.hp - dmg)
            stats["damage_dealt"][side] += dmg

            # Hit-triggered elemental reactions
            reaction, bonus_dmg = target.ailments.on_elemental_hit(
                move.element, res, target.max_hp, mast, atk_stat, actor.level_ppm, now_ms
            )
            if reaction is not None:
                stats["reactions"][reaction] += 1
                if bonus_dmg > 0:
                    target.hp = max(0, target.hp - bonus_dmg)
                    stats["damage_dealt"][side] += bonus_dmg
                    stats["reaction_damage"][reaction] += bonus_dmg

        # Move secondary effect (ailment or debuff)
        if isinstance(move.effect, dict) and target.hp > 0:
            if move.effect_chance >= 100 or rng.randrange(100) < move.effect_chance:
                etype = move.effect.get("type")
                if etype == "apply_ailment":
                    ail = move.effect["params"]["ailment"]
                    buildup = int(move.effect["params"].get("buildup", 45))
                    ail_elem = ELEMENT_BY_AILMENT[ail]
                    ail_res = target.effective_resist(ail_elem, target_mods)
                    res_obj = target.ailments.apply_buildup(
                        ail,
                        buildup,
                        ail_res,
                        target_mods["ailment_resist_delta"],
                        mast,
                        atk_stat,
                        actor.level_ppm,
                        target.max_hp,
                        now_ms,
                    )
                    if res_obj["triggered"]:
                        stats["ailments_triggered"][side][ail] += 1
                    if res_obj["reaction"] is not None:
                        rx = res_obj["reaction"]
                        stats["reactions"][rx] += 1
                        if res_obj["bonus_damage"] > 0:
                            target.hp = max(0, target.hp - res_obj["bonus_damage"])
                            stats["damage_dealt"][side] += res_obj["bonus_damage"]
                            stats["reaction_damage"][rx] += res_obj["bonus_damage"]
                elif etype != "heal_percent_max_hp":
                    target.temp_effects.append((now_ms + move.effect_duration_ms, move.effect))

        # Trigger on_move_used trait
        if actor.trait is not None:
            trig = actor.trait.get("trigger", {})
            if trig.get("type") == "on_move_used":
                telem = trig.get("params", {}).get("element")
                if telem in ("any", move.element):
                    dur = int(trig.get("params", {}).get("duration_ms", 4000))
                    for eff in actor.trait.get("effects", []):
                        actor.temp_effects.append((now_ms + dur, eff))

        # Trigger target on_hp_cross_below trait (if HP dropped during cast)
        self._check_hp_cross_below_trait(target, prev_target_hp, now_ms)

        # Trigger target on_hit_taken trait
        if target.trait is not None and target.hp > 0:
            trig = target.trait.get("trigger", {})
            if trig.get("type") == "on_hit_taken":
                telem = trig.get("params", {}).get("element")
                if telem in ("any", move.element):
                    dur = int(trig.get("params", {}).get("duration_ms", 4000))
                    for eff in target.trait.get("effects", []):
                        if eff.get("type") == "heal_percent_max_hp":
                            pct = int(eff.get("params", {}).get("percent", 0))
                            heal = max(1, target.max_hp * pct // 100)
                            if target.ailments.is_active("toxin", now_ms):
                                heal //= 2
                            target.hp = min(target.max_hp, target.hp + heal)
                        else:
                            target.temp_effects.append((now_ms + dur, eff))

    def simulate_duel(
        self,
        spec_a: CreatureSpec,
        spec_b: CreatureSpec,
        level: int,
        rng: random.Random,
    ) -> dict[str, Any]:
        """Simulate a single deterministic 1v1 duel between spec_a and spec_b."""
        a = self.spawn_combatant(spec_a, level)
        b = self.spawn_combatant(spec_b, level)
        combatants = (a, b)

        stats: dict[str, Any] = {
            "damage_dealt": [0, 0],
            "dot_damage": [Counter(), Counter()],
            "hits": [0, 0],
            "misses": [0, 0],
            "grazes": [0, 0],
            "crits": [0, 0],
            "ailments_triggered": [Counter(), Counter()],
            "reactions": Counter(),
            "reaction_damage": Counter(),
        }

        now_ms = 0
        while now_ms < MAX_BATTLE_MS and a.hp > 0 and b.hp > 0:
            now_ms += TICK_MS

            # 1. Step ailments (DoTs, decay, shock interrupt)
            for idx, (unit, opp) in enumerate(((a, b), (b, a))):
                if unit.hp <= 0:
                    continue
                umods = unit.active_modifiers(now_ms)
                spd_info = self.derived.derive(0, 100, unit.speed, unit.speed)
                eff_move_spd = max(
                    1000,
                    spd_info["move_speed_mm_s"] * max(10, min(300, 100 + umods["move_speed_percent"])) // 100,
                )
                step_res = unit.ailments.step(
                    now_ms,
                    unit.max_hp,
                    unit.effective_resist("wood", umods),
                    unit.effective_resist("fire", umods),
                    unit.effective_resist("thunder", umods),
                    unit.effective_resist("metal", umods),
                    unit.yang_def,
                    unit.yin_def,
                    eff_move_spd,
                )
                attacker_side = 1 - idx
                prev_unit_hp = unit.hp
                for ail_key in ("toxin", "burn", "shock", "sunder"):
                    d = step_res[ail_key]
                    if d > 0:
                        unit.hp = max(0, unit.hp - d)
                        stats["damage_dealt"][attacker_side] += d
                        stats["dot_damage"][attacker_side][ail_key] += d
                if unit.hp < prev_unit_hp:
                    self._check_hp_cross_below_trait(unit, prev_unit_hp, now_ms)
                if step_res["shock_pulse"] and unit.casting_idx is not None and unit.cast_windup_ms >= SHOCK_INTERRUPT_WINDUP_MS:
                    unit.casting_idx = None

            if a.hp <= 0 or b.hp <= 0:
                break

            # 2. Action order: faster unit acts first each tick (ties broken by RNG)
            order = (0, 1) if a.speed > b.speed else ((1, 0) if b.speed > a.speed else ((0, 1) if rng.randrange(2) == 0 else (1, 0)))

            for side in order:
                actor = combatants[side]
                target = combatants[1 - side]
                if actor.hp <= 0 or target.hp <= 0:
                    continue
                if actor.ailments.is_frozen_at(now_ms):
                    actor.casting_idx = None
                    continue

                if actor.casting_idx is not None:
                    if now_ms >= actor.cast_finish_ms:
                        m = actor.loadout[actor.casting_idx]
                        actor.casting_idx = None
                        self._resolve_cast(actor, target, m, now_ms, rng, stats, side)
                        if target.hp <= 0:
                            break
                else:
                    chosen = self._choose_move(actor, target, now_ms, rng)
                    if chosen is not None:
                        m = actor.loadout[chosen]
                        amods = actor.active_modifiers(now_ms)
                        cd_ms = self._effective_cd_ms(
                            m.cooldown_ms, actor.speed, amods["cd_percent"], actor.gear.weapon_speed_permille
                        )
                        windup_ms = self._effective_windup_ms(m, actor.windup_permille)
                        actor.cd_ready_ms[chosen] = now_ms + windup_ms + cd_ms
                        if windup_ms <= TICK_MS:
                            self._resolve_cast(actor, target, m, now_ms, rng, stats, side)
                            if target.hp <= 0:
                                break
                        else:
                            actor.casting_idx = chosen
                            actor.cast_windup_ms = windup_ms
                            actor.cast_finish_ms = now_ms + windup_ms

        if a.hp > 0 and b.hp <= 0:
            winner = "A"
        elif b.hp > 0 and a.hp <= 0:
            winner = "B"
        else:
            ratio_a = a.hp / max(1, a.max_hp)
            ratio_b = b.hp / max(1, b.max_hp)
            if abs(ratio_a - ratio_b) < 1e-9:
                winner = "draw"
            else:
                winner = "A" if ratio_a > ratio_b else "B"

        return {
            "winner": winner,
            "duration_ms": now_ms,
            "hp_remaining_ratio": [round(a.hp / max(1, a.max_hp), 4), round(b.hp / max(1, b.max_hp), 4)],
            "damage_dealt": stats["damage_dealt"],
            "dot_damage": [dict(stats["dot_damage"][0]), dict(stats["dot_damage"][1])],
            "hits": stats["hits"],
            "misses": stats["misses"],
            "grazes": stats["grazes"],
            "crits": stats["crits"],
            "ailments_triggered": [dict(stats["ailments_triggered"][0]), dict(stats["ailments_triggered"][1])],
            "reactions": dict(stats["reactions"]),
            "reaction_damage": dict(stats["reaction_damage"]),
        }

    def simulate_team_battle(
        self,
        team_a: list[Combatant],
        team_b: list[Combatant],
        rng: random.Random,
        *,
        team_a_waves: list[list[Combatant]] | None = None,
        team_b_waves: list[list[Combatant]] | None = None,
        max_battle_ms: int = MAX_BATTLE_MS,
        action_cadence_permille: int = PERMILLE,
    ) -> dict[str, Any]:
        """Simulate a deterministic multi-unit battle (2v2, BOSS + follower waves, party reserve relays).

        Pre: team_a and team_b non-empty; max_battle_ms >= TICK_MS; action_cadence_permille >= 1000.
        Post: deterministic outcome, first-KO timing, reaction stats, and BOSS enrage reach.
        Side effects: mutates Combatant instances passed into this call.
        """
        if not team_a or not team_b:
            raise ValueError("team_a and team_b must be non-empty")
        if max_battle_ms < TICK_MS:
            raise ValueError(f"max_battle_ms must be >= {TICK_MS}")
        if action_cadence_permille < PERMILLE:
            raise ValueError("action_cadence_permille must be >= 1000")

        active_a = list(team_a)
        active_b = list(team_b)
        pending_a_waves = [list(w) for w in (team_a_waves or ())]
        pending_b_waves = [list(w) for w in (team_b_waves or ())]
        stats: dict[str, Any] = {
            "damage_dealt": [0, 0],
            "dot_damage": [Counter(), Counter()],
            "hits": [0, 0],
            "misses": [0, 0],
            "grazes": [0, 0],
            "crits": [0, 0],
            "ailments_triggered": [Counter(), Counter()],
            "reactions": Counter(),
            "reaction_damage": Counter(),
        }
        first_ko_ms: int | None = None
        now_ms = 0

        def living(team: list[Combatant]) -> list[Combatant]:
            return [u for u in team if u.hp > 0]

        def pick_target(enemies: list[Combatant]) -> Combatant | None:
            alive = living(enemies)
            if not alive:
                return None
            return min(alive, key=lambda u: (u.hp / max(1, u.max_hp), u.spec.id))

        def maybe_spawn_wave() -> None:
            if not living(active_a) and pending_a_waves:
                active_a.extend(pending_a_waves.pop(0))
            if not living(active_b) and pending_b_waves:
                active_b.extend(pending_b_waves.pop(0))

        while now_ms < max_battle_ms:
            maybe_spawn_wave()
            alive_a = living(active_a)
            alive_b = living(active_b)
            if not alive_a or not alive_b:
                break

            now_ms += TICK_MS

            # 1. Step ailments on all living combatants
            for side, units in ((0, active_a), (1, active_b)):
                opp_side = 1 - side
                for unit in living(units):
                    umods = unit.active_modifiers(now_ms)
                    spd_info = self.derived.derive(0, 100, unit.speed, unit.speed)
                    eff_move_spd = max(
                        1000,
                        spd_info["move_speed_mm_s"] * max(10, min(300, 100 + umods["move_speed_percent"])) // 100,
                    )
                    step_res = unit.ailments.step(
                        now_ms,
                        unit.max_hp,
                        unit.effective_resist("wood", umods),
                        unit.effective_resist("fire", umods),
                        unit.effective_resist("thunder", umods),
                        unit.effective_resist("metal", umods),
                        unit.yang_def,
                        unit.yin_def,
                        eff_move_spd,
                    )
                    prev_hp = unit.hp
                    for ail_key in ("toxin", "burn", "shock", "sunder"):
                        d = step_res[ail_key]
                        if d > 0:
                            unit.hp = max(0, unit.hp - d)
                            stats["damage_dealt"][opp_side] += d
                            stats["dot_damage"][opp_side][ail_key] += d
                    if unit.hp < prev_hp:
                        self._check_hp_cross_below_trait(unit, prev_hp, now_ms)
                    if unit.hp <= 0 and first_ko_ms is None:
                        first_ko_ms = now_ms
                    if step_res["shock_pulse"] and unit.casting_idx is not None and unit.cast_windup_ms >= SHOCK_INTERRUPT_WINDUP_MS:
                        unit.casting_idx = None

            maybe_spawn_wave()
            if not living(active_a) or not living(active_b):
                break

            # 2. Actions ordered by descending speed (RNG tie-break)
            actors: list[tuple[int, Combatant]] = [(0, u) for u in living(active_a)] + [(1, u) for u in living(active_b)]
            actors.sort(key=lambda pair: (pair[1].speed, rng.random()), reverse=True)

            for side, actor in actors:
                if actor.hp <= 0:
                    continue
                if actor.ailments.is_frozen_at(now_ms):
                    actor.casting_idx = None
                    continue
                enemies = active_b if side == 0 else active_a
                target = pick_target(enemies)
                if target is None:
                    maybe_spawn_wave()
                    target = pick_target(enemies)
                    if target is None:
                        break
                if actor.casting_idx is not None:
                    if now_ms >= actor.cast_finish_ms:
                        m = actor.loadout[actor.casting_idx]
                        actor.casting_idx = None
                        self._resolve_cast(actor, target, m, now_ms, rng, stats, side)
                        if target.hp <= 0 and first_ko_ms is None:
                            first_ko_ms = now_ms
                else:
                    chosen = self._choose_move(actor, target, now_ms, rng)
                    if chosen is not None:
                        m = actor.loadout[chosen]
                        amods = actor.active_modifiers(now_ms)
                        cd_ms = self._effective_cd_ms(
                            m.cooldown_ms, actor.speed, amods["cd_percent"], actor.gear.weapon_speed_permille
                        )
                        if action_cadence_permille != PERMILLE:
                            cd_ms = _ceil_div(cd_ms * action_cadence_permille, PERMILLE)
                        windup_ms = self._effective_windup_ms(m, actor.windup_permille)
                        actor.cd_ready_ms[chosen] = now_ms + windup_ms + cd_ms
                        if windup_ms <= TICK_MS:
                            self._resolve_cast(actor, target, m, now_ms, rng, stats, side)
                            if target.hp <= 0 and first_ko_ms is None:
                                first_ko_ms = now_ms
                        else:
                            actor.casting_idx = chosen
                            actor.cast_windup_ms = windup_ms
                            actor.cast_finish_ms = now_ms + windup_ms

        alive_a = living(active_a)
        alive_b = living(active_b)
        a_has_remaining = bool(alive_a) or bool(pending_a_waves)
        b_has_remaining = bool(alive_b) or bool(pending_b_waves)
        if a_has_remaining and not b_has_remaining:
            winner = "A"
        elif b_has_remaining and not a_has_remaining:
            winner = "B"
        else:
            total_a_hp = sum(u.hp for u in active_a) + sum(u.max_hp for w in pending_a_waves for u in w)
            total_a_max = sum(u.max_hp for u in active_a) + sum(u.max_hp for w in pending_a_waves for u in w)
            total_b_hp = sum(u.hp for u in active_b) + sum(u.max_hp for w in pending_b_waves for u in w)
            total_b_max = sum(u.max_hp for u in active_b) + sum(u.max_hp for w in pending_b_waves for u in w)
            ratio_a = total_a_hp / max(1, total_a_max)
            ratio_b = total_b_hp / max(1, total_b_max)
            winner = "draw" if abs(ratio_a - ratio_b) < 1e-9 else ("A" if ratio_a > ratio_b else "B")

        boss_units = [u for u in active_b if u.is_boss]
        boss_max_enrage = max((u.max_enrage_stage_reached for u in boss_units), default=0)

        return {
            "winner": winner,
            "duration_ms": now_ms,
            "first_ko_ms": first_ko_ms if first_ko_ms is not None else now_ms,
            "damage_dealt": stats["damage_dealt"],
            "hits": stats["hits"],
            "misses": stats["misses"],
            "grazes": stats["grazes"],
            "crits": stats["crits"],
            "reactions": dict(stats["reactions"]),
            "reaction_damage": dict(stats["reaction_damage"]),
            "boss_max_enrage_stage": boss_max_enrage,
            "waves_remaining": len(pending_b_waves),
        }


def run_monte_carlo(
    *,
    seed: int = 20261214,
    trials_per_pair: int = 200,
    level: int = 50,
    stage: str = "adult",
    include_mythic: bool = True,
    balance_path: Path | None = None,
    catalog: CatalogData | None = None,
    tuning_patch: dict[str, Any] | Path | str | None = None,
) -> dict[str, Any]:
    """Run a full 10x10 elemental Monte Carlo auto-battle simulation.

    Pre: trials_per_pair >= 1; level in 1..100.
    Post: deterministic JSON-serializable report with win-rate matrix, per-element
          summaries, ailment impact analytics, and actionable balance recommendations.
    Side effects: none (pure in-memory computation given loaded files).
    """
    if trials_per_pair < 1:
        raise ValueError("trials_per_pair must be >= 1")
    if level < 1 or level > 100:
        raise ValueError("level must be in 1..100")

    patch_meta: dict[str, Any] | None = None
    effective_catalog = catalog
    if tuning_patch is not None:
        patch_obj = load_tuning_patch(tuning_patch) if isinstance(tuning_patch, (str, Path)) else tuning_patch
        base_catalog = effective_catalog if effective_catalog is not None else load_catalog()
        effective_catalog = apply_tuning_patch(base_catalog, patch_obj)
        patch_meta = {
            "tuning_patch_schema_version": int(patch_obj.get("schema_version", 1)),
            "tuning_patch_task_id": str(patch_obj.get("task_id", "")),
        }
    engine = BattleEngine(balance_path=balance_path, catalog=effective_catalog)
    pools = engine.catalog.creatures_by_element(stage=stage, include_mythic=include_mythic)
    missing = [e for e in ELEMENTS if not pools[e]]
    if missing:
        raise ValueError(f"no creatures found for elements {missing} at stage={stage}")

    rng = random.Random(seed)
    matrix_wins: dict[str, dict[str, float]] = {e: {o: 0.0 for o in ELEMENTS} for e in ELEMENTS}
    matrix_games: dict[str, dict[str, int]] = {e: {o: 0 for o in ELEMENTS} for e in ELEMENTS}

    elem_stats: dict[str, dict[str, Any]] = {
        e: {
            "games": 0,
            "wins": 0.0,
            "non_mirror_games": 0,
            "non_mirror_wins": 0.0,
            "total_duration_ms": 0,
            "total_damage": 0,
            "total_hits": 0,
            "total_misses": 0,
            "total_grazes": 0,
            "total_crits": 0,
            "ailment_triggers": 0,
        }
        for e in ELEMENTS
    }

    ailment_stats: dict[str, dict[str, Any]] = {
        a: {
            "element": ELEMENT_BY_AILMENT[a],
            "triggers": 0,
            "dot_damage": 0,
            "games_triggered": 0,
            "wins_when_triggered": 0.0,
            "games_not_triggered": 0,
            "wins_when_not_triggered": 0.0,
        }
        for a in AILMENT_BASE_DURATION_MS
    }
    reaction_counts: Counter[str] = Counter()
    reaction_damage: Counter[str] = Counter()

    total_duels = 0
    for i, elem_a in enumerate(ELEMENTS):
        for j in range(i, len(ELEMENTS)):
            elem_b = ELEMENTS[j]
            pool_a = pools[elem_a]
            pool_b = pools[elem_b]
            pair_trials = trials_per_pair if i == j else trials_per_pair * 2

            for t in range(pair_trials):
                spec_a = pool_a[rng.randrange(len(pool_a))]
                spec_b = pool_b[rng.randrange(len(pool_b))]
                # Swap sides on odd trials to eliminate any residual positional bias
                if t % 2 == 1:
                    res = engine.simulate_duel(spec_b, spec_a, level, rng)
                    winner = "A" if res["winner"] == "B" else ("B" if res["winner"] == "A" else "draw")
                    dmg = [res["damage_dealt"][1], res["damage_dealt"][0]]
                    dots = [res["dot_damage"][1], res["dot_damage"][0]]
                    hits = [res["hits"][1], res["hits"][0]]
                    misses = [res["misses"][1], res["misses"][0]]
                    grazes = [res["grazes"][1], res["grazes"][0]]
                    crits = [res["crits"][1], res["crits"][0]]
                    ails = [res["ailments_triggered"][1], res["ailments_triggered"][0]]
                else:
                    res = engine.simulate_duel(spec_a, spec_b, level, rng)
                    winner = res["winner"]
                    dmg = res["damage_dealt"]
                    dots = res["dot_damage"]
                    hits = res["hits"]
                    misses = res["misses"]
                    grazes = res["grazes"]
                    crits = res["crits"]
                    ails = res["ailments_triggered"]

                total_duels += 1
                win_a = 1.0 if winner == "A" else (0.5 if winner == "draw" else 0.0)
                win_b = 1.0 - win_a

                matrix_games[elem_a][elem_b] += 1
                matrix_wins[elem_a][elem_b] += win_a
                matrix_games[elem_b][elem_a] += 1
                matrix_wins[elem_b][elem_a] += win_b

                for side, elem, w_val in ((0, elem_a, win_a), (1, elem_b, win_b)):
                    es = elem_stats[elem]
                    es["games"] += 1
                    es["wins"] += w_val
                    if i != j:
                        es["non_mirror_games"] += 1
                        es["non_mirror_wins"] += w_val
                    es["total_duration_ms"] += res["duration_ms"]
                    es["total_damage"] += dmg[side]
                    es["total_hits"] += hits[side]
                    es["total_misses"] += misses[side]
                    es["total_grazes"] += grazes[side]
                    es["total_crits"] += crits[side]
                    es["ailment_triggers"] += sum(ails[side].values())

                    # Track native ailment impact for this element's attacker
                    native_ail = AILMENT_BY_ELEMENT[elem]
                    trig_cnt = ails[side].get(native_ail, 0)
                    if trig_cnt > 0:
                        ailment_stats[native_ail]["games_triggered"] += 1
                        ailment_stats[native_ail]["wins_when_triggered"] += w_val
                    else:
                        ailment_stats[native_ail]["games_not_triggered"] += 1
                        ailment_stats[native_ail]["wins_when_not_triggered"] += w_val

                    for ail_name, cnt in ails[side].items():
                        ailment_stats[ail_name]["triggers"] += cnt
                    for ail_name, ddmg in dots[side].items():
                        ailment_stats[ail_name]["dot_damage"] += ddmg

                for rx, cnt in res["reactions"].items():
                    reaction_counts[rx] += cnt
                for rx, rdmg in res["reaction_damage"].items():
                    reaction_damage[rx] += rdmg

    # Build 10x10 win rate matrix (%)
    win_rate_matrix: dict[str, dict[str, float]] = {}
    for e_a in ELEMENTS:
        win_rate_matrix[e_a] = {}
        for e_b in ELEMENTS:
            g = matrix_games[e_a][e_b]
            rate = (matrix_wins[e_a][e_b] / g * 100.0) if g > 0 else 50.0
            win_rate_matrix[e_a][e_b] = round(rate, 2)

    # Build per-element summaries and roster stat profiles
    element_summary: dict[str, dict[str, Any]] = {}
    for e in ELEMENTS:
        es = elem_stats[e]
        roster = pools[e]
        avg_hp = statistics.mean(c.stats["hp"] for c in roster)
        avg_spd = statistics.mean(c.stats["speed"] for c in roster)
        avg_max_atk = statistics.mean(max(c.stats["yin_atk"], c.stats["yang_atk"]) for c in roster)
        avg_def = statistics.mean((c.stats["yin_def"] + c.stats["yang_def"]) / 2.0 for c in roster)
        avg_bst = statistics.mean(sum(c.stats.values()) for c in roster)
        avg_resist_sum = statistics.mean(sum(c.resist.values()) for c in roster)
        weakness_count = statistics.mean(sum(1 for r in c.resist.values() if r < NEUTRAL_STAT) for c in roster)

        non_mirror_wr = (es["non_mirror_wins"] / es["non_mirror_games"] * 100.0) if es["non_mirror_games"] else 50.0
        overall_wr = (es["wins"] / es["games"] * 100.0) if es["games"] else 50.0
        total_attempts = es["total_hits"] + es["total_misses"] + es["total_grazes"]

        # Best / worst matchups (excluding mirror)
        matchups = [(o, win_rate_matrix[e][o]) for o in ELEMENTS if o != e]
        matchups.sort(key=lambda x: x[1], reverse=True)

        element_summary[e] = {
            "element_zh": ELEMENT_NAMES_ZH[e],
            "roster_count": len(roster),
            "win_rate_percent": round(non_mirror_wr, 2),
            "overall_win_rate_with_mirror_percent": round(overall_wr, 2),
            "games_non_mirror": es["non_mirror_games"],
            "avg_duration_s": round((es["total_duration_ms"] / max(1, es["games"])) / 1000.0, 2),
            "avg_damage_per_duel": round(es["total_damage"] / max(1, es["games"]), 1),
            "hit_rate_percent": round(es["total_hits"] / max(1, total_attempts) * 100.0, 2),
            "crit_rate_percent": round(es["total_crits"] / max(1, es["total_hits"]) * 100.0, 2),
            "avg_ailment_triggers_per_duel": round(es["ailment_triggers"] / max(1, es["games"]), 3),
            "best_matchup": {"opponent": matchups[0][0], "win_rate_percent": matchups[0][1]},
            "worst_matchup": {"opponent": matchups[-1][0], "win_rate_percent": matchups[-1][1]},
            "roster_profile": {
                "avg_hp": round(avg_hp, 1),
                "avg_speed": round(avg_spd, 1),
                "avg_max_atk": round(avg_max_atk, 1),
                "avg_def": round(avg_def, 1),
                "avg_bst": round(avg_bst, 1),
                "avg_resist_sum": round(avg_resist_sum, 1),
                "avg_weakness_count": round(weakness_count, 2),
            },
        }

    # Global balance metrics
    win_rates = [element_summary[e]["win_rate_percent"] for e in ELEMENTS]
    sorted_elems = sorted(ELEMENTS, key=lambda e: element_summary[e]["win_rate_percent"], reverse=True)
    max_wr = element_summary[sorted_elems[0]]["win_rate_percent"]
    min_wr = element_summary[sorted_elems[-1]]["win_rate_percent"]
    max_gap = round(max_wr - min_wr, 2)
    std_dev = round(statistics.pstdev(win_rates), 2)

    # Ailment impact report
    ailment_report: dict[str, dict[str, Any]] = {}
    for a, data in ailment_stats.items():
        gt = data["games_triggered"]
        gnt = data["games_not_triggered"]
        wr_t = (data["wins_when_triggered"] / gt * 100.0) if gt > 0 else None
        wr_nt = (data["wins_when_not_triggered"] / gnt * 100.0) if gnt > 0 else None
        delta = round(wr_t - wr_nt, 2) if (wr_t is not None and wr_nt is not None) else None
        ailment_report[a] = {
            "element": data["element"],
            "element_zh": ELEMENT_NAMES_ZH[data["element"]],
            "total_triggers": data["triggers"],
            "total_dot_damage": data["dot_damage"],
            "avg_dot_per_trigger": round(data["dot_damage"] / max(1, data["triggers"]), 1),
            "trigger_rate_in_native_duels_percent": round(gt / max(1, gt + gnt) * 100.0, 2),
            "win_rate_when_triggered_percent": round(wr_t, 2) if wr_t is not None else None,
            "win_rate_when_not_triggered_percent": round(wr_nt, 2) if wr_nt is not None else None,
            "win_rate_lift_percent": delta,
        }

    recommendations = _build_recommendations(element_summary, ailment_report, max_gap)

    return {
        "schema_version": 1,
        "task_id": "SM-01",
        "config": {
            "seed": seed,
            "trials_per_pair": trials_per_pair,
            "total_duels": total_duels,
            "level": level,
            "stage": stage,
            "include_mythic": include_mythic,
            "tick_ms": TICK_MS,
            "max_battle_ms": MAX_BATTLE_MS,
            "target_max_win_rate_gap_percent": BALANCE_TARGET_MAX_GAP_PERCENT,
            **(patch_meta or {}),
        },
        "balance_metrics": {
            "top_element": sorted_elems[0],
            "top_win_rate_percent": max_wr,
            "bottom_element": sorted_elems[-1],
            "bottom_win_rate_percent": min_wr,
            "max_win_rate_gap_percent": max_gap,
            "win_rate_std_dev_percent": std_dev,
            "meets_target_under_10_percent": max_gap < BALANCE_TARGET_MAX_GAP_PERCENT,
            "ranking": [
                {"rank": idx + 1, "element": e, "element_zh": ELEMENT_NAMES_ZH[e], "win_rate_percent": element_summary[e]["win_rate_percent"]}
                for idx, e in enumerate(sorted_elems)
            ],
        },
        "win_rate_matrix": win_rate_matrix,
        "element_summary": element_summary,
        "ailment_impact": {
            "by_ailment": ailment_report,
            "cross_element_reactions": {
                rx: {"count": cnt, "total_bonus_damage": reaction_damage.get(rx, 0)}
                for rx, cnt in sorted(reaction_counts.items())
            },
        },
        "imbalance_recommendations": recommendations,
    }


def _build_recommendations(
    element_summary: dict[str, dict[str, Any]],
    ailment_report: dict[str, dict[str, Any]],
    max_gap: float,
) -> list[dict[str, Any]]:
    """Generate concrete, data-driven tuning recommendations for imbalanced elements."""
    global_avg_hp = statistics.mean(element_summary[e]["roster_profile"]["avg_hp"] for e in ELEMENTS)
    global_avg_def = statistics.mean(element_summary[e]["roster_profile"]["avg_def"] for e in ELEMENTS)
    global_avg_atk = statistics.mean(element_summary[e]["roster_profile"]["avg_max_atk"] for e in ELEMENTS)
    global_avg_spd = statistics.mean(element_summary[e]["roster_profile"]["avg_speed"] for e in ELEMENTS)

    recs: list[dict[str, Any]] = []
    for e in sorted(ELEMENTS, key=lambda x: abs(element_summary[x]["win_rate_percent"] - 50.0), reverse=True):
        s = element_summary[e]
        wr = s["win_rate_percent"]
        delta_wr = round(wr - 50.0, 2)
        if abs(delta_wr) < 5.0:
            continue

        prof = s["roster_profile"]
        severity = "high" if abs(delta_wr) >= 12.0 else "medium"
        direction = "nerf" if delta_wr > 0 else "buff"
        causes: list[str] = []
        actions: list[str] = []

        if direction == "nerf":
            if prof["avg_hp"] > global_avg_hp + 10:
                causes.append(f"平均 HP 偏高（{prof['avg_hp']} vs 全體均值 {global_avg_hp:.1f}）")
                hp_cut = max(5, min(20, int(round((prof["avg_hp"] - global_avg_hp) * 0.5))))
                actions.append(f"建議將 {ELEMENT_NAMES_ZH[e]} 屬性成年期平均 HP 預算下調 {hp_cut} 點（約 {hp_cut * 10} MaxHP），或將部分預算移往次要攻防。")
            if prof["avg_def"] > global_avg_def + 8:
                causes.append(f"雙防均值偏高（{prof['avg_def']} vs 全體均值 {global_avg_def:.1f}）")
                actions.append(f"將 {ELEMENT_NAMES_ZH[e]} 屬性平均陽守/陰守各下調 6–10 點，縮短指數減傷優勢。")
            if prof["avg_max_atk"] > global_avg_atk + 5:
                causes.append(f"主攻均值高於基準（{prof['avg_max_atk']} vs 全體均值 {global_avg_atk:.1f}）")
                actions.append(f"微調 {ELEMENT_NAMES_ZH[e]} 屬性主力高星主動技威力 -5 至 -10，或增加冷卻 200–400 ms。")
            ail_name = AILMENT_BY_ELEMENT[e]
            ail_lift = ailment_report[ail_name]["win_rate_lift_percent"]
            if ail_lift is not None and ail_lift > 8.0:
                causes.append(f"對應異常狀態 {ail_name} 觸發後勝率提升達 +{ail_lift}%")
                actions.append(f"下調 {ail_name} 招式 buildup 10–15 點或縮短持續時間 1000 ms。")
            if not causes:
                causes.append(f"整體六維與招式循環效率顯著優於基準（勝率 {wr}%）")
                actions.append(f"整體下調 {ELEMENT_NAMES_ZH[e]} 屬性主力招式威力 5–8% 或增加 1 項抗性弱點（-15）。")
        else:
            if prof["avg_hp"] < global_avg_hp - 10:
                causes.append(f"平均 HP 過低導致容錯不足（{prof['avg_hp']} vs 全體均值 {global_avg_hp:.1f}）")
                hp_add = max(8, min(25, int(round((global_avg_hp - prof["avg_hp"]) * 0.55))))
                actions.append(f"建議將 {ELEMENT_NAMES_ZH[e]} 屬性成年期平均 HP 預算上調 +{hp_add} 點（+{hp_add * 10} MaxHP），從溢出速度或次要攻擊轉移。")
            if prof["avg_def"] < global_avg_def - 8:
                causes.append(f"雙防偏低使指數傷害放大（{prof['avg_def']} vs 全體均值 {global_avg_def:.1f}）")
                actions.append(f"上調 {ELEMENT_NAMES_ZH[e]} 屬性平均雙防 +6 至 +10 點，減緩被高攻屬性秒殺風險。")
            if prof["avg_max_atk"] < global_avg_atk - 8:
                causes.append(f"主攻均值偏低（{prof['avg_max_atk']} vs 全體均值 {global_avg_atk:.1f}）")
                actions.append(f"上調 {ELEMENT_NAMES_ZH[e]} 屬性主攻 +10 至 +15 點，或提高主力招式威力 +8 至 +12。")
            if prof["avg_speed"] < global_avg_spd - 15:
                causes.append(f"速度偏低導致出手頻率與閃避落後（{prof['avg_speed']} vs 全體均值 {global_avg_spd:.1f}）")
                actions.append(f"縮短 {ELEMENT_NAMES_ZH[e]} 屬性主力招式冷卻 300–500 ms，補償低速造成的 DPS 落差。")
            if not causes:
                causes.append(f"對抗多數主流屬性時換血效率偏低（勝率 {wr}%）")
                actions.append(f"上調 {ELEMENT_NAMES_ZH[e]} 屬性核心招式威力 +5–10% 並強化異常狀態累積值 +10。")

        recs.append({
            "element": e,
            "element_zh": ELEMENT_NAMES_ZH[e],
            "current_win_rate_percent": wr,
            "deviation_from_50_percent": delta_wr,
            "severity": severity,
            "direction": direction,
            "root_causes": causes,
            "suggested_actions": actions,
        })

    if not recs and max_gap < BALANCE_TARGET_MAX_GAP_PERCENT:
        recs.append({
            "element": "all",
            "element_zh": "全屬性",
            "current_win_rate_percent": 50.0,
            "deviation_from_50_percent": 0.0,
            "severity": "info",
            "direction": "keep",
            "root_causes": [f"所有屬性跨屬性勝率差為 {max_gap}%，低於 10% 門檻。"],
            "suggested_actions": ["維持現行六維預算與異常狀態係數，持續於新宙獸入庫時回歸測試。"],
        })
    return recs


def render_markdown_report(report: dict[str, Any]) -> str:
    """Render a concise, human-readable Markdown summary from a simulation report."""
    cfg = report["config"]
    bm = report["balance_metrics"]
    es = report["element_summary"]
    mat = report["win_rate_matrix"]
    ail = report["ailment_impact"]

    status_badge = "PASS（< 10%）" if bm["meets_target_under_10_percent"] else "NEEDS TUNING（>= 10%）"
    lines: list[str] = [
        "# P5-07 十屬性自動對戰 Monte Carlo 數值平衡報告（SM-01）",
        "",
        "## 1. 模擬設定與總覽",
        f"- **固定隨機種子（Seed）**：`{cfg['seed']}`（100% 可重現）",
        f"- **模擬規模**：每組屬性對戰基準 `{cfg['trials_per_pair']}` 場（跨屬性對稱正反交換共 `{cfg['trials_per_pair'] * 2}` 場），總計 **`{cfg['total_duels']:,}`** 場 1v1 自動對戰",
        f"- **參戰基準**：階段 `{cfg['stage']}` / 等級 `LV{cfg['level']}` / 含神獸：`{cfg['include_mythic']}` / 步長 `{cfg['tick_ms']} ms`",
        f"- **最高勝率屬性**：**{ELEMENT_NAMES_ZH[bm['top_element']]}（`{bm['top_element']}`）** — `{bm['top_win_rate_percent']:.2f}%`",
        f"- **最低勝率屬性**：**{ELEMENT_NAMES_ZH[bm['bottom_element']]}（`{bm['bottom_element']}`）** — `{bm['bottom_win_rate_percent']:.2f}%`",
        f"- **最大勝率差**：**`{bm['max_win_rate_gap_percent']:.2f}%`**（標準差 `{bm['win_rate_std_dev_percent']:.2f}%`）｜目標 `< 10.0%`：**{status_badge}**",
        "",
        "## 2. 各屬性總勝率與六維體質排名（排除鏡像對戰）",
        "",
        "| 排名 | 屬性 | 樣本數 | 跨屬性勝率 | 平均戰時(s) | 場均傷害 | 命中率 | 暴擊率 | 平均HP | 平均速度 | 平均主攻 | 平均雙防 | 最佳對局 | 最差對局 |",
        "|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|",
    ]
    for row in bm["ranking"]:
        e = row["element"]
        s = es[e]
        p = s["roster_profile"]
        best = s["best_matchup"]
        worst = s["worst_matchup"]
        lines.append(
            f"| {row['rank']} | {s['element_zh']} (`{e}`) | {s['roster_count']} | **{s['win_rate_percent']:.2f}%** "
            f"| {s['avg_duration_s']:.2f} | {s['avg_damage_per_duel']:.1f} | {s['hit_rate_percent']:.1f}% | {s['crit_rate_percent']:.1f}% "
            f"| {p['avg_hp']:.1f} | {p['avg_speed']:.1f} | {p['avg_max_atk']:.1f} | {p['avg_def']:.1f} "
            f"| vs {ELEMENT_NAMES_ZH[best['opponent']]} ({best['win_rate_percent']:.1f}%) "
            f"| vs {ELEMENT_NAMES_ZH[worst['opponent']]} ({worst['win_rate_percent']:.1f}%) |"
        )

    lines.extend([
        "",
        "## 3. 10×10 屬性勝率矩陣（列屬性對欄屬性勝率 %）",
        "",
        "| 攻\\守 | " + " | ".join(f"{ELEMENT_NAMES_ZH[e]}" for e in ELEMENTS) + " |",
        "|---|" + "|".join("---:" for _ in ELEMENTS) + "|",
    ])
    for e_a in ELEMENTS:
        vals = " | ".join(f"{mat[e_a][e_b]:.1f}%" for e_b in ELEMENTS)
        lines.append(f"| **{ELEMENT_NAMES_ZH[e_a]}** (`{e_a}`) | {vals} |")

    lines.extend([
        "",
        "## 4. 異常狀態影響統計",
        "",
        "| 異常狀態 | 屬性 | 總觸發次數 | 本屬場次觸發率 | 總 DoT 傷害 | 觸發時勝率 | 未觸發勝率 | 勝率提升 |",
        "|---|---|---:|---:|---:|---:|---:|---:|",
    ])
    for a_name, ad in ail["by_ailment"].items():
        wr_t = f"{ad['win_rate_when_triggered_percent']:.2f}%" if ad["win_rate_when_triggered_percent"] is not None else "N/A"
        wr_nt = f"{ad['win_rate_when_not_triggered_percent']:.2f}%" if ad["win_rate_when_not_triggered_percent"] is not None else "N/A"
        lift = f"{ad['win_rate_lift_percent']:+.2f}%" if ad["win_rate_lift_percent"] is not None else "N/A"
        lines.append(
            f"| `{a_name}` | {ad['element_zh']} | {ad['total_triggers']:,} | {ad['trigger_rate_in_native_duels_percent']:.1f}% "
            f"| {ad['total_dot_damage']:,} | {wr_t} | {wr_nt} | {lift} |"
        )

    if ail["cross_element_reactions"]:
        lines.extend(["", "### 跨元素異常反應統計", ""])
        for rx, rdata in ail["cross_element_reactions"].items():
            lines.append(f"- **`{rx}`**：觸發 `{rdata['count']:,}` 次，累計額外反應傷害 `{rdata['total_bonus_damage']:,}`")

    lines.extend(["", "## 5. 失衡診斷與調參建議（目標：全屬性勝率差 < 10%）", ""])
    for rec in report["imbalance_recommendations"]:
        tag = "削弱建議" if rec["direction"] == "nerf" else ("強化建議" if rec["direction"] == "buff" else "維持建議")
        lines.append(
            f"### {rec['element_zh']}（`{rec['element']}`）— 勝率 `{rec['current_win_rate_percent']:.2f}%`（{rec['deviation_from_50_percent']:+.2f}%）｜[{rec['severity'].upper()} / {tag}]"
        )
        lines.append("- **根因分析**：" + "；".join(rec["root_causes"]))
        for act in rec["suggested_actions"]:
            lines.append(f"- **建議調參**：{act}")
        lines.append("")

    return "\n".join(lines).rstrip() + "\n"


def _ttk_summary(durations_ms: list[int], target_min_s: int | None = None, target_max_s: int | None = None) -> dict[str, Any]:
    """Summarize TTK distribution in seconds with optional target-band evaluation."""
    if not durations_ms:
        return {"samples": 0, "mean_s": 0.0, "p10_s": 0.0, "median_s": 0.0, "p90_s": 0.0, "in_target_band": None}
    ordered = sorted(d / 1000.0 for d in durations_ms)
    n = len(ordered)

    def pct(p: float) -> float:
        idx = min(n - 1, max(0, int(round(p * (n - 1)))))
        return round(ordered[idx], 2)

    mean_s = round(statistics.mean(ordered), 2)
    median_s = pct(0.5)
    in_band = None
    if target_min_s is not None and target_max_s is not None:
        in_band = target_min_s <= median_s <= target_max_s
    return {
        "samples": n,
        "mean_s": mean_s,
        "p10_s": pct(0.1),
        "median_s": median_s,
        "p90_s": pct(0.9),
        "target_min_s": target_min_s,
        "target_max_s": target_max_s,
        "in_target_band": in_band,
    }


def run_three_slice_benchmark(
    *,
    seed: int = 20261214,
    trials_per_slice: int = 12,
    balance_path: Path | None = None,
    catalog: CatalogData | None = None,
    tuning_patch: dict[str, Any] | Path | str | None = None,
    include_mythic: bool = True,
) -> dict[str, Any]:
    """Run GD-07 three-slice balance & TTK benchmark.

    Slices:
      1. `lv15_1v1`: juvenile LV15 1v1, no gear -> parity + wild TTK (target 8–15 s).
      2. `lv50_2v2_gear`: adult LV50 2v2 with 2-star gear -> 2v2 parity, reactions, first-KO/clear TTK.
      3. `lv75_boss`: adult LV75 2-unit player team (3-star gear) vs LV75 BOSS (3x HP, windup x1.5,
         enrage stages, 2 follower waves) -> clear rate, enrage reach, BOSS TTK (target 90–180 s).
      Plus `lv50_elite_ref`: LV50 player (2-star gear) vs LV53 Elite (2x HP) reference against elite TTK (25–40 s).
    """
    if trials_per_slice < 1:
        raise ValueError("trials_per_slice must be >= 1")

    patch_meta: dict[str, Any] | None = None
    effective_catalog = catalog
    if tuning_patch is not None:
        patch_obj = load_tuning_patch(tuning_patch) if isinstance(tuning_patch, (str, Path)) else tuning_patch
        base_catalog = effective_catalog if effective_catalog is not None else load_catalog()
        effective_catalog = apply_tuning_patch(base_catalog, patch_obj)
        patch_meta = {
            "tuning_patch_schema_version": int(patch_obj.get("schema_version", 1)),
            "tuning_patch_task_id": str(patch_obj.get("task_id", "")),
        }

    engine = BattleEngine(balance_path=balance_path, catalog=effective_catalog)
    targets = engine.ttk_targets_s
    rng = random.Random(seed)

    # Slice 1: LV15 1v1 (juvenile, no gear)
    s1_report = run_monte_carlo(
        seed=seed,
        trials_per_pair=max(2, trials_per_slice),
        level=15,
        stage="juvenile",
        include_mythic=include_mythic,
        balance_path=balance_path,
        catalog=effective_catalog,
    )
    juv_pools = engine.catalog.creatures_by_element(stage="juvenile", include_mythic=include_mythic)
    s1_durations_ms: list[int] = []
    s1_rng = random.Random(seed + 101)
    for e_a in ELEMENTS:
        for e_b in ELEMENTS:
            if e_a == e_b:
                continue
            spec_a = juv_pools[e_a][s1_rng.randrange(len(juv_pools[e_a]))]
            spec_b = juv_pools[e_b][s1_rng.randrange(len(juv_pools[e_b]))]
            duel = engine.simulate_duel(spec_a, spec_b, 15, s1_rng)
            s1_durations_ms.append(duel["duration_ms"])

    # Slice 2: LV50 2v2 + 1x 2-star gear on master unit only (symmetric partner rotation & side swap)
    adult_pools = engine.catalog.creatures_by_element(stage="adult", include_mythic=include_mythic)
    s2_wins = {e: 0.0 for e in ELEMENTS}
    s2_games = {e: 0 for e in ELEMENTS}
    s2_first_ko_ms: list[int] = []
    s2_clear_ms: list[int] = []
    s2_reactions: Counter[str] = Counter()
    s2_total = 0
    for idx_a, e_a in enumerate(ELEMENTS):
        for idx_b in range(idx_a + 1, len(ELEMENTS)):
            e_b = ELEMENTS[idx_b]
            for t in range(trials_per_slice):
                partner_offset = (t % 9) + 1
                partner_a = ELEMENTS[(idx_a + partner_offset) % len(ELEMENTS)]
                partner_b = ELEMENTS[(idx_b + partner_offset) % len(ELEMENTS)]
                spec_a1 = adult_pools[e_a][rng.randrange(len(adult_pools[e_a]))]
                spec_a2 = adult_pools[partner_a][rng.randrange(len(adult_pools[partner_a]))]
                spec_b1 = adult_pools[e_b][rng.randrange(len(adult_pools[e_b]))]
                spec_b2 = adult_pools[partner_b][rng.randrange(len(adult_pools[partner_b]))]
                a1 = engine.spawn_combatant(spec_a1, 50, gear=GEAR_MID_2STAR)
                a2 = engine.spawn_combatant(spec_a2, 50)
                b1 = engine.spawn_combatant(spec_b1, 50, gear=GEAR_MID_2STAR)
                b2 = engine.spawn_combatant(spec_b2, 50)
                if t % 2 == 1:
                    res = engine.simulate_team_battle([b1, b2], [a1, a2], rng, max_battle_ms=MAX_BATTLE_MS)
                    w_a = 1.0 if res["winner"] == "B" else (0.5 if res["winner"] == "draw" else 0.0)
                else:
                    res = engine.simulate_team_battle([a1, a2], [b1, b2], rng, max_battle_ms=MAX_BATTLE_MS)
                    w_a = 1.0 if res["winner"] == "A" else (0.5 if res["winner"] == "draw" else 0.0)
                s2_games[e_a] += 1
                s2_wins[e_a] += w_a
                s2_games[e_b] += 1
                s2_wins[e_b] += 1.0 - w_a
                s2_first_ko_ms.append(res["first_ko_ms"])
                s2_clear_ms.append(res["duration_ms"])
                for rx, cnt in res["reactions"].items():
                    s2_reactions[rx] += cnt
                s2_total += 1
    s2_wr = {e: round(s2_wins[e] / max(1, s2_games[e]) * 100.0, 2) for e in ELEMENTS}
    s2_sorted = sorted(ELEMENTS, key=lambda e: s2_wr[e], reverse=True)
    s2_gap = round(s2_wr[s2_sorted[0]] - s2_wr[s2_sorted[-1]], 2)

    # Elite reference: 2-unit player team (1 geared master 2* + 1 follower) vs LV53 Elite (elite_hp_multiplier)
    elite_cadence_permille = 1400
    elite_durations_ms: list[int] = []
    elite_win_durations_ms: list[int] = []
    elite_wins = 0
    elite_total = 0
    for idx_b, e_b in enumerate(ELEMENTS):
        for t in range(max(2, trials_per_slice // 2)):
            p1_e = ELEMENTS[(idx_b + t + 1) % len(ELEMENTS)]
            p2_e = ELEMENTS[(idx_b + t + 4) % len(ELEMENTS)]
            p1 = engine.spawn_combatant(
                adult_pools[p1_e][rng.randrange(len(adult_pools[p1_e]))], 50, gear=GEAR_MID_2STAR
            )
            p2 = engine.spawn_combatant(
                adult_pools[p2_e][rng.randrange(len(adult_pools[p2_e]))], 50
            )
            elite_u = engine.spawn_combatant(
                adult_pools[e_b][rng.randrange(len(adult_pools[e_b]))],
                53,
                hp_multiplier=engine.elite_hp_multiplier,
            )
            res = engine.simulate_team_battle(
                [p1, p2], [elite_u], rng, max_battle_ms=MAX_BATTLE_MS, action_cadence_permille=elite_cadence_permille
            )
            elite_durations_ms.append(res["duration_ms"])
            if res["winner"] == "A":
                elite_wins += 1
                elite_win_durations_ms.append(res["duration_ms"])
            elite_total += 1

    # Slice 3: LV75 BOSS (6-creature D0 player party: 2 active [1 geared 3* + 1 follower] + 2 reserve pairs
    # vs BOSS boss_hp_multiplier + windup x1.5 + enrage + 2 follower waves)
    boss_cadence_permille = 1400
    boss_by_elem: dict[str, dict[str, Any]] = {}
    boss_durations_ms: list[int] = []
    boss_win_durations_ms: list[int] = []
    boss_wins = 0
    boss_total = 0
    enrage_hits = {1: 0, 2: 0}
    for idx_b, e_b in enumerate(ELEMENTS):
        elem_durations: list[int] = []
        elem_wins = 0
        for t in range(trials_per_slice):
            def _pick_p(offset: int, gear: GearProfile = GEAR_NONE) -> Combatant:
                pe = ELEMENTS[(idx_b + t + offset) % len(ELEMENTS)]
                return engine.spawn_combatant(adult_pools[pe][rng.randrange(len(adult_pools[pe]))], 75, gear=gear)

            p_active = [_pick_p(1, GEAR_LATE_3STAR), _pick_p(4)]
            p_reserves = [[_pick_p(2), _pick_p(5)], [_pick_p(3), _pick_p(6)]]
            boss_u = engine.spawn_combatant(
                adult_pools[e_b][rng.randrange(len(adult_pools[e_b]))],
                75,
                is_boss=True,
                hp_multiplier=engine.boss_hp_multiplier,
                windup_permille=engine.boss_windup_permille,
                enrage_stages=engine.boss_enrage_stages,
            )
            wave1 = [engine.spawn_combatant(adult_pools[e_b][rng.randrange(len(adult_pools[e_b]))], 72, hp_multiplier=2)]
            wave2_e = ELEMENTS[(idx_b + 2) % len(ELEMENTS)]
            wave2 = [engine.spawn_combatant(adult_pools[wave2_e][rng.randrange(len(adult_pools[wave2_e]))], 72, hp_multiplier=2)]
            res = engine.simulate_team_battle(
                p_active,
                [boss_u],
                rng,
                team_a_waves=p_reserves,
                team_b_waves=[wave1, wave2],
                max_battle_ms=MAX_BOSS_BATTLE_MS,
                action_cadence_permille=boss_cadence_permille,
            )
            elem_durations.append(res["duration_ms"])
            boss_durations_ms.append(res["duration_ms"])
            if res["winner"] == "A":
                elem_wins += 1
                boss_wins += 1
                boss_win_durations_ms.append(res["duration_ms"])
            if res["boss_max_enrage_stage"] >= 1:
                enrage_hits[1] += 1
            if res["boss_max_enrage_stage"] >= 2:
                enrage_hits[2] += 1
            boss_total += 1
        boss_by_elem[e_b] = {
            "element_zh": ELEMENT_NAMES_ZH[e_b],
            "player_clear_rate_percent": round(elem_wins / max(1, trials_per_slice) * 100.0, 2),
            "ttk": _ttk_summary(elem_durations, targets["boss_min"], targets["boss_max"]),
        }

    return {
        "schema_version": 2,
        "task_id": "GD-07-THREE-SLICE",
        "config": {
            "seed": seed,
            "trials_per_slice": trials_per_slice,
            "include_mythic": include_mythic,
            "tick_ms": TICK_MS,
            "elite_hp_multiplier": engine.elite_hp_multiplier,
            "boss_hp_multiplier": engine.boss_hp_multiplier,
            "elite_cadence_permille": elite_cadence_permille,
            "boss_cadence_permille": boss_cadence_permille,
            "ttk_targets_s": targets,
            **(patch_meta or {}),
        },
        "slices": {
            "lv15_1v1": {
                "stage": "juvenile",
                "level": 15,
                "gear": GEAR_NONE.name,
                "balance_metrics": s1_report["balance_metrics"],
                "ttk": _ttk_summary(s1_durations_ms, targets["wild_min"], targets["wild_max"]),
            },
            "lv50_2v2_gear": {
                "stage": "adult",
                "level": 50,
                "gear": GEAR_MID_2STAR.name,
                "total_battles": s2_total,
                "top_element": s2_sorted[0],
                "bottom_element": s2_sorted[-1],
                "max_win_rate_gap_percent": s2_gap,
                "win_rates_percent": s2_wr,
                "first_ko_ttk": _ttk_summary(s2_first_ko_ms, targets["wild_min"], targets["wild_max"]),
                "team_clear_ttk": _ttk_summary(s2_clear_ms, targets["elite_min"], targets["elite_max"]),
                "cross_element_reactions": dict(sorted(s2_reactions.items())),
            },
            "lv50_elite_ref": {
                "player_level": 50,
                "elite_level": 53,
                "elite_hp_multiplier": engine.elite_hp_multiplier,
                "gear": GEAR_MID_2STAR.name,
                "total_battles": elite_total,
                "player_win_rate_percent": round(elite_wins / max(1, elite_total) * 100.0, 2),
                "ttk": _ttk_summary(elite_durations_ms, targets["elite_min"], targets["elite_max"]),
                "win_ttk": _ttk_summary(elite_win_durations_ms, targets["elite_min"], targets["elite_max"]),
            },
            "lv75_boss": {
                "stage": "adult",
                "level": 75,
                "boss_hp_multiplier": engine.boss_hp_multiplier,
                "gear": GEAR_LATE_3STAR.name,
                "total_battles": boss_total,
                "player_clear_rate_percent": round(boss_wins / max(1, boss_total) * 100.0, 2),
                "enrage_stage_1_rate_percent": round(enrage_hits[1] / max(1, boss_total) * 100.0, 2),
                "enrage_stage_2_rate_percent": round(enrage_hits[2] / max(1, boss_total) * 100.0, 2),
                "ttk": _ttk_summary(boss_durations_ms, targets["boss_min"], targets["boss_max"]),
                "win_ttk": _ttk_summary(boss_win_durations_ms, targets["boss_min"], targets["boss_max"]),
                "by_element": boss_by_elem,
            },
        },
    }


def render_three_slice_markdown(report: dict[str, Any]) -> str:
    """Render concise Markdown summary for a GD-07 three-slice benchmark."""
    cfg = report["config"]
    t = cfg["ttk_targets_s"]
    s1 = report["slices"]["lv15_1v1"]
    s2 = report["slices"]["lv50_2v2_gear"]
    se = report["slices"]["lv50_elite_ref"]
    s3 = report["slices"]["lv75_boss"]

    def band_badge(ttk: dict[str, Any]) -> str:
        if ttk["in_target_band"] is True:
            return "IN BAND"
        if ttk["in_target_band"] is False:
            return "OUT OF BAND"
        return "N/A"

    lines = [
        "# GD-07 三切面模擬與 TTK 基準報告",
        "",
        f"- **Seed**：`{cfg['seed']}`｜**Trials/slice**：`{cfg['trials_per_slice']}`",
        f"- **目標 TTK**：野生 `{t['wild_min']}–{t['wild_max']} s` · 菁英 `{t['elite_min']}–{t['elite_max']} s` · BOSS `{t['boss_min']}–{t['boss_max']} s`",
        "",
        "## 切面總覽",
        "",
        "| 切面 | 規模／裝備 | 勝率／通關率 | 勝率差 | Median TTK (s) | P10–P90 (s) | 目標帶判定 |",
        "|---|---|---:|---:|---:|---|---|",
        f"| `LV15 1v1` | juvenile, none | {s1['balance_metrics']['top_win_rate_percent']:.1f}% / {s1['balance_metrics']['bottom_win_rate_percent']:.1f}% | {s1['balance_metrics']['max_win_rate_gap_percent']:.2f}% | {s1['ttk']['median_s']:.2f} | {s1['ttk']['p10_s']:.2f}–{s1['ttk']['p90_s']:.2f} | {band_badge(s1['ttk'])} ({t['wild_min']}–{t['wild_max']} s) |",
        f"| `LV50 2v2+裝備` | adult, 2★ gear (first KO) | {s2['win_rates_percent'][s2['top_element']]:.1f}% / {s2['win_rates_percent'][s2['bottom_element']]:.1f}% | {s2['max_win_rate_gap_percent']:.2f}% | {s2['first_ko_ttk']['median_s']:.2f} | {s2['first_ko_ttk']['p10_s']:.2f}–{s2['first_ko_ttk']['p90_s']:.2f} | {band_badge(s2['first_ko_ttk'])} ({t['wild_min']}–{t['wild_max']} s) |",
        f"| `LV50 2v2+裝備` | adult, 2★ gear (clear) | — | — | {s2['team_clear_ttk']['median_s']:.2f} | {s2['team_clear_ttk']['p10_s']:.2f}–{s2['team_clear_ttk']['p90_s']:.2f} | {band_badge(s2['team_clear_ttk'])} ({t['elite_min']}–{t['elite_max']} s) |",
        f"| `LV50 菁英參考` | 2v1 vs LV53 {se.get('elite_hp_multiplier', 1)}×HP | {se['player_win_rate_percent']:.1f}% | — | {se['ttk']['median_s']:.2f} (win {se.get('win_ttk', se['ttk'])['median_s']:.2f}) | {se['ttk']['p10_s']:.2f}–{se['ttk']['p90_s']:.2f} | {band_badge(se['ttk'])} ({t['elite_min']}–{t['elite_max']} s) |",
        f"| `LV75 BOSS` | 6-party vs {s3.get('boss_hp_multiplier', 3)}×HP+2 waves, 3★ | {s3['player_clear_rate_percent']:.1f}% | — | {s3['ttk']['median_s']:.2f} (win {s3.get('win_ttk', s3['ttk'])['median_s']:.2f}) | {s3['ttk']['p10_s']:.2f}–{s3['ttk']['p90_s']:.2f} | {band_badge(s3['ttk'])} ({t['boss_min']}–{t['boss_max']} s) |",
        "",
        "## LV75 BOSS 分屬性表現",
        "",
        f"- 狂暴階段觸發率：Phase 1 (`<66%`) = `{s3['enrage_stage_1_rate_percent']:.1f}%`，Phase 2 (`<33%`) = `{s3['enrage_stage_2_rate_percent']:.1f}%`",
        "",
        "| 屬性 | 玩家通關率 | Median TTK (s) | P10–P90 (s) |",
        "|---|---:|---:|---|",
    ]
    for e in ELEMENTS:
        row = s3["by_element"][e]
        lines.append(
            f"| {row['element_zh']} (`{e}`) | {row['player_clear_rate_percent']:.1f}% | {row['ttk']['median_s']:.2f} | {row['ttk']['p10_s']:.2f}–{row['ttk']['p90_s']:.2f} |"
        )
    return "\n".join(lines).rstrip() + "\n"


def main(argv: list[str] | None = None) -> int:
    """CLI entrypoint for running the deterministic Monte Carlo balance simulator."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode", type=str, default="single", choices=("single", "three-slice"))
    parser.add_argument("--seed", type=int, default=20261214, help="Fixed PRNG seed (default: 20261214)")
    parser.add_argument("--trials", type=int, default=200, help="Base trials per pair or slice (default: 200)")
    parser.add_argument("--level", type=int, default=50, help="Combatant level 1..100 (default: 50)")
    parser.add_argument("--stage", type=str, default="adult", choices=("juvenile", "adolescent", "adult", "overload"))
    parser.add_argument("--no-mythic", action="store_true", help="Exclude mythic creatures from pools")
    parser.add_argument("--balance-path", type=Path, default=None, help="Path to Data/balance.json")
    parser.add_argument("--catalog-dir", type=Path, default=None, help="Path to Data/_catalog directory")
    parser.add_argument("--tuning-patch", type=Path, default=None, help="Optional path to v1/v2/v3/v4 balance tuning patch JSON")
    parser.add_argument("--json-out", type=Path, default=None, help="Write JSON report to this path")
    parser.add_argument("--md-out", type=Path, default=None, help="Write Markdown summary to this path")
    args = parser.parse_args(argv)

    catalog = load_catalog(catalog_dir=args.catalog_dir) if args.catalog_dir else None
    if args.mode == "three-slice":
        report = run_three_slice_benchmark(
            seed=args.seed,
            trials_per_slice=args.trials,
            include_mythic=not args.no_mythic,
            balance_path=args.balance_path,
            catalog=catalog,
            tuning_patch=args.tuning_patch,
        )
        md_text = render_three_slice_markdown(report)
    else:
        report = run_monte_carlo(
            seed=args.seed,
            trials_per_pair=args.trials,
            level=args.level,
            stage=args.stage,
            include_mythic=not args.no_mythic,
            balance_path=args.balance_path,
            catalog=catalog,
            tuning_patch=args.tuning_patch,
        )
        md_text = render_markdown_report(report)
    json_text = json.dumps(report, ensure_ascii=False, indent=2) + "\n"

    if args.json_out:
        args.json_out.parent.mkdir(parents=True, exist_ok=True)
        args.json_out.write_text(json_text, encoding="utf-8", newline="\n")
    if args.md_out:
        args.md_out.parent.mkdir(parents=True, exist_ok=True)
        args.md_out.write_text(md_text, encoding="utf-8", newline="\n")

    if not args.json_out and not args.md_out:
        print(md_text)
    elif args.mode == "three-slice":
        s1 = report["slices"]["lv15_1v1"]
        s2 = report["slices"]["lv50_2v2_gear"]
        s3 = report["slices"]["lv75_boss"]
        print(
            f"[GD-07] seed={args.seed} lv15_gap={s1['balance_metrics']['max_win_rate_gap_percent']}% "
            f"lv15_ttk={s1['ttk']['median_s']}s lv50_2v2_gap={s2['max_win_rate_gap_percent']}% "
            f"lv75_boss_ttk={s3['ttk']['median_s']}s"
        )
    else:
        bm = report["balance_metrics"]
        print(
            f"[SM-01] duels={report['config']['total_duels']} seed={args.seed} "
            f"top={bm['top_element']}({bm['top_win_rate_percent']}%) "
            f"bottom={bm['bottom_element']}({bm['bottom_win_rate_percent']}%) "
            f"gap={bm['max_win_rate_gap_percent']}%"
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
