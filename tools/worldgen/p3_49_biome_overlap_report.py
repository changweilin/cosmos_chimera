#!/usr/bin/env python3
"""
P3-49 Biome Scatter Overlap Report Tool (Cosmos Chimera Forge)

Non-Unity data analysis script implementing the pairwise overlap check defined in:
- `_game_specs/design/landform-identity.md` (Drive ID: 1QY5FkHwHbAjjiwHe8Mc8g_6nA3vZFnsj)
- `_game_specs/design/planet-world.md` (Drive ID: 1J7UcobFZzWQLSDTGuwXJAKmuWj20W9CB)
- `ScatterBiomes.cs` (Drive ID: 1t6UMZt46o3KGw42_zExVmIAdIK35PhQ9, GeneratorVersion 8)
- `ScatterGeology.cs` (Drive ID: 1TOjT8WFzZvJSG7f1iLvQczrri7MO02Ex)

Metrics computed for all C(24, 2) = 276 unordered landform pairs across both
canopy and understory layers (weights normalized independently per layer):
- Primary (per landform-identity.md): Schoener's D = sum_i min(p_i, q_i)
- Auxiliary: Cosine similarity = dot(P, Q) / (||P||_2 * ||Q||_2)
- Auxiliary: Weighted Jaccard (Ruzicka) = sum_i min(p_i, q_i) / sum_i max(p_i, q_i)
- Auxiliary: Unweighted species Jaccard = |S_P ∩ S_Q| / |S_P ∪ S_Q|

Flagging rules (default threshold = 0.65, strictly greater than):
- dual_layer_flagged: canopy Schoener's D > threshold AND understory Schoener's D > threshold
- canopy_only_flagged: canopy Schoener's D > threshold AND understory Schoener's D <= threshold
- understory_only_flagged: understory Schoener's D > threshold AND canopy Schoener's D <= threshold
"""

from __future__ import annotations

import argparse
from dataclasses import dataclass
import itertools
import json
import math
from pathlib import Path
import re
from typing import Dict, List, Mapping, Optional, Sequence, Tuple

DEFAULT_THRESHOLD = 0.65
EXPECTED_LANDFORM_COUNT = 24
EXPECTED_PAIR_COUNT = EXPECTED_LANDFORM_COUNT * (EXPECTED_LANDFORM_COUNT - 1) // 2

SOURCE_METADATA = {
    "landform_identity_md": {
        "drive_file_id": "1QY5FkHwHbAjjiwHe8Mc8g_6nA3vZFnsj",
        "path": "_game_specs/design/landform-identity.md",
    },
    "planet_world_md": {
        "drive_file_id": "1J7UcobFZzWQLSDTGuwXJAKmuWj20W9CB",
        "path": "_game_specs/design/planet-world.md",
    },
    "scatter_biomes_cs": {
        "drive_file_id": "1t6UMZt46o3KGw42_zExVmIAdIK35PhQ9",
        "title": "ScatterBiomes.cs",
        "generator_version": 8,
    },
    "scatter_geology_cs": {
        "drive_file_id": "1TOjT8WFzZvJSG7f1iLvQczrri7MO02Ex",
        "title": "ScatterGeology.cs",
    },
}

# Landform groupings from landform-identity.md
LANDFORM_GROUPS: Dict[str, str] = {
    "volcano_foothills": "Igneous & Fault",
    "basalt_terrace": "Igneous & Fault",
    "rift_valley": "Igneous & Fault",
    "ice_field": "Glacial & Deglaciated",
    "glacier": "Glacial & Deglaciated",
    "tundra": "Glacial & Deglaciated",
    "cirque": "Glacial & Deglaciated",
    "moraine": "Glacial & Deglaciated",
    "cavern_outer": "Rock & Open Ground",
    "karst": "Rock & Open Ground",
    "grassland": "Rock & Open Ground",
    "granite_domes": "Rock & Open Ground",
    "mountain": "Rock & Open Ground",
    "plateau": "Rock & Open Ground",
    "slate_cliffs": "Rock & Open Ground",
    "archipelago": "Coastal",
    "fjord": "Coastal",
    "eternal_day": "Coastal",
    "eternal_night": "Coastal",
    "river_valley": "Water, Woodland & Arid",
    "forest": "Water, Woodland & Arid",
    "swamp": "Water, Woodland & Arid",
    "desert": "Water, Woodland & Arid",
    "canyon": "Water, Woodland & Arid",
}

# Altitude habitat constraints from ScatterBiomes.cs Catalog
SPECIES_HABITAT: Dict[str, str] = {
    "bamboo": "Highland",
    "reed": "Lowland",
}

