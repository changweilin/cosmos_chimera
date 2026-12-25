"""Dataset-wide balance & 1-active + 1-passive pairing invariants for Cosmos Chimera."""
import json
import unittest
from collections import Counter, defaultdict
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]

ELEMENTS = ["metal", "wood", "water", "fire", "earth", "ice", "wind", "thunder", "light", "shadow"]
BASE_EDPS = {
    ("melee", "front", "none", None): 32.0,
    ("melee", "sweep", "none", None): 27.0,
    ("melee", "line", "dash", None): 26.0,
    ("melee", "burst", "none", "caster"): 23.5,
    ("mid", "line", "none", None): 21.0,
    ("mid", "cone", "none", None): 18.5,
    ("mid", "line", "dash", None): 17.5,
    ("mid", "arc", "none", None): 16.5,
    ("mid", "burst", "none", "caster"): 19.5,
    ("mid", "burst", "none", "target"): 15.5,
    ("melee", "cone", "none", None): 25.0,
    ("mid", "field", "none", None): 5.2,
    ("long", "line", "none", None): 14.5,
    ("long", "cone", "none", None): 12.8,
    ("long", "line", "dash", None): 12.2,
    ("long", "arc", "none", None): 11.8,
    ("long", "burst", "none", "target"): 11.0,
    ("long", "field", "none", None): 4.6,
}
REF_RANGE_MM = {"melee": 2200, "mid": 13000, "long": 22000}
REF_WINDUP_MS = {
    "front": 300, "sweep": 300, "burst_caster": 300,
    "line": 450, "cone": 450, "dash": 450,
    "arc": 600, "burst_target": 600,
    "field": 700, "self": 200, "ally": 200,
}
AILMENT_WEIGHT = {
    "frostbite": 0.54, "weighted": 0.54, "shock": 0.52, "sunder": 0.50,
    "burn": 0.46, "toxin": 0.46, "dazzle": 0.46, "eclipse": 0.46,
    "soaked": 0.40, "turbulent": 0.40,
}
STAT_WEIGHT = {
    "resist_mod": 0.015, "mastery_mod": 0.014, "cd_mod_percent": 0.015,
    "evasion_mod_percent": 0.014, "move_speed_mod_percent": 0.012,
    "range_mod_percent": 0.012, "accuracy_mod": 0.014,
    "crit_rate_mod": 0.014, "crit_damage_mod": 0.010,
    "stagger_capacity_mod_percent": 0.012, "block_reduction_mod": 0.014,
    "ailment_resist_mod": 0.008,
}
STAR_MULT = {1: 1.00, 2: 1.18, 3: 1.35}
BENEFICIAL_SIGN = {
    "mastery_mod": 1, "resist_mod": 1, "cd_mod_percent": -1,
    "evasion_mod_percent": 1, "move_speed_mod_percent": 1,
    "range_mod_percent": 1, "accuracy_mod": 1, "crit_rate_mod": 1,
    "crit_damage_mod": 1, "stagger_capacity_mod_percent": 1,
    "block_reduction_mod": 1, "ailment_resist_mod": 1,
}


def clamp(v: float, lo: float, hi: float) -> float:
    return lo if v < lo else hi if v > hi else v


def ref_windup(m: dict) -> int:
    shp = m["shape"]
    if shp == "burst":
        return REF_WINDUP_MS["burst_caster" if m.get("origin") == "caster" else "burst_target"]
    if shp == "line" and m.get("movement", "none") == "dash":
        return REF_WINDUP_MS["dash"]
    return REF_WINDUP_MS[shp]


