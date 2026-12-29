# P1 Planet Vertical Slice

**Exit Criteria**: Walk/jump full loop around R=640 m procedural planet in 3rd/1st person; crack-free LOD; toon style baseline; 60 fps on target PC, >= 30 fps measured on Steam Deck per phase.
Docs: `../architecture/planet-tech.md`, `../decisions/ADR-0001-cube-sphere.md`

Vegetation work packages for P1-09/12/14/15/18/20 and related world and performance items live in [phase-1-vegetation.md](phase-1-vegetation.md).

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P1-01 | `PlanetConfig`, `PlanetFrame` (up/east/north), direction <-> position | Unit tests: orthonormal basis; up points away from center | 🟨 |
| P1-02 | Cube-sphere quadtree + equal-area mapping + LOD split/merge | Full loop with no cracks or popping (video check) | 🟨 |
| P1-03 | Jobs + Burst chunk meshes; publish camera-range collision with visible leaves and bake outer colliders asynchronously | Main thread < 2 ms/frame; colliders within ~128 m, no first-frame camera gap | 🟨 |
| P1-04 | Height function `height(dir)`: layered 3D noise | Snapshot test; deterministic for seed | 🟨 |
| P1-05 | Spherical Rigidbody controller (custom gravity, slopes, jump) + Cinemachine 3rd/1st person | No jitter/flips at poles or cube-face seams (mandatory review) | 🟨 |
| P1-06 | Navigation prototype: local NavMesh vs steering | Comparison report and decision in `planet-tech.md` | ✅ |
| P1-07 | URP toon shading (terrain/characters), inverted-hull outlines, atmospheric fog (`Logs/style-*.png`, `Logs/volfog-review.html`; visual pick accepted; EditMode material/pass tests green) | Passes reference screenshot comparison | 🟨 |
| P1-08 | Sky: day-night cycle + starfield skybox (shared with `LobbyPlanet`; 24h cycle/starfield/moon handoff PlayMode tests green, `Logs/volfog-review.html` visual pick accepted) | Seamless transitions | 🟨 |
| P1-09 | GPU-instanced grass/vegetation + wind | 100k blades at 60 fps (mandatory review) | 🟨 |
| P1-10 | Radius tier switching (`R=320/640/1280`) | All three walkable; horizon matches formula | ✅ |
| P1-11 | Procedural stroke texture & triplanar biome blending (`CosmiBiome.hlsl`) | Approved screenshots; `_StrokeStrength=0` disables strokes | ✅ |
| P1-12 | Dense grass ring with fern and clover colonies under trees, rushes, rosettes and fescue. Seasonal flowers, seed heads and weather on foliage and rock (`Logs/cover-*.png`, `Logs/meadow-*.png`, `Logs/season-*-sward.png`; visual pick accepted) | Steam Deck 800p >= 30 fps; screenshot approval (mandatory review) | 🟨 |
| P1-13 | Shore foam, refraction, caustics, wind-driven waves (`SeaWaves`), texture-filtered ripple noise and fixed coastal benchmark (`Logs/sea-*.png` visual pick accepted) | Wave physics tests pass; user picks `Logs/sea-*.png` (mandatory review) | 🟨 |
| P1-14 | Height fog & sun shafts (`VolumetricAtmosphere`, weather-tinted; EditMode/PlayMode tier, night, indoor & underwater tests green; `Logs/volfog-review.html` visual pick accepted). Pending: Deck perf | Screenshot approval (`Logs/volfog-*.png`); Steam Deck >= 30 fps | 🟨 |
| P1-15 | Merged LOD beyond 90 m with separate birch, cypress and palm silhouettes, matched tree girth and a full-height transition (`FarScenery`) | Trees/buildings visible past 90 m; Deck perf pending | ✅ |
| P1-16 | Imported art override pipeline (`IAssetMeshProvider`, `AssetOverrideTable`, 67 clean-geometry GLBs wired in `Demo.unity` [52 LOD0 + 15 LOD1]; 64 legacy UV-projected `imgs > 0` GLBs + 13 solid-blob-canopy/bush GLBs gated out to leafy procedural fallbacks pending Forge rebuild in `../tech-debt.md#P1-16-A1～A3`, `ArchEra`/`Tradition` hints, 1:1 GLB gear sockets, crop footprint clamp; procedural crowns/conifers/cypress/krummholz/cushions upgraded to zero solid blobs/cones; `Logs/p1-16-*.png` visual pick accepted) | Per-category asset acceptance | 🟨 |
| P1-17 | Procedural gear looks (`GearLooks.Sample`, per-item seed, placeholder/shield/mount meshes, 7-slot kits; v5 contracts restored & EditMode covered, `gear-looks-v5.txt` bit-identical; `Logs/gear-review.html`, `gear-*.png` 56, `paperdoll-*.png` 6 visual pick accepted). Pending: v5 snapshot review | Deterministic EditMode tests; visual review | 🟨 |
| P1-18 | Forked branches, root flares, contact shadows and seasonal litter (`Logs/season-*-tree.png`, `-roots.png`, `-floor.png`), rock arches, shelves, slope-fitted talus and layered ranges (`Logs/bedrock-*_planet.png`), cliff ribs, slope vegetation, valley haze and riverbeds (`Logs/cliff-compare.html`, `cliff-*.png`, `riverbed-*.png`, `prop-*.png`; visual pick accepted) | Deterministic, user picks testbed screenshots (mandatory review), [forest floor and river shoals](../open-questions.html#VP-TERRAIN-55), [crown silhouettes, winter forks, grass and sky](../open-questions.html#VP-TERRAIN-56), [far tree profiles, mountain spurs and low clouds](../open-questions.html#VP-TERRAIN-57), [grove profiles, summits and cloud outlines](../open-questions.html#VP-TERRAIN-58), [spring foliage, banks and pool depth](../open-questions.html#VP-TERRAIN-59) | 🟨 |
| P1-19 | Procedural everyday objects (ADR-0016, 105 slots across 8 eras, NPC/settlement/dungeon/vehicle wiring; `Logs/objects-runtime-*.png` 105, `npc-*.png` 53, `settlement-props-*.png` 7, `dungeon-*.png` 14 visual pick accepted). Pending: reproducibility review | Deterministic tests/snapshots; screenshot acceptance | 🟨 |
| P1-20 | Visual upgrades: planet/time/weather HDR grading (10 planets), cel shading bands, Deck FXAA, outline color/distance (`ToonStyleTests` + URP HDR/32³ LUT/MSAA checks & `SceneryTests` `GradeVolume`/FXAA PlayMode green; `Logs/style-*.png` & `Logs/volfog-review.html` visual pick accepted). Weather lighting (`Logs/WeatherLight/index.html`) covers cumulus, wet ground, foliage near fires, clearing mist and rainbows. Snow banks, frost, puddle sky tint, updrafts and backlit steam (`Logs/Squall/index.html`) await visual approval. Pending: Deck perf | User picks before/after & style screenshots; Deck frame time unchanged except FXAA | 🟨 |
| P1-21 | [Terrain Art](terrain-art.md) 01 Ice planet tundra | Same-seed/camera glacier & cirque comparisons logged | ✅ |
| P1-22 | [Glacier Weather](terrain-art.md#ice-02) | 8 weather presets, diamond dust, melt screenshots | ✅ |
| P1-23 | [Cradle Surface](terrain-art.md#cradle-03) | 5 surfaces, day cycle, seasons, weather sim | ✅ |