# Climate-bound canopy species from ScatterBiomes.cs ForClimate()
CLIMATE_BOUND_SPECIES: Dict[str, str] = {
    "baobab": "Tropical only (Temperate->umbrella, Cold->krummholz)",
    "mangrove": "Tropical only (non-Tropical->swamp_tree)",
    "cypress": "Temperate only (Tropical->umbrella, Cold->conifer)",
    "krummholz": "Cold or Alpine only (else->conifer)",
}

# Bedrock variation rules from ScatterGeology.cs
BEDROCK_RULES: Dict[str, str] = {
    "grassland": "varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1)",
    "river_valley": "varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1)",
    "forest": "varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1)",
    "plateau": "varies (Native 3, Karst 1, Basalt 2, Granite 1, Slate 3)",
    "fjord": "varies (Native 3, Karst 0, Basalt 1, Granite 3, Slate 3)",
    "mountain": "varies (Native 2, Karst 1, Basalt 1, Granite 3, Slate 3)",
    "eternal_day": "varies (Native 4, Karst 1, Basalt 1, Granite 1, Slate 1)",
    "eternal_night": "varies (Native 4, Karst 1, Basalt 1, Granite 1, Slate 1)",
    "cirque": "varies (Native 2, Karst 0, Basalt 0, Granite 3, Slate 3)",
    "moraine": "varies (Native 3, Karst 0, Basalt 1, Granite 3, Slate 2)",
    "karst": "pinned: Karst (limestone/stone_spire/marble)",
    "basalt_terrace": "pinned: Basalt (basalt/basalt_column)",
    "granite_domes": "pinned: Granite (granite/granite_tor)",
    "slate_cliffs": "pinned: Slate (slate)",
}


@dataclass(frozen=True)
class LandformScatter:
    landform_id: str
    under_chance: float
    canopy_weights: Dict[str, int]
    understory_weights: Dict[str, int]


