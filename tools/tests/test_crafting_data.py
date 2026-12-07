"""Crafting references and permanent-equipment effects must fail before staging."""
import json
import shutil
import sys
from pathlib import Path

import pytest
REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "tools"))
import validate_data

SOURCE = REPO / "Data/_incoming/life-crafting-draft-01"


@pytest.fixture
def crafting(tmp_path):
    for kind in ("craft-items", "craft-recipes", "craft-grips"):
        shutil.copytree(SOURCE / kind, tmp_path / kind)
    return tmp_path


def mutate(root, kind, change):
    path = root / kind / f"{kind}.json"
    data = json.loads(path.read_text(encoding="utf-8"))
    change(data)
    path.write_text(json.dumps(data), encoding="utf-8")


def errors(root):
    return [f for f in validate_data.validate(root, REPO / "Data/schemas") if f.level == "error"]


def test_complete_crafting_batch_validates(crafting):
    assert errors(crafting) == []


@pytest.mark.parametrize("kind,change", [
    ("craft-items", lambda rows: rows[0].update(gather_tool="missing_tool")),
    ("craft-recipes", lambda rows: rows[0]["costs"][0].update(item="missing_item")),
    ("craft-recipes", lambda rows: rows[0].update(tools=["raw_iron_ore"])),
])
def test_unknown_or_non_tool_references_are_rejected(crafting, kind, change):
    mutate(crafting, kind, change)
    assert any(f.code == "dangling_ref" for f in errors(crafting))


def test_permanent_equipment_cannot_contain_healing(crafting):
    def change(rows):
        item = next(row for row in rows if row["category"] == "equipment")
        item["equipment"]["creature_effects"] = [{"type": "heal_percent_max_hp", "params": {"percent": 10}}]
    mutate(crafting, "craft-items", change)
    assert any(f.code == "schema" for f in errors(crafting))


def test_recipe_rejects_nonpositive_cost_and_unqualified_utility(crafting):
    mutate(crafting, "craft-recipes", lambda rows: rows[0].update(utility="none", costs=[{"item": "raw_iron_ore", "quantity": 0}]))
    assert len(errors(crafting)) >= 2


def test_recipe_cannot_consume_its_reusable_tool(crafting):
    mutate(crafting, "craft-recipes", lambda rows: rows[0].update(tools=["craft_needle"], costs=[{"item": "craft_needle", "quantity": 1}]))
    assert any(f.code == "tool_consumed" for f in errors(crafting))


def test_weapon_requires_profile_and_allows_player_target(crafting):
    def change(rows):
        blade = next(row for row in rows if row["id"] == "craft_iron_blade")
        del blade["equipment"]["weapon"]
    mutate(crafting, "craft-items", change)
    assert len([f for f in errors(crafting) if f.code == "schema"]) >= 1


def test_head_and_hands_equipment_items_validate(crafting):
    rows = json.loads((crafting / "craft-items" / "craft-items.json").read_text(encoding="utf-8"))
    kinds = {row["id"]: row["equipment"]["kind"] for row in rows if row.get("category") == "equipment"}
    assert kinds.get("craft_iron_helm") == "head"
    assert kinds.get("craft_iron_gloves") == "hands"
    katar = next(row for row in rows if row["id"] == "craft_fist_katar")
    assert katar["equipment"]["weapon"]["weapon_type"] == "fist_katar"
    assert errors(crafting) == []


def test_added_weapon_types_have_one_item_each(crafting):
    rows = json.loads((crafting / "craft-items" / "craft-items.json").read_text(encoding="utf-8"))
    types = {row["equipment"]["weapon"]["weapon_type"]: row["equipment"]["kind"]
             for row in rows if "weapon" in (row.get("equipment") or {}) and "weapon_type" in row["equipment"]["weapon"]}
    expected = {"flail": "one_handed", "sickle_chain": "one_handed", "scythe": "two_handed", "war_banner": "two_handed",
                "boomerang_chakram": "one_handed", "sling": "one_handed", "blowgun": "one_handed", "harpoon_gun": "two_handed"}
    assert {k: types.get(k) for k in expected} == expected


def test_special_shields_have_one_item_each(crafting):
    rows = json.loads((crafting / "craft-items" / "craft-items.json").read_text(encoding="utf-8"))
    types = {row["equipment"]["shield_type"]: row["equipment"]["kind"]
             for row in rows if "shield_type" in (row.get("equipment") or {})}
    assert types == {"spiked": "shield", "mirror": "shield", "pavise": "shield", "grimoire": "shield"}


def test_shield_type_only_on_a_shield(crafting):
    mutate(crafting, "craft-items", lambda rows: next(r for r in rows if r["id"] == "craft_iron_helm")["equipment"]
           .update(shield_type="spiked"))
    assert any(f.code == "schema" for f in errors(crafting))


def test_non_weapon_cannot_carry_weapon_profile(crafting):
    def change(rows):
        coat = next(row for row in rows if row["id"] == "craft_down_coat")
        coat["equipment"]["weapon"] = {"element": "ice", "element_mastery": 0, "power_permille": 1000, "speed_permille": 1000}
    mutate(crafting, "craft-items", change)
    assert any(f.code == "schema" for f in errors(crafting))


@pytest.mark.parametrize("grips", [[], ["two_handed", "one_hand_shield"], ["two_handed", "dual_wield", "one_hand_shield"], ["dual_wield", "dual_wield"], ["sword"]])
def test_grip_rows_hold_exactly_one_known_grip(crafting, grips):
    mutate(crafting, "craft-grips", lambda rows: rows[0].update(grips=grips))
    assert any(f.code == "schema" for f in errors(crafting))


def test_starters_belong_to_distinct_grip_modes(crafting):
    rows = json.loads((crafting / "craft-grips" / "craft-grips.json").read_text(encoding="utf-8"))
    by_species = {r["species"]: r["grips"] for r in rows}
    sun = {tuple(by_species[s]) for s in (
        "sun_mirror_chick", "sun_heliostat_heron", "sun_array_skyheron",
        "sun_solpip_fox", "sun_trisol_fox", "sun_hexarose_fox", "sun_solakitsune_overload",
    )}
    moon = {tuple(by_species[s]) for s in (
        "moon_night_pup", "moon_shade_wolf", "moon_longnight_wolf",
        "moon_umbraboa_serpent", "moon_lunaveil_serpent", "moon_ouroshade_serpent", "moon_noctoboros_overload",
    )}
    star = {tuple(by_species[s]) for s in (
        "star_blaze_foal", "star_storm_colt", "star_skyhoof_steed",
        "star_hatcalf_elephant", "star_volttusk_elephant", "star_tetracloud_elephant", "star_astrodra_overload",
    )}
    assert sun == {("one_hand_shield",)}
    assert moon == {("dual_wield",)}
    assert star == {("two_handed",)}


def test_grip_species_listed_once(crafting):
    mutate(crafting, "craft-grips", lambda rows: rows.append(dict(rows[0])))
    assert any(f.code == "duplicate_id" for f in errors(crafting))


def test_richest_loadout_cannot_exceed_combined_effect_cap(crafting):
    effect = {"type": "cd_mod_percent", "params": {"element": "any", "delta": -1}}
    def change(rows):
        for kind in ("one_handed", "upper"):
            item = next(row for row in rows if row.get("equipment", {}).get("kind") == kind)
            item["equipment"]["creature_effects"] = [effect] * 128
    mutate(crafting, "craft-items", change)
    assert any(f.code == "equipment_effect_total" for f in errors(crafting))
