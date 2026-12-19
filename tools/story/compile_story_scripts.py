#!/usr/bin/env python3
"""Compile all 78 L2 story markdown scripts under docs/story/chapters/ into JSON.

Usage:
  python tools/story/compile_story_scripts.py          # write Data/story/story_scripts.json + Resources copy
  python tools/story/compile_story_scripts.py --check  # validate count, flags, and byte-exact outputs
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[2]
CHAPTERS_DIR = REPO_ROOT / "docs" / "story" / "chapters"
REGISTRY_DOC = REPO_ROOT / "docs" / "story" / "STORY_FLAG_REGISTRY.md"
OUT_DATA = REPO_ROOT / "Data" / "story" / "story_scripts.json"
OUT_RESOURCES = REPO_ROOT / "Assets" / "_Project" / "Bootstrap" / "Resources" / "Story" / "story_scripts.json"

VARIANT_MAP = {
    "葉澄汐": "ye_chengxi",
    "洛恩": "luo_en",
    "雨森澄羽": "yumori_sumiha",
}

RETIRED_PATTERNS = (
    re.compile(r"\[若\s*\{"),
    re.compile(r"差分\]（主角："),
)

REGISTRY_FLAG_RE = re.compile(
    r"\b(flag_[a-z0-9_]+|story_part1_cleared|homestead_slot_\d_unlocked|new_game_start)\b"
)

VARIANT_RE = re.compile(
    r"^\[(?P<name>葉澄汐|洛恩|雨森澄羽)差分\](?:（(?P<stage>[^）]*)）)?[：:]?\s*(?P<rest>.*)$"
)

CHOICE_RE = re.compile(r"^選項\s*[A-Za-z0-9一二三]+(?:（(?P<label>[^）]*)）)?[：:]?\s*(?P<rest>.*)$")
MONOLOGUE_HDR_RE = re.compile(r"^【內心(?:獨白|話)(?:[｜|](?P<speaker>[^】]+))?】(?:（(?P<stage>[^）]*)）)?[：:]?\s*(?P<rest>.*)$")
NARRATION_HDR_RE = re.compile(r"^【旁白(?:[｜|](?P<label>[^】]+))?】[：:]?\s*(?P<rest>.*)$")
ACTION_RE = re.compile(r"^\[演出／系統動作\][：:]?\s*(?P<rest>.*)$")
SLOT_ANCHOR_RE = re.compile(
    r"^\{(?P<slot>PROTAGONIST|FRIEND|RIVAL|COMPANION)\}(?:（(?P<stage>[^）]*)）)?(?:\s*與\s*\{(?P<slot2>[A-Z]+)\}(?:（[^）]*）)?)?(?:[：:]\s*(?P<rest>.*))?$"
)
SPEAKER_RE = re.compile(
    r"^(?P<speaker>[^：:\n（]{1,42}?)(?:（(?P<stage>[^）]*)）)?[：:]\s*(?P<rest>.*)$"
)
SPEAKER_NO_COLON_RE = re.compile(
    r"^(?P<speaker>\{(?:PROTAGONIST|FRIEND|RIVAL|COMPANION)\}(?:[^（\n]{0,24})?|[^\s：:（\[\]{}]{1,28}?)(?:（(?P<stage>[^）]*)）)?$"
)

# Explicit mapping from script id -> (required_flags, completion_flags, anchor_settlement, legacy_event_id)
# Flags are validated against STORY_FLAG_REGISTRY.md; anchor_settlement uses 0..8 for Mother Planet #1..#9, -1 otherwise.
SCRIPT_META: dict[str, tuple[list[str], list[str], int, str]] = {
    # Ch.00 — Cradle Moon prologue
    "ch00_s01_cradle_awakening": (["new_game_start"], ["flag_ch00_s01_awakened"], -1, ""),
    "ch00_s02_starter_selection": (["flag_ch00_s01_awakened"], ["flag_ch00_s02_starter_picked"], -1, ""),
    "ch00_s03_friend_sparring": (["flag_ch00_s02_starter_picked"], ["flag_ch00_s03_spar_done"], -1, ""),
    "ch00_s04_capture_and_explore": (["flag_ch00_s03_spar_done"], ["flag_ch00_s04_capture_done"], -1, ""),
    "ch00_s05_ridge_2v2_climax": (["flag_ch00_s04_capture_done"], ["flag_ch00_s05_ridge_2v2_done"], -1, ""),
    "ch00_s06_stargates_and_parting": (["flag_ch00_s05_ridge_2v2_done"], ["flag_ch00_s06_landed_shiomi", "flag_sys_asteroid_1star_unlocked"], 0, ""),
    # Ch.01 — #1 Shiomi & #2 Cold Fjord
    "ch01_s01_shiomi_landing": (["flag_ch00_s06_landed_shiomi"], ["flag_ch01_s01_shiomi_arrived"], 0, ""),
    "ch01_s02_star_rift_first_dive": (["flag_ch01_s01_shiomi_arrived", "flag_sys_asteroid_1star_unlocked"], ["flag_ch01_s02_rift_dived"], 0, ""),
    "ch01_s03_food_quest_to_cold_fjord": (["flag_ch01_s02_rift_dived"], ["flag_ch01_s03_food_quest_done"], 1, "main_food_quest"),
    "ch01_s04_cold_fjord_friend_spar": (["flag_ch01_s03_food_quest_done"], ["flag_ch01_s04_fjord_spar_done", "flag_sys_dwarf_2star_unlocked"], 1, "settlement_2_friend"),
    "ch01_s05_boss_baiye_cang": (["flag_ch01_s04_fjord_spar_done"], ["flag_ch01_s05_baiye_defeated"], 1, "bh_battle_1_baiye_cang"),
    "ch01_s06_boss_noah_test_1": (["flag_ch01_s05_baiye_defeated"], ["flag_ch01_s06_noah_test1_done"], 2, "bh_battle_2_chairman_probe_1"),
    # Ch.02 — #3 Andes Citadel
    "ch02_s01_andes_rival_outpost": (["flag_ch01_s06_noah_test1_done"], ["flag_ch02_s01_andes_rival_met"], 2, "settlement_3_rival"),
    "ch02_s02_boss_barba_engu": (["flag_ch02_s01_andes_rival_met"], ["flag_ch02_s02_barba_defeated"], 2, "bh_battle_3_barba_ngu"),
    "ch02_s03_trial_metal_kassim": (["flag_ch02_s02_barba_defeated"], ["flag_ch02_s03_trial_metal"], 2, "trial_metal"),
    "ch02_s04_trial_wood_licuiyun": (["flag_ch02_s02_barba_defeated"], ["flag_ch02_s04_trial_wood"], 2, "trial_wood"),
    "ch02_s05_trial_water_tarani": (["flag_ch02_s02_barba_defeated"], ["flag_ch02_s05_trial_water"], 2, "trial_water"),
    "ch02_s06_trial_fire_kaldu": (["flag_ch02_s02_barba_defeated"], ["flag_ch02_s06_trial_fire"], 2, "trial_fire"),
    "ch02_s07_trial_earth_viraj": (["flag_ch02_s02_barba_defeated"], ["flag_ch02_s07_trial_earth"], 2, "trial_earth"),
    "ch02_s08_boss_evelyn_kovacs": (
        ["flag_ch02_s03_trial_metal", "flag_ch02_s04_trial_wood", "flag_ch02_s05_trial_water", "flag_ch02_s06_trial_fire", "flag_ch02_s07_trial_earth"],
        ["flag_ch02_s08_evelyn_defeated", "flag_key_veil_coords"],
        2,
        "bh_battle_4_evelyn_kovacs",
    ),
    # Ch.03 — #4 Windwatch & Cradle Reunion
    "ch03_s01_windwatch_arrival": (["flag_ch02_s08_evelyn_defeated"], ["flag_ch03_s01_windwatch_arrived"], 3, "settlement_4_friend"),
    "ch03_s02_migratory_return_quest": (["flag_ch03_s01_windwatch_arrived"], ["flag_ch03_s02_migratory_learned", "flag_key_migratory_return", "flag_sys_planet_3star_unlocked"], 3, "main_migratory_return"),
    "ch03_s03_cradle_reunion_battle": (["flag_ch03_s02_migratory_learned"], ["flag_ch03_s03_cradle_reunion_done", "flag_sys_2v2_followers_unlocked"], -1, "cradle_friend_duel"),
    # Ch.04 — #5 Iron Hearth & #6 Bloom Loom (free order)
    "ch04_a1_iron_hearth_rival_outpost": (["flag_ch03_s03_cradle_reunion_done"], ["flag_ch04_a1_iron_hearth_rival"], 4, "settlement_5_rival"),
    "ch04_a2_weapon_craft_quest": (["flag_ch04_a1_iron_hearth_rival"], ["flag_ch04_a2_weapon_chain_done"], 4, "main_weapon_quest"),
    "ch04_b1_bloom_loom_friend_spar": (["flag_ch03_s03_cradle_reunion_done"], ["flag_ch04_b1_bloom_loom_spar"], 5, "settlement_6_friend"),
    "ch04_b2_armor_craft_and_vessels": (["flag_ch04_b1_bloom_loom_spar"], ["flag_ch04_b2_armor_chain_done", "flag_sys_vessel_convert_unlocked"], 5, "main_armor_quest"),
    # Ch.05 — #7 Sunken Star Port
    "ch05_s01_sunken_port_rival": (["flag_ch04_a2_weapon_chain_done", "flag_ch04_b2_armor_chain_done"], ["flag_ch05_s01_port_rival_met"], 6, "settlement_7_rival"),
    "ch05_s02_trial_wind_sierra": (["flag_ch05_s01_port_rival_met"], ["flag_ch05_s02_trial_wind", "flag_follower_sierra_unlocked"], 6, "trial_wind"),
    "ch05_s03_trial_ice_astrid": (["flag_ch05_s01_port_rival_met"], ["flag_ch05_s03_trial_ice", "flag_follower_astrid_unlocked"], 6, "trial_ice"),
    "ch05_s04_trial_thunder_dawit": (["flag_ch05_s01_port_rival_met"], ["flag_ch05_s04_trial_thunder", "flag_item_dawit_beacon", "flag_follower_dawit_unlocked"], 6, "trial_thunder"),
    "ch05_s05_vanguard_raid_witness": (["flag_ch05_s02_trial_wind", "flag_ch05_s03_trial_ice", "flag_ch05_s04_trial_thunder"], ["flag_ch05_s05_raid_evidence"], 6, ""),
    "ch05_s06_boss_sara_moretti": (["flag_ch05_s05_raid_evidence"], ["flag_ch05_s06_sara_defeated"], 6, "bh_battle_5_sara_moretti"),
    # Ch.06 — #8 North Pole & #9 South Pole
    "ch06_a1_solstice_friend_and_mythic": (["flag_ch05_s06_sara_defeated"], ["flag_ch06_a1_solstice_visited", "flag_mythic_thunder_captured"], 7, "settlement_8_friend"),
    "ch06_a2_trial_light_arjun": (["flag_ch06_a1_solstice_visited"], ["flag_ch06_a2_trial_light", "flag_follower_arjun_unlocked"], 7, "trial_light"),
    "ch06_b1_polar_night_rival_and_mythic": (["flag_ch05_s06_sara_defeated"], ["flag_ch06_b1_polar_night_visited", "flag_mythic_shadow_captured"], 8, "settlement_9_rival"),
    "ch06_b2_trial_shadow_nadia": (["flag_ch06_b1_polar_night_visited"], ["flag_ch06_b2_trial_shadow", "flag_item_shadow_passage_coords", "flag_follower_nadia_unlocked"], 8, "trial_shadow"),
    "ch06_s05_boss_noah_test_2": (["flag_ch06_a2_trial_light", "flag_ch06_b2_trial_shadow"], ["flag_ch06_s05_noah_test2_done"], 7, "bh_battle_6_chairman_probe_2"),
    # Ch.07 — Singularity Dome finale
    "ch07_s01_antarctic_secret_passage": (["flag_ch06_s05_noah_test2_done", "flag_item_shadow_passage_coords"], ["flag_ch07_s01_dome_infiltrated"], 8, ""),
    "ch07_s02_phase1_outer_ring": (["flag_ch07_s01_dome_infiltrated"], ["flag_ch07_s02_phase1_cleared"], 8, "bh_battle_7_palace_phase_1"),
    "ch07_s03_phase2_inner_archive": (["flag_ch07_s02_phase1_cleared"], ["flag_ch07_s03_phase2_cleared"], 8, "bh_battle_8_palace_phase_2"),
    "ch07_s04_phase3_throne_reveal": (["flag_ch07_s03_phase2_cleared"], ["flag_ch07_s04_nox_revealed"], 8, "bh_battle_9_palace_phase_3_finale"),
    "ch07_s05_zero_recast_and_veil_fall": (["flag_ch07_s04_nox_revealed"], ["flag_ch07_s05_veil_shattered", "story_part1_cleared", "flag_follower_rival_unlocked"], 8, "rival_finale"),
    # Ch.08 — Part 2 NG+ prologue
    "ch08_s01_world_after_veil": (["story_part1_cleared"], ["flag_ch08_s01_world_tour_done"], -1, "ng_plus_unlock_intro"),
    "ch08_s02_cradle_sunrise_trio": (["flag_ch08_s01_world_tour_done"], ["flag_ch08_s02_cradle_sunrise_done"], -1, ""),
    "ch08_s03_homestead_slot1_pact": (["flag_ch08_s01_world_tour_done"], ["flag_ch08_s03_homestead1_done", "homestead_slot_1_unlocked"], -1, ""),
    # Ch.09 — Five leaders redemption
    "ch09_a1_evelyn_salvage_scrolls": (["flag_ch08_s01_world_tour_done"], ["flag_ch09_a1_scrolls_salvaged"], 2, ""),
    "ch09_a2_evelyn_ink_phantoms": (["flag_ch09_a1_scrolls_salvaged"], ["flag_ch09_a2_phantoms_cleared"], 2, ""),
    "ch09_a3_evelyn_broken_tide_truth": (["flag_ch09_a2_phantoms_cleared"], ["flag_ch09_a3_broken_tide_truth", "flag_follower_evelyn_unlocked"], 2, ""),
    "ch09_b1_barba_gravity_pylons": (["flag_ch08_s01_world_tour_done"], ["flag_ch09_b1_pylons_cleared"], 4, ""),
    "ch09_b2_barba_viraj_duel": (["flag_ch09_b1_pylons_cleared"], ["flag_ch09_b2_viraj_duel_done"], 4, ""),
    "ch09_b3_barba_leyline_restored": (["flag_ch09_b2_viraj_duel_done"], ["flag_ch09_b3_leyline_restored", "flag_follower_barba_unlocked"], 4, ""),
    "ch09_c1_baiye_wiretap_purge": (["flag_ch08_s01_world_tour_done"], ["flag_ch09_c1_wiretap_purged"], 1, ""),
    "ch09_c2_baiye_warning_grid": (["flag_ch09_c1_wiretap_purged"], ["flag_ch09_c2_warning_grid_live"], 1, ""),
    "ch09_c3_baiye_double_trial": (["flag_ch09_c2_warning_grid_live"], ["flag_ch09_c3_double_trial_done", "flag_follower_baiye_unlocked"], 1, ""),
    "ch09_d1_sara_lighthouse_rebuild": (["flag_ch08_s01_world_tour_done"], ["flag_ch09_d1_lighthouse_rebuilt"], 6, ""),
    "ch09_d2_sara_microplanet_clash": (["flag_ch09_d1_lighthouse_rebuilt"], ["flag_ch09_d2_microplanet_saved"], 6, ""),
    "ch09_d3_sara_escort_oath": (["flag_ch09_d2_microplanet_saved"], ["flag_ch09_d3_escort_oath_done", "flag_follower_sara_unlocked"], 6, ""),
    "ch09_e1_nox_homeworld_scar": (["flag_ch09_a3_broken_tide_truth"], ["flag_ch09_e1_homeworld_scar"], -1, ""),
    "ch09_e2_nox_zero_light_secret": (["flag_ch09_e1_homeworld_scar"], ["flag_ch09_e2_zero_light_secret"], -1, ""),
    # Ch.10 — Six mythics & Homestead slots 2/3
    "ch10_s01_second_pole_mythic": (["story_part1_cleared"], ["flag_ch10_s01_second_pole_captured"], -1, ""),
    "ch10_s02_roaming_wind_fire": (["story_part1_cleared"], ["flag_ch10_s02_wind_fire_captured"], -1, ""),
    "ch10_s03_roaming_mountain_forest": (["story_part1_cleared"], ["flag_ch10_s03_mountain_forest_captured", "flag_ch10_six_mythics_collected"], -1, ""),
    "ch10_s04_homestead_slot2_tidal": (["flag_ch10_s01_second_pole_captured"], ["flag_ch10_s04_homestead2_done", "homestead_slot_2_unlocked"], -1, ""),
    "ch10_s05_homestead_slot3_new_era": (["homestead_slot_2_unlocked"], ["flag_ch10_s05_homestead3_done", "homestead_slot_3_unlocked"], -1, ""),
    # Ch.11 — Art of War epilogue & Nox exhibition
    "ch11_s01_act1_six_pillars_ritual": (["flag_ch10_six_mythics_collected"], ["flag_ch11_s01_astrolabe_opened"], -1, ""),
    "ch11_s02_act2_art_of_war_trial": (["flag_ch11_s01_astrolabe_opened"], ["flag_ch11_s02_art_of_war_defeated", "flag_ch11_s03_art_of_war_captured"], -1, "mythic_art_of_war"),
    "ch11_s03_act3_new_horizon_epilogue": (["flag_ch11_s02_art_of_war_defeated"], ["flag_ch11_s03_epilogue_completed", "flag_ch11_s04_nox_invitation_ready"], -1, ""),
    "ch11_s04_nox_memorial_exhibition": (["flag_ch11_s04_nox_invitation_ready"], ["flag_ch11_s04_nox_exhibition_cleared", "flag_follower_nox_unlocked", "flag_story_100_percent_complete"], 8, ""),
    # Cross-chapter side quests
    "side_a_seafood_and_loom": (["flag_ch01_s01_shiomi_arrived"], ["flag_side_a_stage1_packed", "flag_side_a_stage2_whalebone_transit", "flag_side_a_completed"], 0, ""),
    "side_b_wall_tax_and_ore": (["flag_ch02_s01_andes_rival_met"], ["flag_side_b_stage1_stele_damaged", "flag_side_b_stage2_tax_forged", "flag_side_b_completed"], 2, ""),
    "side_c_wind_postman_cipher": (["flag_ch03_s01_windwatch_arrived"], ["flag_side_c_stage1_cipher_packed", "flag_side_c_stage2_window_crossed", "flag_side_c_completed"], 3, ""),
    "side_d_polar_watchers": (["flag_ch05_s06_sara_defeated"], ["flag_side_d_north_lamp_lit", "flag_side_d_south_tide_echoed", "flag_side_d_completed"], 7, ""),
    # Cross-chapter fate eggs
    "egg_01_licuiyun_vs_baiye": (["flag_ch07_s02_phase1_cleared"], ["flag_egg_01_licuiyun_baiye_seen"], 8, ""),
    "egg_02_viraj_vs_barba": (["flag_ch07_s03_phase2_cleared"], ["flag_egg_02_viraj_barba_seen"], 8, ""),
    "egg_03_dawit_vs_sara": (["flag_ch05_s06_sara_defeated"], ["flag_egg_03_ch05_triggered", "flag_egg_03_dawit_sara_seen"], 6, ""),
    "egg_04_nadia_at_dome": (["flag_ch07_s01_dome_infiltrated"], ["flag_egg_04_nadia_dome_seen"], 8, ""),
    "egg_05_former_foes_vs_nox": (["flag_ch11_s04_nox_invitation_ready"], ["flag_egg_05_rival_seen", "flag_egg_05_evelyn_seen", "flag_egg_05_barba_seen", "flag_egg_05_baiye_seen", "flag_egg_05_sara_seen"], 8, ""),
}


def load_registered_flags() -> set[str]:
    text = REGISTRY_DOC.read_text(encoding="utf-8").replace("\\_", "_")
    return set(REGISTRY_FLAG_RE.findall(text))


def unescape_md(text: str) -> str:
    text = (
        text.replace("\\_", "_")
        .replace("\\[", "[")
        .replace("\\]", "]")
        .replace("\\=", "=")
        .replace("\\*", "*")
        .replace("\\>", ">")
        .replace("\\#", "#")
        .replace("\\~", "~")
        .replace("\\-", "-")
        .replace("\\.", ".")
        .replace("\\!", "!")
    )
    return text


def strip_md_inline(text: str) -> str:
    text = text.replace("**", "")
    text = re.sub(r"(?<!\w)\*([^\n*]+?)\*(?!\w)", r"\1", text)
    text = text.replace("*", "")
    text = text.replace("`", "")
    return re.sub(r"[ \t]+", " ", text).strip()


def strip_quotes(text: str) -> str:
    s = text.strip()
    if len(s) >= 2 and s[0] == "「" and s[-1] == "」":
        return s[1:-1].strip()
    return s


def make_beat(
    kind: str,
    speaker: str = "",
    stage: str = "",
    text: str = "",
    variant_slot: str = "",
    variants: dict[str, dict[str, str]] | None = None,
    options: list[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    return {
        "kind": kind,
        "speaker": speaker,
        "stage": stage,
        "text": text,
        "variant_slot": variant_slot,
        "variants": variants or {},
        "options": options or [],
    }


def slot_from_anchor(anchor: str) -> str:
    if anchor == "PROTAGONIST":
        return "protagonist"
    if anchor == "FRIEND":
        return "friend"
    if anchor == "RIVAL":
        return "rival"
    if anchor == "COMPANION":
        return "companion"
    return ""


def parse_script_file(path: Path, registered_flags: set[str]) -> dict[str, Any]:
    raw_text = path.read_text(encoding="utf-8")
    norm_text = unescape_md(raw_text).replace("\r\n", "\n")
    lines = norm_text.split("\n")

    script_id = path.stem
    rel_path = path.relative_to(REPO_ROOT).as_posix()

    if "part2_ng_plus" in rel_path:
        part = "part2"
    elif script_id.startswith("side_"):
        part = "side"
    elif script_id.startswith("egg_"):
        part = "egg"
    else:
        part = "part1"

    code = script_id
    title = script_id
    chapter = path.parent.name

    body_start = 0
    for idx, raw_line in enumerate(lines):
        stripped = strip_md_inline(raw_line.strip())
        if not stripped:
            continue
        if idx == 0 or (stripped.startswith("#") and title == script_id):
            h = stripped.lstrip("#").strip()
            if "｜" in h:
                left, right = h.split("｜", 1)
                code = left.strip()
                title = right.strip()
            else:
                title = h
            body_start = idx + 1
            continue
        if stripped.startswith(("*", "-")) and "所屬大章" in stripped:
            m = re.search(r"所屬大章[：:]\s*(.+)$", stripped)
            if m:
                chapter = m.group(1).strip()
        if stripped == "---":
            body_start = idx + 1
            break
        if stripped.startswith("#") and "【" in stripped:
            body_start = idx
            break

    scenes: list[dict[str, Any]] = []
    cur_scene: dict[str, Any] | None = None
    cur_beat: dict[str, Any] | None = None
    cur_option: dict[str, Any] | None = None
    cur_choice_beat: dict[str, Any] | None = None
    in_narration_block = False
    in_monologue_block = False
    monologue_speaker = ""

    def ensure_scene(default_title: str = "演出") -> dict[str, Any]:
        nonlocal cur_scene
        if cur_scene is None:
            cur_scene = {"title": default_title, "beats": []}
            scenes.append(cur_scene)
        return cur_scene

    def append_beat(beat: dict[str, Any]) -> None:
        nonlocal cur_beat
        if cur_option is not None:
            cur_option["beats"].append(beat)
        else:
            ensure_scene()["beats"].append(beat)
        cur_beat = beat

    def close_choice() -> None:
        nonlocal cur_option, cur_choice_beat
        cur_option = None
        cur_choice_beat = None

    for line_no in range(body_start, len(lines)):
        raw_line = lines[line_no]
        for pat in RETIRED_PATTERNS:
            if pat.search(raw_line):
                raise ValueError(f"{rel_path}:{line_no + 1}: retired syntax matched: {raw_line}")

        stripped_raw = raw_line.strip()
        if not stripped_raw or stripped_raw == "---":
            in_narration_block = False
            in_monologue_block = False
            continue
        # Stray trailing list artifact in Google Docs exports (e.g. "1.")
        if re.fullmatch(r"\d+\.", stripped_raw):
            continue

        # Check blockquote
        is_quote = stripped_raw.startswith(">")
        work = stripped_raw.lstrip(">").strip()
        indent = len(raw_line) - len(raw_line.lstrip(" "))
        is_bullet = bool(re.match(r"^(?:[*\-]|\d+\.)\s+", work))
        if is_bullet:
            work = re.sub(r"^(?:[*\-]|\d+\.)\s+", "", work).strip()
        clean = strip_md_inline(work)
        if not clean:
            continue

        # Heading -> new scene (ignore pure sub-section markers like "## 一、..." unless we have no scene)
        if stripped_raw.startswith("#"):
            close_choice()
            in_narration_block = False
            in_monologue_block = False
            cur_beat = None
            heading_text = clean.lstrip("#").strip()
            if "【" in heading_text and "】" in heading_text:
                m = re.search(r"【([^】]+)】", heading_text)
                cur_scene = {"title": m.group(1).strip() if m else heading_text, "beats": []}
                scenes.append(cur_scene)
            elif cur_scene is None:
                cur_scene = {"title": heading_text, "beats": []}
                scenes.append(cur_scene)
            continue

        # Variant line ([葉澄汐差分] / [洛恩差分] / [雨森澄羽差分])
        vm = VARIANT_RE.match(clean)
        if vm:
            char_id = VARIANT_MAP[vm.group("name")]
            stage = (vm.group("stage") or "").strip()
            text = strip_quotes(vm.group("rest"))
            if cur_beat is None:
                append_beat(make_beat("dialogue", speaker="{PROTAGONIST}", variant_slot="protagonist"))
            elif cur_beat["kind"] == "choice" and cur_option is not None:
                opt_beat = make_beat("dialogue", speaker="{PROTAGONIST}", variant_slot="protagonist")
                cur_option["beats"].append(opt_beat)
                cur_beat = opt_beat
            # If the previous beat already has this variant key (e.g. a sibling speaker), start a new beat.
            if char_id in cur_beat["variants"]:
                append_beat(make_beat("dialogue", speaker=cur_beat["speaker"], variant_slot=cur_beat["variant_slot"]))
            cur_beat["variants"][char_id] = {"stage": stage, "text": text}
            if not cur_beat["variant_slot"]:
                # Infer slot from speaker if it's a ring placeholder.
                for tok, sname in (
                    ("{PROTAGONIST}", "protagonist"),
                    ("{FRIEND}", "friend"),
                    ("{RIVAL}", "rival"),
                    ("{COMPANION}", "companion"),
                ):
                    if tok in cur_beat["speaker"]:
                        cur_beat["variant_slot"] = sname
                        break
            continue

        # Choice option line (選項 A / 選項 B)
        cm = CHOICE_RE.match(clean)
        if cm:
            in_narration_block = False
            in_monologue_block = False
            label = (cm.group("label") or "").strip() or clean
            if cur_choice_beat is None:
                cur_choice_beat = make_beat("choice", text="選擇回應")
                cur_option = None
                ensure_scene()["beats"].append(cur_choice_beat)
            cur_option = {"label": label, "beats": []}
            cur_choice_beat["options"].append(cur_option)
            opt_beat = make_beat("dialogue", speaker="{PROTAGONIST}", variant_slot="protagonist")
            cur_option["beats"].append(opt_beat)
            cur_beat = opt_beat
            continue

        # Top-level (non-indented) anchor closes any open choice block
        if not is_bullet and not is_quote and indent == 0:
            close_choice()
        elif is_bullet and indent == 0 and not cm:
            close_choice()

        # Action / system line
        am = ACTION_RE.match(clean)
        if am:
            in_narration_block = False
            in_monologue_block = False
            close_choice()
            append_beat(make_beat("action", text=am.group("rest").strip()))
            continue

        # Narration header
        nm = NARRATION_HDR_RE.match(clean)
        if nm:
            in_narration_block = True
            in_monologue_block = False
            rest = nm.group("rest").strip()
            if rest:
                append_beat(make_beat("narration", text=rest))
            else:
                cur_beat = make_beat("narration")
                ensure_scene()["beats"].append(cur_beat)
            continue

        # Monologue header
        mm = MONOLOGUE_HDR_RE.match(clean)
        if mm:
            in_narration_block = False
            in_monologue_block = True
            monologue_speaker = (mm.group("speaker") or "{PROTAGONIST}").strip()
            stage = (mm.group("stage") or "").strip()
            rest = strip_quotes(mm.group("rest"))
            slot = ""
            for tok, sname in (("{PROTAGONIST}", "protagonist"), ("{FRIEND}", "friend"), ("{RIVAL}", "rival"), ("{COMPANION}", "companion")):
                if tok in monologue_speaker:
                    slot = sname
                    break
            b = make_beat("monologue", speaker=monologue_speaker, stage=stage, text=rest, variant_slot=slot)
            append_beat(b)
            continue

        # Continuation lines for narration / monologue blocks
        if in_narration_block and cur_beat is not None and cur_beat["kind"] == "narration" and not is_bullet:
            cur_beat["text"] = f"{cur_beat['text']}\n{clean}".strip() if cur_beat["text"] else clean
            continue
        if in_monologue_block and cur_beat is not None and cur_beat["kind"] == "monologue" and not is_bullet:
            piece = strip_quotes(clean)
            cur_beat["text"] = f"{cur_beat['text']}\n{piece}".strip() if cur_beat["text"] else piece
            continue

        # Slot anchor line: {PROTAGONIST} / {FRIEND} / {RIVAL} / {COMPANION}
        sam = SLOT_ANCHOR_RE.match(clean)
        if sam and (is_bullet or indent <= 2):
            in_narration_block = False
            in_monologue_block = False
            slot_name = sam.group("slot")
            stage = (sam.group("stage") or "").strip()
            rest = strip_quotes(sam.group("rest") or "")
            speaker = "{" + slot_name + "}"
            if sam.group("slot2"):
                speaker += f" 與 {{{sam.group('slot2')}}}"
            append_beat(make_beat("dialogue", speaker=speaker, stage=stage, text=rest, variant_slot=slot_from_anchor(slot_name)))
            continue

        # Indented continuation quote for previous dialogue beat (e.g., speaker on line N, 「...」 on line N+1)
        if not is_bullet and cur_beat is not None and cur_beat["kind"] == "dialogue" and not cur_beat["text"] and not cur_beat["variants"] and ("「" in clean or indent >= 2):
            cur_beat["text"] = strip_quotes(clean)
            continue

        # Named speaker with colon
        sm = SPEAKER_RE.match(clean)
        if sm and is_bullet:
            speaker = sm.group("speaker").strip()
            if speaker.startswith(("若 ", "標記 ", "任務推進", "寫入 ", "解鎖 ")):
                in_narration_block = False
                in_monologue_block = False
                append_beat(make_beat("action", text=clean))
                continue
            in_narration_block = False
            in_monologue_block = False
            stage = (sm.group("stage") or "").strip()
            rest = strip_quotes(sm.group("rest"))
            slot = ""
            if "{PROTAGONIST}" in speaker:
                slot = "protagonist"
            elif "{FRIEND}" in speaker:
                slot = "friend"
            elif "{RIVAL}" in speaker:
                slot = "rival"
            elif "{COMPANION}" in speaker:
                slot = "companion"
            append_beat(make_beat("dialogue", speaker=speaker, stage=stage, text=rest, variant_slot=slot))
            continue

        # Named speaker bullet without colon (variants follow on next lines)
        snm = SPEAKER_NO_COLON_RE.match(clean)
        if snm and is_bullet:
            in_narration_block = False
            in_monologue_block = False
            speaker = snm.group("speaker").strip()
            stage = (snm.group("stage") or "").strip()
            slot = ""
            if "{PROTAGONIST}" in speaker:
                slot = "protagonist"
            elif "{FRIEND}" in speaker:
                slot = "friend"
            elif "{RIVAL}" in speaker:
                slot = "rival"
            elif "{COMPANION}" in speaker:
                slot = "companion"
            append_beat(make_beat("dialogue", speaker=speaker, stage=stage, variant_slot=slot))
            continue

        # Branch marker (e.g. [分支 A｜若玩家獲勝])
        if clean.startswith("[分支"):
            in_narration_block = False
            in_monologue_block = False
            append_beat(make_beat("action", text=clean.strip("[]")))
            continue

        # Default fallback: narration paragraph (preserves all prose without silent drops)
        if is_quote or not is_bullet:
            append_beat(make_beat("narration", text=clean))
        else:
            append_beat(make_beat("action", text=clean))

    # Drop empty scenes/beats (e.g. placeholder narration headers with no body)
    cleaned_scenes: list[dict[str, Any]] = []
    for scene in scenes:
        beats = []
        for b in scene["beats"]:
            if b["kind"] == "choice":
                opts = [o for o in b["options"] if o["beats"]]
                if opts:
                    b["options"] = opts
                    beats.append(b)
            elif b["text"] or b["variants"]:
                beats.append(b)
        if beats:
            cleaned_scenes.append({"title": scene["title"], "beats": beats})

    if not cleaned_scenes:
        raise ValueError(f"{rel_path}: produced zero scenes/beats")

    if script_id not in SCRIPT_META:
        raise KeyError(f"{rel_path}: missing SCRIPT_META entry for '{script_id}'")
    req_flags, comp_flags, anchor_settlement, legacy_event_id = SCRIPT_META[script_id]

    for flag in req_flags + comp_flags:
        if flag not in registered_flags:
            raise ValueError(f"{rel_path}: unregistered flag '{flag}'")

    return {
        "id": script_id,
        "code": code,
        "chapter": chapter,
        "part": part,
        "title": title,
        "source_path": rel_path,
        "anchor_settlement": anchor_settlement,
        "legacy_event_id": legacy_event_id,
        "required_flags": req_flags,
        "completion_flags": comp_flags,
        "scenes": cleaned_scenes,
    }


def compile_all() -> dict[str, Any]:
    registered_flags = load_registered_flags()
    mds = sorted(
        p for p in CHAPTERS_DIR.rglob("*.md")
        if p.name not in ("CHAPTER.md", "CROSS_CHAPTER_INDEX.md")
    )
    if len(mds) != 78:
        raise ValueError(f"Expected 78 L2 scripts under {CHAPTERS_DIR}, found {len(mds)}")

    scripts = [parse_script_file(p, registered_flags) for p in mds]
    return {"schema_version": 1, "scripts": scripts}


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="Verify outputs match compiled scripts without writing.")
    args = parser.parse_args(argv)

    catalog = compile_all()
    payload = json.dumps(catalog, ensure_ascii=False, indent=2) + "\n"

    total_scenes = sum(len(s["scenes"]) for s in catalog["scripts"])
    total_beats = sum(len(sc["beats"]) for s in catalog["scripts"] for sc in s["scenes"])
    total_variants = sum(
        len(b["variants"])
        for s in catalog["scripts"]
        for sc in s["scenes"]
        for b in sc["beats"]
    )
    total_variants += sum(
        len(ob["variants"])
        for s in catalog["scripts"]
        for sc in s["scenes"]
        for b in sc["beats"]
        for o in b["options"]
        for ob in o["beats"]
    )

    if args.check:
        for target in (OUT_DATA, OUT_RESOURCES):
            if not target.exists():
                print(f"MISSING: {target}", file=sys.stderr)
                return 1
            if target.read_text(encoding="utf-8") != payload:
                print(f"STALE: {target}", file=sys.stderr)
                return 1
        print(f"OK: 78 scripts, {total_scenes} scenes, {total_beats} beats, {total_variants} variants verified.")
        return 0

    OUT_DATA.parent.mkdir(parents=True, exist_ok=True)
    OUT_RESOURCES.parent.mkdir(parents=True, exist_ok=True)
    OUT_DATA.write_text(payload, encoding="utf-8")
    OUT_RESOURCES.write_text(payload, encoding="utf-8")
    print(f"WROTE: 78 scripts, {total_scenes} scenes, {total_beats} beats, {total_variants} variants -> {OUT_DATA.relative_to(REPO_ROOT)} & {OUT_RESOURCES.relative_to(REPO_ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