# Canonical 24 landforms verbatim from ScatterBiomes.cs (Drive ID: 1t6UMZt46o3KGw42_zExVmIAdIK35PhQ9)
CANONICAL_LANDFORMS: Tuple[LandformScatter, ...] = (
    LandformScatter(
        "grassland",
        0.45,
        {"tree": 2, "umbrella": 1, "granite": 2, "limestone": 1, "baobab": 1, "cypress": 1},
        {"tall_grass": 6, "flowers": 4, "shrub": 2},
    ),
    LandformScatter(
        "ice_field",
        0.15,
        {"ice_spire": 5, "moraine": 3, "granite": 2, "crystal": 1},
        {"dwarf_shrub": 3, "tall_grass": 1},
    ),
    LandformScatter(
        "desert",
        0.12,
        {"cactus": 5, "sandstone": 4, "snag": 1, "granite": 1},
        {"dwarf_shrub": 2, "tall_grass": 1, "succulent": 4},
    ),
    LandformScatter(
        "river_valley",
        0.50,
        {"tree": 6, "granite": 2, "log": 1, "limestone": 1, "ore_gold": 1},
        {"reed": 5, "fern": 3, "shrub": 3, "flowers": 2, "bamboo": 4},
    ),
    LandformScatter(
        "plateau",
        0.35,
        {
            "umbrella": 3,
            "tree": 1,
            "sandstone": 3,
            "slate": 2,
            "ore_iron": 1,
            "ore_copper": 1,
            "baobab": 1,
            "cypress": 1,
        },
        {"tall_grass": 5, "shrub": 3, "flowers": 1, "bamboo": 3, "heather": 1},
    ),
    LandformScatter(
        "swamp",
        0.60,
        {"swamp_tree": 6, "log": 2, "snag": 2, "giant_mushroom": 1, "mangrove": 3},
        {"reed": 6, "fern": 4, "shrub": 2},
    ),
    LandformScatter(
        "archipelago",
        0.35,
        {"reef_rock": 4, "umbrella": 3, "tree": 2, "granite": 1, "mangrove": 2},
        {"tall_grass": 4, "shrub": 3, "flowers": 2, "fern": 1},
    ),
    LandformScatter(
        "fjord",
        0.30,
        {"tree": 4, "slate": 3, "moraine": 2, "reef_rock": 2, "ore_silver": 1},
        {"fern": 3, "dwarf_shrub": 3, "tall_grass": 1, "cotton_grass": 2, "heather": 2},
    ),
    LandformScatter(
        "forest",
        0.60,
        {"tree": 9, "granite": 1, "log": 1, "giant_mushroom": 1},
        {"fern": 5, "shrub": 5, "flowers": 1, "tall_grass": 1, "bamboo": 5},
    ),
    LandformScatter(
        "mountain",
        0.30,
        {
            "tree": 3,
            "granite": 4,
            "slate": 2,
            "moraine": 1,
            "ore_iron": 1,
            "ore_silver": 1,
            "ore_copper": 1,
            "gem_geode": 1,
            "krummholz": 2,
        },
        {"dwarf_shrub": 3, "tall_grass": 2, "bamboo": 5, "cushion_moss": 2, "heather": 2},
    ),
    LandformScatter(
        "canyon",
        0.20,
        {
            "sandstone": 4,
            "stone_spire": 2,
            "cactus": 2,
            "snag": 1,
            "ore_copper": 2,
            "ore_gold": 1,
            "coal_seam": 1,
            "gem_geode": 1,
        },
        {"shrub": 3, "tall_grass": 2, "succulent": 3},
    ),
    LandformScatter(
        "rift_valley",
        0.30,
        {
            "basalt": 4,
            "basalt_column": 2,
            "umbrella": 2,
            "ore_iron": 1,
            "coal_seam": 1,
            "oil_shale": 1,
            "gem_geode": 1,
        },
        {"tall_grass": 4, "shrub": 3, "succulent": 1},
    ),
    LandformScatter(
        "volcano_foothills",
        0.20,
        {"basalt": 5, "basalt_column": 3, "snag": 2, "crystal": 1, "ore_iron": 1, "coal_seam": 1},
        {"tall_grass": 5, "shrub": 2, "fern": 1},
    ),
    LandformScatter(
        "cavern_outer",
        0.30,
        {
            "stone_spire": 5,
            "limestone": 3,
            "giant_mushroom": 2,
            "marble": 1,
            "crystal": 1,
            "ore_silver": 1,
            "ore_copper": 1,
            "ore_gold": 1,
            "gem_geode": 2,
            "coal_seam": 1,
        },
        {"fern": 5, "shrub": 2, "flowers": 1},
    ),
    LandformScatter(
        "eternal_day",
        0.40,
        {"umbrella": 3, "tree": 2, "reef_rock": 2, "marble": 2, "crystal": 1},
        {"flowers": 4, "tall_grass": 3, "shrub": 3, "succulent": 1},
    ),
    LandformScatter(
        "eternal_night",
        0.30,
        {"giant_mushroom": 3, "tree": 2, "moraine": 2, "ice_spire": 2, "crystal": 2, "slate": 1},
        {"fern": 3, "shrub": 3, "dwarf_shrub": 1},
    ),
    LandformScatter(
        "tundra",
        0.25,
        {"moraine": 3, "granite": 2, "ice_spire": 1, "snag": 1, "crystal": 1, "krummholz": 1},
        {"dwarf_shrub": 5, "tall_grass": 2, "flowers": 1, "cushion_moss": 4, "cotton_grass": 3},
    ),
    LandformScatter(
        "glacier",
        0.08,
        {"ice_spire": 5, "moraine": 4, "granite": 1, "crystal": 1},
        {"dwarf_shrub": 1, "cushion_moss": 2},
    ),
    LandformScatter(
        "cirque",
        0.15,
        {
            "moraine": 4,
            "granite": 3,
            "slate": 2,
            "tree": 1,
            "ice_spire": 1,
            "ore_silver": 1,
            "gem_geode": 1,
            "krummholz": 2,
        },
        {"dwarf_shrub": 3, "tall_grass": 1, "bamboo": 2, "cushion_moss": 3, "heather": 1},
    ),
    LandformScatter(
        "moraine",
        0.30,
        {"moraine": 6, "granite": 2, "tree": 2, "log": 1, "ore_gold": 1},
        {"dwarf_shrub": 3, "tall_grass": 3, "fern": 1, "heather": 2, "cotton_grass": 1},
    ),
    LandformScatter(
        "karst",
        0.40,
        {
            "stone_spire": 5,
            "limestone": 4,
            "tree": 2,
            "marble": 1,
            "giant_mushroom": 1,
            "ore_silver": 1,
            "gem_geode": 1,
        },
        {"fern": 4, "shrub": 3, "flowers": 1, "bamboo": 3},
    ),
    LandformScatter(
        "basalt_terrace",
        0.25,
        {"basalt_column": 5, "basalt": 4, "umbrella": 1, "snag": 1, "ore_iron": 1, "coal_seam": 1},
        {"tall_grass": 4, "shrub": 2, "fern": 1},
    ),
    LandformScatter(
        "granite_domes",
        0.35,
        {"granite": 6, "umbrella": 2, "tree": 2, "ore_copper": 1, "cypress": 1},
        {"tall_grass": 4, "shrub": 3, "flowers": 2, "heather": 1},
    ),
    LandformScatter(
        "slate_cliffs",
        0.30,
        {
            "slate": 6,
            "tree": 2,
            "snag": 1,
            "ore_iron": 1,
            "coal_seam": 1,
            "gem_geode": 1,
            "krummholz": 1,
        },
        {"tall_grass": 3, "dwarf_shrub": 2, "fern": 2, "bamboo": 3},
    ),
)

