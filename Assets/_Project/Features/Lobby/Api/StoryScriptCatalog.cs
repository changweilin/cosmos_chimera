using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json.Linq;

namespace Cosmimera.Lobby
{
    /// <summary>Read-only catalog of compiled L2 story scripts loaded from JSON.</summary>
    /// <remarks>
    /// Pre: valid story_scripts.json payload. Post: immutable indexed lookups. Side effects: none after construction.
    /// </remarks>
    public sealed class StoryScriptCatalog
    {
        private readonly List<StoryScriptDef> _all;
        private readonly Dictionary<string, StoryScriptDef> _byId;
        private readonly Dictionary<string, StoryScriptDef> _byLegacyEvent;

        private StoryScriptCatalog(List<StoryScriptDef> all)
        {
            _all = all;
            _byId = new Dictionary<string, StoryScriptDef>(all.Count, StringComparer.Ordinal);
            _byLegacyEvent = new Dictionary<string, StoryScriptDef>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                StoryScriptDef s = all[i];
                _byId[s.Id] = s;
                if (!string.IsNullOrEmpty(s.LegacyEventId))
                {
                    _byLegacyEvent[s.LegacyEventId] = s;
                }
            }
        }

        /// <summary>All compiled story scripts in catalog order.</summary>
        public IReadOnlyList<StoryScriptDef> All => _all;

        /// <summary>Parses a compiled story script catalog JSON string.</summary>
        /// <remarks>
        /// Pre: json non-empty and matches Data/schemas/story-script.schema.json.
        /// Post: non-null catalog with all scripts indexed.
        /// Side effects: allocates catalog structures.
        /// </remarks>
        public static StoryScriptCatalog FromJson(string json)
        {
            Contract.Requires(!string.IsNullOrEmpty(json), "story script json required");
            JObject root = JObject.Parse(json);
            JArray arr = (JArray)root["scripts"];
            if (arr == null)
            {
                throw new FormatException("story_scripts.json missing 'scripts' array");
            }

            var list = new List<StoryScriptDef>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                list.Add(ParseScript((JObject)arr[i]));
            }

