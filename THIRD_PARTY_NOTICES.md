# Third-Party Software & Font Notices — Cosmos Chimera

- **Task ID**: `SM-15` (`P7-04`)
- **Base Commit**: `9df5573b`
- **Audit Date**: `2026-12-14`
- **Sources Scanned**: `Packages/manifest.json` (52 declared Unity packages & built-in modules), `tools/requirements.txt` (3 declared Python toolchain dependencies), and project UI typography (`docs/design/ui.md`).

Cosmos Chimera incorporates or relies on the following third-party software packages, runtime modules, development/CI libraries, and font assets. All copyrights belong to their respective owners.

---

## 1. Unity Engine Packages & Third-Party Libraries (`Packages/manifest.json`)

| Package ID | Display Name | Version | License | Copyright / Upstream | Usage Scope |
|---|---|---|---|---|---|
| `com.unity.ai.navigation` | Unity AI Navigation | `2.0.16` | Unity Companion License | Unity Technologies | Runtime NavMesh baking and pathfinding |
| `com.unity.burst` | Unity Burst Compiler | `1.8.31` | Unity Companion License | Unity Technologies | LLVM-based high-performance C# job compilation |
| `com.unity.cinemachine` | Unity Cinemachine | `3.1.7` | Unity Companion License | Unity Technologies | Procedural third-person / first-person spherical camera rig |
| `com.unity.cloud.gltfast` | Unity glTFast | `6.21.0` | Apache-2.0 | Unity Technologies / Andreas Atteneder | Runtime glTF / GLB 3D creature and character model loader |
| `com.unity.collab-proxy` | Unity Version Control (Plastic SCM Proxy) | `2.14.0` | Unity Companion License | Unity Technologies | Editor version-control integration (Editor-only) |
| `com.unity.collections` | Unity Collections | `2.7.1` | Unity Companion License | Unity Technologies | Native unmanaged containers for Burst/Jobs |
| `com.unity.ide.rider` | JetBrains Rider Editor Integration | `3.1.0` | Unity Companion License | Unity Technologies | IDE project generation (Editor-only) |
| `com.unity.ide.visualstudio` | Visual Studio Editor Integration | `2.0.26` | Unity Companion License | Unity Technologies | IDE project generation (Editor-only) |
| `com.unity.inputsystem` | Unity Input System | `1.20.1` | Unity Companion License | Unity Technologies | Cross-platform keyboard, mouse, XInput, and Steam Deck gamepad input |
| `com.unity.mathematics` | Unity Mathematics | `1.3.3` | MIT | Unity Technologies | SIMD-friendly vector/quaternion math library |
| `com.unity.meshopt.decompress` | meshoptimizer mesh compression for Unity | `0.3.0-exp.1` | Unity Terms of Service (bundles meshoptimizer under MIT) | Unity Technologies / Arseny Kapoulkine | Runtime/import decoding of `EXT_meshopt_compression` GLB assets (ADR-0017) |
| `com.unity.multiplayer.center` | Unity Multiplayer Center | `1.0.1` | Unity Companion License | Unity Technologies | Multiplayer setup tooling (Editor-only) |
| `com.unity.nuget.newtonsoft-json` | Newtonsoft.Json (Json.NET) | `3.2.2` | MIT | James Newton-King | JSON serialization for game catalogs, saves, and telemetry |
| `com.unity.pipeline` | Unity Pipeline Core | `0.10.0-exp.1` | Unity Companion License | Unity Technologies | Render pipeline infrastructure |
| `com.unity.render-pipelines.universal` | Universal Render Pipeline (URP) | `17.3.0` | Unity Companion License | Unity Technologies | Japanese cel-shaded rendering, HDR volume grading, volumetric beams, and FXAA/MSAA |
| `com.unity.test-framework` | Unity Test Framework (with NUnit) | `1.6.0` | MIT | Unity Technologies / NUnit Project | EditMode and PlayMode automated test runner (Test-only) |
| `com.unity.timeline` | Unity Timeline | `1.8.13` | Unity Companion License | Unity Technologies | Cutscene, egg-hatching, and Plus Move sequencing |
| `com.unity.ugui` | Unity uGUI & TextMeshPro | `2.0.0` | Unity Companion License (bundles Liberation Sans under SIL OFL 1.1) | Unity Technologies | Canvas UI and SDF text rendering |
| `com.unity.visualscripting` | Unity Visual Scripting | `1.9.12` | Unity Companion License | Unity Technologies | Graph scripting runtime package |

