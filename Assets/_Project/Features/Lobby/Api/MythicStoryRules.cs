using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure rules for the seven mythic beasts storyline:
    /// North/South pole split (Thunder vs Shadow across loop 1 &amp; NG+),
    /// teamed boss battles (Thunder+Wind+Fire / Shadow+Mountain+Forest),
    /// Pokémon Gold/Silver-style roaming across Mother Planet &amp; Cradle Moon,
    /// and unlocking the 7th mythic beast (Art of War) after capturing all six.
    /// REQ: docs/design/lobby-meta.md#神獸劇情.
    /// </summary>
    /// <remarks>
    /// Pre: valid settlement indices, snapshots, region counts (&gt;= 1), and deterministic seeds.
    /// Post: pure evaluation and deterministic state transitions.
    /// Side effects: none (pure).
    /// </remarks>
    public static class MythicStoryRules
    {
        private static readonly MythicBeastId[] BaseSixMythics =
        {
            MythicBeastId.Wind,
            MythicBeastId.Forest,
            MythicBeastId.Fire,
            MythicBeastId.Mountain,
            MythicBeastId.Thunder,
            MythicBeastId.Shadow,
        };

        /// <summary>Returns the polar mythic beast assigned to settlement <paramref name="settlementIndex"/> (7 or 8).</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情 — #8 North Pole Eternal Day = Thunder, #9 South Pole Eternal Night = Shadow.
        /// Pre: settlementIndex is 7 (#8 Tribe) or 8 (#9 Tribe).
        /// Post: Thunder for 7, Shadow for 8. Side effects: none.
        /// </remarks>
        public static MythicBeastId PolarMythicForSettlement(int settlementIndex)
        {
            Contract.Requires(settlementIndex == 7 || settlementIndex == 8,
                "polar mythics only reside at settlement index 7 (#8) or 8 (#9)");
            return settlementIndex == 7 ? MythicBeastId.Thunder : MythicBeastId.Shadow;
        }

        /// <summary>Returns the 3-unit boss team deployed when fighting <paramref name="polarBeast"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情 — Thunder teams with Wind+Fire; Shadow teams with Mountain+Forest.
        /// Pre: polarBeast is Thunder or Shadow.
        /// Post: 3-element read-only list starting with polarBeast. Side effects: allocates returned array.
        /// </remarks>
        public static IReadOnlyList<MythicBeastId> BossTeamForPolarMythic(MythicBeastId polarBeast)
        {
            Contract.Requires(polarBeast == MythicBeastId.Thunder || polarBeast == MythicBeastId.Shadow,
                "polarBeast must be Thunder or Shadow");
            return polarBeast == MythicBeastId.Thunder
                ? new[] { MythicBeastId.Thunder, MythicBeastId.Wind, MythicBeastId.Fire }
                : new[] { MythicBeastId.Shadow, MythicBeastId.Mountain, MythicBeastId.Forest };
        }

        /// <summary>Returns the 2 teammate beasts released to roam after defeating <paramref name="polarBeast"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: polarBeast is Thunder or Shadow.
        /// Post: Wind+Fire for Thunder; Mountain+Forest for Shadow. Side effects: allocates returned array.
        /// </remarks>
        public static IReadOnlyList<MythicBeastId> RoamingPairForPolarMythic(MythicBeastId polarBeast)
        {
            Contract.Requires(polarBeast == MythicBeastId.Thunder || polarBeast == MythicBeastId.Shadow,
                "polarBeast must be Thunder or Shadow");
            return polarBeast == MythicBeastId.Thunder
                ? new[] { MythicBeastId.Wind, MythicBeastId.Fire }
                : new[] { MythicBeastId.Mountain, MythicBeastId.Forest };
        }

        /// <summary>True when all six base mythic beasts (風林火山雷陰) have been captured.</summary>
        /// <remarks>Pre: progress != null. Post: true iff all 6 base mythics are captured. Side effects: none.</remarks>
        public static bool HasAllSixBaseMythics(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            for (int i = 0; i < BaseSixMythics.Length; i++)
            {
                if (!progress.HasCapturedMythic(BaseSixMythics[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Evaluates whether the polar mythic story + 3-mythic boss encounter triggers before entering the Light/Shadow
        /// trial at settlement <paramref name="settlementIndex"/> (7 or 8).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情 — loop 1 lets the player trigger &amp; capture whichever pole they reach
        /// first; the opposite pole triggers only after NG+ (<c>NgPlusUnlocked</c>) is reached.
        /// Pre: settlementIndex is 7 or 8; progress != null.
        /// Post: PolarMythic plan when eligible, else StoryEncounterPlan.None.
        /// Side effects: allocates plan when triggered.
        /// </remarks>
        public static StoryEncounterPlan EvaluatePolarMythicTrigger(
            int settlementIndex,
            StoryProgressSnapshot progress,
            string friendName,
            string rivalName)
        {
            Contract.Requires(settlementIndex == 7 || settlementIndex == 8,
                "polar mythic trigger only applies to settlement index 7 (#8) or 8 (#9)");
            Contract.Requires(progress != null, "progress must be non-null");

            MythicBeastId polar = PolarMythicForSettlement(settlementIndex);
            if (progress.HasCapturedMythic(polar))
            {
                return StoryEncounterPlan.None;
            }

            if (!progress.NgPlusUnlocked && progress.FirstLoopPolarMythic.HasValue)
            {
                // Loop 1 allows claiming only the first pole visited; the other pole unlocks in NG+.
                return StoryEncounterPlan.None;
            }

            string friend = string.IsNullOrWhiteSpace(friendName) ? "好友" : friendName;
            string rival = string.IsNullOrWhiteSpace(rivalName) ? "宿敵" : rivalName;
            bool isThunder = polar == MythicBeastId.Thunder;
            string beastLabel = isThunder ? "雷神獸" : "陰神獸";
            string pairLabel = isThunder ? "風、火" : "山、林";
            string poleLabel = isThunder ? "北極永晝（8 號部落）" : "南極永夜（9 號部落）";
            string keyPrefix = isThunder ? "story.mythic.thunder" : "story.mythic.shadow";
            string companionSpeaker = isThunder ? friend : rival;
            StorySpeakerRole companionRole = isThunder ? StorySpeakerRole.Friend : StorySpeakerRole.Rival;

            return new StoryEncounterPlan(
                StoryEncounterKind.PolarMythic,
                isThunder ? "polar_mythic_thunder" : "polar_mythic_shadow",
                settlementIndex,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: polar,
                bossTeam: BossTeamForPolarMythic(polar),
                previewKey: keyPrefix + ".preview",
                previewPlaceholder: $"[神獸劇情] {poleLabel}：{beastLabel}攜{pairLabel}現身於試煉入口前",
                dialogue: new[]
                {
                    new StoryDialogueLine(companionRole, companionSpeaker, keyPrefix + ".companion_line",
                        isThunder
                            ? $"光之神廟前出現了異常雷鳴……{beastLabel}正與{pairLabel}一同守在那裡！"
                            : $"影之迷宮深處的寒氣正在匯聚……{beastLabel}正率領{pairLabel}擋在前方！"),
                    new StoryDialogueLine(StorySpeakerRole.Mythic, beastLabel, keyPrefix + ".boss_line",
                        $"（{beastLabel}與{pairLabel}發出共鳴威壓，準備迎戰——戰勝後{pairLabel}將會分散至母星與搖籃星。）"),
                },
                choices: MainStoryRules.StandardBattleChoices);
        }

        /// <summary>
        /// Creates initial roaming placements for the 2 teammate mythics released after defeating
        /// <paramref name="defeatedPolarBeast"/>.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: defeatedPolarBeast is Thunder or Shadow; motherRegionCount &gt;= 1; cradleRegionCount &gt;= 1.
        /// Post: 2 RoamingMythicState entries with HpPermille == 1000 and valid region indices.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<RoamingMythicState> CreateReleasedRoamers(
            MythicBeastId defeatedPolarBeast,
            ulong seed,
            int motherRegionCount,
            int cradleRegionCount)
        {
            Contract.Requires(defeatedPolarBeast == MythicBeastId.Thunder || defeatedPolarBeast == MythicBeastId.Shadow,
                "defeatedPolarBeast must be Thunder or Shadow");
            Contract.Requires(motherRegionCount >= 1 && cradleRegionCount >= 1,
                "region counts must be >= 1");

            IReadOnlyList<MythicBeastId> pair = RoamingPairForPolarMythic(defeatedPolarBeast);
            var rng = new Pcg32(seed, 0x524F414DUL ^ (uint)defeatedPolarBeast);
            var list = new List<RoamingMythicState>(pair.Count);
            for (int i = 0; i < pair.Count; i++)
            {
                // Place one on Mother Planet and one on Cradle Moon by default when possible, or random split.
                StoryPlanetId planet = (rng.NextUInt(2) == 0 && i == 0) || (i == 1 && list[0].Planet == StoryPlanetId.CradleMoon)
                    ? StoryPlanetId.MotherPlanet
                    : StoryPlanetId.CradleMoon;
                int count = planet == StoryPlanetId.MotherPlanet ? motherRegionCount : cradleRegionCount;
                int region = (int)rng.NextUInt((uint)count);
                list.Add(new RoamingMythicState(pair[i], planet, region, 1000, string.Empty));
            }

            return list;
        }

        /// <summary>
        /// Advances all active roaming mythics deterministically (Gold/Silver-style) on region change or rest,
        /// preserving each roamer's remaining HP and status ailment.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: active != null; stepCounter &gt;= 0; motherRegionCount &gt;= 1; cradleRegionCount &gt;= 1.
        /// Post: returned list has same count/beasts/HP/status as active, with updated regions/planets.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<RoamingMythicState> AdvanceRoaming(
            IReadOnlyList<RoamingMythicState> active,
            ulong seed,
            int stepCounter,
            int motherRegionCount,
            int cradleRegionCount)
        {
            Contract.Requires(active != null, "active must be non-null");
            Contract.Requires(stepCounter >= 0, "stepCounter must be >= 0");
            Contract.Requires(motherRegionCount >= 1 && cradleRegionCount >= 1, "region counts must be >= 1");

            var next = new List<RoamingMythicState>(active.Count);
            for (int i = 0; i < active.Count; i++)
            {
                RoamingMythicState cur = active[i];
                var rng = new Pcg32(seed ^ unchecked((ulong)(stepCounter + 1) * 0x9E3779B97F4A7C15UL),
                    0x524D4F56UL ^ (uint)cur.Beast);
                // 25% chance to hop between Mother Planet and Cradle Moon, otherwise move to another region on same planet.
                bool hopPlanet = rng.NextUInt(4) == 0;
                StoryPlanetId nextPlanet = hopPlanet
                    ? (cur.Planet == StoryPlanetId.MotherPlanet ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet)
                    : cur.Planet;
                int regionCount = nextPlanet == StoryPlanetId.MotherPlanet ? motherRegionCount : cradleRegionCount;
                int nextRegion = PickDifferentRegion(ref rng, cur.Planet == nextPlanet ? cur.RegionIndex : -1, regionCount);
                next.Add(new RoamingMythicState(cur.Beast, nextPlanet, nextRegion, cur.HpPermille, cur.StatusAilmentId));
            }

            return next;
        }

        /// <summary>
        /// Persists a roaming mythic's remaining HP and status ailment when it flees (Gold/Silver-style) and
        /// immediately relocates it to a new region.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: remainingHpPermille in 1..1000; stepCounter &gt;= 0; motherRegionCount &gt;= 1; cradleRegionCount &gt;= 1.
        /// Post: returned state keeps remainingHpPermille &amp; statusAilmentId and relocates away from current region.
        /// Side effects: none.
        /// </remarks>
        public static RoamingMythicState ApplyFleeOutcome(
            in RoamingMythicState current,
            int remainingHpPermille,
            string statusAilmentId,
            ulong seed,
            int stepCounter,
            int motherRegionCount,
            int cradleRegionCount)
        {
            Contract.Requires(remainingHpPermille >= 1 && remainingHpPermille <= 1000,
                "remainingHpPermille must be in 1..1000 (0 HP means defeated/captured)");
            Contract.Requires(stepCounter >= 0, "stepCounter must be >= 0");
            Contract.Requires(motherRegionCount >= 1 && cradleRegionCount >= 1, "region counts must be >= 1");

            var damaged = new RoamingMythicState(
                current.Beast,
                current.Planet,
                current.RegionIndex,
                remainingHpPermille,
                statusAilmentId ?? string.Empty);

            List<RoamingMythicState> moved = AdvanceRoaming(
                new[] { damaged }, seed, stepCounter, motherRegionCount, cradleRegionCount);
            return moved[0];
        }

        /// <summary>Finds all active roaming mythics currently located in (<paramref name="planet"/>, <paramref name="regionIndex"/>).</summary>
        /// <remarks>
        /// Pre: active != null; planet defined; regionIndex &gt;= 0.
        /// Post: list of matching RoamingMythicState entries (may be empty). Side effects: allocates returned list.
        /// </remarks>
        public static List<RoamingMythicState> FindRoamingInRegion(
            IReadOnlyList<RoamingMythicState> active,
            StoryPlanetId planet,
            int regionIndex)
        {
            Contract.Requires(active != null, "active must be non-null");
            Contract.Requires(Enum.IsDefined(typeof(StoryPlanetId), planet), "planet must be defined");
            Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");

            var matches = new List<RoamingMythicState>();
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].Planet == planet && active[i].RegionIndex == regionIndex)
                {
                    matches.Add(active[i]);
                }
            }

            return matches;
        }

        /// <summary>True when the 7th mythic beast「孫子兵法」is unlocked and not yet captured.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: progress != null.
        /// Post: true iff all 6 base mythics (風林火山雷陰) are captured and ArtOfWar is not yet captured.
        /// Side effects: none.
        /// </remarks>
        public static bool CanTriggerArtOfWar(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            return HasAllSixBaseMythics(progress) && !progress.HasCapturedMythic(MythicBeastId.ArtOfWar);
        }

        /// <summary>Evaluates the encounter plan for the 7th mythic beast「孫子兵法」once all six base mythics are captured.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: progress != null.
        /// Post: ArtOfWar plan iff CanTriggerArtOfWar(progress); otherwise StoryEncounterPlan.None.
        /// Side effects: allocates plan when triggered.
        /// </remarks>
        public static StoryEncounterPlan EvaluateArtOfWarTrigger(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (!CanTriggerArtOfWar(progress))
            {
                return StoryEncounterPlan.None;
            }

            return new StoryEncounterPlan(
                StoryEncounterKind.ArtOfWar,
                "mythic_art_of_war",
                -1,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: MythicBeastId.ArtOfWar,
                bossTeam: new[] { MythicBeastId.ArtOfWar },
                previewKey: "story.mythic.art_of_war.preview",
                previewPlaceholder: "[終極神獸] 已集齊風林火山雷陰：第 7 隻神獸「孫子兵法」現身可供捕捉",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Narrator, "系統", "story.mythic.art_of_war.line_1",
                        "風、林、火、山、雷、陰六隻神獸的力量產生共鳴，第 7 隻神獸「孫子兵法」已降臨！"),
                },
                choices: MainStoryRules.StandardBattleChoices);
        }

        private static int PickDifferentRegion(ref Pcg32 rng, int currentRegion, int regionCount)
        {
            if (regionCount <= 1)
            {
                return 0;
            }

            int pick = (int)rng.NextUInt((uint)regionCount);
            if (pick == currentRegion)
            {
                pick = (pick + 1 + (int)rng.NextUInt((uint)(regionCount - 1))) % regionCount;
            }

            return pick;
        }
    }
}
