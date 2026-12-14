"""Unit & acceptance tests for tools/audit_catalog_l10n.py.

Compatible with both pytest and unittest:
    pytest tools/tests/test_audit_catalog_l10n.py
    python3 -m unittest discover -s tools/tests -p "test_audit_catalog_l10n.py"
"""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path

# Support running from either tools/tests/ or a standalone patch directory
_HERE = Path(__file__).resolve().parent
for _candidate in (_HERE, _HERE.parent, _HERE.parents[1] / "tools"):
    if (_candidate / "audit_catalog_l10n.py").exists():
        if str(_candidate) not in sys.path:
            sys.path.insert(0, str(_candidate))
        break

import audit_catalog_l10n as audit  # noqa: E402


class TestAuditCatalogL10n(unittest.TestCase):
    def _write_json(self, path: Path, payload: object) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")

    def test_load_retired_ids_ignores_comments_and_blanks(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp) / "retired-ids.txt"
            p.write_text(
                "# Header comment\n\n"
                "thunder_chain_needle\n"
                "line_fire_runefox # inline comment\n"
                "   \n"
                "wood_vine_grapple\n",
                encoding="utf-8",
            )
            ids = audit.load_retired_ids(p)
            self.assertEqual(
                ids, {"thunder_chain_needle", "line_fire_runefox", "wood_vine_grapple"}
            )
            self.assertEqual(audit.load_retired_ids(Path(tmp) / "missing.txt"), set())

    def test_extract_localized_field_supports_flat_dict_l10n_and_nested(self) -> None:
        flat_rec = {"name_zh": "星焰狐", "name_en": "Starfox", "name_ja": "ホシギツネ"}
        self.assertEqual(audit.extract_localized_field(flat_rec, "name", "zh-TW")[0], "星焰狐")
        self.assertEqual(audit.extract_localized_field(flat_rec, "name", "en")[0], "Starfox")
        self.assertEqual(audit.extract_localized_field(flat_rec, "name", "ja")[0], "ホシギツネ")

        dict_rec = {"name": {"zh-Hant": "潮汐史萊姆", "en-US": "Tide Slime", "ja-JP": "タイドスライム"}}
        self.assertEqual(audit.extract_localized_field(dict_rec, "name", "zh-TW")[0], "潮汐史萊姆")
        self.assertEqual(audit.extract_localized_field(dict_rec, "name", "en")[0], "Tide Slime")
        self.assertEqual(audit.extract_localized_field(dict_rec, "name", "ja")[0], "タイドスライム")

        l10n_rec = {
            "l10n": {
                "zh-TW": {"description": "水屬性幼體"},
                "en": {"description": "Water juvenile"},
                "ja": {"description": "水属性の幼体"},
            }
        }
        self.assertEqual(audit.extract_localized_field(l10n_rec, "description", "zh-TW")[0], "水屬性幼體")
        self.assertEqual(audit.extract_localized_field(l10n_rec, "description", "en")[0], "Water juvenile")
        self.assertEqual(audit.extract_localized_field(l10n_rec, "description", "ja")[0], "水属性の幼体")

        nested_rec = {"concept": {"name_zh": "微露凝膠水滴", "name_en": None}}
        self.assertEqual(
            audit.extract_localized_field(nested_rec, "name", "zh-TW", ("concept",))[0],
            "微露凝膠水滴",
        )
        self.assertIsNone(
            audit.extract_localized_field(nested_rec, "name", "en", ("concept",))[0]
        )

    def test_clean_trilingual_catalog_has_zero_issues(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "_catalog"
            retired = Path(tmp) / "retired-ids.txt"
            retired.write_text("line_fire_runefox\n", encoding="utf-8")

            self._write_json(
                root / "creatures" / "sample--creatures.json",
                [
                    {
                        "id": "sun_solpip_fox",
                        "line_id": "starter_sun_line",
                        "l10n": {
                            "name": {"zh-TW": "陽焰幼狐", "en": "Solpip Fox", "ja": "ソルピップ"},
                            "description": {
                                "zh-TW": "沐浴日光的幼狐。",
                                "en": "A sunlit fox cub.",
                                "ja": "陽光を浴びる子狐。",
                            },
                        },
                    }
                ],
            )
            self._write_json(
                root / "moves" / "sample--moves.json",
                [
                    {
                        "id": "fire_spark_jab",
                        "name": {"zh-TW": "火星突刺", "en": "Spark Jab", "ja": "スパークジャブ"},
                        "description": {
                            "zh-TW": "高速火屬性近戰攻擊。",
                            "en": "A quick fire melee strike.",
                            "ja": "素早い炎の近接攻撃。",
                        },
                    }
                ],
            )
            self._write_json(
                root / "relations" / "sample--edges.json",
                [
                    {
                        "a": "sun_solpip_fox",
                        "b": "moon_umbraboa_serpent",
                        "kind": "rival",
                        "note_zh": "日與月互相制衡。",
                        "note_en": "Sun and moon counterbalance each other.",
                        "note_ja": "太陽と月は互いに均衡を保つ。",
                    }
                ],
            )
            self._write_json(
                root / "character-creature-links.json",
                {
                    "trial_wardens": [
                        {
                            "character_id": "warden_01",
                            "name_zh": "熔爐守望者",
                            "name_en": "Furnace Warden",
                            "name_ja": "溶炉の番人",
                        }
                    ],
                    "field_utility_quests": [],
                    "side_field_utility_quests": [],
                },
            )

            report = audit.audit_catalog(root, retired)
            self.assertEqual(report["summary"]["total_files"], 4)
            self.assertEqual(report["summary"]["total_records"], 4)
            self.assertEqual(report["summary"]["total_issues"], 0)
            for loc in audit.LOCALES:
                self.assertEqual(report["summary"]["locale_coverage"][loc]["pct"], 100.0)

            json_out = Path(tmp) / "out.json"
            md_out = Path(tmp) / "out.md"
            rc = audit.main(
                [
                    "--catalog",
                    str(root),
                    "--retired-ids",
                    str(retired),
                    "--json-out",
                    str(json_out),
                    "--md-out",
                    str(md_out),
                    "--fail-on-issues",
                ]
            )
            self.assertEqual(rc, 0)
            self.assertTrue(json_out.exists())
            self.assertTrue(md_out.exists())

    def test_detects_missing_locales_empty_placeholders_and_retired_ids(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "_catalog"
            retired = Path(tmp) / "retired-ids.txt"
            retired.write_text(
                "line_fire_runefox\nthunder_chain_needle\n", encoding="utf-8"
            )

            self._write_json(
                root / "creatures" / "bad--creatures.json",
                [
                    {
                        "id": "fire_test_01",
                        "line_id": "line_fire_runefox",
                        "signature_move": "thunder_chain_needle",
                        "concept": {
                            "name_zh": "   ",
                            "name_en": "TODO fire fox",
                            "stage_look": "待補外觀描述",
                        },
                    }
                ],
            )
            self._write_json(
                root / "moves" / "bad--moves.json",
                [{"id": "move_test_01"}],
            )
            self._write_json(
                root / "relations" / "bad--edges.json",
                [{"a": "x", "b": "y", "kind": "ally", "note": "TBD relation"}],
            )
            self._write_json(
                root / "character-creature-links.json",
                {
                    "trial_wardens": [{"character_id": "w1"}],
                    "field_utility_quests": [{"character_id": "q1", "name_zh": "角色一"}],
                    "side_field_utility_quests": [
                        {
                            "character_id": "sq1",
                            "name_zh": "支線角色",
                            "name_en": "Side NPC",
                            "quest_name_zh": "任務名",
                            "quest_goal_zh": "任務目標",
                        }
                    ],
                },
            )

            report = audit.audit_catalog(root, retired)
            codes = report["summary"]["issues_by_code"]
            self.assertGreaterEqual(codes.get("retired_id_residual", 0), 2)
            self.assertGreaterEqual(codes.get("empty_string", 0), 1)
            self.assertGreaterEqual(codes.get("placeholder_text", 0), 3)
            self.assertGreater(codes.get("missing_locale_name", 0), 0)
            self.assertGreater(codes.get("missing_locale_description", 0), 0)
            self.assertGreater(codes.get("missing_locale_quest_text", 0), 0)
            self.assertGreater(codes.get("missing_locale_relation_note", 0), 0)
            self.assertGreater(codes.get("unexternalized_prose", 0), 0)

            md = audit.render_markdown_summary(report)
            self.assertIn("retired_id_residual", md)
            self.assertIn("P0", md)

            rc_err = audit.main(
                [
                    "--catalog",
                    str(root),
                    "--retired-ids",
                    str(retired),
                    "--json-out",
                    str(Path(tmp) / "bad.json"),
                    "--fail-on-error",
                ]
            )
            self.assertEqual(rc_err, 1)

    def test_malformed_json_reports_invalid_json_without_crashing(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "_catalog"
            bad_file = root / "moves" / "corrupt.json"
            bad_file.parent.mkdir(parents=True, exist_ok=True)
            bad_file.write_text("{not valid json", encoding="utf-8")

            report = audit.audit_catalog(root, None)
            self.assertEqual(report["summary"]["issues_by_code"].get("invalid_json"), 1)

    def test_external_l10n_dir_achieves_full_trilingual_coverage_and_backward_compat(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "_catalog"
            l10n_dir = Path(tmp) / "l10n"
            retired = Path(tmp) / "retired-ids.txt"
            retired.write_text("line_fire_runefox\n", encoding="utf-8")

            # Raw catalog records without inline ja/en fields or inline descriptions
            self._write_json(
                root / "creatures" / "sample--creatures.json",
                [
                    {
                        "id": "sun_solpip_fox",
                        "concept": {
                            "name_zh": "陽焰幼狐",
                            "name_en": "Solpip Fox",
                            "stage_look": "披著淡金火毛的小狐狸。",
                        },
                    }
                ],
            )
            self._write_json(
                root / "moves" / "sample--moves.json",
                [{"id": "fire_spark_jab", "element": "fire"}],
            )
            self._write_json(
                root / "relations" / "sample--edges.json",
                [
                    {
                        "a": "sun_solpip_fox",
                        "b": "moon_umbraboa_serpent",
                        "kind": "rival",
                        "note": "日與月互相制衡。",
                    }
                ],
            )
            self._write_json(
                root / "character-creature-links.json",
                {
                    "trial_wardens": [{"character_id": "warden_01"}],
                    "field_utility_quests": [
                        {"character_id": "guide_01", "name_zh": "引路人"}
                    ],
                    "side_field_utility_quests": [
                        {
                            "character_id": "npc_01",
                            "name_zh": "林間採藥師",
                            "name_en": "Forest Herbalist",
                            "quest_name_zh": "採集月露草",
                            "quest_goal_zh": "採集三株月露草交給採藥師。",
                        }
                    ],
                },
            )

            # Without --l10n-dir, missing locales & unexternalized prose must still be reported
            baseline = audit.audit_catalog(root, retired)
            self.assertGreater(baseline["summary"]["total_issues"], 0)
            self.assertLess(baseline["summary"]["locale_coverage"]["ja"]["pct"], 100.0)
            self.assertGreater(
                baseline["summary"]["issues_by_code"].get("unexternalized_prose", 0), 0
            )

            # Populate external l10n tables for all 4 categories x 3 locales
            self._write_json(
                l10n_dir / "creatures.zh-TW.json",
                {"sun_solpip_fox": {"name": "陽焰幼狐", "description": "沐浴日光的幼狐。"}},
            )
            self._write_json(
                l10n_dir / "creatures.en.json",
                {"sun_solpip_fox": {"name": "Solpip Fox", "description": "A sunlit fox cub."}},
            )
            self._write_json(
                l10n_dir / "creatures.ja.json",
                {"sun_solpip_fox": {"name": "ソルピップ", "description": "陽光を浴びる子狐。"}},
            )
            self._write_json(
                l10n_dir / "moves.zh-TW.json",
                {"fire_spark_jab": {"name": "火星突刺", "description": "高速火屬性近戰攻擊。"}},
            )
            self._write_json(
                l10n_dir / "moves.en.json",
                {"fire_spark_jab": {"name": "Spark Jab", "description": "A quick fire melee strike."}},
            )
            self._write_json(
                l10n_dir / "moves.ja.json",
                {"fire_spark_jab": {"name": "スパークジャブ", "description": "素早い炎の近接攻撃。"}},
            )
            edge_key = "sun_solpip_fox--rival--moon_umbraboa_serpent"
            self._write_json(
                l10n_dir / "relations.zh-TW.json",
                {edge_key: {"note": "日與月互相制衡。"}},
            )
            self._write_json(
                l10n_dir / "relations.en.json",
                {edge_key: {"note": "Sun and moon counterbalance each other."}},
            )
            self._write_json(
                l10n_dir / "relations.ja.json",
                {edge_key: {"note": "太陽と月は互いに均衡を保つ。"}},
            )
            self._write_json(
                l10n_dir / "characters.zh-TW.json",
                {
                    "warden_01": {"name": "熔爐守望者", "title": "試煉守門人"},
                    "guide_01": {"name": "引路人", "title": "地圖引導者"},
                    "npc_01": {
                        "name": "林間採藥師",
                        "title": "支線委託人",
                        "quest_name": "採集月露草",
                        "quest_goal": "採集三株月露草交給採藥師。",
                    },
                },
            )
            self._write_json(
                l10n_dir / "characters.en.json",
                {
                    "warden_01": {"name": "Furnace Warden", "title": "Trial Keeper"},
                    "guide_01": {"name": "Pathfinder", "title": "Field Guide"},
                    "npc_01": {
                        "name": "Forest Herbalist",
                        "title": "Side Quest Client",
                        "quest_name": "Gather Moondew",
                        "quest_goal": "Collect three Moondew herbs for the herbalist.",
                    },
                },
            )
            self._write_json(
                l10n_dir / "characters.ja.json",
                {
                    "warden_01": {"name": "溶炉の番人", "title": "試練の番人"},
                    "guide_01": {"name": "道案内人", "title": "フィールド案内人"},
                    "npc_01": {
                        "name": "森の薬草師",
                        "title": "サブ依頼主",
                        "quest_name": "月露草の採取",
                        "quest_goal": "月露草を三株集めて薬草師に渡す。",
                    },
                },
            )

            report = audit.audit_catalog(root, retired, l10n_dir=l10n_dir)
            self.assertEqual(report["summary"]["total_issues"], 0)
            self.assertEqual(report["l10n_dir"], str(l10n_dir))
            for loc in audit.LOCALES:
                self.assertEqual(report["summary"]["locale_coverage"][loc]["pct"], 100.0)

            json_out = Path(tmp) / "re_audit.json"
            rc = audit.main(
                [
                    "--catalog",
                    str(root),
                    "--l10n-dir",
                    str(l10n_dir),
                    "--retired-ids",
                    str(retired),
                    "--fail-on-error",
                    "--fail-on-issues",
                    "--json-out",
                    str(json_out),
                ]
            )
            self.assertEqual(rc, 0)
            self.assertTrue(json_out.exists())

    def test_external_l10n_dir_detects_empty_placeholder_retired_id_and_missing_dir(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "_catalog"
            l10n_dir = Path(tmp) / "l10n"
            retired = Path(tmp) / "retired-ids.txt"
            retired.write_text("line_fire_runefox\n", encoding="utf-8")

            self._write_json(
                root / "moves" / "sample--moves.json",
                [{"id": "fire_spark_jab"}],
            )
            self._write_json(
                l10n_dir / "moves.zh-TW.json",
                {"fire_spark_jab": {"name": "   ", "description": "待補說明"}},
            )
            self._write_json(
                l10n_dir / "moves.en.json",
                {"fire_spark_jab": {"name": "Spark Jab", "description": "Uses line_fire_runefox."}},
            )
            self._write_json(
                l10n_dir / "moves.ja.json",
                {"fire_spark_jab": {"name": "TODO", "description": "素早い炎の攻撃。"}},
            )

            report = audit.audit_catalog(root, retired, l10n_dir=l10n_dir)
            codes = report["summary"]["issues_by_code"]
            self.assertGreaterEqual(codes.get("empty_string", 0), 1)
            self.assertGreaterEqual(codes.get("placeholder_text", 0), 2)
            self.assertGreaterEqual(codes.get("retired_id_residual", 0), 1)

            rc_fail = audit.main(
                [
                    "--catalog",
                    str(root),
                    "--l10n-dir",
                    str(l10n_dir),
                    "--retired-ids",
                    str(retired),
                    "--fail-on-error",
                ]
            )
            self.assertEqual(rc_fail, 1)

            rc_missing_dir = audit.main(
                [
                    "--catalog",
                    str(root),
                    "--l10n-dir",
                    str(Path(tmp) / "nonexistent_l10n"),
                ]
            )
            self.assertEqual(rc_missing_dir, 2)


if __name__ == "__main__":
    unittest.main()