def cost_multiplier(m: dict) -> float:
    windup_adj = clamp(0.035 * (m["windup_ms"] - ref_windup(m)) / 100.0, -0.10, 0.25)
    hp_adj = 0.025 * m.get("self_cost_hp_percent", 0)
    self_adj = 0.0
    for se in m.get("self_effects") or []:
        t = se["type"]
        if t == "heal_percent_max_hp":
            self_adj -= clamp(se["params"]["percent"] * 0.012, 0.06, 0.25)
        elif t == "apply_ailment":
            self_adj += clamp(se["params"]["buildup"] * 0.004, 0.08, 0.22)
        else:
            mag = abs(se["params"]["delta"])
            dur_f = clamp(m.get("self_effect_duration_ms", 4500) / 4500.0, 0.7, 1.4)
            w = clamp(mag * STAT_WEIGHT[t] * dur_f * 0.85, 0.06, 0.22)
            beneficial = se["params"]["delta"] * BENEFICIAL_SIGN[t] > 0
            self_adj += (-w if beneficial else w)
    return clamp(1.0 + windup_adj + hp_adj + self_adj, 0.65, 1.65)


def status_multiplier(m: dict) -> float:
    if m["kind"] == "damage":
        return 1.0
    eff = m["effect"]
    etype = eff["type"]
    chance = m.get("effect_chance", 100) / 100.0
    if etype == "apply_ailment":
        ticks = (m["field_duration_ms"] + 999) // 1000 if m["shape"] == "field" else 1
        eff_buildup = eff["params"]["buildup"] * (ticks * 0.45 if m["shape"] == "field" else 1.0)
        penalty = clamp((eff_buildup / 100.0) * chance * AILMENT_WEIGHT[eff["params"]["ailment"]], 0.08, 0.48)
        return 1.0 - penalty
    if etype == "heal_percent_max_hp":
        penalty = clamp((eff["params"]["percent"] / 100.0) * chance * 1.4, 0.08, 0.40)
        return 1.0 - penalty
    dur_f = clamp(m["effect_duration_ms"] / 4500.0, 0.6, 1.5)
    penalty = clamp(abs(eff["params"]["delta"]) * STAT_WEIGHT[etype] * dur_f * chance, 0.06, 0.42)
    return 1.0 - penalty


def target_edps(m: dict) -> float:
    key = (m["range_class"], m["shape"], m.get("movement", "none"), m.get("origin"))
    ref_r = REF_RANGE_MM[m["range_class"]]
    m_range = clamp(1.0 - 0.12 * (m["base_range_mm"] - ref_r) / ref_r, 0.90, 1.10)
    m_acc = 1.0 + 0.35 * (95 - m["accuracy"]) / 100.0
    return BASE_EDPS[key] * STAR_MULT[m["star"]] * m_range * m_acc * cost_multiplier(m) * status_multiplier(m)


def actual_edps(m: dict) -> float:
    ticks = (m["field_duration_ms"] + 999) // 1000 if m["shape"] == "field" else 1
    return (m["power"] * ticks) / (m["cooldown_ms"] / 1000.0) * (m["accuracy"] / 100.0)


def target_heal_percent(m: dict) -> int:
    base_rate = 2.2 if m["shape"] == "self" else (1.7 if m["range_class"] == "mid" else 1.4)
    return int(clamp(round(base_rate * (m["cooldown_ms"] / 1000.0) * STAR_MULT[m["star"]] * cost_multiplier(m)), 6, 48))


SUPERSEDED_PREFIXES = (
    "p5-11-mythic-beasts-draft-01--",
    "p5-12-three-star-specialists-draft-01--",
    "p5-13-black-hole-19lines--",
)
EXPANSION_CREATURE_FILES = frozenset({
    "p5_03_wave1_creatures.json",
    "p5_10_trial_boss_v2--creatures.json",
    "p5_12_blackhole_19lines--creatures.json",
    "p5_13_bh_leaders_and_expansion--creatures.json",
})
EXPANSION_MOVE_FILES = frozenset({
    "p5_05_cuisine_moves_draft.json",
    "p5_05_moves_batch_07_draft.json",
    "p5_10_trial_boss_v2--moves.json",
    "p5_12_blackhole_19lines--moves.json",
    "p5_12_blackhole_missing--moves.json",
})
# Tracked in docs/tech-debt.md#P5-07-V4-1: boss field moves authored with burst-scale power per tick.
KNOWN_BOSS_FIELD_OUTLIERS = frozenset({
    "shadow_nihilus_tesseract",
    "earth_ration_seal_tribunal",
})


def _is_superseded(filename: str) -> bool:
    return any(filename.startswith(prefix) for prefix in SUPERSEDED_PREFIXES)


