using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Presentation metadata for one Black Hole Party leader or chairman (P5-12).</summary>
    /// <remarks>Pre: serialized by VillainPresentationTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct BlackHoleLeaderPresentationEntry
    {
        public string characterId;
        public string displayName;
        public string roleTitle;
        public BlackHoleDept department;
        public string symbolicLineId;
        public string primaryElement;
        public string secondaryElement;
        public string[] pairedMoveIds;
        public string[] stageCreatureIds;
        public bool hasDedicatedCharacterModel;
        public bool hasSymbolicGlb;
        public bool hasAllPairedMoveVfx;

        /// <summary>Creates a Black Hole leader presentation entry.</summary>
        /// <remarks>Pre: characterId and symbolicLineId non-empty. Post: fields set. Side effects: none.</remarks>
        public BlackHoleLeaderPresentationEntry(
            string characterId,
            string displayName,
            string roleTitle,
            BlackHoleDept department,
            string symbolicLineId,
            string primaryElement,
            string secondaryElement,
            string[] pairedMoveIds,
            string[] stageCreatureIds,
            bool hasDedicatedCharacterModel,
            bool hasSymbolicGlb,
            bool hasAllPairedMoveVfx)
        {
            this.characterId = characterId;
            this.displayName = displayName;
            this.roleTitle = roleTitle;
            this.department = department;
            this.symbolicLineId = symbolicLineId;
            this.primaryElement = primaryElement;
            this.secondaryElement = secondaryElement;
            this.pairedMoveIds = pairedMoveIds ?? Array.Empty<string>();
            this.stageCreatureIds = stageCreatureIds ?? Array.Empty<string>();
            this.hasDedicatedCharacterModel = hasDedicatedCharacterModel;
            this.hasSymbolicGlb = hasSymbolicGlb;
            this.hasAllPairedMoveVfx = hasAllPairedMoveVfx;
        }
    }

    /// <summary>Presentation metadata for one of the 19 Black Hole villain creature evolution lines (P5-12).</summary>
    /// <remarks>Pre: serialized by VillainPresentationTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct VillainCreatureLinePresentationEntry
    {
        public string lineId;
        public string primaryElement;
        public string gripMode;
        public bool hasGlbInStreamingCatalog;
        public bool hasAnimAlignment;

        /// <summary>Creates a villain creature line presentation entry.</summary>
        /// <remarks>Pre: lineId non-empty. Post: fields set. Side effects: none.</remarks>
        public VillainCreatureLinePresentationEntry(
            string lineId,
            string primaryElement,
            string gripMode,
            bool hasGlbInStreamingCatalog,
            bool hasAnimAlignment)
        {
            this.lineId = lineId;
            this.primaryElement = primaryElement;
            this.gripMode = gripMode;
            this.hasGlbInStreamingCatalog = hasGlbInStreamingCatalog;
            this.hasAnimAlignment = hasAnimAlignment;
        }
    }

    /// <summary>Presentation metadata for one of the 22 Black Hole villain moves (P5-12).</summary>
    /// <remarks>Pre: serialized by VillainPresentationTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct VillainMovePresentationEntry
    {
        public string moveId;
        public string element;
        public bool hasVfxInStreamingCatalog;

        /// <summary>Creates a villain move presentation entry.</summary>
        /// <remarks>Pre: moveId non-empty. Post: fields set. Side effects: none.</remarks>
        public VillainMovePresentationEntry(string moveId, string element, bool hasVfxInStreamingCatalog)
        {
            this.moveId = moveId;
            this.element = element;
            this.hasVfxInStreamingCatalog = hasVfxInStreamingCatalog;
        }
    }

    /// <summary>
    /// Presentation metadata for one of the 100 procedural combat trainers
    /// (60 Amateur Battlers + 40 Black Hole Grunts) aligned with <see cref="NpcMeshes"/> and <c>TrainerPlanner</c>.
    /// </summary>
    /// <remarks>Pre: serialized by VillainPresentationTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct TrainerArchetypePresentationEntry
    {
        public string professionId;
        public NpcArchetypeKind archetypeKind;
        public BlackHoleDept department;
        public int primaryElement;
        public int secondaryElement;
        public NpcSex assignedSex;

        /// <summary>Creates a procedural trainer presentation entry.</summary>
        /// <remarks>Pre: professionId non-empty. Post: fields set. Side effects: none.</remarks>
        public TrainerArchetypePresentationEntry(
            string professionId,
            NpcArchetypeKind archetypeKind,
            BlackHoleDept department,
            int primaryElement,
            int secondaryElement,
            NpcSex assignedSex)
        {
            this.professionId = professionId;
            this.archetypeKind = archetypeKind;
            this.department = department;
            this.primaryElement = primaryElement;
            this.secondaryElement = secondaryElement;
            this.assignedSex = assignedSex;
        }
    }

    /// <summary>
    /// Unity presentation lookup table for P5-12: 5 Black Hole leaders/chairman, 19 villain creature lines,
    /// 22 villain move VFX, 40 Black Hole grunts, and 60 amateur battlers.
    /// </summary>
    /// <remarks>
    /// Pre: populated by <c>VillainPresentationTableBuilder</c>.
    /// Post: O(1) runtime lookup for story encounters, pre-warming, and trainer appearance checks.
    /// Side effects: lazily builds internal lookup dictionaries on first query.
    /// </remarks>
    public sealed class VillainPresentationTable : ScriptableObject
    {
        [SerializeField] private List<BlackHoleLeaderPresentationEntry> leaders =
            new List<BlackHoleLeaderPresentationEntry>();
        [SerializeField] private List<VillainCreatureLinePresentationEntry> villainLines =
            new List<VillainCreatureLinePresentationEntry>();
        [SerializeField] private List<VillainMovePresentationEntry> villainMoves =
            new List<VillainMovePresentationEntry>();
        [SerializeField] private List<TrainerArchetypePresentationEntry> trainerArchetypes =
            new List<TrainerArchetypePresentationEntry>();

        private Dictionary<string, int> _leaderIndex;
        private Dictionary<string, int> _lineIndex;
        private Dictionary<string, int> _moveIndex;
        private Dictionary<string, int> _trainerIndex;

        /// <summary>All 5 Black Hole leaders and chairman presentation records.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<BlackHoleLeaderPresentationEntry> Leaders => leaders;

        /// <summary>All 19 Black Hole villain creature evolution lines.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<VillainCreatureLinePresentationEntry> VillainLines => villainLines;

        /// <summary>All 22 Black Hole villain moves.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<VillainMovePresentationEntry> VillainMoves => villainMoves;

        /// <summary>All 100 procedural combat trainer archetypes (60 amateur battlers + 40 Black Hole grunts).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<TrainerArchetypePresentationEntry> TrainerArchetypes => trainerArchetypes;

        /// <summary>Finds a Black Hole leader/chairman record by character id (or canonical alias).</summary>
        /// <remarks>Pre: none. Post: returns true iff found. Side effects: lazy index build.</remarks>
        public bool TryFindLeader(string characterId, out BlackHoleLeaderPresentationEntry entry)
        {
            if (!string.IsNullOrEmpty(characterId))
            {
                EnsureIndices();
                string canonical = CharacterModelTable.CanonicalAssetId(characterId);
                if (_leaderIndex.TryGetValue(canonical, out int idx))
                {
                    entry = leaders[idx];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Finds the primary Black Hole leader/chairman featured in <paramref name="battleId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true iff a matching leader entry is indexed. Side effects: lazy index build.</remarks>
        public bool TryFindPrimaryLeaderForBattle(
            BlackHoleCoreBattleId battleId,
            out BlackHoleLeaderPresentationEntry entry)
        {
            string charId = PrimaryLeaderIdForBattle(battleId);
            return TryFindLeader(charId, out entry);
        }

        /// <summary>Appends all Black Hole leaders/chairman participating in <paramref name="battleId"/> (1 for 1v1, 1–2 for 2v2).</summary>
        /// <remarks>Pre: output non-null. Post: matching leader entries appended without duplicates. Side effects: mutates output.</remarks>
        public void GetLeadersForBattle(BlackHoleCoreBattleId battleId, List<BlackHoleLeaderPresentationEntry> output)
        {
            Contract.Requires(output != null, "output must not be null");
            string primary = PrimaryLeaderIdForBattle(battleId);
            if (!string.IsNullOrEmpty(primary) && TryFindLeader(primary, out BlackHoleLeaderPresentationEntry first))
            {
                output.Add(first);
            }

            string partner = PartnerLeaderIdForBattle(battleId);
            if (!string.IsNullOrEmpty(partner) && TryFindLeader(partner, out BlackHoleLeaderPresentationEntry second))
            {
                output.Add(second);
            }
        }

        /// <summary>Finds a villain creature line entry by <paramref name="lineId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true iff indexed. Side effects: lazy index build.</remarks>
        public bool TryFindVillainLine(string lineId, out VillainCreatureLinePresentationEntry entry)
        {
            if (!string.IsNullOrEmpty(lineId))
            {
                EnsureIndices();
                if (_lineIndex.TryGetValue(lineId, out int idx))
                {
                    entry = villainLines[idx];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Finds a villain move entry by <paramref name="moveId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true iff indexed. Side effects: lazy index build.</remarks>
        public bool TryFindVillainMove(string moveId, out VillainMovePresentationEntry entry)
        {
            if (!string.IsNullOrEmpty(moveId))
            {
                EnsureIndices();
                if (_moveIndex.TryGetValue(moveId, out int idx))
                {
                    entry = villainMoves[idx];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Finds a procedural trainer archetype presentation entry by <paramref name="professionId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true iff indexed. Side effects: lazy index build.</remarks>
        public bool TryFindTrainerArchetype(string professionId, out TrainerArchetypePresentationEntry entry)
        {
            if (!string.IsNullOrEmpty(professionId))
            {
                EnsureIndices();
                if (_trainerIndex.TryGetValue(professionId, out int idx))
                {
                    entry = trainerArchetypes[idx];
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Maps a <see cref="BlackHoleCoreBattleId"/> to its primary leader/chairman character ID.</summary>
        /// <remarks>Pre: none. Post: canonical character ID or empty string if unmapped. Side effects: none (pure).</remarks>
        public static string PrimaryLeaderIdForBattle(BlackHoleCoreBattleId battleId) => battleId switch
        {
            BlackHoleCoreBattleId.LeaderDuel1_BaiyeCang => "chr_blackhole_leader_scout",
            BlackHoleCoreBattleId.ChairmanProbe1_DisguisedInformant => "chr_blackhole_chairman_nihilus",
            BlackHoleCoreBattleId.LeaderDuel2_BarbaNgu => "chr_blackhole_leader_enforcer",
            BlackHoleCoreBattleId.LeaderDuel3_EvelynKovacs => "chr_blackhole_leader_tech",
            BlackHoleCoreBattleId.LeaderDuel4_SaraMoretti => "chr_blackhole_leader_vanguard",
            BlackHoleCoreBattleId.ChairmanProbe2_DisguisedInformant => "chr_blackhole_chairman_nihilus",
            BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain => "chr_blackhole_leader_scout",
            BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault => "chr_blackhole_leader_enforcer",
            BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale => "chr_blackhole_chairman_nihilus",
            _ => string.Empty,
        };

        /// <summary>Maps a 2v2 <see cref="BlackHoleCoreBattleId"/> to its partner Black Hole leader character ID, or empty.</summary>
        /// <remarks>Pre: none. Post: canonical partner character ID or empty string. Side effects: none (pure).</remarks>
        public static string PartnerLeaderIdForBattle(BlackHoleCoreBattleId battleId) => battleId switch
        {
            BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain => "chr_blackhole_leader_vanguard",
            BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault => "chr_blackhole_leader_tech",
            _ => string.Empty,
        };

        /// <summary>Replaces serialized entries and clears lookup caches.</summary>
        /// <remarks>Pre: editor or test setup; lists non-null. Post: indices rebuilt on next query. Side effects: mutates lists.</remarks>
        public void SetData(
            List<BlackHoleLeaderPresentationEntry> newLeaders,
            List<VillainCreatureLinePresentationEntry> newVillainLines,
            List<VillainMovePresentationEntry> newVillainMoves,
            List<TrainerArchetypePresentationEntry> newTrainerArchetypes)
        {
            Contract.Requires(newLeaders != null, "newLeaders required");
            Contract.Requires(newVillainLines != null, "newVillainLines required");
            Contract.Requires(newVillainMoves != null, "newVillainMoves required");
            Contract.Requires(newTrainerArchetypes != null, "newTrainerArchetypes required");

            leaders = newLeaders;
            villainLines = newVillainLines;
            villainMoves = newVillainMoves;
            trainerArchetypes = newTrainerArchetypes;
            _leaderIndex = null;
            _lineIndex = null;
            _moveIndex = null;
            _trainerIndex = null;
        }

        private void EnsureIndices()
        {
            if (_leaderIndex != null)
            {
                return;
            }

            _leaderIndex = new Dictionary<string, int>(leaders.Count, StringComparer.Ordinal);
            for (int i = 0; i < leaders.Count; i++)
            {
                if (!string.IsNullOrEmpty(leaders[i].characterId))
                {
                    _leaderIndex[leaders[i].characterId] = i;
                }
            }

            _lineIndex = new Dictionary<string, int>(villainLines.Count, StringComparer.Ordinal);
            for (int i = 0; i < villainLines.Count; i++)
            {
                if (!string.IsNullOrEmpty(villainLines[i].lineId))
                {
                    _lineIndex[villainLines[i].lineId] = i;
                }
            }

            _moveIndex = new Dictionary<string, int>(villainMoves.Count, StringComparer.Ordinal);
            for (int i = 0; i < villainMoves.Count; i++)
            {
                if (!string.IsNullOrEmpty(villainMoves[i].moveId))
                {
                    _moveIndex[villainMoves[i].moveId] = i;
                }
            }

            _trainerIndex = new Dictionary<string, int>(trainerArchetypes.Count, StringComparer.Ordinal);
            for (int i = 0; i < trainerArchetypes.Count; i++)
            {
                if (!string.IsNullOrEmpty(trainerArchetypes[i].professionId))
                {
                    _trainerIndex[trainerArchetypes[i].professionId] = i;
                }
            }
        }
    }
}
