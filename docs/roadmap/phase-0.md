# P0 Foundation

**Exit Criteria**: Unity project opens; EditMode tests run from CLI; data schemas and validator work; core docs and rules in place.

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P0-01 | Documentation skeleton (`CLAUDE.md`, `AGENTS.md`, rules, design, roadmap) | Docs exist and confirmed by user | ✅ |
| P0-02 | Unity 6 LTS + URP project (Win x64, Input System, LFS, `PC`/`SteamDeck` quality profiles) | Opens cleanly; real paths in `CLAUDE.md`; both profiles present | ✅ |
| P0-03 | `.editorconfig`, Roslyn analyzers, feature `.asmdef` skeleton | 0 warnings; cross-feature `Internal/` ref fails compile | ✅ |
| P0-04 | `Core/Contracts` (`Contract.Requires/Ensures`, stripped in Release) & `Core/Random/Pcg32` | Unit-tested; `Pcg32` matches official vectors (mandatory review) | 🟨 |
| P0-05 | `Data/schemas/*.schema.json` + `tools/validate-data` | Valid samples pass; invalid inputs emit readable errors | ✅ |
| P0-05a | Validator robustness for invalid inputs | Non-standard constants/root nulls rejected; typed errors keep cross-file diagnostics; nonzero exit code | ✅ |
| P0-06 | Editor JSON -> ScriptableObject importer | Re-import updates registry lookups by ID | ✅ |
| P0-07 | CI (GitHub Actions + GameCI) EditMode tests & data validation | Runs on PRs; failures block merge | ✅ |
| P0-07a | CI EditMode speedup (`-releaseCodeOptimization`, cache split, `DungeonPlannerTests`/`ChunkQuadtreeTests`) | Significantly faster green CI; cache kept on failure | ✅ |