            return new StoryScriptCatalog(list);
        }

        /// <summary>Finds a script by unique id, or returns null.</summary>
        /// <remarks>Pre: none. Post: matching script or null. Side effects: none.</remarks>
        public StoryScriptDef FindById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            return _byId.TryGetValue(id, out StoryScriptDef script) ? script : null;
        }

        /// <summary>Finds a script mapped to a legacy encounter event id, or returns null.</summary>
        /// <remarks>Pre: none. Post: matching script or null. Side effects: none.</remarks>
        public StoryScriptDef FindByLegacyEvent(string eventId)
        {
            if (string.IsNullOrEmpty(eventId))
            {
                return null;
            }

            return _byLegacyEvent.TryGetValue(eventId, out StoryScriptDef script) ? script : null;
        }

        /// <summary>Returns all scripts anchored to <paramref name="settlementIndex"/> (0..8 or -1 for Cradle/global).</summary>
        /// <remarks>Pre: -1 &lt;= settlementIndex &lt;= 8. Post: non-null list in catalog order. Side effects: allocates list.</remarks>
        public List<StoryScriptDef> ForSettlement(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= -1 && settlementIndex <= 8, "settlementIndex must be in -1..8");
            var result = new List<StoryScriptDef>();
            for (int i = 0; i < _all.Count; i++)
            {
                if (_all[i].AnchorSettlement == settlementIndex)
                {
                    result.Add(_all[i]);
                }
            }

            return result;
        }

        private static StoryScriptDef ParseScript(JObject obj)
        {
            var scenesArr = (JArray)obj["scenes"];
            var scenes = new List<StorySceneDef>(scenesArr?.Count ?? 0);
            if (scenesArr != null)
            {
                for (int i = 0; i < scenesArr.Count; i++)
                {
                    var sObj = (JObject)scenesArr[i];
                    var beats = ParseBeats((JArray)sObj["beats"]);
                    scenes.Add(new StorySceneDef((string)sObj["title"], beats));
                }
            }

            return new StoryScriptDef(
                (string)obj["id"],
                (string)obj["code"],
                (string)obj["chapter"],
                (string)obj["part"],
                (string)obj["title"],
                (string)obj["source_path"],
                obj["anchor_settlement"] != null ? (int)obj["anchor_settlement"] : -1,
                (string)obj["legacy_event_id"],
                ParseStringArray((JArray)obj["required_flags"]),
                ParseStringArray((JArray)obj["completion_flags"]),
                scenes);
        }

        private static List<StoryBeatDef> ParseBeats(JArray arr)
        {
            var list = new List<StoryBeatDef>(arr?.Count ?? 0);
            if (arr == null)
            {
                return list;
            }

            for (int i = 0; i < arr.Count; i++)
            {
                var bObj = (JObject)arr[i];
                StoryBeatKind kind = ParseKind((string)bObj["kind"]);
                var variants = new Dictionary<string, StoryVariantLine>(StringComparer.Ordinal);
                if (bObj["variants"] is JObject vObj)
                {
                    foreach (KeyValuePair<string, JToken> kv in vObj)
                    {
                        if (kv.Value is JObject lineObj)
                        {
                            variants[kv.Key] = new StoryVariantLine((string)lineObj["stage"], (string)lineObj["text"]);
                        }
                    }
                }

                var options = new List<StoryBeatOption>();
                if (bObj["options"] is JArray oArr)
                {
                    for (int j = 0; j < oArr.Count; j++)
                    {
                        var oObj = (JObject)oArr[j];
                        options.Add(new StoryBeatOption((string)oObj["label"], ParseBeats((JArray)oObj["beats"])));
                    }
                }

                list.Add(new StoryBeatDef(
                    kind,
                    (string)bObj["speaker"],
                    (string)bObj["stage"],
                    (string)bObj["text"],
                    (string)bObj["variant_slot"],
                    variants,
                    options));
            }

            return list;
        }

        private static StoryBeatKind ParseKind(string raw) => raw switch
        {
            "narration" => StoryBeatKind.Narration,
            "dialogue" => StoryBeatKind.Dialogue,
            "monologue" => StoryBeatKind.Monologue,
            "action" => StoryBeatKind.Action,
            "choice" => StoryBeatKind.Choice,
            _ => throw new FormatException($"Unknown story beat kind: {raw}"),
        };

        private static string[] ParseStringArray(JArray arr)
        {
            if (arr == null || arr.Count == 0)
            {
                return Array.Empty<string>();
            }

            var result = new string[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                result[i] = (string)arr[i];
            }

            return result;
        }
    }

    /// <summary>Resolves placeholder tokens and three-protagonist variants for a <see cref="StoryCastContext"/>.</summary>
    /// <remarks>Pre: valid ring ids. Post: stateless pure resolution. Side effects: none.</remarks>
    public static class StoryScriptResolver
    {
        /// <summary>Maps a ring character id to its localized Traditional Chinese display name.</summary>
        /// <remarks>Pre: none. Post: display name string. Side effects: none.</remarks>
        public static string DisplayName(string characterId) => characterId switch
        {
            "ye_chengxi" => "葉澄汐",
            "luo_en" => "洛恩",
            "yumori_sumiha" => "雨森澄羽",
            _ => string.IsNullOrEmpty(characterId) ? "葉澄汐" : characterId,
        };

        /// <summary>Expands all {PROTAGONIST}, {FRIEND}, {RIVAL}, and {COMPANION} tokens in <paramref name="raw"/>.</summary>
        /// <remarks>Pre: none. Post: zero remaining role placeholder tokens. Side effects: none.</remarks>
        public static string ResolveText(string raw, StoryCastContext cast)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            return raw
                .Replace("{PROTAGONIST}", DisplayName(cast.ProtagonistId))
                .Replace("{FRIEND}", DisplayName(cast.FriendId))
                .Replace("{RIVAL}", DisplayName(cast.RivalId))
                .Replace("{COMPANION}", DisplayName(cast.CompanionId));
        }

        /// <summary>Resolves a single story beat into speaker, stage, and body text for <paramref name="cast"/>.</summary>
        /// <remarks>Pre: beat non-null. Post: resolved line with active variant selected and tokens expanded. Side effects: none.</remarks>
        public static StoryResolvedLine ResolveBeat(StoryBeatDef beat, StoryCastContext cast)
        {
            Contract.Requires(beat != null, "beat required");

            string slotCharId = ResolveSlotCharacterId(beat.VariantSlot, cast);
            string speakerCharId = slotCharId;
            if (string.IsNullOrEmpty(speakerCharId))
            {
                if (beat.Speaker.Contains("{PROTAGONIST}", StringComparison.Ordinal)) speakerCharId = cast.ProtagonistId;
                else if (beat.Speaker.Contains("{FRIEND}", StringComparison.Ordinal)) speakerCharId = cast.FriendId;
                else if (beat.Speaker.Contains("{RIVAL}", StringComparison.Ordinal)) speakerCharId = cast.RivalId;
                else if (beat.Speaker.Contains("{COMPANION}", StringComparison.Ordinal)) speakerCharId = cast.CompanionId;
            }

            string speaker = beat.Kind switch
            {
                StoryBeatKind.Narration => "旁白",
                StoryBeatKind.Action => "演出／系統",
                StoryBeatKind.Monologue => string.IsNullOrEmpty(beat.Speaker) ? "內心獨白" : $"內心獨白｜{ResolveText(beat.Speaker, cast)}",
                StoryBeatKind.Choice => "劇情選擇",
                _ => ResolveText(beat.Speaker, cast),
            };

            string stage = ResolveText(beat.Stage, cast);
            string shared = ResolveText(beat.Text, cast);

            // For variant blocks anchored to an NPC (e.g. Nox reacting to {RIVAL}), prefer rival variant when present.
            StoryVariantLine variant = beat.VariantFor(slotCharId);
            if (variant == null && beat.Variants.Count > 0)
            {
                variant = beat.VariantFor(cast.RivalId)
                    ?? beat.VariantFor(cast.ProtagonistId)
                    ?? beat.VariantFor(cast.FriendId);
            }

            if (variant != null)
            {
                string variantStage = ResolveText(variant.Stage, cast);
                string variantText = ResolveText(variant.Text, cast);
                if (!string.IsNullOrEmpty(variantStage))
                {
                    stage = string.IsNullOrEmpty(stage) ? variantStage : $"{stage} · {variantStage}";
                }

                string body = string.IsNullOrEmpty(shared) ? variantText
                    : string.IsNullOrEmpty(variantText) ? shared
                    : $"{shared}\n{variantText}";
                return new StoryResolvedLine(beat.Kind, speaker, stage, body, speakerCharId);
            }

            return new StoryResolvedLine(beat.Kind, speaker, stage, shared, speakerCharId);
        }

        private static string ResolveSlotCharacterId(string variantSlot, StoryCastContext cast) => variantSlot switch
        {
            "protagonist" => cast.ProtagonistId,
            "friend" => cast.FriendId,
            "rival" => cast.RivalId,
            "companion" => cast.CompanionId,
            _ => string.Empty,
        };
    }

    /// <summary>Evaluates prerequisite eligibility and completion state for compiled story scripts.</summary>
    /// <remarks>Pre: non-null catalog and flag set. Post: deterministic queries. Side effects: none.</remarks>
    public static class StoryScriptProgression
    {
        /// <summary>True when all required flags for <paramref name="script"/> are active.</summary>
        /// <remarks>Pre: script non-null; activeFlags non-null. Post: boolean. Side effects: none.</remarks>
        public static bool ArePrerequisitesMet(StoryScriptDef script, IReadOnlyCollection<string> activeFlags)
        {
            Contract.Requires(script != null, "script required");
            Contract.Requires(activeFlags != null, "activeFlags required");
            if (script.RequiredFlags.Count == 0)
            {
                return true;
            }

            var set = activeFlags as ISet<string> ?? new HashSet<string>(activeFlags, StringComparer.Ordinal);
            for (int i = 0; i < script.RequiredFlags.Count; i++)
            {
                if (!set.Contains(script.RequiredFlags[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>True when every completion flag of <paramref name="script"/> is already active.</summary>
        /// <remarks>Pre: script non-null; activeFlags non-null. Post: boolean. Side effects: none.</remarks>
        public static bool IsCompleted(StoryScriptDef script, IReadOnlyCollection<string> activeFlags)
        {
            Contract.Requires(script != null, "script required");
            Contract.Requires(activeFlags != null, "activeFlags required");
            if (script.CompletionFlags.Count == 0)
            {
                return false;
            }

            var set = activeFlags as ISet<string> ?? new HashSet<string>(activeFlags, StringComparer.Ordinal);
            for (int i = 0; i < script.CompletionFlags.Count; i++)
            {
                if (!set.Contains(script.CompletionFlags[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Returns all eligible, not-yet-completed scripts (optionally filtered to one settlement anchor).</summary>
        /// <remarks>Pre: catalog and activeFlags non-null. Post: ordered list of available scripts. Side effects: allocates list.</remarks>
        public static List<StoryScriptDef> EvaluateAvailable(
            StoryScriptCatalog catalog,
            IReadOnlyCollection<string> activeFlags,
            int? settlementIndex = null)
        {
            Contract.Requires(catalog != null, "catalog required");
            Contract.Requires(activeFlags != null, "activeFlags required");
            IReadOnlyCollection<string> lookup = activeFlags is ISet<string>
                ? activeFlags
                : new HashSet<string>(activeFlags, StringComparer.Ordinal);
            var available = new List<StoryScriptDef>();
            for (int i = 0; i < catalog.All.Count; i++)
            {
                StoryScriptDef script = catalog.All[i];
                if (settlementIndex.HasValue && script.AnchorSettlement != settlementIndex.Value)
                {
                    continue;
                }

                if (!IsCompleted(script, lookup) && ArePrerequisitesMet(script, lookup))
                {
                    available.Add(script);
                }
            }

            return available;
        }
    }
}
