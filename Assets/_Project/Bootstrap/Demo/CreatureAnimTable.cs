using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One clip definition inside a creature grip-mode action set (<c>creature-grip-anims.json</c>).</summary>
    /// <remarks>Pre: serialized by CreatureAnimTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureGripClipSpec
    {
        public string actionId;
        public string category;
        public int frames;
        public int durationMs;
        public bool loop;
        public bool unused;
        public string[] activeSockets;

        /// <summary>Creates a grip clip specification.</summary>
        /// <remarks>Pre: actionId non-empty; frames &gt;= 0; durationMs &gt;= 0. Post: fields set. Side effects: none.</remarks>
        public CreatureGripClipSpec(
            string actionId,
            string category,
            int frames,
            int durationMs,
            bool loop,
            bool unused,
            string[] activeSockets)
        {
            this.actionId = actionId;
            this.category = category;
            this.frames = frames;
            this.durationMs = durationMs;
            this.loop = loop;
            this.unused = unused;
            this.activeSockets = activeSockets ?? Array.Empty<string>();
        }
    }

    /// <summary>One grip-mode animation profile (<c>two_handed</c>, <c>dual_wield</c>, or <c>one_hand_shield</c>).</summary>
    /// <remarks>Pre: serialized by CreatureAnimTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureGripModeSpec
    {
        public string gripAnimId;
        public string gripMode;
        public string rigType;
        public int maxBones;
        public int fps;
        public string eggAlignmentSocket;
        public CreatureGripClipSpec[] clips;

        /// <summary>Creates a grip-mode profile.</summary>
        /// <remarks>Pre: gripAnimId and gripMode non-empty. Post: fields set. Side effects: none.</remarks>
        public CreatureGripModeSpec(
            string gripAnimId,
            string gripMode,
            string rigType,
            int maxBones,
            int fps,
            string eggAlignmentSocket,
            CreatureGripClipSpec[] clips)
        {
            this.gripAnimId = gripAnimId;
            this.gripMode = gripMode;
            this.rigType = rigType;
            this.maxBones = maxBones;
            this.fps = fps;
            this.eggAlignmentSocket = eggAlignmentSocket;
            this.clips = clips ?? Array.Empty<CreatureGripClipSpec>();
        }
    }

    /// <summary>Per-stage animation alignment metadata for one creature form (<c>form1..4</c>).</summary>
    /// <remarks>Pre: serialized by CreatureAnimTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureAnimStageEntry
    {
        public CreatureStage stage;
        public string creatureId;
        public string glbFileName;
        public string clipPrefix;
        public string gripAnimId;
        public string gripMode;
        public int requiredClipCount;

        /// <summary>Creates a stage animation alignment record.</summary>
        /// <remarks>Pre: creatureId non-empty; requiredClipCount &gt;= 0. Post: fields set. Side effects: none.</remarks>
        public CreatureAnimStageEntry(
            CreatureStage stage,
            string creatureId,
            string glbFileName,
            string clipPrefix,
            string gripAnimId,
            string gripMode,
            int requiredClipCount)
        {
            this.stage = stage;
            this.creatureId = creatureId;
            this.glbFileName = glbFileName;
            this.clipPrefix = clipPrefix;
            this.gripAnimId = gripAnimId;
            this.gripMode = gripMode;
            this.requiredClipCount = requiredClipCount;
        }
    }

    /// <summary>Per-line animation, grip-mode, and socket alignment metadata from <c>p5_13_catalog_131_anim_alignment.json</c>.</summary>
    /// <remarks>Pre: serialized by CreatureAnimTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureAnimLineEntry
    {
        public string folderId;
        public string canonicalLineId;
        public string gameDataLineId;
        public string element;
        public string bodyPlan;
        public string defaultGripAnimId;
        public string defaultGripMode;
        public string rigType;
        public int maxBones;
        public int fps;
        public string eggAlignmentSocket;
        public string weaponSocketR;
        public string weaponSocketL;
        public CreatureAnimStageEntry[] stages;

        /// <summary>Creates a creature line animation alignment record.</summary>
        /// <remarks>Pre: folderId and canonicalLineId non-empty. Post: fields set. Side effects: none.</remarks>
        public CreatureAnimLineEntry(
            string folderId,
            string canonicalLineId,
            string gameDataLineId,
            string element,
            string bodyPlan,
            string defaultGripAnimId,
            string defaultGripMode,
            string rigType,
            int maxBones,
            int fps,
            string eggAlignmentSocket,
            string weaponSocketR,
            string weaponSocketL,
            CreatureAnimStageEntry[] stages)
        {
            this.folderId = folderId;
            this.canonicalLineId = canonicalLineId;
            this.gameDataLineId = gameDataLineId;
            this.element = element;
            this.bodyPlan = bodyPlan;
            this.defaultGripAnimId = defaultGripAnimId;
            this.defaultGripMode = defaultGripMode;
            this.rigType = rigType;
            this.maxBones = maxBones;
            this.fps = fps;
            this.eggAlignmentSocket = eggAlignmentSocket;
            this.weaponSocketR = weaponSocketR;
            this.weaponSocketL = weaponSocketL;
            this.stages = stages ?? Array.Empty<CreatureAnimStageEntry>();
        }
    }

    /// <summary>
    /// Unity runtime table wiring the 131-line creature animation alignment (<c>p5_13_catalog_131_anim_alignment.json</c>)
    /// and the 3 grip-mode action specs (<c>creature-grip-anims.json</c>) for P5-13.
    /// </summary>
    /// <remarks>
    /// Pre: populated by <c>CreatureAnimTableBuilder</c>.
    /// Post: O(1) lookup by game-data line id, canonical line id, or art folder id; zero hard prefab/clip references.
    /// Side effects: lazily builds internal lookup dictionaries on first query.
    /// </remarks>
    public sealed class CreatureAnimTable : ScriptableObject
    {
        private static readonly string[] KnownClipPrefixes =
        {
            "cr_juvenile_",
            "cr_adolescent_",
            "cr_adult_",
            "cr_overload_",
        };

        [SerializeField] private string schemaVersion = string.Empty;
        [SerializeField] private string animSpecRef = string.Empty;
        [SerializeField] private List<CreatureGripModeSpec> gripModes = new List<CreatureGripModeSpec>();
        [SerializeField] private List<CreatureAnimLineEntry> lines = new List<CreatureAnimLineEntry>();

        private Dictionary<string, int> _lineIndex;
        private Dictionary<string, int> _gripIndex;

        /// <summary>Schema version imported from the alignment JSON.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string SchemaVersion => schemaVersion;

        /// <summary>Animation specification identifier (e.g. <c>cosmimera-creature-grip-anim/1</c>).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string AnimSpecRef => animSpecRef;

        /// <summary>All registered grip-mode animation profiles.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<CreatureGripModeSpec> GripModes => gripModes;

        /// <summary>All registered creature line animation alignment records.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<CreatureAnimLineEntry> Lines => lines;

        /// <summary>Total stage form entries across all registered lines.</summary>
        /// <remarks>Pre: none. Post: result &gt;= 0. Side effects: none.</remarks>
        public int TotalFormCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].stages != null)
                    {
                        total += lines[i].stages.Length;
                    }
                }

                return total;
            }
        }

        /// <summary>Finds the animation alignment record for <paramref name="lineIdOrFolder"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and populates <paramref name="entry"/> iff matched. Side effects: lazy index build.</remarks>
        public bool TryFindLine(string lineIdOrFolder, out CreatureAnimLineEntry entry)
        {
            if (!string.IsNullOrEmpty(lineIdOrFolder))
            {
                EnsureIndices();
                if (_lineIndex.TryGetValue(lineIdOrFolder, out int idx))
                {
                    entry = lines[idx];
                    return true;
                }

                string canonical = AssetBundlePartitioner.CanonicalCreatureLineId(lineIdOrFolder);
                if (!string.Equals(canonical, lineIdOrFolder, StringComparison.Ordinal) &&
                    _lineIndex.TryGetValue(canonical, out int canonicalIdx))
                {
                    entry = lines[canonicalIdx];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Finds the per-stage animation metadata for (<paramref name="lineIdOrFolder"/>, <paramref name="stage"/>).</summary>
        /// <remarks>Pre: none. Post: returns true iff line and stage exist. Side effects: lazy index build.</remarks>
        public bool TryFindStage(string lineIdOrFolder, CreatureStage stage, out CreatureAnimStageEntry stageEntry)
        {
            if (TryFindLine(lineIdOrFolder, out CreatureAnimLineEntry line) && line.stages != null)
            {
                for (int i = 0; i < line.stages.Length; i++)
                {
                    if (line.stages[i].stage == stage)
                    {
                        stageEntry = line.stages[i];
                        return true;
                    }
                }
            }

            stageEntry = default;
            return false;
        }

        /// <summary>Finds a grip-mode animation specification by <c>gripAnimId</c> or <c>gripMode</c>.</summary>
        /// <remarks>Pre: none. Post: returns true iff matched. Side effects: lazy index build.</remarks>
        public bool TryFindGripMode(string gripAnimIdOrMode, out CreatureGripModeSpec spec)
        {
            if (!string.IsNullOrEmpty(gripAnimIdOrMode))
            {
                EnsureIndices();
                if (_gripIndex.TryGetValue(gripAnimIdOrMode, out int idx))
                {
                    spec = gripModes[idx];
                    return true;
                }
            }

            spec = default;
            return false;
        }

        /// <summary>
        /// Maps a raw GLB <see cref="AnimationClip"/> name (bare or prefixed with <c>cr_&lt;stage&gt;_</c>) to one of the
        /// 10 runtime playback slot keys (<c>idle</c>, <c>walk</c>, <c>run</c>, <c>crouch</c>, <c>jump</c>,
        /// <c>attack</c>, <c>cast</c>, <c>guard</c>, <c>roll</c>, <c>down</c>), or empty string if unrecognized.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returned string is either empty or one of the 10 canonical lowercase slot keys.
        /// Side effects: none (pure).
        /// </remarks>
        public static string ResolveClipSlotKey(string rawClipName, string clipPrefix = null)
        {
            if (string.IsNullOrEmpty(rawClipName))
            {
                return string.Empty;
            }

            string key = rawClipName.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(clipPrefix))
            {
                string prefixLower = clipPrefix.Trim().ToLowerInvariant();
                if (key.StartsWith(prefixLower, StringComparison.Ordinal))
                {
                    key = key.Substring(prefixLower.Length);
                }
            }

            for (int i = 0; i < KnownClipPrefixes.Length; i++)
            {
                if (key.StartsWith(KnownClipPrefixes[i], StringComparison.Ordinal))
                {
                    key = key.Substring(KnownClipPrefixes[i].Length);
                    break;
                }
            }

            switch (key)
            {
                case "idle":
                case "idle_long":
                case "follow_idle":
                    return "idle";
                case "walk":
                case "move":
                    return "walk";
                case "run":
                case "sprint":
                case "follow_dash":
                case "relay_enter":
                    return "run";
                case "crouch":
                case "crouch_idle":
                    return "crouch";
                case "jump":
                    return "jump";
                case "attack":
                case "attack_light":
                case "attack_heavy":
                case "attack_r":
                case "attack_l":
                case "melee":
                    return "attack";
                case "cast":
                case "ranged":
                case "ranged_cast":
                case "skill_cast":
                case "link_channel":
                    return "cast";
                case "guard":
                case "guard_hold":
                case "block":
                    return "guard";
                case "roll":
                case "dodge":
                case "evade":
                    return "roll";
                case "down":
                case "knockdown":
                case "faint":
                case "defeated":
                    return "down";
                default:
                    return string.Empty;
            }
        }

        /// <summary>Replaces table contents and invalidates cached lookup dictionaries.</summary>
        /// <remarks>Pre: editor or test setup. Post: lookup indices rebuilt on next query. Side effects: mutates serialized lists.</remarks>
        public void SetData(
            string newSchemaVersion,
            string newAnimSpecRef,
            List<CreatureGripModeSpec> newGripModes,
            List<CreatureAnimLineEntry> newLines)
        {
            Contract.Requires(newGripModes != null, "newGripModes required");
            Contract.Requires(newLines != null, "newLines required");

            schemaVersion = newSchemaVersion ?? string.Empty;
            animSpecRef = newAnimSpecRef ?? string.Empty;
            gripModes = newGripModes;
            lines = newLines;
            _lineIndex = null;
            _gripIndex = null;
        }

        private void EnsureIndices()
        {
            if (_lineIndex != null)
            {
                return;
            }

            _lineIndex = new Dictionary<string, int>(lines.Count * 3, StringComparer.Ordinal);
            for (int i = 0; i < lines.Count; i++)
            {
                CreatureAnimLineEntry entry = lines[i];
                RegisterLineKey(entry.gameDataLineId, i);
                RegisterLineKey(entry.canonicalLineId, i);
                RegisterLineKey(entry.folderId, i);
            }

            _gripIndex = new Dictionary<string, int>(gripModes.Count * 2, StringComparer.Ordinal);
            for (int i = 0; i < gripModes.Count; i++)
            {
                CreatureGripModeSpec spec = gripModes[i];
                if (!string.IsNullOrEmpty(spec.gripAnimId) && !_gripIndex.ContainsKey(spec.gripAnimId))
                {
                    _gripIndex[spec.gripAnimId] = i;
                }

                if (!string.IsNullOrEmpty(spec.gripMode) && !_gripIndex.ContainsKey(spec.gripMode))
                {
                    _gripIndex[spec.gripMode] = i;
                }
            }
        }

        private void RegisterLineKey(string key, int index)
        {
            if (!string.IsNullOrEmpty(key) && !_lineIndex.ContainsKey(key))
            {
                _lineIndex[key] = index;
            }
        }
    }
}