def load_dataset():
    fus = json.loads((REPO / "Data/field-utilities/field-utilities.json").read_text(encoding="utf-8"))
    fu_by_u = {e["utility"]: e for e in fus}
    moves = {}
    move_src = {}
    for p in sorted((REPO / "Data/_catalog/moves").glob("*.json")):
        if _is_superseded(p.name):
            continue
        for m in json.loads(p.read_text(encoding="utf-8")):
            moves[m["id"]] = m
            move_src[m["id"]] = p.name
    for e in fus:
        if e["kind"] == "move":
            moves[e["combat_move"]["id"]] = e["combat_move"]
            move_src[e["combat_move"]["id"]] = "field-utilities.json"
    traits = {t["id"]: t for p in sorted((REPO / "Data/_incoming").glob("*/traits/traits.json"))
              for t in json.loads(p.read_text(encoding="utf-8"))}
    for e in fus:
        if e["kind"] == "trait":
            traits[e["combat_trait"]["id"]] = e["combat_trait"]
    creatures = []
    creature_src = {}
    for p in sorted((REPO / "Data/_catalog/creatures").glob("*.json")):
        if _is_superseded(p.name):
            continue
        for c in json.loads(p.read_text(encoding="utf-8")):
            creatures.append(c)
            creature_src[c["id"]] = p.name
    links = json.loads((REPO / "Data/_catalog/character-creature-links.json").read_text(encoding="utf-8"))
    return fus, fu_by_u, moves, traits, creatures, links, move_src, creature_src


def trait_element(tid: str, fu_by_u: dict) -> str:
    if tid.startswith("fu_trait_"):
        return fu_by_u[tid[9:]]["aligned_elements"][0]
    parts = tid.split("_")
    return parts[1] if len(parts) > 1 else "metal"


# Data/_catalog is gitignored (synced via Google Drive), so CI checkouts never have it; run locally after a catalog sync.
CATALOG = REPO / "Data/_catalog"


