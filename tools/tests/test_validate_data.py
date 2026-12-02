"""Acceptance tests for tools/validate_data.py against Data/_incoming/p0-05-samples.

Run: python -m unittest discover -s tools/tests
Each invalid fixture is overlaid onto a copy of the valid set so cross-file checks
(dangling refs, edge endpoints) have real context, mirroring how a batch lands in Data/.
"""
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "tools"))
import validate_data  # noqa: E402

SAMPLES = REPO / "Data" / "_incoming" / "p0-05-samples"
SCHEMAS = REPO / "Data" / "schemas"

# fixture → (expected code, pointer prefix the error must point at)
EXPECTED = {
    "creatures/dangling_signature_move.json": ("dangling_ref", "/0/signature_move"),
    "creatures/evolves_to_on_adult.json": ("schema", "/0/evolves_to"),
    "creatures/mastery_too_many.json": ("mastery_count", "/0/mastery"),
    "creatures/missing_resist_key.json": ("schema", "/0/resist"),
    "moves/bad_id_case.json": ("schema", "/0/id"),
    "moves/field_missing_duration.json": ("schema", "/0"),
    "moves/float_number.json": ("float_literal", ""),
    "moves/unknown_element.json": ("schema", "/0/element"),
    "relations/edge_wrong_order.json": ("edge_order", "/0"),
    "traits/unknown_trigger.json": ("schema", "/0/trigger/type"),
    "traits/effect_bad_params.json": ("schema", "/0/effects/0/params/element"),
    "traits/heal_max_stacks.json": ("schema", "/0/effects/0"),
    "characters/missing_vessel.json": ("schema", "/0"),
    "env-materials/dangling_substance.json": ("dangling_ref", "/buildings/0/composition/0/substance"),
    "env-materials/building_duplicate.json": ("building_duplicate", "/buildings/1/kind"),
    "env-materials/ground_element_mismatch.json": ("ground_element_mismatch", "/ground_materials/metal"),
    "env-materials/element_without_source.json": ("element_without_source", "/substances"),
    "env-materials/drop_cap_below_base.json": ("drop_cap_below_base", "/drops/material"),
    "env-materials/substance_element_shadow.json": ("schema", "/substances/1/element"),
}


class ValidSamples(unittest.TestCase):
    def test_valid_set_has_no_findings(self):
        findings = validate_data.validate(SAMPLES / "valid", SCHEMAS)
        self.assertEqual([], [str(f) for f in findings])

    def test_every_invalid_fixture_is_covered(self):
        on_disk = {p.relative_to(SAMPLES / "invalid").as_posix() for p in (SAMPLES / "invalid").rglob("*.json")}
        self.assertEqual(set(EXPECTED), on_disk)


class InvalidSamples(unittest.TestCase):
    def _run_overlay(self, rel: str):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "data"
            shutil.copytree(SAMPLES / "valid", root)
            dest = root / rel
            dest.parent.mkdir(parents=True, exist_ok=True)
            if dest.parent.name == "env-materials":
                for existing in dest.parent.glob("*.json"):
                    existing.unlink()
            shutil.copy(SAMPLES / "invalid" / rel, dest)
            return validate_data.validate(root, SCHEMAS)

    def test_each_invalid_fixture_reports_its_defect(self):
        for rel, (code, pointer) in EXPECTED.items():
            with self.subTest(fixture=rel):
                findings = self._run_overlay(rel)
                hits = [f for f in findings if f.level == "error" and f.file == rel
                        and f.code == code and f.pointer.startswith(pointer)]
                self.assertTrue(hits, f"expected [{code}] at {pointer}; got:\n" + "\n".join(map(str, findings)))
                # Readable: names the file and a JSON pointer, not a raw validator dump.
                self.assertIn(rel, str(hits[0]))
                self.assertLess(len(hits[0].message), 200)


