# P3-49 Biome Scatter Overlap Report

## Overview & Methodology
- **Task**: `P3-49-BIOME-OVERLAP-REPORT-TOOL`
- **Data source**: `embedded_canonical_ScatterBiomes_cs` (`ScatterBiomes.cs`, GeneratorVersion 8)
- **Landforms analyzed**: 24 canonical landforms
- **Pairs computed**: 276 unordered pairs ($\binom{24}{2} = 276$)
- **Primary metric**: Schoener's $D = \sum_i \min(p_i, q_i)$ per layer after independent normalization
- **Auxiliary metrics**: Cosine similarity, Weighted Jaccard (Ruzicka), unweighted Species Jaccard
- **Flagging threshold**: strictly `> 65.00%`

## Flagged Summary
| Category | Count |
|---|---:|
| Dual-layer flagged (canopy > 65.00% AND understory > 65.00%) | **5** |
| Canopy-only flagged (canopy > 65.00% only) | **3** |
| Understory-only flagged (understory > 65.00% only) | **22** |
| Any-layer flagged (union) | **30** |
| Max canopy Schoener's D | 90.91% |
| Max understory Schoener's D | 94.64% |

## Dual-Layer Flagged Pairs (Canopy > 65.00% AND Understory > 65.00%)

| Pair | Canopy D | Understory D | Mean D | Canopy Cosine / wJac | Understory Cosine / wJac | Top Shared Canopy | Top Shared Understory |
|---|---:|---:|---:|---:|---:|---|---|
| `basalt_terrace` ↔ `volcano_foothills` | 76.92% | 94.64% | 85.78% | 0.908 / 0.625 | 0.996 / 0.898 | `basalt` (30.77%), `basalt_column` (23.08%), `coal_seam` (7.69%) | `tall_grass` (57.14%), `shrub` (25.00%), `fern` (12.50%) |
| `basalt_terrace` ↔ `rift_valley` | 70.51% | 78.57% | 74.54% | 0.845 / 0.545 | 0.942 / 0.647 | `basalt` (30.77%), `basalt_column` (16.67%), `coal_seam` (7.69%) | `tall_grass` (50.00%), `shrub` (28.57%) |
| `cirque` ↔ `mountain` | 70.42% | 75.71% | 73.07% | 0.773 / 0.543 | 0.873 / 0.609 | `granite` (20.00%), `krummholz` (12.50%), `slate` (12.50%) | `dwarf_shrub` (21.43%), `bamboo` (20.00%), `cushion_moss` (14.29%) |
| `rift_valley` ↔ `volcano_foothills` | 65.38% | 75.00% | 70.19% | 0.826 / 0.486 | 0.931 / 0.600 | `basalt` (33.33%), `basalt_column` (16.67%), `coal_seam` (7.69%) | `tall_grass` (50.00%), `shrub` (25.00%) |
| `cavern_outer` ↔ `karst` | 68.89% | 70.45% | 69.67% | 0.887 / 0.525 | 0.833 / 0.544 | `stone_spire` (27.78%), `limestone` (16.67%), `gem_geode` (6.67%) | `fern` (36.36%), `shrub` (25.00%), `flowers` (9.09%) |

## High Single-Layer Pairs — Canopy Only (> 65.00%)

| Pair | Canopy D | Understory D | Canopy Cosine / wJac | Top Shared Canopy |
|---|---:|---:|---:|---|
| `glacier` ↔ `ice_field` | 90.91% | 33.33% | 0.977 / 0.833 | `ice_spire` (45.45%), `moraine` (27.27%), `crystal` (9.09%) |
| `forest` ↔ `river_valley` | 71.21% | 64.71% | 0.948 / 0.553 | `tree` (54.55%), `granite` (8.33%), `log` (8.33%) |
| `ice_field` ↔ `tundra` | 65.66% | 46.67% | 0.738 / 0.489 | `moraine` (27.27%), `granite` (18.18%), `ice_spire` (11.11%) |

## High Single-Layer Pairs — Understory Only (> 65.00%)

