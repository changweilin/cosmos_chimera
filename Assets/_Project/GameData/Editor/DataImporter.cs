using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.GameData.Editor
{
    /// <summary>Counts of assets touched by one import.</summary>
    /// <remarks>Pre: none. Post: all counts >= 0. Side effects: none.</remarks>
    public readonly struct DataImportReport
    {
        /// <summary>Creates a report.</summary>
        /// <remarks>Pre: counts >= 0. Post: fields set. Side effects: none.</remarks>
        public DataImportReport(int created, int updated, int deleted)
        {
            Created = created;
            Updated = updated;
            Deleted = deleted;
        }

        /// <summary>Definition assets created.</summary>
        public int Created { get; }

        /// <summary>Existing definition assets overwritten in place (GUID kept).</summary>
        public int Updated { get; }

        /// <summary>Definition assets deleted because their id left the source data.</summary>
        public int Deleted { get; }

        /// <inheritdoc />
        public override string ToString() => $"created {Created}, updated {Updated}, deleted {Deleted}";
    }

    /// <summary>Imports Data/**/*.json into definition assets plus one <see cref="GameDatabase"/>. REQ: P0-06, ADR-0004.</summary>
    /// <remarks>
    /// Two phases: parse + resolve everything, then write. Any error aborts before the first write so a bad
    /// batch never leaves a half-updated database (assets referencing ids that no longer exist).
    /// Existing assets are overwritten in place rather than recreated so their GUIDs, and therefore every
    /// scene/prefab reference to them, survive a re-import.
    /// </remarks>
    public static class DataImporter
    {
        /// <summary>Where generated assets live (overview.md: Assets/_Project/Data, never hand-edited).</summary>
        public const string DefaultOutputFolder = "Assets/_Project/Data";

        /// <summary>File name of the registry asset inside the output folder.</summary>
        public const string DatabaseFileName = "GameDatabase.asset";

        // Source folder (tools/validate-data KINDS) → asset subfolder.
        private const string MovesSrc = "moves";
        private const int MaxDurationMs = 600000; // common.schema.json#/$defs/durationMs
        private const string TraitsSrc = "traits";
        private const string PlanetTypesSrc = "planet-types";
        private const string CreaturesSrc = "creatures";
        private const string RelationsSrc = "relations";
        private const string NichesSrc = "niches";
        private const string FieldUtilitiesSrc = "field-utilities";
        private const string NichesOut = "Niches";
        private const string MovesOut = "Moves";
        private const string TraitsOut = "Traits";
        private const string PlanetTypesOut = "PlanetTypes";
        private const string CreaturesOut = "Creatures";

        private static readonly Regex SnakeCase = new Regex("^[a-z][a-z0-9]*(_[a-z0-9]+)*$");

        private static readonly JsonLoadSettings LoadSettings = new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
        };

        private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            DateParseHandling = DateParseHandling.None,
        });

        /// <summary>The repo-root Data/ folder.</summary>
        /// <remarks>Pre: running in the Editor. Post: absolute path (may not exist). Side effects: none.</remarks>
        public static string DefaultSourceRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data"));

        [MenuItem("Cosmimera/Data/Import All")]
        private static void ImportFromMenu()
        {
            try
            {
                DataImportReport report = Import(DefaultSourceRoot, DefaultOutputFolder);
                Debug.Log("Data import: " + report);
            }
            catch (DataImportException e)
            {
                Debug.LogError(e.Message);
            }
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.GameData.Editor.DataImporter.ImportAllBatch [-dataRoot DIR] [-fieldUtilitiesOnly]</c>.</summary>
        /// <remarks>
        /// Pre: Unity started with -batchmode. Post: exits the Editor with 0 on success, 1 on any error.
        /// Side effects: same as <see cref="Import"/>; terminates the process.
        /// </remarks>
        public static void ImportAllBatch()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-dataRoot");
            string root = i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : DefaultSourceRoot;
            try
            {
                DataImportReport report = Array.IndexOf(args, "-fieldUtilitiesOnly") >= 0
                    ? ImportFieldUtilities(root, DefaultOutputFolder) : Import(root, DefaultOutputFolder);
                Debug.Log($"Data import from {root}: {report}");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Imports every definition under <paramref name="sourceRoot"/> into <paramref name="outputFolder"/>.</summary>
        /// <remarks>
        /// Pre: sourceRoot is an existing directory laid out like Data/ (creatures/ moves/ traits/ relations/
        ///      planet-types/; missing folders mean "none"); the data passed tools/validate-data (this importer
        ///      re-checks only what it needs to build references, not every schema rule);
        ///      outputFolder is an "Assets/..." project path; not called during asset editing batches.
        /// Post: outputFolder holds one asset per id and GameDatabase.asset listing them; assets whose id left the
        ///       source are deleted; existing assets keep their GUID.
        /// Side effects: creates/overwrites/deletes assets under outputFolder and saves the AssetDatabase.
        ///       Throws <see cref="DataImportException"/> with every problem found, before writing anything.
        /// </remarks>
        public static DataImportReport Import(string sourceRoot, string outputFolder)
        {
            Contract.Requires(sourceRoot != null && Directory.Exists(sourceRoot), "sourceRoot must be an existing directory");
            Contract.Requires(outputFolder != null && outputFolder.StartsWith("Assets/", StringComparison.Ordinal),
                "outputFolder must be a project path under Assets/");

            var errors = new List<string>();
            List<Sourced<MoveDto>> moves = ReadKind<MoveDto>(sourceRoot, MovesSrc, errors);
            List<Sourced<TraitDto>> traits = ReadKind<TraitDto>(sourceRoot, TraitsSrc, errors);
            List<Sourced<PlanetTypeDto>> planets = ReadKind<PlanetTypeDto>(sourceRoot, PlanetTypesSrc, errors);
            List<Sourced<CreatureDto>> creatures = ReadKind<CreatureDto>(sourceRoot, CreaturesSrc, errors);
            List<Sourced<EdgeDto>> edges = ReadKind<EdgeDto>(sourceRoot, RelationsSrc, errors);
            List<Sourced<NicheDto>> niches = ReadKind<NicheDto>(sourceRoot, NichesSrc, errors);
            List<Sourced<FieldUtilityEntryDto>> fieldUtilities = ReadKind<FieldUtilityEntryDto>(sourceRoot, FieldUtilitiesSrc, errors);
            var fieldUtilityBindings = new List<(FieldUtility Utility, string MoveId, string TraitId)>();
            if (errors.Count == 0)
            {
                CollectFieldUtilityCombatEntries(fieldUtilities, moves, traits, fieldUtilityBindings, errors);
            }

            if (errors.Count == 0)
            {
                Resolve(moves, traits, planets, creatures, edges, niches, errors);
            }

            if (errors.Count > 0)
            {
                throw new DataImportException(errors);
            }

            return Write(outputFolder, moves, traits, planets, creatures, edges, niches, fieldUtilityBindings);
        }

        /// <summary>Refreshes only explicit field utilities on existing creature assets.</summary>
        /// <remarks>
        /// Pre: sourceRoot exists with validated creatures/ JSON; outputFolder is an Assets/ path containing those creatures.
        /// Post: explicit field_utility values updated; omitted fields and all combat definitions unchanged;
        ///       invalid ids, missing assets or invalid utility values throw DataImportException before any writes.
        /// Side effects: saves affected creature assets. Used by ImportAllBatch with -fieldUtilitiesOnly.
        /// </remarks>
        public static DataImportReport ImportFieldUtilities(string sourceRoot, string outputFolder)
        {
            Contract.Requires(sourceRoot != null && Directory.Exists(sourceRoot), "sourceRoot must exist");
            Contract.Requires(outputFolder != null && outputFolder.StartsWith("Assets/", StringComparison.Ordinal), "outputFolder must be under Assets/");
            var errors = new List<string>();
            var updates = new Dictionary<CreatureDef, FieldUtility>();
            foreach (Sourced<CreatureDto> source in ReadKind<CreatureDto>(sourceRoot, CreaturesSrc, errors))
            {
                CreatureDto dto = source.Dto;
                if (dto.FieldUtility == null) continue;
                if (string.IsNullOrEmpty(dto.Id) || !SnakeCase.IsMatch(dto.Id))
                { errors.Add(source.Where + ": invalid creature id"); continue; }
                if (!TryParseEnum(dto.FieldUtility, out FieldUtility utility))
                { errors.Add(source.Where + ": invalid field utility"); continue; }
                CreatureDef def = AssetDatabase.LoadAssetAtPath<CreatureDef>(outputFolder + "/" + CreaturesOut + "/" + dto.Id + ".asset");
                if (def == null || updates.ContainsKey(def))
                { errors.Add(source.Where + ": missing or duplicate creature " + dto.Id); continue; }
                updates.Add(def, utility);
            }
            if (errors.Count > 0) throw new DataImportException(errors);
            foreach (KeyValuePair<CreatureDef, FieldUtility> update in updates)
            {
                var serialized = new SerializedObject(update.Key);
                serialized.FindProperty("fieldUtility").intValue = (int)update.Value;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            return new DataImportReport(0, updates.Count, 0);
        }

        private readonly struct Sourced<T>
        {
            public Sourced(string where, T dto)
            {
                Where = where;
                Dto = dto;
            }

            public string Where { get; }
            public T Dto { get; }
        }

        private static List<Sourced<T>> ReadKind<T>(string sourceRoot, string folder, List<string> errors)
        {
            var result = new List<Sourced<T>>();
            string dir = Path.Combine(sourceRoot, folder);
            if (!Directory.Exists(dir))
            {
                return result;
            }

            // Ordinal sort: import order (and therefore GameDatabase order) must not depend on OS locale.
            string[] files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string rel = folder + "/" + Path.GetFileName(file);
                JToken root;
                try
                {
                    // DateParseHandling.None: the default would turn date-like strings (e.g. in a note) into DateTime
                    // and re-format them, silently changing the text.
                    using (var reader = new JsonTextReader(new StringReader(File.ReadAllText(file))) { DateParseHandling = DateParseHandling.None })
                    {
                        root = JToken.ReadFrom(reader, LoadSettings);
                    }
                }
                catch (JsonException e)
                {
                    errors.Add($"{rel}: {e.Message}");
                    continue;
                }

                if (!(root is JArray array))
                {
                    errors.Add($"{rel}: top level must be an array");
                    continue;
                }

                // Float literals would be rounded into int fields by the converter; data-content.md bans them.
                JToken flt = array.Descendants().FirstOrDefault(t => t.Type == JTokenType.Float);
                if (flt != null)
                {
                    errors.Add($"{rel}: float literal at {flt.Path}; numbers must be integers");
                    continue;
                }

                for (int i = 0; i < array.Count; i++)
                {
                    try
                    {
                        result.Add(new Sourced<T>($"{rel}#{i}", array[i].ToObject<T>(Serializer)));
                    }
                    catch (JsonException e)
                    {
                        errors.Add($"{rel}#{i}: {e.Message}");
                    }
                }
            }

            return result;
        }

        private static void Resolve(List<Sourced<MoveDto>> moves, List<Sourced<TraitDto>> traits,
            List<Sourced<PlanetTypeDto>> planets, List<Sourced<CreatureDto>> creatures, List<Sourced<EdgeDto>> edges,
            List<Sourced<NicheDto>> niches, List<string> errors)
        {
            var kindById = new Dictionary<string, string>(StringComparer.Ordinal);

            void Claim(string where, string id, string kind)
            {
                if (id == null || !SnakeCase.IsMatch(id))
                {
                    errors.Add($"{where}: id '{id}' is not snake_case");
                }
                else if (kindById.ContainsKey(id))
                {
                    errors.Add($"{where}: duplicate id '{id}' (ids are global)");
                }
                else
                {
                    kindById.Add(id, kind);
                }
            }

            void RequireRef(string where, string field, string target, string kind)
            {
                if (target == null || !kindById.TryGetValue(target, out string actual) || actual != kind)
                {
                    errors.Add($"{where}: {field} '{target}' is not a known {kind} id");
                }
            }

            void RequireEnum<TEnum>(string where, string field, string value) where TEnum : struct, Enum
            {
                if (!TryParseEnum(value, out TEnum _))
                {
                    errors.Add($"{where}: {field} '{value}' is not a valid {typeof(TEnum).Name}");
                }
            }

            foreach (Sourced<MoveDto> m in moves)
            {
                Claim(m.Where, m.Dto.Id, "move");
                RequireEnum<Element>(m.Where, "element", m.Dto.Element);
                RequireEnum<MoveKind>(m.Where, "kind", m.Dto.Kind);
                RequireEnum<RangeClass>(m.Where, "range_class", m.Dto.RangeClass);
                RequireEnum<MoveShape>(m.Where, "shape", m.Dto.Shape);
                RequireEnum<MoveMovement>(m.Where, "movement", m.Dto.Movement ?? "none");
                if (m.Dto.Shape == "burst")
                {
                    RequireEnum<BurstOrigin>(m.Where, "origin", m.Dto.Origin);
                    if (m.Dto.Origin == "target" && m.Dto.RangeClass == "melee")
                    {
                        errors.Add($"{m.Where}: a target-point burst must be mid or long range (combat.md 目標點爆發)");
                    }
                }
                else if (m.Dto.Origin != null)
                {
                    errors.Add($"{m.Where}: origin is only allowed for burst moves");
                }

                if (m.Dto.BaseRangeMm < 0 || (m.Dto.Movement == "dash"
                    && (m.Dto.Shape != "line" || m.Dto.BaseRangeMm == 0 || m.Dto.BaseRangeMm > MoveDef.MaxDashRangeMm)))
                {
                    errors.Add($"{m.Where}: base_range_mm must be nonnegative; dash requires line shape and range 1..{MoveDef.MaxDashRangeMm}");
                }
                if ((m.Dto.Kind == "damage") != (m.Dto.Effect == null))
                {
                    errors.Add($"{m.Where}: effect must be present iff kind is not 'damage'");
                }

                if (m.Dto.Effect != null)
                {
                    CheckRule(m.Where, "effect", m.Dto.Effect, EffectParams, errors);
                }

                // REQ: docs/design/combat.md#主動技效果 — heal and apply_ailment are instant, every other effect is a timed window.
                bool needsDuration = m.Dto.Effect != null && !IsInstantEffect(m.Dto.Effect);
                if (needsDuration != m.Dto.EffectDurationMs.HasValue)
                {
                    errors.Add($"{m.Where}: effect_duration_ms is required iff the move has a timed effect");
                }
                else if (needsDuration && (m.Dto.EffectDurationMs < 1 || m.Dto.EffectDurationMs > MaxDurationMs))
                {
                    errors.Add($"{m.Where}: effect_duration_ms must be 1..{MaxDurationMs}");
                }

                if (m.Dto.EffectChance.HasValue)
                {
                    if (m.Dto.Kind == "damage")
                    {
                        errors.Add($"{m.Where}: effect_chance is not allowed when kind is 'damage'");
                    }
                    else if (m.Dto.EffectChance < 1 || m.Dto.EffectChance > 100)
                    {
                        errors.Add($"{m.Where}: effect_chance must be 1..100");
                    }
                }

                if (m.Dto.SelfCostHpPercent.HasValue && (m.Dto.SelfCostHpPercent < 1 || m.Dto.SelfCostHpPercent > 50))
                {
                    errors.Add($"{m.Where}: self_cost_hp_percent must be 1..50");
                }

                bool hasTimedSelfEffect = false;
                if (m.Dto.SelfEffects != null)
                {
                    if (m.Dto.SelfEffects.Count == 0 || m.Dto.SelfEffects.Count > 2)
                    {
                        errors.Add($"{m.Where}: self_effects must have 1..2 entries");
                    }
                    else
                    {
                        for (int i = 0; i < m.Dto.SelfEffects.Count; i++)
                        {
                            CheckRule(m.Where, $"self_effects[{i}]", m.Dto.SelfEffects[i], EffectParams, errors);
                            if (!IsInstantEffect(m.Dto.SelfEffects[i]))
                            {
                                hasTimedSelfEffect = true;
                            }
                        }
                    }
                }

                if (hasTimedSelfEffect != m.Dto.SelfEffectDurationMs.HasValue)
                {
                    errors.Add($"{m.Where}: self_effect_duration_ms is required iff self_effects contains a timed effect");
                }
                else if (hasTimedSelfEffect && (m.Dto.SelfEffectDurationMs < 1 || m.Dto.SelfEffectDurationMs > MaxDurationMs))
                {
                    errors.Add($"{m.Where}: self_effect_duration_ms must be 1..{MaxDurationMs}");
                }

                // REQ: docs/design/combat.md#場地 (Q-C17) — a field's lifetime is its own field, not effect_duration_ms.
                bool isField = m.Dto.Shape == "field";
                if (isField != m.Dto.FieldDurationMs.HasValue)
                {
                    errors.Add($"{m.Where}: field_duration_ms is required iff shape is 'field'");
                }
                else if (isField && (m.Dto.FieldDurationMs < 1 || m.Dto.FieldDurationMs > MaxDurationMs))
                {
                    errors.Add($"{m.Where}: field_duration_ms must be 1..{MaxDurationMs}");
                }

                // REQ: docs/design/combat.md#前搖 (Q-C45).
                if (m.Dto.WindupMs < 0 || m.Dto.WindupMs > MoveDef.MaxWindupMs)
                {
                    errors.Add($"{m.Where}: windup_ms must be 0..{MoveDef.MaxWindupMs}");
                }

                // REQ: creatures.md#技能星級, #六大能力值 (D0-S1).
                CheckStar(m.Where, m.Dto.Star, m.Dto.Downgraded != null, errors);
                if ((m.Dto.Kind != "effect") != (m.Dto.Polarity != null))
                {
                    errors.Add($"{m.Where}: polarity is required iff the move deals damage");
                }
                else if (m.Dto.Polarity != null)
                {
                    RequireEnum<Polarity>(m.Where, "polarity", m.Dto.Polarity);
                }

                MoveDowngradedDto dg = m.Dto.Downgraded;
                if (dg != null)
                {
                    if (dg.Power == null && dg.CooldownMs == null && dg.Accuracy == null && dg.Effect == null
                        && dg.EffectDurationMs == null && dg.EffectChance == null && dg.SelfCostHpPercent == null
                        && dg.SelfEffects == null && dg.SelfEffectDurationMs == null)
                    {
                        errors.Add($"{m.Where}: downgraded must change at least one field");
                    }

                    if (dg.Power < 0 || dg.Power > 100000 || dg.CooldownMs < 0 || dg.Accuracy < 0 || dg.Accuracy > 100)
                    {
                        errors.Add($"{m.Where}: downgraded power / cooldown_ms / accuracy out of range");
                    }

                    if (dg.EffectChance.HasValue)
                    {
                        if (m.Dto.Kind == "damage")
                        {
                            errors.Add($"{m.Where}: downgraded.effect_chance is not allowed when kind is 'damage'");
                        }
                        else if (dg.EffectChance < 1 || dg.EffectChance > 100)
                        {
                            errors.Add($"{m.Where}: downgraded.effect_chance must be 1..100");
                        }
                    }

                    if (dg.SelfCostHpPercent.HasValue && (dg.SelfCostHpPercent < 1 || dg.SelfCostHpPercent > 50))
                    {
                        errors.Add($"{m.Where}: downgraded.self_cost_hp_percent must be 1..50");
                    }

                    if (dg.Effect != null)
                    {
                        if (m.Dto.Effect == null)
                        {
                            errors.Add($"{m.Where}: downgraded.effect needs an effect on the full move");
                        }
                        else
                        {
                            CheckRule(m.Where, "downgraded.effect", dg.Effect, EffectParams, errors);
                            if (IsInstantEffect(dg.Effect) != IsInstantEffect(m.Dto.Effect))
                            {
                                errors.Add($"{m.Where}: downgraded.effect must keep the move's instant / timed kind");
                            }
                        }
                    }

                    if (dg.EffectDurationMs != null && (m.Dto.EffectDurationMs == null || dg.EffectDurationMs < 1
                        || dg.EffectDurationMs > MaxDurationMs))
                    {
                        errors.Add($"{m.Where}: downgraded.effect_duration_ms needs a timed effect and 1..{MaxDurationMs}");
                    }

                    if (dg.SelfEffects != null)
                    {
                        if (m.Dto.SelfEffects == null || m.Dto.SelfEffects.Count == 0)
                        {
                            errors.Add($"{m.Where}: downgraded.self_effects needs self_effects on the full move");
                        }
                        else if (dg.SelfEffects.Count == 0 || dg.SelfEffects.Count > 2)
                        {
                            errors.Add($"{m.Where}: downgraded.self_effects must have 1..2 entries");
                        }
                        else
                        {
                            bool dgTimed = false;
                            for (int i = 0; i < dg.SelfEffects.Count; i++)
                            {
                                CheckRule(m.Where, $"downgraded.self_effects[{i}]", dg.SelfEffects[i], EffectParams, errors);
                                if (!IsInstantEffect(dg.SelfEffects[i]))
                                {
                                    dgTimed = true;
                                }
                            }
                            if (dgTimed != hasTimedSelfEffect)
                            {
                                errors.Add($"{m.Where}: downgraded.self_effects must keep the move's instant / timed kind");
                            }
                        }
                    }

                    if (dg.SelfEffectDurationMs != null && (!hasTimedSelfEffect || dg.SelfEffectDurationMs < 1
                        || dg.SelfEffectDurationMs > MaxDurationMs))
                    {
                        errors.Add($"{m.Where}: downgraded.self_effect_duration_ms needs a timed self_effect and 1..{MaxDurationMs}");
                    }
                }
            }

            foreach (Sourced<TraitDto> t in traits)
            {
                Claim(t.Where, t.Dto.Id, "trait");
                CheckRule(t.Where, "trigger", t.Dto.Trigger, TriggerParams, errors);
                CheckStar(t.Where, t.Dto.Star, t.Dto.Downgraded != null, errors);
                if (t.Dto.Downgraded != null)
                {
                    List<RuleDto> down = t.Dto.Downgraded.Effects;
                    if (down == null || down.Count == 0 || down.Count > TraitDef.MaxEffects)
                    {
                        errors.Add($"{t.Where}: downgraded.effects must have 1..{TraitDef.MaxEffects} entries");
                    }
                    else
                    {
                        for (int i = 0; i < down.Count; i++)
                        {
                            CheckRule(t.Where, $"downgraded.effects[{i}]", down[i], EffectParams, errors);
                        }
                    }
                }
                if (t.Dto.Effects == null || t.Dto.Effects.Count == 0 || t.Dto.Effects.Count > TraitDef.MaxEffects)
                {
                    errors.Add($"{t.Where}: effects must have 1..{TraitDef.MaxEffects} entries");
                    continue;
                }

                // REQ: docs/design/combat.md#被動技觸發 — a heal is instant; a continuous trigger has no moment to fire it
                // (SOL P2-09 E4: the schema accepted it and EffectBook then rejected the imported trait).
                bool continuous = t.Dto.Trigger != null
                    && (t.Dto.Trigger.Type == "always" || t.Dto.Trigger.Type == "on_hp_below" || t.Dto.Trigger.Type == "on_hp_above");
                for (int i = 0; i < t.Dto.Effects.Count; i++)
                {
                    CheckRule(t.Where, $"effects[{i}]", t.Dto.Effects[i], EffectParams, errors);
                    if (continuous && IsInstantEffect(t.Dto.Effects[i]))
                    {
                        errors.Add($"{t.Where}: effects[{i}] {t.Dto.Effects[i].Type} needs an event trigger, not '{t.Dto.Trigger.Type}'");
                    }
                }
            }

            foreach (Sourced<NicheDto> n in niches)
            {
                Claim(n.Where, n.Dto.Id, "niche");
                RequireEnum<WanderMode>(n.Where, "wander.mode", n.Dto.Wander.Mode);
                RequireEnum<TrophicGroup>(n.Where, "trophic_group", n.Dto.TrophicGroup);
                if (n.Dto.TrophicTier < 1 || n.Dto.TrophicTier > 4)
                {
                    errors.Add($"{n.Where}: trophic_tier must be 1..4");
                }
                if (n.Dto.HabitatKinds.Count == 0 || n.Dto.HabitWeights.Count == 0)
                {
                    errors.Add($"{n.Where}: habitat_kinds and habit_weights must not be empty");
                }

                foreach (KeyValuePair<string, int> hw in n.Dto.HabitWeights)
                {
                    RequireEnum<Habit>(n.Where, "habit_weights key", hw.Key);
                    if (hw.Value <= 0)
                    {
                        errors.Add($"{n.Where}: habit weight for '{hw.Key}' must be > 0");
                    }
                }

                if (n.Dto.DielWeights.Count == 0)
                {
                    errors.Add($"{n.Where}: diel_weights must not be empty");
                }

                foreach (KeyValuePair<string, int> dw in n.Dto.DielWeights)
                {
                    RequireEnum<DielActivity>(n.Where, "diel_weights key", dw.Key);
                    if (dw.Value <= 0)
                    {
                        errors.Add($"{n.Where}: diel weight for '{dw.Key}' must be > 0");
                    }
                }

                bool unbounded = n.Dto.Wander.Mode == "unbounded_random";
                bool radiusOk = unbounded
                    ? n.Dto.Wander.RadiusMm == null && n.Dto.Wander.ExclusionRadiusMm > 0
                    : n.Dto.Wander.RadiusMm > 0 && n.Dto.Wander.ExclusionRadiusMm == null;
                if (!radiusOk)
                {
                    errors.Add($"{n.Where}: unbounded_random needs radius_mm null and exclusion_radius_mm > 0; other modes radius_mm > 0 only");
                }

                CheckDistribution(n.Where, "speed_permille", n.Dto.Wander.SpeedPermille, errors);
                CheckDistribution(n.Where, "move_ms", n.Dto.Wander.MoveMs, errors);
                CheckDistribution(n.Where, "pause_ms", n.Dto.Wander.PauseMs, errors);
            }

            foreach (Sourced<PlanetTypeDto> p in planets)
            {
                Claim(p.Where, p.Dto.Id, "planet-type");
                foreach (string e in p.Dto.ElementBias)
                {
                    RequireEnum<Element>(p.Where, "element_bias", e);
                }
            }

            var creatureById = new Dictionary<string, CreatureDto>(StringComparer.Ordinal);
            foreach (Sourced<CreatureDto> c in creatures)
            {
                Claim(c.Where, c.Dto.Id, "creature");
                if (c.Dto.Id != null && !creatureById.ContainsKey(c.Dto.Id))
                {
                    creatureById.Add(c.Dto.Id, c.Dto);
                }
            }

            var overloadTargets = new Dictionary<string, string>(StringComparer.Ordinal);
            var affixCategoryByLine = new Dictionary<string, CreatureAffixCategory>(StringComparer.Ordinal);
            foreach (Sourced<CreatureDto> c in creatures)
            {
                CreatureDto d = c.Dto;
                RequireEnum<CreatureStage>(c.Where, "stage", d.Stage);
                if (!TryParseSizeClass(d.SizeClass, out _))
                {
                    errors.Add($"{c.Where}: size_class '{d.SizeClass}' must be XS, S, M, L or XL");
                }
                RequireEnum<AiStyle>(c.Where, "ai_style", d.AiStyle);
                RequireEnum<BodyPlan>(c.Where, "body_plan", d.BodyPlan);
                foreach (NicheCandidateDto nc in d.Niches)
                {
                    RequireRef(c.Where, "niches.niche", nc.Niche, "niche");
                    if (nc.Weight <= 0)
                    {
                        errors.Add($"{c.Where}: niche weight for '{nc.Niche}' must be > 0");
                    }
                }

                if (d.Stage != "overload" && d.Niches.Count == 0)
                {
                    errors.Add($"{c.Where}: non-overload forms need at least one candidate niche");
                }
                RequireRef(c.Where, "signature_move", d.SignatureMove, "move");
                RequireRef(c.Where, "trait", d.Trait, "trait");
                if (d.FieldUtility != null)
                {
                    RequireEnum<FieldUtility>(c.Where, "field_utility", d.FieldUtility);
                }
                if (d.AffixCategory != null)
                {
                    if (!TryParseEnum(d.AffixCategory, out CreatureAffixCategory parsedCat) || parsedCat == CreatureAffixCategory.Auto)
                    {
                        errors.Add($"{c.Where}: affix_category '{d.AffixCategory}' must be weapon, armor or accessory");
                    }
                    else if (!string.IsNullOrEmpty(d.LineId))
                    {
                        if (affixCategoryByLine.TryGetValue(d.LineId, out CreatureAffixCategory existingCat) && existingCat != parsedCat)
                        {
                            errors.Add($"{c.Where}: affix_category '{d.AffixCategory}' conflicts with '{ToSnake(existingCat.ToString())}' in line '{d.LineId}'");
                        }
                        else
                        {
                            affixCategoryByLine[d.LineId] = parsedCat;
                        }
                    }
                }
                if ((d.EvolvesTo == null) != (d.Evolution == null))
                {
                    errors.Add($"{c.Where}: evolves_to and evolution must both be null or both be set");
                }

                bool hasStage = TryParseEnum(d.Stage, out CreatureStage stage);
                if (hasStage && stage == CreatureStage.Overload)
                {
                    if (d.EvolvesTo != null || d.Evolution != null)
                    {
                        errors.Add($"{c.Where}: overload form cannot have evolves_to or evolution");
                    }
                    if (d.OverloadOf == null)
                    {
                        errors.Add($"{c.Where}: overload form must specify overload_of");
                    }
                    else
                    {
                        RequireRef(c.Where, "overload_of", d.OverloadOf, "creature");
                        if (creatureById.TryGetValue(d.OverloadOf, out CreatureDto target))
                        {
                            if (target.LineId != d.LineId)
                            {
                                errors.Add($"{c.Where}: overload_of '{d.OverloadOf}' is in line '{target.LineId}', not '{d.LineId}'");
                            }
                            if (target.Stage != "adult")
                            {
                                errors.Add($"{c.Where}: overload_of '{d.OverloadOf}' must be an adult form, got '{target.Stage}'");
                            }
                            if (overloadTargets.TryGetValue(d.OverloadOf, out string existingId))
                            {
                                errors.Add($"{c.Where}: '{d.OverloadOf}' already has overload form '{existingId}'");
                            }
                            else
                            {
                                overloadTargets.Add(d.OverloadOf, d.Id);
                            }
                        }
                    }
                }
                else if (d.OverloadOf != null)
                {
                    errors.Add($"{c.Where}: only overload stage may set overload_of");
                }

                if (d.EvolvesTo != null)
                {
                    RequireRef(c.Where, "evolves_to", d.EvolvesTo, "creature");
                    // An adult/overload with evolves_to is reported above / by chain checks; only juvenile/adolescent have a band.
                    if (d.Evolution != null && hasStage && (stage == CreatureStage.Juvenile || stage == CreatureStage.Adolescent) &&
                        (d.Evolution.Level < CreatureDef.EvolutionLevelMin[(int)stage] ||
                         d.Evolution.Level > CreatureDef.EvolutionLevelMax[(int)stage]))
                    {
                        errors.Add($"{c.Where}: evolution.level {d.Evolution.Level} is outside the {d.Stage} band " +
                            $"{CreatureDef.EvolutionLevelMin[(int)stage]}..{CreatureDef.EvolutionLevelMax[(int)stage]}");
                    }

                    foreach (MaterialDto mat in d.Evolution?.Materials ?? new List<MaterialDto>())
                    {
                        RequireEnum<Element>(c.Where, "evolution.materials.element", mat.Element);
                    }

                    // EvolutionRequirement merges repeated (element, tier) entries into one int Qty; the schema only
                    // bounds each entry, so a legal file could otherwise import and then throw at evolution time.
                    foreach (var g in (d.Evolution?.Materials ?? new List<MaterialDto>()).GroupBy(m => (m.Element, m.Tier)))
                    {
                        if (g.Sum(m => (long)m.Qty) > int.MaxValue)
                        {
                            errors.Add($"{c.Where}: evolution.materials {g.Key.Element}/tier {g.Key.Tier} summed qty exceeds {int.MaxValue}");
                        }
                    }
                }

                foreach (string key in d.Resist.Keys.Concat(d.Mastery.Keys))
                {
                    RequireEnum<Element>(c.Where, "resist/mastery key", key);
                }

                // A missing resist key would silently read as 0 (creature.schema.json requires all ten).
                foreach (string name in Enum.GetNames(typeof(Element)))
                {
                    if (!d.Resist.ContainsKey(ToSnake(name)))
                    {
                        errors.Add($"{c.Where}: resist is missing '{ToSnake(name)}'");
                    }
                }
            }

            foreach (Sourced<EdgeDto> e in edges)
            {
                RequireEnum<RelationKind>(e.Where, "kind", e.Dto.Kind);
                RequireRef(e.Where, "a", e.Dto.A, "creature");
                RequireRef(e.Where, "b", e.Dto.B, "creature");
                if (string.CompareOrdinal(e.Dto.A, e.Dto.B) >= 0)
                {
                    errors.Add($"{e.Where}: edge must satisfy a < b (data-content.md)");
                }
            }
        }

        private static bool IsInstantEffect(RuleDto dto)
            => dto != null && (dto.Type == "heal_percent_max_hp" || dto.Type == "apply_ailment");

        private static void CollectFieldUtilityCombatEntries(
            List<Sourced<FieldUtilityEntryDto>> entries,
            List<Sourced<MoveDto>> moves,
            List<Sourced<TraitDto>> traits,
            List<(FieldUtility Utility, string MoveId, string TraitId)> bindings,
            List<string> errors)
        {
            var seen = new HashSet<FieldUtility>();
            foreach (Sourced<FieldUtilityEntryDto> entry in entries)
            {
                FieldUtilityEntryDto d = entry.Dto;
                if (!TryParseEnum(d.Utility, out FieldUtility utility) || utility == FieldUtility.None)
                {
                    errors.Add($"{entry.Where}: utility '{d.Utility}' is not a valid non-none FieldUtility");
                    continue;
                }

                if (!seen.Add(utility))
                {
                    errors.Add($"{entry.Where}: duplicate utility '{d.Utility}'");
                    continue;
                }

                if (d.Kind == "move")
                {
                    if (d.CombatMove == null || d.CombatTrait != null)
                    {
                        errors.Add($"{entry.Where}: kind 'move' requires combat_move and forbids combat_trait");
                        continue;
                    }
                    if (d.CombatMove.Star == 3)
                    {
                        errors.Add($"{entry.Where}: field utility skills cannot be 3-star");
                        continue;
                    }

                    moves.Add(new Sourced<MoveDto>(entry.Where, d.CombatMove));
                    bindings.Add((utility, d.CombatMove.Id, null));
                }
                else if (d.Kind == "trait")
                {
                    if (d.CombatTrait == null || d.CombatMove != null)
                    {
                        errors.Add($"{entry.Where}: kind 'trait' requires combat_trait and forbids combat_move");
                        continue;
                    }
                    if (d.CombatTrait.Star == 3)
                    {
                        errors.Add($"{entry.Where}: field utility skills cannot be 3-star");
                        continue;
                    }

                    traits.Add(new Sourced<TraitDto>(entry.Where, d.CombatTrait));
                    bindings.Add((utility, null, d.CombatTrait.Id));
                }
                else
                {
                    errors.Add($"{entry.Where}: kind must be 'move' or 'trait', got '{d.Kind}'");
                }
            }
        }

        private static DataImportReport Write(string outputFolder, List<Sourced<MoveDto>> moves,
            List<Sourced<TraitDto>> traits, List<Sourced<PlanetTypeDto>> planets, List<Sourced<CreatureDto>> creatures,
            List<Sourced<EdgeDto>> edges, List<Sourced<NicheDto>> niches,
            List<(FieldUtility Utility, string MoveId, string TraitId)> fieldUtilityBindings)
        {
            int created = 0;
            int updated = 0;
            int deleted = 0;

            EnsureFolder(outputFolder);
            if (niches.Count > 0)
            {
                EnsureFolder(outputFolder + "/" + NichesOut);
            }

            if (moves.Count > 0)
            {
                EnsureFolder(outputFolder + "/" + MovesOut);
            }

            if (traits.Count > 0)
            {
                EnsureFolder(outputFolder + "/" + TraitsOut);
            }

            if (planets.Count > 0)
            {
                EnsureFolder(outputFolder + "/" + PlanetTypesOut);
            }

            if (creatures.Count > 0)
            {
                EnsureFolder(outputFolder + "/" + CreaturesOut);
            }

            // Batch AssetDatabase mutations so Unity performs one asset-pipeline refresh instead of one per asset.
            AssetDatabase.StartAssetEditing();
            try
            {
                deleted += DeleteOrphans(outputFolder + "/" + MovesOut, moves.Select(m => m.Dto.Id));
                deleted += DeleteOrphans(outputFolder + "/" + TraitsOut, traits.Select(t => t.Dto.Id));
                deleted += DeleteOrphans(outputFolder + "/" + PlanetTypesOut, planets.Select(p => p.Dto.Id));
                deleted += DeleteOrphans(outputFolder + "/" + CreaturesOut, creatures.Select(c => c.Dto.Id));
                deleted += DeleteOrphans(outputFolder + "/" + NichesOut, niches.Select(n => n.Dto.Id));

                // Create every asset before filling any, so cross references (creature → move) point at persisted objects.
                var moveDefs = new Dictionary<string, MoveDef>(StringComparer.Ordinal);
                var traitDefs = new Dictionary<string, TraitDef>(StringComparer.Ordinal);
                var planetDefs = new Dictionary<string, PlanetTypeDef>(StringComparer.Ordinal);
                var creatureDefs = new Dictionary<string, CreatureDef>(StringComparer.Ordinal);
                var nicheDefs = new Dictionary<string, NicheDef>(StringComparer.Ordinal);
                foreach (Sourced<NicheDto> n in niches)
                {
                    nicheDefs.Add(n.Dto.Id, GetOrCreate<NicheDef>(outputFolder + "/" + NichesOut, n.Dto.Id, ref created, ref updated));
                }

                foreach (Sourced<NicheDto> s in niches)
                {
                    NicheDto d = s.Dto;
                    List<HabitWeight> habits = d.HabitWeights
                        .Select(kv => new HabitWeight(ParseEnum<Habit>(kv.Key), kv.Value))
                        .OrderBy(h => h.Habit)
                        .ToList();
                    nicheDefs[d.Id].Set(d.NameZh, new List<string>(d.HabitatKinds), habits, ParseEnum<WanderMode>(d.Wander.Mode),
                        d.Wander.RadiusMm ?? 0, d.Wander.ExclusionRadiusMm ?? 0, ToDistribution(d.Wander.SpeedPermille),
                        ToDistribution(d.Wander.MoveMs), ToDistribution(d.Wander.PauseMs),
                        d.TrophicTier, ParseEnum<TrophicGroup>(d.TrophicGroup));
                    nicheDefs[d.Id].SetDiels(d.DielWeights
                        .Select(kv => new DielWeight(ParseEnum<DielActivity>(kv.Key), kv.Value))
                        .OrderBy(w => w.Activity)
                        .ToList());
                }

                foreach (Sourced<MoveDto> m in moves)
                {
                    moveDefs.Add(m.Dto.Id, GetOrCreate<MoveDef>(outputFolder + "/" + MovesOut, m.Dto.Id, ref created, ref updated));
                }

                foreach (Sourced<TraitDto> t in traits)
                {
                    traitDefs.Add(t.Dto.Id, GetOrCreate<TraitDef>(outputFolder + "/" + TraitsOut, t.Dto.Id, ref created, ref updated));
                }

                foreach (Sourced<PlanetTypeDto> p in planets)
                {
                    planetDefs.Add(p.Dto.Id, GetOrCreate<PlanetTypeDef>(outputFolder + "/" + PlanetTypesOut, p.Dto.Id, ref created, ref updated));
                }

                foreach (Sourced<CreatureDto> c in creatures)
                {
                    creatureDefs.Add(c.Dto.Id, GetOrCreate<CreatureDef>(outputFolder + "/" + CreaturesOut, c.Dto.Id, ref created, ref updated));
                }

                foreach (Sourced<MoveDto> s in moves)
                {
                    MoveDto d = s.Dto;
                    moveDefs[d.Id].Set(ParseEnum<Element>(d.Element), ParseEnum<MoveKind>(d.Kind), d.Power, ToEffect(d.Effect),
                        d.EffectDurationMs ?? 0, d.FieldDurationMs ?? 0, d.CooldownMs, d.Accuracy, ParseEnum<RangeClass>(d.RangeClass), ParseEnum<MoveShape>(d.Shape),
                        d.BaseRangeMm, ParseEnum<MoveMovement>(d.Movement ?? "none"),
                        d.Shape == "burst" ? ParseEnum<BurstOrigin>(d.Origin) : default);
                    moveDefs[d.Id].SetWindup(d.WindupMs);
                    moveDefs[d.Id].SetSkill(d.Star, d.Polarity != null ? ParseEnum<Polarity>(d.Polarity) : default);
                    moveDefs[d.Id].SetExtended(
                        d.EffectChance ?? 100,
                        d.SelfCostHpPercent ?? 0,
                        d.SelfEffects?.Select(ToEffect).ToList(),
                        d.SelfEffectDurationMs ?? 0);
                    if (d.Downgraded != null)
                    {
                        MoveDowngradedDto g = d.Downgraded;
                        moveDefs[d.Id].SetDowngraded(g.Power ?? -1, g.CooldownMs ?? -1, g.Accuracy ?? -1,
                            g.Effect != null ? ToEffect(g.Effect) : null, g.EffectDurationMs ?? -1,
                            g.EffectChance ?? -1, g.SelfCostHpPercent ?? -1,
                            g.SelfEffects?.Select(ToEffect).ToList(), g.SelfEffectDurationMs ?? -1);
                    }
                }

                foreach (Sourced<TraitDto> s in traits)
                {
                    traitDefs[s.Dto.Id].Set(ToTrigger(s.Dto.Trigger), s.Dto.Effects.Select(ToEffect).ToList());
                    traitDefs[s.Dto.Id].SetSkill(s.Dto.Star, s.Dto.Downgraded?.Effects.Select(ToEffect).ToList());
                }

                foreach (Sourced<PlanetTypeDto> s in planets)
                {
                    PlanetTypeDto d = s.Dto;
                    planetDefs[d.Id].Set(new List<string>(d.TerrainTags),
                        d.ElementBias.Select(ParseEnum<Element>).ToList());
                }

                var overloadFormByAdult = new Dictionary<string, CreatureDef>(StringComparer.Ordinal);
                var affixCategoryByLine = new Dictionary<string, CreatureAffixCategory>(StringComparer.Ordinal);
                foreach (Sourced<CreatureDto> s in creatures)
                {
                    if (s.Dto.OverloadOf != null)
                    {
                        overloadFormByAdult[s.Dto.OverloadOf] = creatureDefs[s.Dto.Id];
                    }
                    if (s.Dto.AffixCategory != null && TryParseEnum(s.Dto.AffixCategory, out CreatureAffixCategory lineCat) &&
                        lineCat != CreatureAffixCategory.Auto && !string.IsNullOrEmpty(s.Dto.LineId))
                    {
                        affixCategoryByLine[s.Dto.LineId] = lineCat;
                    }
                }

                foreach (Sourced<CreatureDto> s in creatures)
                {
                    CreatureDto d = s.Dto;
                    var resist = new int[Enum.GetValues(typeof(Element)).Length];
                    foreach (KeyValuePair<string, int> kv in d.Resist)
                    {
                        resist[(int)ParseEnum<Element>(kv.Key)] = kv.Value;
                    }

                    // Sorted by element so asset YAML does not churn when JSON key order changes.
                    List<ElementValue> mastery = d.Mastery
                        .Select(kv => new ElementValue(ParseEnum<Element>(kv.Key), kv.Value))
                        .OrderBy(ev => ev.Element)
                        .ToList();
                    List<EvolutionMaterial> materials = d.Evolution?.Materials
                        .Select(m => new EvolutionMaterial(ParseEnum<Element>(m.Element), m.Tier, m.Qty))
                        .ToList() ?? new List<EvolutionMaterial>();
                    string sensitivity = (string)d.Concept["sensitivity"];

                    TryParseSizeClass(d.SizeClass, out CreatureSizeClass sizeClass);
                    FieldUtility fieldUtility = d.FieldUtility != null ? ParseEnum<FieldUtility>(d.FieldUtility) : FieldUtility.None;
                    CreatureDef def = creatureDefs[d.Id];
                    def.Set(d.LineId, ParseEnum<CreatureStage>(d.Stage), sizeClass, ParseEnum<AiStyle>(d.AiStyle),
                        d.Niches.Select(nc => new NicheCandidate(nicheDefs[nc.Niche], nc.Weight)).ToList(),
                        d.EvolvesTo != null ? creatureDefs[d.EvolvesTo] : null, d.Evolution?.Level ?? 0, materials, resist,
                        mastery, new CreatureStats(d.Stats.Hp, d.Stats.Speed, d.Stats.YinAtk, d.Stats.YangAtk, d.Stats.YinDef, d.Stats.YangDef),
                        moveDefs[d.SignatureMove], traitDefs[d.Trait], fieldUtility, d.Concept.ToString(Formatting.None),
                        sensitivity == "review");
                    def.SetBodyPlan(ParseEnum<BodyPlan>(d.BodyPlan));
                    def.SetOverloadLinks(
                        d.OverloadOf != null ? creatureDefs[d.OverloadOf] : null,
                        overloadFormByAdult.TryGetValue(d.Id, out CreatureDef ovForm) ? ovForm : null);
                    def.SetMythic(d.Mythic);
                    def.SetAffixCategory(affixCategoryByLine.TryGetValue(d.LineId, out CreatureAffixCategory cat)
                        ? cat
                        : CreatureAffixCategory.Auto);
                }

                var allDefs = new List<GameDef>();
                allDefs.AddRange(moveDefs.Values.OrderBy(x => x.Id, StringComparer.Ordinal));
                allDefs.AddRange(traitDefs.Values.OrderBy(x => x.Id, StringComparer.Ordinal));
                allDefs.AddRange(planetDefs.Values.OrderBy(x => x.Id, StringComparer.Ordinal));
                allDefs.AddRange(creatureDefs.Values.OrderBy(x => x.Id, StringComparer.Ordinal));
                allDefs.AddRange(nicheDefs.Values.OrderBy(x => x.Id, StringComparer.Ordinal));
                foreach (GameDef def in allDefs)
                {
                    EditorUtility.SetDirty(def);
                }

                List<RelationEdge> relations = edges
                    .Select(e => new RelationEdge(creatureDefs[e.Dto.A], creatureDefs[e.Dto.B],
                        ParseEnum<RelationKind>(e.Dto.Kind), e.Dto.Note ?? string.Empty))
                    .ToList();

                string dbPath = outputFolder + "/" + DatabaseFileName;
                GameDatabase db = AssetDatabase.LoadAssetAtPath<GameDatabase>(dbPath);
                if (db == null)
                {
                    db = ScriptableObject.CreateInstance<GameDatabase>();
                    AssetDatabase.CreateAsset(db, dbPath);
                }

                var fuEntries = new List<FieldUtilityCombatEntry>(fieldUtilityBindings.Count);
                foreach ((FieldUtility utility, string moveId, string traitId) in fieldUtilityBindings)
                {
                    fuEntries.Add(new FieldUtilityCombatEntry(utility,
                        moveId != null ? moveDefs[moveId] : null,
                        traitId != null ? traitDefs[traitId] : null));
                }

                db.SetContents(allDefs, relations, fuEntries);
                EditorUtility.SetDirty(db);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            return new DataImportReport(created, updated, deleted);
        }

        private static T GetOrCreate<T>(string folder, string id, ref int created, ref int updated) where T : GameDef
        {
            EnsureFolder(folder);
            string path = folder + "/" + id + ".asset";
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                updated++;
                return existing;
            }

            var def = ScriptableObject.CreateInstance<T>();
            def.SetId(id);
            AssetDatabase.CreateAsset(def, path);
            created++;
            return def;
        }

        private static int DeleteOrphans(string folder, IEnumerable<string> keepIds)
        {
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return 0;
            }

            var keep = new HashSet<string>(keepIds, StringComparer.Ordinal);
            int deleted = 0;
            foreach (string file in Directory.GetFiles(folder, "*.asset", SearchOption.TopDirectoryOnly))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (!keep.Contains(id) && AssetDatabase.DeleteAsset(folder + "/" + Path.GetFileName(file)))
                {
                    deleted++;
                }
            }

            return deleted;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            int slash = folder.LastIndexOf('/');
            string parent = folder.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
        }

        private enum ParamKind
        {
            Percent, DurationMs, Delta, Element, ElementOrAny, Ailment, AilmentOrAny, Buildup,
        }

        // Mirrors common.schema.json#/$defs/trigger and #/$defs/effect. Re-checked here because a wrong param
        // would otherwise import as 0 and only surface when P2-09 reads it mid-battle.
        private static readonly Dictionary<string, (string Key, ParamKind Kind)[]> TriggerParams =
            new Dictionary<string, (string Key, ParamKind Kind)[]>(StringComparer.Ordinal)
            {
                ["always"] = new (string Key, ParamKind Kind)[0],
                ["on_hp_below"] = new[] { ("percent", ParamKind.Percent) },
                ["on_hp_above"] = new[] { ("percent", ParamKind.Percent) },
                ["on_summon"] = new[] { ("duration_ms", ParamKind.DurationMs) },
                ["on_hit_taken"] = new[] { ("element", ParamKind.ElementOrAny), ("duration_ms", ParamKind.DurationMs) },
                ["on_move_used"] = new[] { ("element", ParamKind.Element), ("duration_ms", ParamKind.DurationMs) },
                ["on_ally_swap"] = new[] { ("duration_ms", ParamKind.DurationMs) },
                ["on_hp_cross_below"] = new[] { ("percent", ParamKind.Percent), ("duration_ms", ParamKind.DurationMs) },
            };

        // REQ: creatures.md#技能星級 — the ★ version is required iff the skill is ★★ or ★★★.
        private static void CheckStar(string where, int star, bool hasDowngraded, List<string> errors)
        {
            if (star < 1 || star > 3)
            {
                errors.Add($"{where}: star must be 1..3");
            }
            else if ((star >= 2) != hasDowngraded)
            {
                errors.Add($"{where}: downgraded is required iff star >= 2");
            }
        }

        private static readonly Dictionary<string, (string Key, ParamKind Kind)[]> EffectParams =
            new Dictionary<string, (string Key, ParamKind Kind)[]>(StringComparer.Ordinal)
            {
                ["mastery_mod"] = new[] { ("element", ParamKind.Element), ("delta", ParamKind.Delta) },
                ["resist_mod"] = new[] { ("element", ParamKind.Element), ("delta", ParamKind.Delta) },
                ["cd_mod_percent"] = new[] { ("element", ParamKind.ElementOrAny), ("delta", ParamKind.Delta) },
                ["evasion_mod_percent"] = new[] { ("delta", ParamKind.Delta) },
                ["move_speed_mod_percent"] = new[] { ("delta", ParamKind.Delta) },
                ["range_mod_percent"] = new[] { ("delta", ParamKind.Delta) },
                ["heal_percent_max_hp"] = new[] { ("percent", ParamKind.Percent) },
                ["accuracy_mod"] = new[] { ("delta", ParamKind.Delta) },
                ["crit_rate_mod"] = new[] { ("delta", ParamKind.Delta) },
                ["crit_damage_mod"] = new[] { ("delta", ParamKind.Delta) },
                ["stagger_capacity_mod_percent"] = new[] { ("delta", ParamKind.Delta) },
                ["block_reduction_mod"] = new[] { ("delta", ParamKind.Delta) },
                ["apply_ailment"] = new[] { ("ailment", ParamKind.Ailment), ("buildup", ParamKind.Buildup) },
                ["ailment_resist_mod"] = new[] { ("ailment", ParamKind.AilmentOrAny), ("delta", ParamKind.Delta) },
            };

        private static void CheckRule(string where, string field, RuleDto dto,
            Dictionary<string, (string Key, ParamKind Kind)[]> vocabulary, List<string> errors)
        {
            if (dto == null || dto.Type == null || !vocabulary.TryGetValue(dto.Type, out (string Key, ParamKind Kind)[] spec))
            {
                errors.Add($"{where}: {field} type '{dto?.Type}' is not in the closed vocabulary");
                return;
            }

            // REQ: docs/design/combat.md#效果疊加 — stacking is an effect property; instant effects never stack.
            if (dto.MaxStacks.HasValue)
            {
                if (vocabulary != EffectParams || IsInstantEffect(dto))
                {
                    errors.Add($"{where}: {field} '{dto.Type}' does not accept max_stacks");
                }
                else if (dto.MaxStacks < 1 || dto.MaxStacks > EffectDef.MaxStacksLimit)
                {
                    errors.Add($"{where}: {field} max_stacks must be 1..{EffectDef.MaxStacksLimit}");
                }
            }

            JObject ps = dto.Params ?? new JObject();
            foreach (JProperty p in ps.Properties())
            {
                if (Array.FindIndex(spec, s => s.Key == p.Name) < 0)
                {
                    errors.Add($"{where}: {field} '{dto.Type}' has unknown param '{p.Name}'");
                }
            }

            foreach ((string key, ParamKind kind) in spec)
            {
                JToken token = ps[key];
                if (token == null)
                {
                    errors.Add($"{where}: {field} '{dto.Type}' is missing param '{key}'");
                }
                else if (!ParamValid(token, kind))
                {
                    errors.Add($"{where}: {field} '{dto.Type}' param '{key}' = {token.ToString(Formatting.None)} is not a valid {kind}");
                }
            }
        }

        private static bool ParamValid(JToken token, ParamKind kind)
        {
            switch (kind)
            {
                case ParamKind.Percent:
                    return IsIntegerInRange(token, 1, 100);
                case ParamKind.DurationMs:
                    return IsIntegerInRange(token, 1, MaxDurationMs);
                case ParamKind.Delta:
                    return IsIntegerInRange(token, -100, 100);
                case ParamKind.Element:
                    return token.Type == JTokenType.String && TryParseEnum((string)token, out Element _);
                case ParamKind.ElementOrAny:
                    return token.Type == JTokenType.String
                        && ((string)token == "any" || TryParseEnum((string)token, out Element _));
                case ParamKind.Ailment:
                    return token.Type == JTokenType.String && TryParseEnum((string)token, out Ailment _);
                case ParamKind.AilmentOrAny:
                    return token.Type == JTokenType.String
                        && ((string)token == "any" || TryParseEnum((string)token, out Ailment _));
                case ParamKind.Buildup:
                    return IsIntegerInRange(token, 1, EffectDef.MaxBuildup);
                default:
                    return false;
            }
        }

        private static bool IsIntegerInRange(JToken token, int minimum, int maximum)
        {
            return token.Type == JTokenType.Integer
                && long.TryParse(token.ToString(Formatting.None), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value)
                && value >= minimum && value <= maximum;
        }

        // Pre (all three readers): CheckRule passed for dto, so present params are in range.
        private static void ReadElement(JObject ps, out bool any, out Element element)
        {
            string raw = (string)ps["element"];
            any = raw == "any";
            element = raw == null || any ? default : ParseEnum<Element>(raw);
        }

        private static void ReadAilment(JObject ps, out bool any, out Ailment ailment)
        {
            string raw = (string)ps["ailment"];
            any = raw == "any";
            ailment = raw == null || any ? default : ParseEnum<Ailment>(raw);
        }

        private static TriggerDef ToTrigger(RuleDto dto)
        {
            JObject ps = dto.Params ?? new JObject();
            ReadElement(ps, out bool any, out Element element);
            return new TriggerDef(ParseEnum<TriggerType>(dto.Type), any, element,
                (int?)ps["percent"] ?? 0, (int?)ps["duration_ms"] ?? 0);
        }

        private static EffectDef ToEffect(RuleDto dto)
        {
            if (dto == null)
            {
                return null;
            }

            JObject ps = dto.Params ?? new JObject();
            ReadElement(ps, out bool any, out Element element);
            ReadAilment(ps, out bool anyAilment, out Ailment ailment);
            return new EffectDef(ParseEnum<EffectType>(dto.Type), any, element,
                (int?)ps["delta"] ?? 0, (int?)ps["percent"] ?? 0, dto.MaxStacks ?? 1,
                anyAilment, ailment, (int?)ps["buildup"] ?? 0);
        }

        private static void CheckDistribution(string where, string key, DistributionDto d, List<string> errors)
        {
            if (!(d.Min > 0 && d.Min <= d.Mean && d.Mean <= d.Max && d.IndividualSd >= 0 && d.ActionSd >= 0))
            {
                errors.Add($"{where}: wander.{key} needs 0 < min <= mean <= max and SDs >= 0");
            }
        }

        private static WanderDistribution ToDistribution(DistributionDto d)
            => new WanderDistribution(d.Mean, d.IndividualSd, d.ActionSd, d.Min, d.Max);

        private static T ParseEnum<T>(string snake) where T : struct, Enum
        {
            bool ok = TryParseEnum(snake, out T value);
            Contract.Requires(ok, $"'{snake}' was not checked in Resolve");
            return value;
        }

        private static bool TryParseSizeClass(string value, out CreatureSizeClass sizeClass)
        {
            sizeClass = default;
            return (value == "XS" || value == "S" || value == "M" || value == "L" || value == "XL")
                && Enum.TryParse(value, out sizeClass);
        }

        private static bool TryParseEnum<T>(string snake, out T value) where T : struct, Enum
        {
            value = default;
            if (snake == null || !SnakeCase.IsMatch(snake))
            {
                return false;
            }

            // Exact name match instead of Enum.TryParse, which also accepts numbers ("3") and flag lists ("a, b").
            foreach (string name in Enum.GetNames(typeof(T)))
            {
                if (ToSnake(name) == snake)
                {
                    value = (T)Enum.Parse(typeof(T), name);
                    return true;
                }
            }

            return false;
        }

        private static string ToSnake(string pascal)
        {
            return Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();
        }
    }
}