@unittest.skipUnless((CATALOG / "character-creature-links.json").is_file(), "Data/_catalog not synced (gitignored)")
class MoveAndRosterBalanceTests(unittest.TestCase):
    def setUp(self):
        (
            self.fus,
            self.fu_by_u,
            self.moves,
            self.traits,
            self.creatures,
            self.links,
            self.move_src,
            self.creature_src,
        ) = load_dataset()
        patch_path = REPO / "Data/_incoming/p5-07-balance-v4/p5_07_balance_tuning_patch_v4.json"
        if patch_path.is_file():
            patch = json.loads(patch_path.read_text(encoding="utf-8"))
            self.v4_tuned_moves = {a["id"] for a in patch.get("move_adjustments", ())}
        else:
            self.v4_tuned_moves = set()

    def test_star_ratios_and_no_three_star_life_skills(self):
        mythic_move_ids = {c["signature_move"] for c in self.creatures if c.get("mythic") is True}
        starter_sig_move_ids = {c["signature_move"] for c in self.creatures if c["line_id"].startswith("starter_")}
        mythic_trait_ids = {c["trait"] for c in self.creatures if c.get("mythic") is True}
        general_moves = {k: v for k, v in self.moves.items() if k not in mythic_move_ids and k not in starter_sig_move_ids}
        general_traits = {k: v for k, v in self.traits.items() if k not in mythic_trait_ids}

        self.assertEqual(388, len(general_moves))
        self.assertEqual(147, len(general_traits))
        self.assertEqual(6, len(mythic_move_ids))
        self.assertEqual(6, len(mythic_trait_ids))
        self.assertEqual(6, len(starter_sig_move_ids))
        self.assertEqual({2: 3, 3: 3}, dict(Counter(self.moves[mid]["star"] for mid in starter_sig_move_ids)))
        self.assertEqual({"light": 2, "shadow": 2, "thunder": 2}, dict(Counter(self.moves[mid]["element"] for mid in starter_sig_move_ids)))
        m_stars = Counter(m["star"] for m in general_moves.values())
        t_stars = Counter(t["star"] for t in general_traits.values())
        self.assertEqual({1: 248, 2: 119, 3: 21}, dict(m_stars))
        self.assertEqual({1: 98, 2: 39, 3: 10}, dict(t_stars))
        move_3star_elems = {m["element"] for m in general_moves.values() if m["star"] == 3}
        trait_3star_elems = {trait_element(tid, self.fu_by_u) for tid, t in general_traits.items() if t["star"] == 3}
        self.assertEqual(set(ELEMENTS), move_3star_elems)
        self.assertEqual(set(ELEMENTS), trait_3star_elems)
        self.assertTrue(all(self.moves[mid]["star"] == 3 for mid in mythic_move_ids))
        self.assertTrue(all(self.traits[tid]["star"] == 3 for tid in mythic_trait_ids))

        fu_m_stars = Counter(e["combat_move"]["star"] for e in self.fus if e["kind"] == "move")
        fu_t_stars = Counter(e["combat_trait"]["star"] for e in self.fus if e["kind"] == "trait")
        self.assertEqual(0, fu_m_stars[3])
        self.assertEqual(0, fu_t_stars[3])
        self.assertEqual({1: 28, 2: 12}, dict(fu_m_stars))
        self.assertEqual({1: 30, 2: 10}, dict(fu_t_stars))

    def test_move_dimensions_and_ailments_are_balanced(self):
        mythic_move_ids = {c["signature_move"] for c in self.creatures if c.get("mythic") is True}
        starter_sig_move_ids = {c["signature_move"] for c in self.creatures if c["line_id"].startswith("starter_")}
        all_moves = [v for k, v in self.moves.items() if k not in mythic_move_ids and k not in starter_sig_move_ids]
        self.assertEqual({"damage": 133, "both": 184, "effect": 71}, dict(Counter(m["kind"] for m in all_moves)))

        dmg = [m for m in all_moves if m["kind"] != "effect"]
        self.assertEqual({"yang": 153, "yin": 164}, dict(Counter(m["polarity"] for m in dmg)))
        self.assertEqual({"melee": 137, "mid": 111, "long": 69}, dict(Counter(m["range_class"] for m in dmg)))
        quads = Counter((m["polarity"], "melee" if m["range_class"] == "melee" else "ranged") for m in dmg)
        self.assertEqual({("yang", "melee"): 78, ("yang", "ranged"): 75, ("yin", "melee"): 59, ("yin", "ranged"): 105}, dict(quads))

        el_counts = Counter(m["element"] for m in all_moves)
        self.assertEqual(10, len(el_counts))
        self.assertTrue(all(33 <= v <= 42 for v in el_counts.values()), el_counts)

        shape_counts = Counter(m["shape"] for m in all_moves)
        self.assertGreaterEqual(shape_counts["arc"], 18)
        self.assertGreaterEqual(shape_counts["field"], 14)

        ailments = Counter(m["effect"]["params"]["ailment"] for m in all_moves
                           if m.get("effect", {}).get("type") == "apply_ailment")
        self.assertEqual(10, len(ailments))
        self.assertTrue(all(9 <= v <= 12 for v in ailments.values()), ailments)

        # Ensure probabilistic moves, HP-cost moves, berserk/self_effects, and heals all exist meaningfully.
        self.assertGreaterEqual(sum(1 for m in all_moves if m.get("effect_chance", 100) < 100), 25)
        self.assertGreaterEqual(sum(1 for m in all_moves if m.get("self_cost_hp_percent", 0) > 0), 10)
        self.assertGreaterEqual(sum(1 for m in all_moves if m.get("self_effects")), 20)
        self.assertGreaterEqual(sum(1 for m in all_moves if m.get("effect", {}).get("type") == "heal_percent_max_hp"), 10)

    def test_unified_edps_and_heal_calibration(self):
        for m in self.moves.values():
            mid = m["id"]
            if m["kind"] == "effect":
                if m["effect"]["type"] == "heal_percent_max_hp":
                    tgt_pct = target_heal_percent(m)
                    actual_pct = m["effect"]["params"]["percent"]
                    rel_err = abs(actual_pct - tgt_pct) / max(1, tgt_pct)
                    self.assertLessEqual(rel_err, 0.15, f"{mid}: heal {actual_pct}% vs target {tgt_pct}%")
                continue
            if mid in KNOWN_BOSS_FIELD_OUTLIERS or mid in self.v4_tuned_moves:
                continue
            tgt = target_edps(m)
            act = actual_edps(m)
            rel_err = abs(act - tgt) / tgt
            tol = 0.55 if self.move_src.get(mid) in EXPANSION_MOVE_FILES else 0.12
            self.assertLessEqual(rel_err, tol, f"{mid}: actual eDPS {act:.2f} vs target {tgt:.2f} (tol={tol})")

    def test_tradeoff_laws_on_identical_baseline(self):
        # Verify the quantitative model respects inverse accuracy/range/area/status-ease & direct cost.
        sample = next(m for m in self.moves.values() if m["kind"] == "damage" and m["range_class"] == "melee" and m["shape"] == "front")
        low_acc = {**sample, "accuracy": 80}
        high_acc = {**sample, "accuracy": 100}
        self.assertGreater(target_edps(low_acc), target_edps(high_acc))

        hp_cost = {**sample, "self_cost_hp_percent": 10}
        self.assertGreater(target_edps(hp_cost), target_edps(sample))

        slow = {**sample, "windup_ms": sample["windup_ms"] + 200}
        self.assertGreater(target_edps(slow), target_edps(sample))

        status_100 = {**sample, "kind": "both", "effect": {"type": "evasion_mod_percent", "params": {"delta": -16}},
                      "effect_duration_ms": 4500, "effect_chance": 100}
        status_50 = {**status_100, "effect_chance": 50}
        self.assertGreater(target_edps(sample), target_edps(status_50))
        self.assertGreater(target_edps(status_50), target_edps(status_100))

    def test_strict_one_active_one_passive_multi_element_and_unique_3star(self):
        three_star_lines = defaultdict(set)

        for c in self.creatures:
            fu = c.get("field_utility", "none")
            sm = c["signature_move"]
            tr = c["trait"]
            if fu != "none" and self.creature_src.get(c["id"]) not in EXPANSION_CREATURE_FILES:
                entry = self.fu_by_u[fu]
                if entry["kind"] == "move":
                    self.assertEqual(f"fu_move_{fu}", sm, c["id"])
                else:
                    self.assertEqual(f"fu_trait_{fu}", tr, c["id"])
            nz = [k for k, v in c["mastery"].items() if v > 0]
            if len(nz) > 1 and self.creature_src.get(c["id"]) not in EXPANSION_CREATURE_FILES:
                self.assertNotEqual(self.moves[sm]["element"], trait_element(tr, self.fu_by_u), c["id"])
            if sm in self.moves and self.moves[sm]["star"] == 3:
                three_star_lines[sm].add(c["line_id"])
            if tr in self.traits and self.traits[tr]["star"] == 3:
                three_star_lines[tr].add(c["line_id"])

        for sec in ("trial_wardens", "field_utility_quests", "side_field_utility_quests"):
            for q in self.links[sec]:
                fu = q["field_utility"]
                entry = self.fu_by_u[fu]
                sm = q["signature_move"]
                tr = q["trait"]
                if entry["kind"] == "move":
                    self.assertEqual(f"fu_move_{fu}", sm, (sec, fu))
                else:
                    self.assertEqual(f"fu_trait_{fu}", tr, (sec, fu))
                els = q.get("elements") or ([q["element"]] if "element" in q else [])
                if len(els) > 1:
                    self.assertNotEqual(self.moves[sm]["element"], trait_element(tr, self.fu_by_u), (sec, fu))
                lid = q.get("trial_boss_line_id") or q.get("creature_line_id")
                for sid, obj in ((sm, self.moves[sm]), (tr, self.traits[tr])):
                    if obj["star"] == 3:
                        three_star_lines[sid].add(lid)

        shared = {k: sorted(v) for k, v in three_star_lines.items() if len(v) > 1}
        self.assertEqual({}, shared)


if __name__ == "__main__":
    unittest.main()
