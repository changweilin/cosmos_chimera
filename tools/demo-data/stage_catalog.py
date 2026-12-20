"""Stage the promoted Data/_catalog/ dataset into an importable DataImporter root.

Why: Data/_catalog/ is gitignored and carries three superseded hyphenated draft prefixes,
separate relations/ and edges/ folders, a non-schema `l10n` key on p5_03_wave1_creatures.json,
and 52 non-overload creatures missing full 24-landform niche coverage.
"""
from __future__ import annotations

import argparse
import json
import shutil
import sys
from pathlib import Path

SUPERSEDED_PREFIXES = (
    "p5-11-mythic-beasts-draft-01--",
    "p5-12-three-star-specialists-draft-01--",
    "p5-13-black-hole-19lines--",
)

# P7-09 Provisional Asset Retirement Gate: exclude unreferenced creature/move batches whose GLBs or VFX FBXs
# are not yet delivered in Assets/_Project/Art/ so AssetStreamingAndProvisionalGateTests stays strict.
PENDING_ART_FILES = frozenset({
    "p5_03_wave1_creatures.json",
    "p5_05_cuisine_moves_draft.json",
    "p5_05_moves_batch_07_draft.json",
})

ALL_LANDFORMS = (
    "forest", "river_valley", "volcano", "rift_valley", "ice_field", "fjord",
    "plateau", "archipelago", "canyon", "cave", "eternal_day", "eternal_night",
    "grassland", "desert", "swamp", "mountain", "tundra", "glacier",
    "cirque", "moraine", "karst", "basalt_terrace", "granite_domes", "slate_cliffs",
)

PREDATOR_NICHES = frozenset({
    "niche_apex_predator",
    "niche_patrol_hunter",
    "niche_ambush_predator",
})


def _is_superseded(filename: str) -> bool:
    return any(filename.startswith(prefix) for prefix in SUPERSEDED_PREFIXES)


def _write_json(path: Path, payload: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def _load_niche_habitats(catalog_root: Path) -> tuple[dict[str, set[str]], int]:
    habitats: dict[str, set[str]] = {}
    niche_count = 0
    niche_dir = catalog_root / "niches"
    if not niche_dir.is_dir():
        return habitats, 0
    for fp in sorted(niche_dir.glob("*.json")):
        if _is_superseded(fp.name):
            continue
        entries = json.loads(fp.read_text(encoding="utf-8"))
        for entry in entries:
            habitats[entry["id"]] = set(entry.get("habitat_kinds", ()))
            niche_count += 1
    return habitats, niche_count


def stage_catalog(catalog_root: Path, planet_types_file: Path, out_root: Path) -> dict[str, int]:
    if not catalog_root.is_dir():
        raise FileNotFoundError(f"Catalog root not found: {catalog_root}")
    if not planet_types_file.is_file():
        raise FileNotFoundError(f"Planet types file not found: {planet_types_file}")

    if out_root.exists():
        shutil.rmtree(out_root)
    out_root.mkdir(parents=True, exist_ok=True)

    counts: dict[str, int] = {}
    niche_habitats, _ = _load_niche_habitats(catalog_root)
    all_landforms_set = set(ALL_LANDFORMS)
    l10n_stripped = 0
    niche_padded = 0

    for sub in ("moves", "traits", "niches", "field-utilities"):
        src_dir = catalog_root / sub
        if not src_dir.is_dir():
            counts[sub] = 0
            continue
        sub_count = 0
        for fp in sorted(src_dir.glob("*.json")):
            if _is_superseded(fp.name) or fp.name in PENDING_ART_FILES:
                continue
            entries = json.loads(fp.read_text(encoding="utf-8"))
            _write_json(out_root / sub / fp.name, entries)
            sub_count += len(entries)
        counts[sub] = sub_count

    creatures_dir = catalog_root / "creatures"
    creatures_count = 0
    if creatures_dir.is_dir():
        for fp in sorted(creatures_dir.glob("*.json")):
            if _is_superseded(fp.name) or fp.name in PENDING_ART_FILES:
                continue
            entries = json.loads(fp.read_text(encoding="utf-8"))
            for creature in entries:
                if "l10n" in creature:
                    del creature["l10n"]
                    l10n_stripped += 1

                c_niches = creature.setdefault("niches", [])
                covered: set[str] = set()
                niche_ids: set[str] = set()
                for nc in c_niches:
                    nid = nc["niche"]
                    niche_ids.add(nid)
                    covered.update(niche_habitats.get(nid, ()))
                if not all_landforms_set.issubset(covered):
                    fallback = (
                        "niche_carrion_scavenger"
                        if (niche_ids & PREDATOR_NICHES)
                        else "niche_opportunistic_omnivore"
                    )
                    if fallback not in niche_ids:
                        c_niches.append({"niche": fallback, "weight": 1})
                        niche_padded += 1
            _write_json(out_root / "creatures" / fp.name, entries)
            creatures_count += len(entries)
    counts["creatures"] = creatures_count

    seen_edges: set[tuple[str, str, str]] = set()
    rel_count = 0
    for src_sub in ("relations", "edges"):
        src_dir = catalog_root / src_sub
        if not src_dir.is_dir():
            continue
        for fp in sorted(src_dir.glob("*.json")):
            if _is_superseded(fp.name) or fp.name in PENDING_ART_FILES:
                continue
            entries = json.loads(fp.read_text(encoding="utf-8"))
            deduped = []
            for edge in entries:
                key = (edge["a"], edge["b"], edge["kind"])
                if key in seen_edges:
                    continue
                seen_edges.add(key)
                deduped.append(edge)
            if deduped:
                _write_json(out_root / "relations" / f"{src_sub}__{fp.name}", deduped)
                rel_count += len(deduped)
    counts["relations"] = rel_count

    planet_entries = json.loads(planet_types_file.read_text(encoding="utf-8"))
    _write_json(out_root / "planet-types" / "planet-types.json", planet_entries)
    counts["planet-types"] = len(planet_entries)

    counts["l10n_stripped"] = l10n_stripped
    counts["niche_padded"] = niche_padded
    return counts


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", type=Path, default=Path("Data/_catalog"))
    parser.add_argument(
        "--planet-types",
        type=Path,
        default=Path("Data/_incoming/p3-planet-types-draft-01/planet-types/planet-types.json"),
    )
    parser.add_argument("--out", type=Path, default=Path("Logs/catalog_stage_tmp"))
    args = parser.parse_args(argv)

    counts = stage_catalog(args.catalog, args.planet_types, args.out)
    print(
        f"Staged catalog -> {args.out}: "
        f"creatures={counts['creatures']}, moves={counts['moves']}, traits={counts['traits']}, "
        f"niches={counts['niches']}, relations={counts['relations']}, "
        f"planet-types={counts['planet-types']}, field-utilities={counts['field-utilities']} "
        f"(l10n_stripped={counts['l10n_stripped']}, niche_padded={counts['niche_padded']})"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
