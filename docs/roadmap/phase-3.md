# P3 World Generation

**Exit Criteria**: Seed + planet type generates landforms, roads/settlements, biomes, region graph, dungeons, and BOSS playable from landing to BOSS clear.
Docs: `../design/planet-world.md`, `../architecture/planet-tech.md`

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P3-02 | Procedural landform synth `LandformSynth` (12 integer-math tags, ADR-0008) | All tags distinct; bit-identical across backends (mandatory review) | 🟨 |
| P3-03 | Gnomonic landform stamp tiling + edge blending | Stamps recognizable; seamless borders (mandatory review) | 🟨 |
| P3-11 | Roads & settlements (`SettlementPlanner` spanning tree, plots, views) | Regions reachable by road; no sea/overlapping buildings; snapshot | 🟨 |
| P3-04 | Biomes (latitude x elevation x moisture x planet type; `WorldGen.PlanetBiome`, `_MoistureBias` in `CosmiBiome.hlsl`, `PlanetLook.PaintFor` fix covering all 10 planets; EditMode/PlayMode green; `Logs/biome-planets-review.html`, 10 open-vista `Logs/biome-*.png`, 45/45 pairs distinct, visual pick accepted after 8-variant `SceneryMeshes`, 4–6 variant `CropMeshes`, 50/50 GLB mix & 4-variant `FarSceneryMeshes`). Pending: mandatory `Api/` review | 10 planet types visually distinct | 🟨 |
| P3-04a | Local environment wiring (landform speed mods, 180 s weather rotation) | Accurate core/outside mods; regressions for transitions | ✅ |
| P3-04b | Active weather manipulation (8 kinds, 180 s CD, HUD/journal info) | Rejects invalid/CD casts; region-scoped; trilingual strings | ✅ |
| P3-05 | Region graph (Voronoi + connectivity) & affixes | 1000 seeds: 100% reach BOSS | ✅ |
| P3-06 | POIs, creature habitats, wild spawning | POI density meets per-km² budget | ✅ |
| P3-07 | Diablo-style room dungeons (`RoomDungeonPlanner`, independent scene, atmosphere, wall dressing, culture, chests, affixes) | Snapshot tests; no sealed rooms (mandatory review) | 🟨 |
| P3-08 | Quest chain generation & BOSS encounter framework | >= 1 main quest + 1 BOSS per planet | ✅ |
| P3-09 | Biome scatter (flora/rocks/interactables) | No floating or clipped objects | ✅ |
| P3-12 | Destructible world props (ADR-0009/0010, materials, drops, sleep writeback, stealth) | Per-material tests; all 10 elements drop; no LOD respawn; PlayMode pass-through | 🟨 |
| P3-13 | Advanced terrain dungeons (10 elemental terrains only; general surface stays open) | 900 seeds: dungeon paths/rooms reachable; no global walls on open surface; snapshot | 🟨 |
| P3-14 | Settlement walls & gates (destructible; stone/palisade/fence/ruin) | Gate-only entry until breached; snapshot | ✅ |
| P3-15 | Factories (`BuildingKind.Factory`, dry flat plot) | Cities include non-overlapping factory when space permits; snapshot | ✅ |
| P3-16 | Tunnels linking mountain/canyon entrances via independent interior scene (ADR-0011) | Bidirectional travel; party follows; no dead-end seals; refuses entry in combat | 🟨 |
| P3-17 | Destructible road vehicles (5 types, deterministic paths, body overlap resolution) | Consistent positions per seed; drops materials; never traps actors | 🟨 |
| P3-18 | Settlement/road/camp NPCs (procedural looks, bounded sampling, flee, dialogues/services) | Consistent per seed; visible individual variation within style | 🟨 |
| P3-18a | Procedural NPC art (silhouette, face, outfit, boots) | Race/role distinct; grounded boots; < 45k verts | ✅ |
| P3-18b | Procedural NPC skeletal gait & weight shift | Planted stance foot, toe lift, clean idle return | ✅ |
| P3-19 | Natural fauna/flora (age/health variation, destructible ambient critters, wild scars/wounds) | Consistent per seed; recognizable biome mix | ✅ |
| P3-20 | Understory scatter layer (`ScatterPlanner` v2: shrubs, bamboo, silvergrass) | Canopy snapshot unchanged; elevation bands respected; collision flags correct | 🟨 |
| P3-21 | Crop fields (12 crops, grass stealth / orchard fruit) | Dry, non-overlapping plots; snapshot | ✅ |
| P3-22 | Geothermal features (7 kinds) + seismic eruption schedule (`Logs/quake-*.png` visual pick accepted) | Rule tests per feature; deterministic positions & timing | 🟨 |
| P3-23 | Seabed features (5 kinds) + underwater diving/oxygen/combat (`underwater.md`; `Logs/dive-*.png`, visual pick accepted) | Rule tests and PlayMode verification | 🟨 |
| P3-24 | Geological variants (4 bedrocks + `LandformSynth` v2 karst/basalt/granite/slate, 8 stone finishes, chipped basalt columns; `Logs/geology-*.png` & `Logs/stone-*.png` visual pick accepted) | Recognizable bedrocks and weathering at landscape and prop scale, v1 12 landforms bit-identical | 🟨 |
| P3-25 | Landform-driven scatter density and species tables (`ScatterBiomes`, `GeneratorVersion` 4) | Species restricted to table; consistent forest type; deterministic | ✅ |
| P3-26 | Seasons (visuals, winter snow movement mods, weather ban table in `WeatherField` v3, seasonal species weights in `RunPlanner`, 4 seasonal ingredients/foods in `FoodCatalog` + `strings.json`, HUD/journal done; `Logs/season-*.png` visual pick accepted) | Consistent season per seed; distinct visuals (`Logs/season-*.png`); identical collisions (mandatory review) | 🟨 |
| P3-27 | Minerals & mining (10 element jewels, geode pools, earth/metal move bonus) | Gems drop matching jewels; mining vs normal bonus verified | ✅ |
| P3-28 | Polar landforms (`tundra`/`glacier`/`cirque`/`moraine`, per-stamp snowline) & floating sea icebergs (`SeaIcebergPlanner`/`SeaIcebergView`, 3 variants, colliders, polar belt rule; `Logs/iceberg-polar-sea.png` visual pick accepted). Pending: mandatory review | Restricted to ice planet / polar belt; deterministic tests & PlayMode view pass | 🟨 |
| P3-29 | Landmarks & dungeon entrances (8 + 5 advanced kinds; `Logs/landmark-*.png`, 17 visual pick accepted; P3-07 interior wiring + multi-trial lobby dressing/props/mood fix + entrance portals; `LandmarkInteractionRules`/`LandmarkDiscoveryState` tower survey map reveal, walkable floating decks, orbital tether, trilingual prompts, minimap markers; `LandmarkLodRules` + `BuildFarSilhouette` spherical horizon LOD scaled by perf preset). Pending: mandatory `Api/` & spherical math review | Snapshot; dry/non-overlapping; distinct silhouettes | 🟨 |
| P3-30 | Dungeon dark atmosphere, lighting, vignette, audio, affix plates, loot bursts. Pending: Steam Deck perf & manual playtest | Open surface unchanged; Deck fps; manual playtest | 🟨 |
| P3-31 | Wild creature ecology (niches, habits, wandering variance, 2v2 cap, save v11). Pending: draft promotion | Schema/semantic checks; migration & repro verified | 🟨 |
| P3-32 | Battle travelers (32 jobs, independent RNG, sightline pursuit, 25 m dodge) | Deterministic; existing gen untouched; level between wild and BOSS | 🟨 |
| P3-33 | Terrain trials (10 masters, dungeon guide, guaranteed BOSS capture, vessel recipes) | Full PlayMode flow per advanced terrain (mandatory review) | 🟨 |
| P3-34 | Weather & day-phase overhaul (integer fBM 8+10 vector, surface accumulation, anomalies, diurnal activity) | Bit-identical cross-backend; anomalies locked to landforms; `ReproProbe` covered | 🟨 |
| P3-35 | Wind direction, gusts & storm debris (`Logs/wind-gale-debris.png` visual pick accepted) | Deterministic; `ReproProbe` v9 covered; screenshots | 🟨 |
| P3-36 | Deterministic lightning strikes (high/metal/lone-tree weights, telegraphs, ignite) | Identical strikes/times; dmg inside ring only; elec resist >= 100% immune | 🟨 |
| P3-37 | Fire spread & 6 fire kinds (1 s fixed step, rain extinguish, scorched earth; `Logs/fire-kinds-*.png` & `lightning-strike-night.png` visual pick accepted) | Downwind spreads faster; heavy rain extinguishes; `Logs/fire-kinds-*.png` | 🟨 |
| P3-38 | Wind field v2 (3-cell circulation, 4 vortex scales, spiral typhoon; `WindVortex.shader` helical ribbons + vapor/cloud collar + tangential streaks + 3D natural & man-made debris in `VortexView`, `Logs/wind-vortices.png` visual pick accepted) | `WindFieldTests`; `ReproProbe` v11 hashes discrete spawns/spin | 🟨 |
| P3-39 | Slope-avoiding roads & cultural paving (`SettlementPlanner` v5, `ToonRoad`; `Logs/road-*.png`, `arch-*.png`, `walls-*.png`, `factory-*.png` visual pick accepted) | v4 unchanged without height; lower avg slope with height | 🟨 |
| P3-40 | Latitude x elevation flora & roadside fauna (`ScatterPlanner` v7, `FieldSpecimen` v4; `Logs/scenery-*.png` & `field-*.png` visual pick accepted) | `ClimateFloraTests` / `SceneryMeshesTests`; snapshot updated | 🟨 |
| P3-41 | Story geography & strongholds (`WORLD_MAP_ATLAS.md`). Done: Cradle landmarks, Singularity Dome (`#9`), Silent Canopy, 4 Black Hole strongholds (ADR-0011), `#3` Bronze Star-Charter Plaza, 9x2 settlement blockade/civil hidden props, 64 trilingual settlement/terrain/stronghold/landmark l10n keys wired (`strings.json`, `SettlementDisplayName`, `CradleLandmarks`) | Preserve base `LobbyPlanetPlanner` topology or re-baseline snapshot; interiors use ADR-0011 (mandatory review) | 🟨 |
| P3-10 | Cross-machine generation reproducibility (local Mono vs IL2CPP `Q-T6(b) PASS`: 0/150 discrete diffs, max height diff 1.63 mm, landing disp 0.21 mm) | Two Windows machines pass `tools/repro/compare.py --policy b` (ADR-0007) | 🟦 |