class CrossFileRules(unittest.TestCase):
    def _write(self, root: Path, rel: str, text: str):
        p = root / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(text, encoding="utf-8")

    def _with_valid(self, extra: dict[str, str], retired: str | None = None):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "data"
            shutil.copytree(SAMPLES / "valid", root)
            for rel, text in extra.items():
                self._write(root, rel, text)
            retired_path = None
            if retired is not None:
                retired_path = Path(tmp) / "retired-ids.txt"
                retired_path.write_text(retired, encoding="utf-8")
            return validate_data.validate(root, SCHEMAS, retired_path)

    def codes(self, findings):
        return {f.code for f in findings}

    def test_duplicate_id_across_kinds(self):
        dup = '[{"id":"sample_ember_strike","trigger":{"type":"on_spawn"},"effects":[{"type":"noop"}]}]'
        self.assertIn("duplicate_id", self.codes(self._with_valid({"traits/dup.json": dup})))

    def test_duplicate_json_key(self):
        self.assertIn("duplicate_key", self.codes(self._with_valid({"traits/k.json": '[{"id":"x_a","id":"x_b"}]'})))

    def test_parse_error_is_reported_not_raised(self):
        self.assertIn("parse_error", self.codes(self._with_valid({"moves/broken.json": "[{"})))

    def test_nonstandard_json_constants_are_rejected_in_open_concept_fields(self):
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        for value in (float("nan"), float("inf"), float("-inf")):
            with self.subTest(value=value):
                creatures[0]["concept"]["invalid_number"] = value
                findings = self._with_valid({"creatures/creatures.json": json.dumps(creatures)})
                self.assertIn("parse_error", self.codes(findings))

    def test_null_documents_report_root_schema_errors_for_every_kind(self):
        relatives = [f"{kind}/null.json" for kind in validate_data.KINDS]
        relatives.append("env-materials/env-materials.json")
        for relative in relatives:
            with self.subTest(relative=relative):
                findings = self._with_valid({relative: "null"})
                self.assertTrue(any(f.code == "schema" and f.file == relative and f.pointer == "" for f in findings))

    def test_wrong_type_evolution_fields_preserve_schema_and_cross_ref_findings(self):
        for field in ("stage", "materials"):
            for value in (None, True, 1, "invalid", {}, []):
                if field == "materials" and isinstance(value, list):
                    continue
                with self.subTest(field=field, value=value):
                    creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
                    parent = creatures[0] if field == "stage" else creatures[0]["evolution"]
                    parent[field] = value
                    creatures[0]["signature_move"] = "missing_move"
                    findings = self._with_valid({"creatures/creatures.json": json.dumps(creatures)})
                    self.assertIn("schema", self.codes(findings))
                    self.assertTrue(any(f.code == "dangling_ref" and f.pointer == "/0/signature_move" for f in findings))

    def test_wrong_type_food_ingredients_preserve_schema_and_other_findings(self):
        for value in (None, True, 1, "invalid", {}):
            with self.subTest(value=value):
                foods = [
                    {"id": "invalid_food", "ingredients": value},
                    {"id": "dangling_food", "ingredients": [{"ingredient_id": "missing_ingredient", "qty": 1}]},
                ]
                findings = self._with_valid({"foods/invalid.json": json.dumps(foods)})
                self.assertTrue(any(f.code == "schema" and f.pointer == "/0/ingredients" for f in findings))
                self.assertTrue(any(f.code == "dangling_ref" and f.pointer == "/1/ingredients/0/ingredient_id" for f in findings))

    def test_egg_outcomes_must_be_known_juvenile_creatures_listed_once(self):
        ok = [{"id": "egg_ok", "outcomes": [{"species": "sample_fox_cub", "weight": 2}]}]
        self.assertEqual(self.codes(self._with_valid({"eggs/ok.json": json.dumps(ok)})), set())
        cases = {
            "dangling_ref": [{"species": "sample_zz_ghost", "weight": 1}],
            "egg_outcome_stage": [{"species": "sample_fox_beast", "weight": 1}],
            "egg_outcome_duplicate": [{"species": "sample_fox_cub", "weight": 1}, {"species": "sample_fox_cub", "weight": 1}],
            "schema": [{"species": "sample_fox_cub", "weight": 0}],
        }
        for code, outcomes in cases.items():
            with self.subTest(code=code):
                egg = [{"id": "egg_bad", "outcomes": outcomes}]
                self.assertIn(code, self.codes(self._with_valid({"eggs/bad.json": json.dumps(egg)})))

    def test_retired_id(self):
        self.assertIn("retired_id", self.codes(self._with_valid({}, retired="# header\nsample_fox_cub\n")))

    def test_duplicate_edge_in_other_file(self):
        edge = '[{"a":"sample_fox_beast","b":"sample_fox_cub","kind":"mentor"}]'
        self.assertIn("edge_duplicate", self.codes(self._with_valid({"relations/more.json": edge})))

    def test_edge_to_unknown_creature(self):
        edge = '[{"a":"sample_fox_cub","b":"sample_zz_ghost","kind":"mentor"}]'
        self.assertIn("dangling_ref", self.codes(self._with_valid({"relations/more.json": edge})))

    def test_edge_kind_outside_enum(self):
        edge = '[{"a":"sample_fox_cub","b":"sample_fox_lord","kind":"friends"}]'
        self.assertIn("schema", self.codes(self._with_valid({"relations/more.json": edge})))

    def test_trait_heal_needs_event_trigger_and_effects_are_bounded(self):
        # SOL P2-09 E4: these were schema-valid but rejected by EffectBook.
        heal = '{"type":"heal_percent_max_hp","params":{"percent":10}}'
        mod = '{"type":"mastery_mod","params":{"element":"fire","delta":5}}'

        def trait(trigger, effects):
            return '[{"id":"sample_extra_trait","star":1,"trigger":' + trigger + ',"effects":[' + ",".join(effects) + ']}]'

        for trigger in ('{"type":"always"}', '{"type":"on_hp_below","params":{"percent":30}}',
                        '{"type":"on_hp_above","params":{"percent":30}}'):
            findings = self._with_valid({"traits/extra.json": trait(trigger, [heal])})
            self.assertTrue(any("event trigger" in f.message for f in findings), trigger)
        summon = '{"type":"on_summon","params":{"duration_ms":1000}}'
        self.assertEqual([], self._with_valid({"traits/extra.json": trait(summon, [heal])}))
        self.assertEqual([], self._with_valid({"traits/extra.json": trait(summon, [mod] * 8)}))
        self.assertIn("schema", self.codes(self._with_valid({"traits/extra.json": trait(summon, [mod] * 9)})))

    def test_hp_cross_below_is_an_event_trigger_with_percent_and_duration(self):
        # Q-C18 (user decision 2026-11-07): the heal-on-threshold traits use this event trigger.
        heal = '{"type":"heal_percent_max_hp","params":{"percent":12}}'

        def trait(params):
            return ('[{"id":"sample_extra_trait","star":1,"trigger":{"type":"on_hp_cross_below","params":' + params
                    + '},"effects":[' + heal + ']}]')

        self.assertEqual([], self._with_valid({"traits/extra.json": trait('{"percent":25,"duration_ms":1000}')}))
        for params in ('{"percent":25}', '{"duration_ms":1000}', '{"percent":0,"duration_ms":1000}',
                       '{"percent":25,"duration_ms":1000,"element":"fire"}'):
            self.assertIn("schema", self.codes(self._with_valid({"traits/extra.json": trait(params)})), params)

    def test_effect_move_requires_effect(self):
        move = ('[{"id":"sample_buff","star":1,"element":"light","kind":"effect","power":0,"cooldown_ms":1000,"windup_ms":300,'
                '"accuracy":100,"range_class":"mid","shape":"burst","origin":"target","base_range_mm":12000}]')
        self.assertIn("schema", self.codes(self._with_valid({"moves/buff.json": move})))

    def test_target_burst_must_not_be_melee(self):
        move = ('{"id":"sample_blast","star":1,"polarity":"yang","element":"fire","kind":"damage","power":30,"cooldown_ms":1000,"windup_ms":300,'
                '"accuracy":100,"range_class":"%s","shape":"burst","origin":"%s","base_range_mm":3000}')
        for rc, origin, valid in [("melee", "target", False), ("mid", "target", True), ("melee", "caster", True)]:
            with self.subTest(rc=rc, origin=origin):
                errors = [f for f in self._with_valid({"moves/blast.json": "[" + move % (rc, origin) + "]"})
                          if f.level == "error"]
                self.assertEqual(valid, not errors, "\n".join(map(str, errors)))

    def test_effect_duration_required_iff_timed_effect(self):
        base = ('{"id":"sample_buff","star":1,"element":"light","kind":"effect","power":0,"cooldown_ms":1000,"windup_ms":300,'
                '"accuracy":100,"range_class":"melee","shape":"self","base_range_mm":0')
        haste = ',"effect":{"type":"move_speed_mod_percent","params":{"delta":20}}'
        heal = ',"effect":{"type":"heal_percent_max_hp","params":{"percent":20}}'
        cases = [
            (haste + ',"effect_duration_ms":5000', True),
            (haste, False),
            (haste + ',"effect_duration_ms":0', False),
            (heal, True),
            (heal + ',"effect_duration_ms":5000', False),
        ]
        for extra, valid in cases:
            with self.subTest(extra=extra):
                errors = [f for f in self._with_valid({"moves/buff.json": "[" + base + extra + "}]"})
                          if f.level == "error"]
                self.assertEqual(valid, not errors, "\n".join(map(str, errors)))
        damage = json.loads((SAMPLES / "valid" / "moves/moves.json").read_text(encoding="utf-8"))
        damage[0]["effect_duration_ms"] = 5000
        errors = [str(f) for f in self._with_valid({"moves/moves.json": json.dumps(damage)}) if f.level == "error"]
        self.assertTrue(any("must be omitted" in e for e in errors), errors)

    def test_numeric_representation_boundaries(self):
        cases = [
            ("moves", ("power",), 100000),
            ("moves", ("cooldown_ms",), 2147483647),
            ("moves", ("base_range_mm",), 2147483647),
            ("creatures", ("mastery", "fire"), 125),
            ("creatures", ("stats", "hp"), 2147483647),
            ("creatures", ("evolution", "materials", 0, "tier"), 2147483647),
            ("creatures", ("evolution", "materials", 0, "qty"), 2147483647),
        ]
        for kind, path, maximum in cases:
            for value, valid in [(maximum, True), (maximum + 1, False), (-1, False)]:
                with self.subTest(kind=kind, path=path, value=value):
                    relative = f"{kind}/{kind}.json"
                    records = json.loads((SAMPLES / "valid" / relative).read_text(encoding="utf-8"))
                    parent = records[0]
                    if path == ("base_range_mm",):
                        parent["movement"] = "none"  # the sample is a dash, capped at 36000 by Q-C19
                    for key in path[:-1]:
                        parent = parent[key]
                    parent[path[-1]] = value
                    # Representability only: an Int32-max stat is schema-valid but breaks the budget by design.
                    errors = [f for f in self._with_valid({relative: json.dumps(records)})
                              if f.level == "error" and f.code not in ("stat_budget", "stat_exchange_limit")]
                    self.assertEqual(valid, not errors, "\n".join(map(str, errors)))

    def test_evolution_level_bands_per_stage(self):
        # REQ: docs/design/level-progression.md — juvenile gates LV20-30, adolescent LV35-50, inclusive.
        records = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        by_stage = {r["stage"]: i for i, r in enumerate(records) if r.get("evolution")}
        for stage, low, high in (("juvenile", 20, 30), ("adolescent", 35, 50)):
            if stage not in by_stage:
                continue
            for value, valid in ((low, True), (high, True), (low - 1, False), (high + 1, False)):
                with self.subTest(stage=stage, value=value):
                    edited = json.loads(json.dumps(records))
                    edited[by_stage[stage]]["evolution"]["level"] = value
                    errors = [f for f in self._with_valid({"creatures/creatures.json": json.dumps(edited)})
                              if f.level == "error"]
                    self.assertEqual(valid, not errors, "\n".join(map(str, errors)))

    def test_schema_bands_match_balance(self):
        schema = json.loads((REPO / "Data/schemas/creature.schema.json").read_text(encoding="utf-8"))
        bands = json.loads((REPO / "Data/balance.json").read_text(encoding="utf-8"))["progression"]["evolution_level_bands"]
        checked = set()
        for rule in schema["$defs"]["creature"]["allOf"]:
            then_props = rule.get("then", {}).get("properties", {})
            if "evolution" not in then_props:
                continue
            stage = rule["if"]["properties"]["stage"]["const"]
            level = then_props["evolution"]["properties"]["level"]
            self.assertEqual(bands[stage], [level["minimum"], level["maximum"]], stage)
            checked.add(stage)
        self.assertEqual(set(bands.keys()), checked)

    def test_move_geometry_contracts(self):
        source = json.loads((SAMPLES / "valid/moves/moves.json").read_text(encoding="utf-8"))[0]
        for shape in ("front", "sweep", "burst", "line", "cone", "arc", "self", "ally", "field"):
            with self.subTest(shape=shape):
                move = {**source, "id": "review_move", "shape": shape, "movement": "none"}
                if shape == "burst":
                    move["origin"] = "target"
                    move["range_class"] = "mid"  # a target-point burst cannot be melee
                if shape == "field":
                    move["field_duration_ms"] = 6000  # Q-C17: required iff field
                self.assertEqual(set(), self.codes(self._with_valid({"moves/review.json": json.dumps([move])})))
        for changes in [
            {"shape": "aoe"}, {"shape": "dash"}, {"shape": "burst"},
            {"origin": "caster"}, {"shape": "cone"}, {"base_range_mm": 0}, {"base_range_mm": 36001},
        ]:
            with self.subTest(changes=changes):
                move = {**source, "id": "review_move", **changes}
                findings = self._with_valid({"moves/review.json": json.dumps([move])})
                self.assertIn("schema", self.codes(findings))

    def test_dash_range_cap_is_inclusive(self):
        # Q-C19: dash path length is capped at 36000 mm in data, same as the ranged cap.
        source = json.loads((SAMPLES / "valid/moves/moves.json").read_text(encoding="utf-8"))[0]
        self.assertEqual("dash", source["movement"])
        move = {**source, "id": "review_move", "base_range_mm": 36000}
        self.assertEqual(set(), self.codes(self._with_valid({"moves/review.json": json.dumps([move])})))
        undashed = {**source, "id": "review_move", "movement": "none", "base_range_mm": 36001}
        self.assertEqual(set(), self.codes(self._with_valid({"moves/review.json": json.dumps([undashed])})))

    def _samples(self, kind):
        return json.loads((SAMPLES / f"valid/{kind}/{kind}.json").read_text(encoding="utf-8"))

    def test_damage_move_needs_polarity_and_effect_move_must_not_have_one(self):
        moves = self._samples("moves")
        damage = next(i for i, m in enumerate(moves) if m["kind"] != "effect")
        del moves[damage]["polarity"]
        found = self._with_valid({"moves/moves.json": json.dumps(moves)})
        self.assertTrue(any(f.code == "schema" and f.pointer.startswith(f"/{damage}") for f in found),
                        "\n".join(map(str, found)))

    def test_star_two_needs_a_valid_downgraded_version(self):
        moves = self._samples("moves")
        i = next(i for i, m in enumerate(moves) if m["kind"] == "damage")
        moves[i]["star"] = 2
        found = self._with_valid({"moves/moves.json": json.dumps(moves)})
        self.assertIn("schema", self.codes(found), "★★ without downgraded")
        moves[i]["downgraded"] = {"effect": {"type": "range_mod_percent", "params": {"delta": 5}}}
        found = self._with_valid({"moves/moves.json": json.dumps(moves)})
        self.assertIn("downgraded_invalid", self.codes(found), "a damage-only move cannot gain an effect")
        moves[i]["downgraded"] = {"power": max(1, moves[i]["power"] // 2)}
        found = [f for f in self._with_valid({"moves/moves.json": json.dumps(moves)})
                 if f.code in ("schema", "downgraded_invalid")]
        self.assertEqual([], found)

    def test_stat_budget_drops_ten_percent_per_extra_star(self):
        # REQ: creatures.md#綜合值預算 — juvenile base 400; ★★★ signature + ★ trait = 2 extra stars → 320 ±5%.
        creatures, moves = self._samples("creatures"), self._samples("moves")
        cub = next(c for c in creatures if c["stage"] == "juvenile")
        sig = next(m for m in moves if m["id"] == cub["signature_move"])
        others = {c["signature_move"] for c in creatures if c is not cub}
        self.assertNotIn(sig["id"], others, "fixture: the cub's signature must be its own")
        sig["star"] = 3
        sig["downgraded"] = {"power": max(1, sig["power"] // 2)}
        files = {"moves/moves.json": json.dumps(moves), "creatures/creatures.json": json.dumps(creatures)}
        self.assertIn("stat_budget", self.codes(self._with_valid(files)))
        cub["stats"] = {"hp": 60, "speed": 60, "yin_atk": 40, "yang_atk": 40, "yin_def": 60, "yang_def": 60}
        files["creatures/creatures.json"] = json.dumps(creatures)
        self.assertNotIn("stat_budget", self.codes(self._with_valid(files)))
        cub["stats"]["hp"] += 17  # 337 > 320 × 1.05 = 336
        files["creatures/creatures.json"] = json.dumps(creatures)
        self.assertIn("stat_budget", self.codes(self._with_valid(files)))

    def test_three_star_skill_is_unique_to_one_line(self):
        skill = validate_data.Record("moves", "moves/m.json", 0, {"id": "m_unique", "star": 3})
        trait = validate_data.Record("traits", "traits/t.json", 0, {"id": "t_common", "star": 1})
        six = {"hp": 100, "speed": 100, "yin_atk": 100, "yang_atk": 100, "yin_def": 100, "yang_def": 100}
        creatures = [validate_data.Record("creatures", "creatures/c.json", i,
                                          {"id": f"c{i}", "line_id": line, "stage": "adult", "stats": six,
                                           "signature_move": "m_unique", "trait": "t_common"})
                     for i, line in enumerate(("line_a", "line_a", "line_b"))]
        records = {k: [] for k in validate_data.KINDS}
        records["moves"], records["traits"], records["creatures"] = [skill], [trait], creatures
        budget = json.loads((REPO / "Data/balance.json").read_text(encoding="utf-8"))["stat_budget"]
        findings = []
        validate_data._check_skill_stars(records, findings, budget, {})
        self.assertEqual(["unique_skill_shared"], [f.code for f in findings if f.code != "stat_budget"])
        records["creatures"] = creatures[:2]
        findings = []
        validate_data._check_skill_stars(records, findings, budget, {})
        self.assertNotIn("unique_skill_shared", {f.code for f in findings})

    def test_starter_active_must_deal_damage_but_wild_may_not(self):
        # REQ: creatures.md#嚴格1主1被 (Q-C80).
        buff = validate_data.Record("moves", "moves/m.json", 0, {"id": "m_buff", "star": 1, "kind": "effect", "power": 0})
        hit = validate_data.Record("moves", "moves/m.json", 1, {"id": "m_hit", "star": 1, "kind": "damage", "power": 40})
        trait = validate_data.Record("traits", "traits/t.json", 0, {"id": "t_common", "star": 1})
        six = {"hp": 100, "speed": 100, "yin_atk": 100, "yang_atk": 100, "yin_def": 100, "yang_def": 100}

        def codes(line, move):
            records = {k: [] for k in validate_data.KINDS}
            records["moves"], records["traits"] = [buff, hit], [trait]
            records["creatures"] = [validate_data.Record("creatures", "creatures/c.json", 0,
                                                         {"id": "c0", "line_id": line, "stage": "adult", "stats": six,
                                                          "signature_move": move, "trait": "t_common"})]
            findings = []
            budget = json.loads((REPO / "Data/balance.json").read_text(encoding="utf-8"))["stat_budget"]
            validate_data._check_skill_stars(records, findings, budget, {})
            return {f.code for f in findings}

        self.assertIn("starter_status_only", codes("starter_moon_line", "m_buff"))
        self.assertNotIn("starter_status_only", codes("starter_moon_line", "m_hit"))
        self.assertNotIn("starter_status_only", codes("line_wild", "m_buff"))

    def test_material_outside_mastery_is_an_error(self):
        src = (SAMPLES / "valid" / "creatures" / "creatures.json").read_text(encoding="utf-8")
        mutated = src.replace('"element": "fire",\n          "tier": 1', '"element": "ice",\n          "tier": 1', 1)
        self.assertNotEqual(src, mutated)
        findings = self._with_valid({"creatures/creatures.json": mutated})
        self.assertEqual({"material_not_mastery"}, self.codes(findings))
        self.assertTrue(all(f.level == "error" for f in findings))

    def test_repeated_material_sum_is_bounded_by_int32(self):
        # Sol P2-05 review C2: each qty is legal alone, the merged (element, tier) total is not.
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        mats = creatures[0]["evolution"]["materials"]
        base = dict(mats[0])
        mats[:] = [{**base, "qty": 2147483647}, {**base, "qty": 1}]
        findings = self._with_valid({"creatures/creatures.json": json.dumps(creatures)})
        self.assertEqual({"material_sum_overflow"}, self.codes(findings))
        mats[:] = [{**base, "qty": 2147483646}, {**base, "qty": 1}]
        self.assertEqual(set(), self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))
        mats[:] = [{**base, "qty": 2147483647}, {**base, "tier": base["tier"] + 1, "qty": 1}]
        self.assertEqual(set(), self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))

    def test_malformed_material_key_is_a_schema_error_not_a_crash(self):
        # Sol P2-05/07 r2 C8: unhashable element/tier crashed the material-sum check.
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        mats = creatures[0]["evolution"]["materials"]
        base = dict(mats[0])
        for bad in ({"tier": []}, {"tier": {}}, {"element": []}, {"element": {}}, {"tier": True}):
            with self.subTest(bad=bad):
                mats[:] = [{**base, **bad, "qty": 1}]
                findings = self._with_valid({"creatures/creatures.json": json.dumps(creatures)})
                self.assertIn("schema", self.codes(findings))
                self.assertNotIn("material_sum_overflow", self.codes(findings))

    def test_malformed_material_entries_are_excluded_from_the_sum(self):
        # Sol P2-05/07 r3: with qty=1 a malformed entry could be summed wrongly yet stay below Int32 and pass.
        # Pair each with a legal MaxValue entry on the same key so wrongly summing it overflows.
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        mats = creatures[0]["evolution"]["materials"]
        base = dict(mats[0])
        for bad in ({"tier": True}, {"tier": float(base["tier"])}, {"tier": None}, {"qty": True},
                    {"element": None}):
            with self.subTest(bad=bad):
                for pair in ([{**base, "qty": 2147483647}, {**base, "qty": 1, **bad}],
                             [{**base, "qty": 2147483647, **bad}, {**base, "qty": 1, **bad}]):
                    if "qty" in bad and pair[0].get("qty") is True:
                        continue
                    mats[:] = pair
                    findings = self._with_valid({"creatures/creatures.json": json.dumps(creatures)})
                    self.assertNotIn("material_sum_overflow", self.codes(findings))
                    self.assertTrue(self.codes(findings) & {"schema", "float_literal"})

    def test_ai_style_is_required_and_closed(self):
        # Q-C21: P2-10 reads the positioning style from data; a missing or unknown style must not default silently.
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        for value in ("keep_distance", "flank", "charge", "hold"):
            creatures[0]["ai_style"] = value
            self.assertEqual(set(), self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))
        creatures[0]["ai_style"] = "kite"
        self.assertIn("schema", self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))
        del creatures[0]["ai_style"]
        self.assertIn("schema", self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))

    def test_niches_are_required_resolved_and_cover_every_landform(self):
        # P3-31: a spawn whose form has no niche for its landform fails generation, so data must cover every landform.
        creatures = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        niches = json.loads((SAMPLES / "valid/niches/niches.json").read_text(encoding="utf-8"))
        files = lambda: {"creatures/creatures.json": json.dumps(creatures), "niches/niches.json": json.dumps(niches)}
        self.assertEqual(set(), self.codes(self._with_valid(files())))
        creatures[0]["niches"] = [{"niche": "niche_missing", "weight": 1}]
        self.assertIn("dangling_ref", self.codes(self._with_valid(files())))
        creatures[0]["niches"] = []
        self.assertIn("niche_candidates", self.codes(self._with_valid(files())))
        creatures[0]["niches"] = [{"niche": "niche_sample_generalist", "weight": 0}]
        self.assertIn("schema", self.codes(self._with_valid(files())))
        creatures[0]["niches"] = [{"niche": "niche_sample_generalist", "weight": 1}]
        niches[0]["habitat_kinds"] = ["forest"]
        self.assertIn("niche_coverage", self.codes(self._with_valid(files())))
        niches[0]["habitat_kinds"] = ["forest", "lava_lake"]
        self.assertIn("niche_habitat", self.codes(self._with_valid(files())))
        del creatures[0]["niches"]
        self.assertIn("schema", self.codes(self._with_valid(files())))

    def test_niche_distribution_and_mode_rules(self):
        niches = json.loads((SAMPLES / "valid/niches/niches.json").read_text(encoding="utf-8"))
        niches[0]["wander"]["speed_permille"]["mean"] = 50  # below min 100
        self.assertIn("niche_distribution", self.codes(self._with_valid({"niches/niches.json": json.dumps(niches)})))
        niches = json.loads((SAMPLES / "valid/niches/niches.json").read_text(encoding="utf-8"))
        niches[0]["wander"]["mode"] = "unbounded_random"  # radius_mm must become null and exclusion_radius_mm appear
        self.assertIn("schema", self.codes(self._with_valid({"niches/niches.json": json.dumps(niches)})))
        niches[0]["wander"]["radius_mm"] = None
        niches[0]["wander"]["exclusion_radius_mm"] = 9000
        self.assertEqual(set(), self.codes(self._with_valid({"niches/niches.json": json.dumps(niches)})))
        niches[0]["habit_weights"] = {"shy": 1}
        self.assertIn("schema", self.codes(self._with_valid({"niches/niches.json": json.dumps(niches)})))

    def test_niche_diel_weights_rules(self):
        # creature-ecology.md#晝夜活動性: required, non-empty, keys from the four diel activities, positive int weights.
        base = json.loads((SAMPLES / "valid/niches/niches.json").read_text(encoding="utf-8"))
        self.assertIn("diel_weights", base[0])
        self.assertEqual(set(), self.codes(self._with_valid({"niches/niches.json": json.dumps(base)})))

        def codes_with(mutate):
            niches = json.loads(json.dumps(base))
            mutate(niches[0])
            return self.codes(self._with_valid({"niches/niches.json": json.dumps(niches)}))

        self.assertIn("schema", codes_with(lambda n: n.pop("diel_weights")))
        self.assertIn("schema", codes_with(lambda n: n.__setitem__("diel_weights", {"diurnal": 1, "dawn": 1})))
        self.assertIn("schema", codes_with(lambda n: n.__setitem__("diel_weights", {})))
        self.assertIn("schema", codes_with(lambda n: n.__setitem__("diel_weights", {"diurnal": 0})))
        self.assertIn("schema", codes_with(lambda n: n.__setitem__("diel_weights", {"diurnal": -2})))

    def test_env_materials_multiple(self):
        findings = self._with_valid({"env-materials/extra.json": "{}"})
        self.assertIn("env_materials_multiple", self.codes(findings))
        hits = [f for f in findings if f.code == "env_materials_multiple"]
        self.assertEqual("env-materials/extra.json", hits[0].file)
        self.assertEqual("", hits[0].pointer)

    def test_substance_id_colliding_with_creature_id(self):
        valid_text = (SAMPLES / "valid/env-materials/env-materials.json").read_text(encoding="utf-8")
        data = json.loads(valid_text)
        data["substances"][0]["id"] = "sample_fox_cub"
        findings = self._with_valid({"env-materials/env-materials.json": json.dumps(data)})
        self.assertIn("duplicate_id", self.codes(findings))
        hits = [f for f in findings if f.code == "duplicate_id" and f.file == "env-materials/env-materials.json"]
        self.assertEqual("/substances/0/id", hits[0].pointer)

    def test_retired_substance_id(self):
        findings = self._with_valid({}, retired="# header\nmetal\n")
        self.assertIn("retired_id", self.codes(findings))
        hits = [f for f in findings if f.code == "retired_id" and f.file == "env-materials/env-materials.json"]
        self.assertEqual("/substances/0/id", hits[0].pointer)

    def test_wrong_type_composition_entry_does_not_crash(self):
        valid_text = (SAMPLES / "valid/env-materials/env-materials.json").read_text(encoding="utf-8")
        data = json.loads(valid_text)
        data["buildings"][0]["composition"][0] = "wrong_type"
        findings = self._with_valid({"env-materials/env-materials.json": json.dumps(data)})
        self.assertIn("schema", self.codes(findings))

    def test_root_without_env_materials_is_valid(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "data"
            shutil.copytree(SAMPLES / "valid", root)
            shutil.rmtree(root / "env-materials")
            findings = validate_data.validate(root, SCHEMAS)
            self.assertEqual([], [str(f) for f in findings])

    def test_cli_exit_codes(self):
        self.assertEqual(0, validate_data.main(["--root", str(SAMPLES / "valid")]))
        self.assertEqual(2, validate_data.main(["--root", str(SAMPLES / "does_not_exist")]))

    def test_cli_returns_data_error_for_malformed_documents(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "data"
            for text in ("null", '[{"ingredients":1}]', '[{"ingredients":NaN}]'):
                with self.subTest(text=text):
                    self._write(root, "foods/invalid.json", text)
                    self.assertEqual(1, validate_data.main(["--root", str(root)]))

    def _overload_entry(self, creature_id="sample_fox_overload", target="sample_fox_lord", line_id="sample_line_a"):
        valid = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        adult = dict(valid[-1])
        adult["id"] = creature_id
        adult["line_id"] = line_id
        adult["stage"] = "overload"
        adult["overload_of"] = target
        adult["evolves_to"] = None
        adult["evolution"] = None
        # REQ: creatures.md#綜合值預算 — overload base 720 vs adult 600.
        adult["stats"] = {k: v * 6 // 5 for k, v in adult["stats"].items()}
        adult["stats"]["hp"] += 720 - sum(adult["stats"].values())
        return valid, adult

    def test_overload_form_valid(self):
        valid, ov = self._overload_entry()
        valid.append(ov)
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertEqual([], [str(f) for f in findings])

    def test_cross_pool_50_share_exchange(self):
        # 50 shares: -50 stats (+0), +20 shares resist (+100 pts), +30 shares mastery (+45 pts) -> valid.
        valid = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        c = valid[0]
        c["stats"]["hp"] -= 50
        c["resist"]["metal"] += 50
        c["resist"]["earth"] += 50
        c["mastery"]["metal"] += 45  # 75 -> 120 (still <= 125)
        self.assertEqual([], [str(f) for f in self._with_valid({"creatures/creatures.json": json.dumps(valid)})])

        # 52 shares (> 50 max) -> stat_exchange_limit.
        c["stats"]["hp"] -= 2
        c["resist"]["wind"] += 10
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertIn("stat_exchange_limit", self.codes(findings))

    def test_overload_requires_overload_of(self):
        valid, ov = self._overload_entry()
        ov.pop("overload_of")
        valid.append(ov)
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertIn("schema", self.codes(findings))

    def test_overload_rejects_non_adult_target(self):
        valid, ov = self._overload_entry(target="sample_fox_cub")
        valid.append(ov)
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertIn("overload_chain", self.codes(findings))

    def test_overload_rejects_duplicate_target(self):
        valid, ov1 = self._overload_entry(creature_id="sample_fox_overload_a")
        _, ov2 = self._overload_entry(creature_id="sample_fox_overload_b")
        valid.extend([ov1, ov2])
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertIn("overload_duplicate", self.codes(findings))

    def test_non_overload_rejects_overload_of(self):
        valid = json.loads((SAMPLES / "valid/creatures/creatures.json").read_text(encoding="utf-8"))
        valid[-1]["overload_of"] = "sample_fox_lord"
        findings = self._with_valid({"creatures/creatures.json": json.dumps(valid)})
        self.assertIn("schema", self.codes(findings))

    def test_field_utilities_combat_data_and_checks(self):
        fu_path = REPO / "Data/field-utilities/field-utilities.json"
        entries = json.loads(fu_path.read_text(encoding="utf-8"))
        self.assertEqual([], [str(f) for f in self._with_valid({"field-utilities/field-utilities.json": json.dumps(entries)})])

        # Verify 40/40 split, 58/22/0 star split, 10-element 2★ parity, and 8/8/8/8 quadrant parity.
        moves = [e["combat_move"] for e in entries if e["kind"] == "move"]
        traits = [e["combat_trait"] for e in entries if e["kind"] == "trait"]
        self.assertEqual((40, 40), (len(moves), len(traits)))
        stars = [s["star"] for s in moves + traits]
        self.assertEqual((58, 22, 0), (stars.count(1), stars.count(2), stars.count(3)))
        two_star_move_elements = [e["combat_move"]["element"] for e in entries if e["kind"] == "move" and e["combat_move"]["star"] == 2]
        two_star_trait_elements = [e["aligned_elements"][0] for e in entries if e["kind"] == "trait" and e["combat_trait"]["star"] == 2]
        self.assertEqual(12, len(two_star_move_elements))
        self.assertEqual(10, len(set(two_star_move_elements)))
        self.assertEqual(10, len(two_star_trait_elements))
        self.assertEqual(10, len(set(two_star_trait_elements)))
        quads = {}
        for m in moves:
            if "polarity" in m:
                key = (m["polarity"], "melee" if m["range_class"] == "melee" else "ranged")
                quads[key] = quads.get(key, 0) + 1
        self.assertEqual({("yang", "melee"): 8, ("yang", "ranged"): 8, ("yin", "melee"): 8, ("yin", "ranged"): 8}, quads)

        # Verify range/geometry/utility eDPS hierarchy on 1★ pure-damage anchors.
        by_u = {e["utility"]: e["combat_move"] for e in entries if e["kind"] == "move"}
        def edps(m):
            ticks = (m["field_duration_ms"] + 999) // 1000 if m["shape"] == "field" else 1
            return (m["power"] * ticks) / (m["cooldown_ms"] / 1000.0) * (m["accuracy"] / 100.0)
        self.assertGreater(edps(by_u["craft_carpentry_earth"]), edps(by_u["mount"]))               # melee front > melee dash
        self.assertGreater(edps(by_u["mount"]), edps(by_u["craft_smelt_metal"]))                   # melee dash > burst(caster)
        self.assertGreater(edps(by_u["craft_smelt_metal"]), edps(by_u["craft_carpentry_wind"]))    # melee burst > mid cone
        self.assertGreater(edps(by_u["craft_carpentry_wind"]), edps(by_u["craft_jewelcraft_earth"])) # mid cone > mid burst(target)
        self.assertGreater(edps(by_u["craft_jewelcraft_earth"]), edps(by_u["craft_weave_wind"]))   # mid burst > long line
        self.assertGreater(edps(by_u["craft_carpentry_earth"]), edps(by_u["craft_tailor_shadow"])) # pure damage > soft debuff
        self.assertGreater(edps(by_u["craft_tailor_shadow"]), edps(by_u["craft_smith_earth"]))     # soft debuff > ailment (same shape)

        # Every one of the 10 elemental ailments must be applied by at least one active life skill.
        ailments_covered = {
            m["effect"]["params"]["ailment"]
            for m in moves
            if m.get("effect", {}).get("type") == "apply_ailment"
        }
        self.assertEqual(
            {"sunder", "toxin", "soaked", "burn", "weighted", "frostbite", "turbulent", "shock", "dazzle", "eclipse"},
            ailments_covered,
        )

        # Missing utility -> field_utility_missing.
        findings = self._with_valid({"field-utilities/field-utilities.json": json.dumps(entries[:-1])})
        self.assertIn("field_utility_missing", self.codes(findings))

        # Move element outside aligned_elements -> field_utility_element_mismatch.
        bad_el = json.loads(json.dumps(entries))
        move_entry = next(e for e in bad_el if e["kind"] == "move" and "metal" not in e["aligned_elements"])
        move_entry["combat_move"]["element"] = "metal"
        findings = self._with_valid({"field-utilities/field-utilities.json": json.dumps(bad_el)})
        self.assertIn("field_utility_element_mismatch", self.codes(findings))

        # Invalid downgraded ★ version -> downgraded_invalid.
        bad_down = json.loads(json.dumps(entries))
        star2_trait = next(e for e in bad_down if e["kind"] == "trait" and e["combat_trait"]["star"] == 2 and e["combat_trait"]["trigger"]["type"] == "always")
        star2_trait["combat_trait"]["downgraded"]["effects"] = [{"type": "heal_percent_max_hp", "params": {"percent": 10}}]
        findings = self._with_valid({"field-utilities/field-utilities.json": json.dumps(bad_down)})
        self.assertIn("downgraded_invalid", self.codes(findings))

        # 3★ field utility is forbidden -> field_utility_three_star.
        bad_3 = json.loads(json.dumps(entries))
        mv2 = next(e for e in bad_3 if e["kind"] == "move" and e["combat_move"]["star"] == 2)
        mv2["combat_move"]["star"] = 3
        findings = self._with_valid({"field-utilities/field-utilities.json": json.dumps(bad_3)})
        self.assertIn("field_utility_three_star", self.codes(findings))

    def test_move_extended_cost_and_effect_chance_rules(self):
        moves = self._samples("moves")
        dmg = moves[0]
        both = moves[1]
        both["kind"] = "both"
        both["effect"] = {"type": "resist_mod", "params": {"element": "fire", "delta": -15}}
        both["effect_duration_ms"] = 4000
        star2 = {**moves[0], "id": "sample_star2_clone", "star": 2, "downgraded": {"power": 20}}
        moves.append(star2)

        # Valid extended fields on `both` / `damage`: effect_chance, self_cost_hp_percent, self_effects.
        both["effect_chance"] = 75
        dmg["self_cost_hp_percent"] = 10
        dmg["self_effects"] = [{"type": "evasion_mod_percent", "params": {"delta": -16}}]
        dmg["self_effect_duration_ms"] = 4000
        self.assertEqual(set(), self.codes(self._with_valid({"moves/moves.json": json.dumps(moves)})))

        # `damage` move cannot have `effect_chance`.
        dmg["effect_chance"] = 75
        self.assertIn("schema", self.codes(self._with_valid({"moves/moves.json": json.dumps(moves)})))
        dmg.pop("effect_chance")

        # Non-instant `self_effects` requires `self_effect_duration_ms`.
        dmg.pop("self_effect_duration_ms")
        self.assertIn("schema", self.codes(self._with_valid({"moves/moves.json": json.dumps(moves)})))
        dmg["self_effect_duration_ms"] = 4000

        # `downgraded.self_effects` invalid when full move lacks `self_effects`.
        star2["downgraded"]["self_effects"] = [{"type": "evasion_mod_percent", "params": {"delta": -10}}]
        self.assertIn("downgraded_invalid", self.codes(self._with_valid({"moves/moves.json": json.dumps(moves)})))

    def test_creature_can_reference_field_utility_move_and_trait(self):
        fus = json.loads((REPO / "Data/field-utilities/field-utilities.json").read_text(encoding="utf-8"))
        creatures = self._samples("creatures")
        moves = self._samples("moves")
        traits = self._samples("traits")
        cub = next(c for c in creatures if c["stage"] == "juvenile")
        fu_move_entry = next(e for e in fus if e["kind"] == "move" and e["combat_move"]["star"] == 1)
        fu_trait_entry = next(e for e in fus if e["kind"] == "trait" and e["combat_trait"]["star"] == 1)
        cub["signature_move"] = fu_move_entry["combat_move"]["id"]
        cub["trait"] = fu_trait_entry["combat_trait"]["id"]
        findings = self._with_valid({
            "field-utilities/field-utilities.json": json.dumps(fus),
            "creatures/creatures.json": json.dumps(creatures),
            "moves/moves.json": json.dumps(moves),
            "traits/traits.json": json.dumps(traits),
        })
        self.assertNotIn("dangling_ref", self.codes(findings))

    def test_character_anims_and_creature_grip_anims_rules(self):
        chr_anims = json.loads((REPO / "Data/character-anims/character-anims.json").read_text(encoding="utf-8"))
        cr_anims = json.loads((REPO / "Data/creature-grip-anims/creature-grip-anims.json").read_text(encoding="utf-8"))
        self.assertEqual(3, len(chr_anims))
        union_ids = {c["action_id"] for entry in chr_anims for c in entry["clips"]}
        self.assertEqual(158, len(union_ids))
        req_chr_clips = (
            "crouch_move", "crouch_roll", "crouch_jump", "crouch_block",
            "dive_idle", "dive_move", "fly_idle", "fly_move", "climb_idle", "climb_move",
            "jump_forward", "jump_backward", "jump_left", "jump_right",
            "roll_dodge_backward", "roll_dodge_left", "roll_dodge_right",
        )
        for req in ("wpn_unarmed_fist_idle", "atk_unarmed_fist_front", "atk_sword_shield_guard_front", "wpn_cannon_2h_idle"):
            self.assertIn(req, union_ids)
        by_grip = {entry["grip_mode"]: {c["action_id"] for c in entry["clips"]} for entry in chr_anims}
        self.assertIn("wpn_unarmed_fist_idle", by_grip["dual_wield"])
        self.assertIn("wpn_unarmed_fist_idle", by_grip["one_hand_shield"])
        self.assertIn("atk_sword_shield_guard_front", by_grip["one_hand_shield"])
        self.assertIn("wpn_cannon_2h_idle", by_grip["two_handed"])
        for req in ("atk_scythe_reap", "sup_war_banner_plant", "atk_harpoon_reel"):
            self.assertIn(req, by_grip["two_handed"])
        for grip in ("dual_wield", "one_hand_shield"):
            for req in ("atk_sickle_chain_throw", "atk_boomerang_throw", "atk_boomerang_catch", "atk_sling_whirl",
                        "wpn_blowgun_idle", "atk_blowgun_shot"):
                self.assertIn(req, by_grip[grip])
        for entry in chr_anims:
            self.assertEqual("t_pose", entry["bind_pose"])
            self.assertEqual("Idle_Art", entry["showcase_clip"])
            self.assertEqual(["unity_humanoid", "mpfb_game_engine"], entry["rig_conventions"])
            self.assertEqual("sw_", entry["spring_bone_prefix"])
            self.assertEqual("_end", entry["spring_end_suffix"])
            self.assertEqual(17, len(entry["animator_parameters"]))
            self.assertIn("WeaponAnimGroup", entry["animator_parameters"])
            self.assertIn("WeaponType", entry["animator_parameters"])
            # Q-A42: a weapon-type clip belongs to a group that lists that type.
            groups = {g["group_id"]: g["weapon_types"] for g in entry["weapon_anim_groups"]}
            for c in entry["clips"]:
                if "weapon_type" in c:
                    self.assertIn(c["weapon_type"], groups[c["weapon_anim_group"]], c["action_id"])
            self.assertIn("BlockAttack", entry["animator_parameters"])
            self.assertGreaterEqual(len(entry["weapon_anim_groups"]), 6)
            chr_ids = {c["action_id"] for c in entry["clips"]}
            for req in req_chr_clips:
                self.assertIn(req, chr_ids)
            socket_names = {s["name"] for s in entry["sockets"]}
            self.assertIn("Socket_Head_Armor", socket_names)
            self.assertIn("Socket_Hands_Armor", socket_names)
        req_cr_clips = (
            "follow_idle", "follow_dash", "link_channel", "relay_enter",
            "boss_moveset_switch", "boss_summon_follower",
            "crouch_move", "crouch_roll", "crouch_jump", "crouch_block",
            "climb", "hatch_emerge",
        )
        for entry in cr_anims:
            self.assertEqual("unity_generic", entry["rig_type"])
            self.assertEqual(120, entry["max_bones"])
            self.assertEqual("Socket_EggCore", entry["egg_alignment_socket"])
            self.assertEqual(21, len(entry["body_plans"]))
            self.assertIn("hatch_rule", entry["pose_rules"])
            cr_ids = {c["action_id"] for c in entry["clips"]}
            for req in req_cr_clips:
                self.assertIn(req, cr_ids)

        bad_slot = json.loads(json.dumps(chr_anims))
        bad_slot[0]["equipment_slots"].append("invalid_slot")
        self.assertIn("schema", self.codes(self._with_valid({"character-anims/character-anims.json": json.dumps(bad_slot)})))

        bad_socket = json.loads(json.dumps(chr_anims))
        bad_socket[0]["clips"][0]["active_sockets"] = ["Socket_Fake"]
        self.assertIn("schema", self.codes(self._with_valid({"character-anims/character-anims.json": json.dumps(bad_socket)})))

    def test_mythic_creature_exempts_star_penalty_and_uses_220_pool_shares(self):
        creatures, moves, traits = self._samples("creatures"), self._samples("moves"), self._samples("traits")
        cub = next(c for c in creatures if c["stage"] == "juvenile")
        sig = json.loads(json.dumps(next(m for m in moves if m["id"] == cub["signature_move"])))
        tr = json.loads(json.dumps(next(t for t in traits if t["id"] == cub["trait"])))
        sig["id"] = "sample_mythic_move"
        sig["star"] = 3
        sig["downgraded"] = {"power": max(1, sig["power"] // 2)}
        tr["id"] = "sample_mythic_trait"
        tr["star"] = 3
        tr["downgraded"] = {"effects": tr["effects"]}
        moves.append(sig)
        traits.append(tr)
        cub["signature_move"] = sig["id"]
        cub["trait"] = tr["id"]
        cub["mythic"] = True
        cub["stats"] = {"hp": 80, "speed": 80, "yin_atk": 60, "yang_atk": 60, "yin_def": 60, "yang_def": 60}
        cub["resist"] = {
            "metal": 110, "wood": 110, "water": 110, "fire": 175, "earth": 115,
            "ice": 110, "wind": 110, "thunder": 110, "light": 105, "shadow": 45,
        }
        cub["mastery"] = {"fire": 125, "earth": 110, "metal": 55, "thunder": 40}
        files = {
            "creatures/creatures.json": json.dumps(creatures),
            "moves/moves.json": json.dumps(moves),
            "traits/traits.json": json.dumps(traits),
        }
        self.assertEqual(set(), self.codes(self._with_valid(files)))

        # Regular resist total (1000) without stat exchange fails for mythic.
        bad_resist = json.loads(json.dumps(creatures))
        bad_resist[0]["resist"] = {
            "metal": 100, "wood": 100, "water": 100, "fire": 155, "earth": 100,
            "ice": 100, "wind": 100, "thunder": 100, "light": 100, "shadow": 45,
        }
        self.assertIn("stat_budget", self.codes(self._with_valid({**files, "creatures/creatures.json": json.dumps(bad_resist)})))

        # Single resist > 175 still fails schema even for mythic.
        over_resist = json.loads(json.dumps(creatures))
        over_resist[0]["resist"]["fire"] = 180
        over_resist[0]["resist"]["metal"] = 105
        self.assertIn("schema", self.codes(self._with_valid({**files, "creatures/creatures.json": json.dumps(over_resist)})))

        # Single mastery > 125 still fails schema even for mythic.
        over_mastery = json.loads(json.dumps(creatures))
        over_mastery[0]["mastery"] = {"fire": 130, "earth": 110, "metal": 50, "thunder": 40}
        self.assertIn("schema", self.codes(self._with_valid({**files, "creatures/creatures.json": json.dumps(over_mastery)})))

        # 3-star skill shared across two lines still fails unique_skill_shared.
        shared = json.loads(json.dumps(creatures))
        other = json.loads(json.dumps(shared[0]))
        other.update(
            id="sample_other_line_beast",
            line_id="other_line",
            stage="adult",
            evolves_to=None,
            evolution=None,
            signature_move=sig["id"],
        )
        shared.append(other)
        self.assertIn("unique_skill_shared", self.codes(self._with_valid({**files, "creatures/creatures.json": json.dumps(shared)})))

    def test_affix_category_validation_and_line_consistency(self):
        creatures = self._samples("creatures")
        self.assertEqual(set(), self.codes(self._with_valid({"creatures/creatures.json": json.dumps(creatures)})))

        valid_explicit = json.loads(json.dumps(creatures))
        valid_explicit[0]["affix_category"] = "weapon"
        valid_explicit[1]["affix_category"] = "weapon"
        self.assertEqual(set(), self.codes(self._with_valid({"creatures/creatures.json": json.dumps(valid_explicit)})))

        bad_enum = json.loads(json.dumps(creatures))
        bad_enum[0]["affix_category"] = "trinket"
        self.assertIn("schema", self.codes(self._with_valid({"creatures/creatures.json": json.dumps(bad_enum)})))

        mismatch = json.loads(json.dumps(creatures))
        mismatch[0]["affix_category"] = "weapon"
        mismatch[1]["affix_category"] = "armor"
        self.assertIn("affix_category_mismatch",
                      self.codes(self._with_valid({"creatures/creatures.json": json.dumps(mismatch)})))


if __name__ == "__main__":
    unittest.main()