| Pair | Understory D | Canopy D | Understory Chance (A / B) | Understory Cosine / wJac | Top Shared Understory |
|---|---:|---:|---:|---:|---|
| `archipelago` ↔ `granite_domes` | 90.00% | 41.67% | 0.35 / 0.35 | 0.967 / 0.818 | `tall_grass` (40.00%), `shrub` (30.00%), `flowers` (20.00%) |
| `forest` ↔ `karst` | 89.84% | 20.00% | 0.60 / 0.40 | 0.982 / 0.816 | `fern` (29.41%), `bamboo` (27.27%), `shrub` (27.27%) |
| `archipelago` ↔ `basalt_terrace` | 78.57% | 7.69% | 0.35 / 0.25 | 0.916 / 0.647 | `tall_grass` (40.00%), `shrub` (28.57%), `fern` (10.00%) |
| `eternal_day` ↔ `grassland` | 77.27% | 32.50% | 0.40 / 0.45 | 0.904 / 0.630 | `flowers` (33.33%), `tall_grass` (27.27%), `shrub` (16.67%) |
| `granite_domes` ↔ `plateau` | 76.92% | 39.74% | 0.35 / 0.35 | 0.871 / 0.625 | `tall_grass` (38.46%), `shrub` (23.08%), `flowers` (7.69%) |
| `archipelago` ↔ `grassland` | 76.67% | 37.50% | 0.35 / 0.45 | 0.927 / 0.622 | `tall_grass` (40.00%), `flowers` (20.00%), `shrub` (16.67%) |
| `granite_domes` ↔ `grassland` | 76.67% | 62.50% | 0.35 / 0.45 | 0.927 / 0.622 | `tall_grass` (40.00%), `flowers` (20.00%), `shrub` (16.67%) |
| `archipelago` ↔ `volcano_foothills` | 75.00% | 0.00% | 0.35 / 0.20 | 0.900 / 0.600 | `tall_grass` (40.00%), `shrub` (25.00%), `fern` (10.00%) |
| `canyon` ↔ `rift_valley` | 75.00% | 14.29% | 0.20 / 0.30 | 0.836 / 0.600 | `shrub` (37.50%), `tall_grass` (25.00%), `succulent` (12.50%) |
| `archipelago` ↔ `eternal_day` | 74.55% | 61.67% | 0.35 / 0.40 | 0.895 / 0.594 | `shrub` (27.27%), `tall_grass` (27.27%), `flowers` (20.00%) |
| `eternal_day` ↔ `granite_domes` | 74.55% | 33.33% | 0.40 / 0.35 | 0.895 / 0.594 | `shrub` (27.27%), `tall_grass` (27.27%), `flowers` (20.00%) |
| `fjord` ↔ `moraine` | 74.55% | 33.33% | 0.30 / 0.30 | 0.825 / 0.594 | `dwarf_shrub` (27.27%), `heather` (18.18%), `cotton_grass` (10.00%) |
| `archipelago` ↔ `rift_valley` | 70.00% | 16.67% | 0.35 / 0.30 | 0.895 / 0.538 | `tall_grass` (40.00%), `shrub` (30.00%) |
| `granite_domes` ↔ `rift_valley` | 70.00% | 16.67% | 0.35 / 0.30 | 0.895 / 0.538 | `tall_grass` (40.00%), `shrub` (30.00%) |
| `archipelago` ↔ `plateau` | 69.23% | 30.77% | 0.35 / 0.35 | 0.844 / 0.529 | `tall_grass` (38.46%), `shrub` (23.08%), `flowers` (7.69%) |
| `basalt_terrace` ↔ `granite_domes` | 68.57% | 7.69% | 0.25 / 0.35 | 0.877 / 0.522 | `tall_grass` (40.00%), `shrub` (28.57%) |
| `karst` ↔ `river_valley` | 67.91% | 22.42% | 0.40 / 0.50 | 0.745 / 0.514 | `bamboo` (23.53%), `fern` (17.65%), `shrub` (17.65%) |
| `cavern_outer` ↔ `eternal_night` | 67.86% | 16.67% | 0.30 / 0.30 | 0.880 / 0.514 | `fern` (42.86%), `shrub` (25.00%) |
| `basalt_terrace` ↔ `grassland` | 66.67% | 7.69% | 0.25 / 0.45 | 0.816 / 0.500 | `tall_grass` (50.00%), `shrub` (16.67%) |
| `cirque` ↔ `tundra` | 66.67% | 64.44% | 0.15 / 0.25 | 0.798 / 0.500 | `dwarf_shrub` (30.00%), `cushion_moss` (26.67%), `tall_grass` (10.00%) |
| `grassland` ↔ `rift_valley` | 66.67% | 12.50% | 0.45 / 0.30 | 0.786 / 0.500 | `tall_grass` (50.00%), `shrub` (16.67%) |
| `grassland` ↔ `volcano_foothills` | 66.67% | 0.00% | 0.45 / 0.20 | 0.830 / 0.500 | `tall_grass` (50.00%), `shrub` (16.67%) |