_BIOME_CALL_RE = re.compile(
    r'B\(\s*"(?P<id>[a-z_]+)"\s*,\s*(?P<chance>[0-9.]+)f\s*,\s*'
    r'C\((?P<canopy>(?:\s*\(\s*"[a-z_]+"\s*,\s*\d+\s*\)\s*,?)+)\)\s*,\s*'
    r'C\((?P<under>(?:\s*\(\s*"[a-z_]+"\s*,\s*\d+\s*\)\s*,?)+)\)\s*\)',
    re.DOTALL,
)
_ENTRY_RE = re.compile(r'\(\s*"(?P<species>[a-z_]+)"\s*,\s*(?P<weight>\d+)\s*\)')


def parse_scatter_biomes_cs(text: str) -> Tuple[LandformScatter, ...]:
    """Parse canonical landform B(...) definitions directly from ScatterBiomes.cs text."""
    results: List[LandformScatter] = []
    for match in _BIOME_CALL_RE.finditer(text):
        landform_id = match.group("id")
        under_chance = float(match.group("chance"))
        canopy = {m.group("species"): int(m.group("weight")) for m in _ENTRY_RE.finditer(match.group("canopy"))}
        under = {m.group("species"): int(m.group("weight")) for m in _ENTRY_RE.finditer(match.group("under"))}
        if not canopy or not under:
            raise ValueError(f"Landform {landform_id!r} has empty canopy or understory table.")
        results.append(LandformScatter(landform_id, under_chance, canopy, under))
    if not results:
        raise ValueError("No B(...) landform definitions found in ScatterBiomes.cs content.")
    return tuple(results)


def normalize_weights(weights: Mapping[str, float]) -> Dict[str, float]:
    """Normalize a non-negative weight mapping into a discrete probability distribution summing to 1.0."""
    if not weights:
        raise ValueError("Weight mapping must be non-empty.")
    for species, weight in weights.items():
        if weight < 0:
            raise ValueError(f"Negative weight for species {species!r}: {weight}")
    total = float(sum(weights.values()))
    if total <= 0.0:
        raise ValueError("Total weight must be strictly positive.")
    return {species: float(weights[species]) / total for species in sorted(weights.keys())}