## 2. Unity Built-in Engine Modules (`Packages/manifest.json`)

All 34 built-in Unity engine modules declared in `Packages/manifest.json` are licensed under the **Unity Software Terms of Service / Unity Companion License** (Copyright © Unity Technologies).

| Module Package ID | Version | License | Copyright |
|---|---|---|---|
| `com.unity.modules.accessibility` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.adaptiveperformance` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.ai` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.androidjni` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.animation` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.assetbundle` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.audio` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.cloth` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.director` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.imageconversion` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.imgui` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.jsonserialize` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.particlesystem` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.physics` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.physics2d` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.screencapture` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.terrain` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.terrainphysics` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.tilemap` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.ui` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.uielements` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.umbra` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unityanalytics` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unitywebrequest` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unitywebrequestassetbundle` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unitywebrequestaudio` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unitywebrequesttexture` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.unitywebrequestwww` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.vectorgraphics` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.vehicles` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.video` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.vr` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.wind` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |
| `com.unity.modules.xr` | `1.0.0` | Unity Software Terms of Service / Unity Companion License | Unity Technologies |

## 3. Python Build, Validation & CI Toolchain (`tools/requirements.txt`)

The following open-source Python packages are used strictly for offline catalog validation, balance simulation, and CI verification and are not bundled into distributed game client binaries.

| Package ID | Version Constraint | License | Copyright / Upstream | Usage Scope |
|---|---|---|---|---|
| `jsonschema` | `>=4.18` | MIT | Julian Berman | JSON Schema validation for game catalog SSOT (build/CI tooling only; not shipped in game binaries) |
| `pytest` | `>=8.0` | MIT | Holger Krekel and pytest-dev team | Automated Python unit and contract test suite (build/CI tooling only; not shipped in game binaries) |
| `PyYAML` | `>=6.0` | MIT | Kirill Simonov and Ingy döt Net | YAML parsing for CI workflow validation in Python test suite (build/CI tooling only; not shipped in game binaries) |

## 4. Typography & Font Licenses

| Font Asset | Version | License | Copyright / Upstream | Usage Scope |
|---|---|---|---|---|
| Liberation Sans (TextMeshPro Default SDF) (`font_liberation_sans_sdf`) | `2.1.5` | SIL OFL 1.1 | Copyright (c) 2012 Red Hat, Inc. / Liberation Fonts Project | Bundled via com.unity.ugui (TextMeshPro) for Latin glyphs and UI numerals |
| Noto Sans CJK / Source Han Sans (TC / JP) (`font_noto_sans_cjk`) | `2.004` | SIL OFL 1.1 | Copyright (c) 2014-2026 Adobe & Google LLC | Primary open-source CJK typography standard for Traditional Chinese (zh-TW) and Japanese (ja) UI and Steam Deck 7-inch readability |
| OS System CJK Fallback Fonts (Runtime Resolved via UitkRuntimeHost) (`font_os_cjk_fallback`) | `OS-provided` | OS System License (not redistributed) | Respective Operating System Vendors (Microsoft / SteamOS) | Dynamic runtime fallback resolved locally on Windows (Microsoft JhengHei / Yu Gothic UI) and SteamOS/Proton without redistributing proprietary font binaries |

---

## 5. Reference Open-Source License Texts

### MIT License (Applies to `com.unity.nuget.newtonsoft-json`, `com.unity.mathematics`, `com.unity.meshopt.decompress` bundled meshoptimizer, `com.unity.test-framework` / NUnit, `jsonschema`, `pytest`, `PyYAML`)

```text
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Apache License, Version 2.0 (Applies to `com.unity.cloud.gltfast`)

```text
Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at:

    http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

### SIL Open Font License, Version 1.1 (Applies to Liberation Sans & Noto Sans CJK / Source Han Sans)

```text
This Font Software is licensed under the SIL Open Font License, Version 1.1.
Permission is hereby granted, free of charge, to any person obtaining a copy
of the Font Software, to use, study, copy, merge, embed, modify, redistribute,
and sell modified and unmodified copies of the Font Software, subject to the
conditions of the SIL Open Font License 1.1 (https://openfontlicense.org/).
The Font Software is provided "AS IS", without warranty of any kind.
```