## Top 15 Landform Pairs by Mean Schoener's D

| Rank | Pair | Flag | Canopy D | Understory D | Mean D |
|---:|---|---|---:|---:|---:|
| 1 | `basalt_terrace` ↔ `volcano_foothills` | `dual_layer_flagged` | 76.92% | 94.64% | 85.78% |
| 2 | `basalt_terrace` ↔ `rift_valley` | `dual_layer_flagged` | 70.51% | 78.57% | 74.54% |
| 3 | `cirque` ↔ `mountain` | `dual_layer_flagged` | 70.42% | 75.71% | 73.07% |
| 4 | `rift_valley` ↔ `volcano_foothills` | `dual_layer_flagged` | 65.38% | 75.00% | 70.19% |
| 5 | `cavern_outer` ↔ `karst` | `dual_layer_flagged` | 68.89% | 70.45% | 69.67% |
| 6 | `granite_domes` ↔ `grassland` | `understory_only_flagged` | 62.50% | 76.67% | 69.58% |
| 7 | `archipelago` ↔ `eternal_day` | `understory_only_flagged` | 61.67% | 74.55% | 68.11% |
| 8 | `forest` ↔ `river_valley` | `canopy_only_flagged` | 71.21% | 64.71% | 67.96% |
| 9 | `archipelago` ↔ `granite_domes` | `understory_only_flagged` | 41.67% | 90.00% | 65.83% |
| 10 | `cirque` ↔ `tundra` | `understory_only_flagged` | 64.44% | 66.67% | 65.56% |
| 11 | `glacier` ↔ `ice_field` | `canopy_only_flagged` | 90.91% | 33.33% | 62.12% |
| 12 | `glacier` ↔ `tundra` | `below_threshold` | 62.63% | 60.00% | 61.31% |
| 13 | `granite_domes` ↔ `plateau` | `understory_only_flagged` | 39.74% | 76.92% | 58.33% |
| 14 | `archipelago` ↔ `grassland` | `understory_only_flagged` | 37.50% | 76.67% | 57.08% |
| 15 | `mountain` ↔ `slate_cliffs` | `below_threshold` | 48.08% | 64.29% | 56.18% |

## Canonical Landform Inventory (24)