def schoeners_d(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> float:
    """Schoener's D probability overlap: sum_i min(p_i, q_i) in [0, 1]."""
    shared = set(dist_a.keys()) & set(dist_b.keys())
    return sum(min(dist_a[s], dist_b[s]) for s in sorted(shared))


def cosine_similarity(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> float:
    """Cosine similarity between two discrete distributions in [0, 1]."""
    shared = sorted(set(dist_a.keys()) & set(dist_b.keys()))
    dot = sum(dist_a[s] * dist_b[s] for s in shared)
    norm_a = math.sqrt(sum(v * v for v in dist_a.values()))
    norm_b = math.sqrt(sum(v * v for v in dist_b.values()))
    if norm_a == 0.0 or norm_b == 0.0:
        return 0.0
    return dot / (norm_a * norm_b)


def weighted_jaccard(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> float:
    """Weighted Jaccard (Ruzicka) similarity: sum min(p_i, q_i) / sum max(p_i, q_i)."""
    all_species = sorted(set(dist_a.keys()) | set(dist_b.keys()))
    num = sum(min(dist_a.get(s, 0.0), dist_b.get(s, 0.0)) for s in all_species)
    den = sum(max(dist_a.get(s, 0.0), dist_b.get(s, 0.0)) for s in all_species)
    return 0.0 if den == 0.0 else num / den


def species_jaccard(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> float:
    """Unweighted Jaccard similarity on species presence sets."""
    set_a = {s for s, v in dist_a.items() if v > 0.0}
    set_b = {s for s, v in dist_b.items() if v > 0.0}
    union = set_a | set_b
    return 0.0 if not union else len(set_a & set_b) / len(union)


def shared_contributions(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> List[Dict[str, object]]:
    """Return shared species ordered by descending Schoener's D contribution min(p_i, q_i)."""
    shared = sorted(set(dist_a.keys()) & set(dist_b.keys()))
    rows = [
        {
            "species": s,
            "overlap": round(min(dist_a[s], dist_b[s]), 6),
            "p_a": round(dist_a[s], 6),
            "p_b": round(dist_b[s], 6),
        }
        for s in shared
    ]
    rows.sort(key=lambda r: (-float(r["overlap"]), str(r["species"])))
    return rows


def classify_pair(canopy_d: float, understory_d: float, threshold: float) -> str:
    """Classify a pair strictly against threshold (> threshold)."""
    canopy_high = canopy_d > threshold
    under_high = understory_d > threshold
    if canopy_high and under_high:
        return "dual_layer_flagged"
    if canopy_high:
        return "canopy_only_flagged"
    if under_high:
        return "understory_only_flagged"
    return "below_threshold"


def compute_layer_metrics(dist_a: Mapping[str, float], dist_b: Mapping[str, float]) -> Dict[str, object]:
    """Compute all overlap metrics and shared species contributions for a single layer."""
    d_val = schoeners_d(dist_a, dist_b)
    cos_val = cosine_similarity(dist_a, dist_b)
    wj_val = weighted_jaccard(dist_a, dist_b)
    sj_val = species_jaccard(dist_a, dist_b)
    return {
        "schoeners_d": round(d_val, 6),
        "cosine": round(cos_val, 6),
        "weighted_jaccard": round(wj_val, 6),
        "species_jaccard": round(sj_val, 6),
        "shared_species": shared_contributions(dist_a, dist_b),
    }


def build_report(
    landforms: Sequence[LandformScatter] = CANONICAL_LANDFORMS,
    threshold: float = DEFAULT_THRESHOLD,
    source_label: str = "embedded_canonical_ScatterBiomes_cs",
) -> Dict[str, object]:
    """Build the complete deterministic JSON-serializable P3-49 overlap report."""
    if not (0.0 <= threshold <= 1.0):
        raise ValueError(f"Threshold must be in [0, 1], got {threshold}")

    seen_ids = [lf.landform_id for lf in landforms]
    if len(seen_ids) != len(set(seen_ids)):
        raise ValueError("Duplicate landform IDs detected.")

    ordered = sorted(landforms, key=lambda lf: lf.landform_id)
    normalized_canopy: Dict[str, Dict[str, float]] = {}
    normalized_under: Dict[str, Dict[str, float]] = {}
    landform_summaries: List[Dict[str, object]] = []

    for lf in ordered:
        c_norm = normalize_weights(lf.canopy_weights)
        u_norm = normalize_weights(lf.understory_weights)
        normalized_canopy[lf.landform_id] = c_norm
        normalized_under[lf.landform_id] = u_norm

        habitat_notes = [
            f"{s}:{SPECIES_HABITAT[s]}" for s in sorted(lf.understory_weights.keys()) if s in SPECIES_HABITAT
        ]
        climate_notes = [
            f"{s}" for s in sorted(lf.canopy_weights.keys()) if s in CLIMATE_BOUND_SPECIES
        ]
        landform_summaries.append(
            {
                "landform_id": lf.landform_id,
                "group": LANDFORM_GROUPS.get(lf.landform_id, "Unknown"),
                "understory_chance": lf.under_chance,
                "canopy_total_weight": sum(lf.canopy_weights.values()),
                "canopy_species_count": len(lf.canopy_weights),
                "understory_total_weight": sum(lf.understory_weights.values()),
                "understory_species_count": len(lf.understory_weights),
                "bedrock_rule": BEDROCK_RULES.get(lf.landform_id, "fixed: Native"),
                "understory_habitat_filters": habitat_notes,
                "climate_bound_canopy": climate_notes,
                "canopy_normalized": {k: round(v, 6) for k, v in c_norm.items()},
                "understory_normalized": {k: round(v, 6) for k, v in u_norm.items()},
            }
        )

    pairs: List[Dict[str, object]] = []
    for lf_a, lf_b in itertools.combinations(ordered, 2):
        id_a, id_b = lf_a.landform_id, lf_b.landform_id
        canopy_m = compute_layer_metrics(normalized_canopy[id_a], normalized_canopy[id_b])
        under_m = compute_layer_metrics(normalized_under[id_a], normalized_under[id_b])

        canopy_d = float(canopy_m["schoeners_d"])
        under_d = float(under_m["schoeners_d"])
        flag = classify_pair(canopy_d, under_d, threshold)
        mean_d = round((canopy_d + under_d) / 2.0, 6)

        pairs.append(
            {
                "landform_a": id_a,
                "landform_b": id_b,
                "group_a": LANDFORM_GROUPS.get(id_a, "Unknown"),
                "group_b": LANDFORM_GROUPS.get(id_b, "Unknown"),
                "flag": flag,
                "mean_schoeners_d": mean_d,
                "understory_chance_a": lf_a.under_chance,
                "understory_chance_b": lf_b.under_chance,
                "understory_chance_delta": round(abs(lf_a.under_chance - lf_b.under_chance), 4),
                "canopy": canopy_m,
                "understory": under_m,
            }
        )

    # Sort deterministically: dual-layer first, then by mean Schoener's D desc, then pair IDs
    pairs.sort(
        key=lambda p: (
            0
            if p["flag"] == "dual_layer_flagged"
            else 1
            if p["flag"] in ("canopy_only_flagged", "understory_only_flagged")
            else 2,
            -float(p["mean_schoeners_d"]),
            str(p["landform_a"]),
            str(p["landform_b"]),
        )
    )

    dual_flagged = [p for p in pairs if p["flag"] == "dual_layer_flagged"]
    canopy_only = [p for p in pairs if p["flag"] == "canopy_only_flagged"]
    under_only = [p for p in pairs if p["flag"] == "understory_only_flagged"]

    return {
        "schema_version": "p3_49_biome_overlap_report.v1",
        "task_id": "P3-49-BIOME-OVERLAP-REPORT-TOOL",
        "data_source": source_label,
        "sources": SOURCE_METADATA,
        "parameters": {
            "primary_metric": "schoeners_d (sum min(p_i, q_i))",
            "auxiliary_metrics": ["cosine", "weighted_jaccard", "species_jaccard"],
            "overlap_threshold": threshold,
            "comparison_operator": ">",
            "landform_count": len(ordered),
            "pair_count": len(pairs),
        },
        "summary": {
            "dual_layer_flagged_count": len(dual_flagged),
            "canopy_only_flagged_count": len(canopy_only),
            "understory_only_flagged_count": len(under_only),
            "any_layer_flagged_count": len(dual_flagged) + len(canopy_only) + len(under_only),
            "max_canopy_schoeners_d": max((p["canopy"]["schoeners_d"] for p in pairs), default=0.0),
            "max_understory_schoeners_d": max((p["understory"]["schoeners_d"] for p in pairs), default=0.0),
            "dual_layer_pairs": [f"{p['landform_a']} <-> {p['landform_b']}" for p in dual_flagged],
            "canopy_only_pairs": [f"{p['landform_a']} <-> {p['landform_b']}" for p in canopy_only],
            "understory_only_pairs": [f"{p['landform_a']} <-> {p['landform_b']}" for p in under_only],
        },
        "caveats": [
            "Raw candidate weights reflect ScatterBiomes.cs (GeneratorVersion 8) before runtime screening.",
            "Canopy 'tree' slot resolves per ForestType (Broadleaf/Conifer/Mixed/Plantation/Secondary) and climate band.",
            "ScatterGeology.cs substitutes country rock (granite, limestone, marble, slate, sandstone, basalt) on 10 varying landforms and pins 4 bedrock landforms.",
            "Understory species 'bamboo' (Highland) and 'reed' (Lowland) are altitude-filtered at runtime, changing realized overlap.",
            "Visual silhouettes, 100-200m screenshots, material/lighting reads, and traversal checks remain local Unity QA per landform-identity.md.",
        ],
        "landforms": landform_summaries,
        "pairs": pairs,
    }


def _pct(val: float) -> str:
    return f"{val * 100.0:.2f}%"


def _top_shared_str(shared: Sequence[Mapping[str, object]], limit: int = 3) -> str:
    top = shared[:limit]
    return ", ".join(f"`{row['species']}` ({_pct(float(row['overlap']))})" for row in top)


def render_markdown(report: Mapping[str, object]) -> str:
    """Render a readable Markdown summary report from the structured report dict."""
    params = report["parameters"]
    summary = report["summary"]
    threshold = float(params["overlap_threshold"])
    pairs: List[Mapping[str, object]] = list(report["pairs"])
    landforms: List[Mapping[str, object]] = list(report["landforms"])

    dual = [p for p in pairs if p["flag"] == "dual_layer_flagged"]
    canopy_only = [p for p in pairs if p["flag"] == "canopy_only_flagged"]
    under_only = [p for p in pairs if p["flag"] == "understory_only_flagged"]
    top_mean = sorted(
        pairs,
        key=lambda p: (-float(p["mean_schoeners_d"]), str(p["landform_a"]), str(p["landform_b"])),
    )[:15]

    lines: List[str] = [
        "# P3-49 Biome Scatter Overlap Report",
        "",
        "## Overview & Methodology",
        f"- **Task**: `{report['task_id']}`",
        f"- **Data source**: `{report['data_source']}` (`ScatterBiomes.cs`, GeneratorVersion 8)",
        f"- **Landforms analyzed**: {params['landform_count']} canonical landforms",
        f"- **Pairs computed**: {params['pair_count']} unordered pairs ($\\binom{{24}}{{2}} = 276$)",
        f"- **Primary metric**: Schoener's $D = \\sum_i \\min(p_i, q_i)$ per layer after independent normalization",
        "- **Auxiliary metrics**: Cosine similarity, Weighted Jaccard (Ruzicka), unweighted Species Jaccard",
        f"- **Flagging threshold**: strictly `> {_pct(threshold)}`",
        "",
        "## Flagged Summary",
        "| Category | Count |",
        "|---|---:|",
        f"| Dual-layer flagged (canopy > {_pct(threshold)} AND understory > {_pct(threshold)}) | **{summary['dual_layer_flagged_count']}** |",
        f"| Canopy-only flagged (canopy > {_pct(threshold)} only) | **{summary['canopy_only_flagged_count']}** |",
        f"| Understory-only flagged (understory > {_pct(threshold)} only) | **{summary['understory_only_flagged_count']}** |",
        f"| Any-layer flagged (union) | **{summary['any_layer_flagged_count']}** |",
        f"| Max canopy Schoener's D | {_pct(float(summary['max_canopy_schoeners_d']))} |",
        f"| Max understory Schoener's D | {_pct(float(summary['max_understory_schoeners_d']))} |",
        "",
    ]

    # Dual-layer flagged table
    lines.extend([
        f"## Dual-Layer Flagged Pairs (Canopy > {_pct(threshold)} AND Understory > {_pct(threshold)})",
        "",
    ])
    if not dual:
        lines.append("_None._")
    else:
        lines.extend([
            "| Pair | Canopy D | Understory D | Mean D | Canopy Cosine / wJac | Understory Cosine / wJac | Top Shared Canopy | Top Shared Understory |",
            "|---|---:|---:|---:|---:|---:|---|---|",
        ])
        for p in dual:
            c, u = p["canopy"], p["understory"]
            lines.append(
                f"| `{p['landform_a']}` ↔ `{p['landform_b']}` | {_pct(c['schoeners_d'])} | {_pct(u['schoeners_d'])} | "
                f"{_pct(p['mean_schoeners_d'])} | {c['cosine']:.3f} / {c['weighted_jaccard']:.3f} | "
                f"{u['cosine']:.3f} / {u['weighted_jaccard']:.3f} | {_top_shared_str(c['shared_species'])} | "
                f"{_top_shared_str(u['shared_species'])} |"
            )
    lines.append("")

    # Canopy-only table
    lines.extend([
        f"## High Single-Layer Pairs — Canopy Only (> {_pct(threshold)})",
        "",
    ])
    if not canopy_only:
        lines.append("_None._")
    else:
        canopy_only_sorted = sorted(
            canopy_only,
            key=lambda p: (-float(p["canopy"]["schoeners_d"]), str(p["landform_a"]), str(p["landform_b"])),
        )
        lines.extend([
            "| Pair | Canopy D | Understory D | Canopy Cosine / wJac | Top Shared Canopy |",
            "|---|---:|---:|---:|---|",
        ])
        for p in canopy_only_sorted:
            c, u = p["canopy"], p["understory"]
            lines.append(
                f"| `{p['landform_a']}` ↔ `{p['landform_b']}` | {_pct(c['schoeners_d'])} | {_pct(u['schoeners_d'])} | "
                f"{c['cosine']:.3f} / {c['weighted_jaccard']:.3f} | {_top_shared_str(c['shared_species'])} |"
            )
    lines.append("")

    # Understory-only table
    lines.extend([
        f"## High Single-Layer Pairs — Understory Only (> {_pct(threshold)})",
        "",
    ])
    if not under_only:
        lines.append("_None._")
    else:
        under_only_sorted = sorted(
            under_only,
            key=lambda p: (-float(p["understory"]["schoeners_d"]), str(p["landform_a"]), str(p["landform_b"])),
        )
        lines.extend([
            "| Pair | Understory D | Canopy D | Understory Chance (A / B) | Understory Cosine / wJac | Top Shared Understory |",
            "|---|---:|---:|---:|---:|---|",
        ])
        for p in under_only_sorted:
            c, u = p["canopy"], p["understory"]
            lines.append(
                f"| `{p['landform_a']}` ↔ `{p['landform_b']}` | {_pct(u['schoeners_d'])} | {_pct(c['schoeners_d'])} | "
                f"{p['understory_chance_a']:.2f} / {p['understory_chance_b']:.2f} | "
                f"{u['cosine']:.3f} / {u['weighted_jaccard']:.3f} | {_top_shared_str(u['shared_species'])} |"
            )
    lines.append("")

    # Top 15 overall pairs by mean D
    lines.extend([
        "## Top 15 Landform Pairs by Mean Schoener's D",
        "",
        "| Rank | Pair | Flag | Canopy D | Understory D | Mean D |",
        "|---:|---|---|---:|---:|---:|",
    ])
    for idx, p in enumerate(top_mean, start=1):
        lines.append(
            f"| {idx} | `{p['landform_a']}` ↔ `{p['landform_b']}` | `{p['flag']}` | "
            f"{_pct(p['canopy']['schoeners_d'])} | {_pct(p['understory']['schoeners_d'])} | "
            f"{_pct(p['mean_schoeners_d'])} |"
        )
    lines.append("")

    # Landform catalog summary
    lines.extend([
        "## Canonical Landform Inventory (24)",
        "",
        "| Landform | Group | Under Chance | Canopy W (Species) | Under W (Species) | Bedrock Rule | Habitat / Climate Notes |",
        "|---|---|---:|---:|---:|---|---|",
    ])
    for lf in landforms:
        notes_parts = []
        if lf["understory_habitat_filters"]:
            notes_parts.append("habitat: " + ", ".join(lf["understory_habitat_filters"]))
        if lf["climate_bound_canopy"]:
            notes_parts.append("climate: " + ", ".join(lf["climate_bound_canopy"]))
        notes = "; ".join(notes_parts) if notes_parts else "—"
        lines.append(
            f"| `{lf['landform_id']}` | {lf['group']} | {lf['understory_chance']:.2f} | "
            f"{lf['canopy_total_weight']} ({lf['canopy_species_count']}) | "
            f"{lf['understory_total_weight']} ({lf['understory_species_count']}) | "
            f"{lf['bedrock_rule']} | {notes} |"
        )
    lines.append("")

    # Caveats & Unity boundary
    lines.extend([
        "## Caveats & Local Unity Boundary",
        "",
    ])
    for caveat in report["caveats"]:
        lines.append(f"- {caveat}")
    lines.append("")
    return "\n".join(lines)


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(
        description="Compute P3-49 canopy & understory scatter overlap across all 24 canonical landforms."
    )
    parser.add_argument(
        "--threshold",
        type=float,
        default=DEFAULT_THRESHOLD,
        help=f"Strict overlap threshold (> threshold) for flagging (default: {DEFAULT_THRESHOLD}).",
    )
    parser.add_argument(
        "--source-cs",
        type=Path,
        default=None,
        help="Optional path to a local ScatterBiomes.cs file to parse instead of embedded canonical weights.",
    )
    parser.add_argument(
        "--json-out",
        type=Path,
        default=Path("out/p3_49_biome_overlap_report.json"),
        help="Output path for structured JSON report.",
    )
    parser.add_argument(
        "--md-out",
        type=Path,
        default=Path("out/p3_49_biome_overlap_report.md"),
        help="Output path for readable Markdown report.",
    )
    args = parser.parse_args(argv)

    if args.source_cs is not None:
        text = args.source_cs.read_text(encoding="utf-8")
        landforms = parse_scatter_biomes_cs(text)
        source_label = f"file:{args.source_cs}"
    else:
        landforms = CANONICAL_LANDFORMS
        source_label = "embedded_canonical_ScatterBiomes_cs"

    report = build_report(landforms=landforms, threshold=args.threshold, source_label=source_label)
    md_text = render_markdown(report)

    args.json_out.parent.mkdir(parents=True, exist_ok=True)
    args.md_out.parent.mkdir(parents=True, exist_ok=True)
    args.json_out.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    args.md_out.write_text(md_text, encoding="utf-8")

    s = report["summary"]
    print(
        f"P3-49 report generated: {report['parameters']['pair_count']} pairs | "
        f"dual={s['dual_layer_flagged_count']} | "
        f"canopy_only={s['canopy_only_flagged_count']} | "
        f"understory_only={s['understory_only_flagged_count']}"
    )
    print(f"JSON: {args.json_out}")
    print(f"MD:   {args.md_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