| Landform | Group | Under Chance | Canopy W (Species) | Under W (Species) | Bedrock Rule | Habitat / Climate Notes |
|---|---|---:|---:|---:|---|---|
| `archipelago` | Coastal | 0.35 | 12 (5) | 10 (4) | fixed: Native | climate: mangrove |
| `basalt_terrace` | Igneous & Fault | 0.25 | 13 (6) | 7 (3) | pinned: Basalt (basalt/basalt_column) | — |
| `canyon` | Water, Woodland & Arid | 0.20 | 14 (8) | 8 (3) | fixed: Native | — |
| `cavern_outer` | Rock & Open Ground | 0.30 | 18 (10) | 8 (3) | fixed: Native | — |
| `cirque` | Glacial & Deglaciated | 0.15 | 15 (8) | 10 (5) | varies (Native 2, Karst 0, Basalt 0, Granite 3, Slate 3) | habitat: bamboo:Highland; climate: krummholz |
| `desert` | Water, Woodland & Arid | 0.12 | 11 (4) | 7 (3) | fixed: Native | — |
| `eternal_day` | Coastal | 0.40 | 10 (5) | 11 (4) | varies (Native 4, Karst 1, Basalt 1, Granite 1, Slate 1) | — |
| `eternal_night` | Coastal | 0.30 | 12 (6) | 7 (3) | varies (Native 4, Karst 1, Basalt 1, Granite 1, Slate 1) | — |
| `fjord` | Coastal | 0.30 | 12 (5) | 11 (5) | varies (Native 3, Karst 0, Basalt 1, Granite 3, Slate 3) | — |
| `forest` | Water, Woodland & Arid | 0.60 | 12 (4) | 17 (5) | varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1) | habitat: bamboo:Highland |
| `glacier` | Glacial & Deglaciated | 0.08 | 11 (4) | 3 (2) | fixed: Native | — |
| `granite_domes` | Rock & Open Ground | 0.35 | 12 (5) | 10 (4) | pinned: Granite (granite/granite_tor) | climate: cypress |
| `grassland` | Rock & Open Ground | 0.45 | 8 (6) | 12 (3) | varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1) | climate: baobab, cypress |
| `ice_field` | Glacial & Deglaciated | 0.15 | 11 (4) | 4 (2) | fixed: Native | — |
| `karst` | Rock & Open Ground | 0.40 | 15 (7) | 11 (4) | pinned: Karst (limestone/stone_spire/marble) | habitat: bamboo:Highland |
| `moraine` | Glacial & Deglaciated | 0.30 | 12 (5) | 10 (5) | varies (Native 3, Karst 0, Basalt 1, Granite 3, Slate 2) | — |
| `mountain` | Rock & Open Ground | 0.30 | 16 (9) | 14 (5) | varies (Native 2, Karst 1, Basalt 1, Granite 3, Slate 3) | habitat: bamboo:Highland; climate: krummholz |
| `plateau` | Rock & Open Ground | 0.35 | 13 (8) | 13 (5) | varies (Native 3, Karst 1, Basalt 2, Granite 1, Slate 3) | habitat: bamboo:Highland; climate: baobab, cypress |
| `rift_valley` | Igneous & Fault | 0.30 | 12 (7) | 8 (3) | fixed: Native | — |
| `river_valley` | Water, Woodland & Arid | 0.50 | 11 (5) | 17 (5) | varies (Native 4, Karst 2, Basalt 1, Granite 2, Slate 1) | habitat: bamboo:Highland, reed:Lowland |
| `slate_cliffs` | Rock & Open Ground | 0.30 | 13 (7) | 10 (4) | pinned: Slate (slate) | habitat: bamboo:Highland; climate: krummholz |
| `swamp` | Water, Woodland & Arid | 0.60 | 14 (5) | 12 (3) | fixed: Native | habitat: reed:Lowland; climate: mangrove |
| `tundra` | Glacial & Deglaciated | 0.25 | 9 (6) | 15 (5) | fixed: Native | climate: krummholz |
| `volcano_foothills` | Igneous & Fault | 0.20 | 13 (6) | 8 (3) | fixed: Native | — |

## Caveats & Local Unity Boundary

- Raw candidate weights reflect ScatterBiomes.cs (GeneratorVersion 8) before runtime screening.
- Canopy 'tree' slot resolves per ForestType (Broadleaf/Conifer/Mixed/Plantation/Secondary) and climate band.
- ScatterGeology.cs substitutes country rock (granite, limestone, marble, slate, sandstone, basalt) on 10 varying landforms and pins 4 bedrock landforms.
- Understory species 'bamboo' (Highland) and 'reed' (Lowland) are altitude-filtered at runtime, changing realized overlap.
- Visual silhouettes, 100-200m screenshots, material/lighting reads, and traversal checks remain local Unity QA per landform-identity.md.
