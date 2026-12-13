using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Procedural NPC archetype overlay (PA-25): Civilian default vs. AmateurBattler (60) vs. VillainGrunt (40).</summary>
    public enum NpcArchetypeKind : byte
    {
        None = 0,
        AmateurBattler = 1,
        VillainGrunt = 2,
    }

    /// <summary>Black Hole Party four operational bureaus (original cosmic-totalitarian metaphor).</summary>
    public enum BlackHoleDept : byte
    {
        None = 0,
        /// <summary>動員兵（奇點動員署 / Singularity Mobilization Corps）— 常態戰備動員與引力推進。</summary>
        Vanguard = 1,
        /// <summary>監察員（視界監察署 / Event-Horizon Watch）— 全視凝視與全域巡檢監控。</summary>
        Scout = 2,
        /// <summary>校訂員（星史校訂署 / Astrolabe Revision Bureau）— 星曆覆寫與訊號校訂。</summary>
        Tech = 3,
        /// <summary>矯正官（配給矯正署 / Accretion Ration &amp; Correction）— 配給統制與秩序矯正。</summary>
        Enforcer = 4,
    }

    /// <summary>Immutable archetype descriptor carried on <see cref="NpcSpec"/>; default == Civilian (zero behavior change).</summary>
    public readonly struct NpcArchetype
    {
        public NpcArchetype(NpcArchetypeKind kind, string archetypeId, int primaryElement, int secondaryElement,
            BlackHoleDept department, NpcSex assignedSex, int omniVariant = 0)
        {
            Kind = kind;
            ArchetypeId = archetypeId ?? string.Empty;
            PrimaryElement = primaryElement;
            SecondaryElement = secondaryElement;
            Department = department;
            AssignedSex = assignedSex;
            OmniVariant = omniVariant;
        }

        public NpcArchetypeKind Kind { get; }
        public string ArchetypeId { get; }
        /// <summary>0..9 matching common.schema.json element order (metal..shadow), or -1 for element-agnostic battlers.</summary>
        public int PrimaryElement { get; }
        /// <summary>0..9 for dual-element AmateurBattler, or -1 otherwise.</summary>
        public int SecondaryElement { get; }
        public BlackHoleDept Department { get; }
        public NpcSex AssignedSex { get; }
        public int OmniVariant { get; }

        public bool IsCustom => Kind != NpcArchetypeKind.None;
    }

    /// <summary>One static catalog row for the 60 AmateurBattler or 40 VillainGrunt procedural archetypes.</summary>
    public readonly struct NpcArchetypeEntry
    {
        public NpcArchetypeEntry(string id, NpcArchetypeKind kind, int primaryElement, int secondaryElement,
            BlackHoleDept department, NpcSex sex)
        {
            Id = id;
            Kind = kind;
            PrimaryElement = primaryElement;
            SecondaryElement = secondaryElement;
            Department = department;
            Sex = sex;
        }

        public string Id { get; }
        public NpcArchetypeKind Kind { get; }
        public int PrimaryElement { get; }
        public int SecondaryElement { get; }
        public BlackHoleDept Department { get; }
        public NpcSex Sex { get; }
    }

    public static partial class NpcMeshes
    {
        private readonly struct ElementPalette
        {
            public readonly int Primary, Secondary, Accent, Glow;
            public ElementPalette(int primary, int secondary, int accent, int glow)
            {
                Primary = primary;
                Secondary = secondary;
                Accent = accent;
                Glow = glow;
            }
        }

        // 10 canonical elements in common.schema.json order: metal, wood, water, fire, earth, ice, wind, thunder, light, shadow.
        private static readonly ElementPalette[] ElementPalettes =
        {
            new ElementPalette(0xC8D4E2, 0x566478, 0xF4CA4C, 0xD8F0FF), // metal
            new ElementPalette(0x2EA854, 0x1D5E38, 0xF2CE42, 0x8EF6A8), // wood
            new ElementPalette(0x2482D8, 0x1B3E78, 0x62E6F8, 0x7CF2FF), // water
            new ElementPalette(0xE63C28, 0x5C1B24, 0xFFB830, 0xFF943C), // fire
            new ElementPalette(0xC87A32, 0x5A3620, 0xF2C248, 0xFFD274), // earth
            new ElementPalette(0x54C4E8, 0x265482, 0xE4F8FF, 0x9EF6FF), // ice
            new ElementPalette(0x2CC49C, 0x1C5A54, 0xDCF8A4, 0xA4FFE0), // wind
            new ElementPalette(0xF2C224, 0x3A2E6A, 0x76E4FF, 0xFFF066), // thunder
            new ElementPalette(0xF6ECC8, 0xC8942E, 0xFFF8D6, 0xFFF6B0), // light
            new ElementPalette(0x662CA8, 0x221636, 0xE64298, 0xC468FF), // shadow
        };

        private static readonly ElementPalette[] OmniBattlerPalettes =
        {
            new ElementPalette(0xE63946, 0x24345C, 0xF8CC3E, 0xFFF096), // amt_omni_01
            new ElementPalette(0x2B72D6, 0xF4ECE0, 0xFF8832, 0x90ECFF), // amt_omni_02
            new ElementPalette(0xF09428, 0x262C44, 0x48E0C2, 0xFFE278), // amt_omni_03
            new ElementPalette(0x26A87E, 0x242A48, 0xF6C842, 0x94FFD8), // amt_omni_04
            new ElementPalette(0x8438C8, 0xECE4D4, 0xF8C63A, 0xE2A4FF), // amt_omni_05
        };

        // Black Hole Party uniform constants (60% obsidian, 25% deep violet, 15% accretion gold).
        private const int BhObsidianHex = 0x17151F;
        private const int BhCharcoalHex = 0x242030;
        private const int BhVioletHex = 0x4A2678;
        private const int BhGoldHex = 0xF2BE3A;

        private static readonly int[] BhDeptGlowHex =
        {
            0xF2BE3A, // None
            0xFF5638, // Vanguard (動員兵)
            0x3CF0FF, // Scout (監察員)
            0xB86BFF, // Tech (校訂員)
            0xFFD248, // Enforcer (矯正官)
        };

        /// <summary>All 60 AmateurBattler archetypes: 10 single-element + 45 dual-element + 5 omni-element (strictly 30M / 30F).</summary>
        public static readonly NpcArchetypeEntry[] AmateurBattlerCatalog =
        {
            new NpcArchetypeEntry("amt_metal", NpcArchetypeKind.AmateurBattler, 0, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wood", NpcArchetypeKind.AmateurBattler, 1, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_water", NpcArchetypeKind.AmateurBattler, 2, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_fire", NpcArchetypeKind.AmateurBattler, 3, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_earth", NpcArchetypeKind.AmateurBattler, 4, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_ice", NpcArchetypeKind.AmateurBattler, 5, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wind", NpcArchetypeKind.AmateurBattler, 6, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_thunder", NpcArchetypeKind.AmateurBattler, 7, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_light", NpcArchetypeKind.AmateurBattler, 8, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_shadow", NpcArchetypeKind.AmateurBattler, 9, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_metal_wood", NpcArchetypeKind.AmateurBattler, 0, 1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_metal_water", NpcArchetypeKind.AmateurBattler, 0, 2, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_metal_fire", NpcArchetypeKind.AmateurBattler, 0, 3, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_metal_earth", NpcArchetypeKind.AmateurBattler, 0, 4, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_metal_ice", NpcArchetypeKind.AmateurBattler, 0, 5, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_metal_wind", NpcArchetypeKind.AmateurBattler, 0, 6, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_metal_thunder", NpcArchetypeKind.AmateurBattler, 0, 7, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_metal_light", NpcArchetypeKind.AmateurBattler, 0, 8, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_metal_shadow", NpcArchetypeKind.AmateurBattler, 0, 9, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wood_water", NpcArchetypeKind.AmateurBattler, 1, 2, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wood_fire", NpcArchetypeKind.AmateurBattler, 1, 3, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wood_earth", NpcArchetypeKind.AmateurBattler, 1, 4, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wood_ice", NpcArchetypeKind.AmateurBattler, 1, 5, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wood_wind", NpcArchetypeKind.AmateurBattler, 1, 6, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wood_thunder", NpcArchetypeKind.AmateurBattler, 1, 7, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wood_light", NpcArchetypeKind.AmateurBattler, 1, 8, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wood_shadow", NpcArchetypeKind.AmateurBattler, 1, 9, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_water_fire", NpcArchetypeKind.AmateurBattler, 2, 3, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_water_earth", NpcArchetypeKind.AmateurBattler, 2, 4, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_water_ice", NpcArchetypeKind.AmateurBattler, 2, 5, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_water_wind", NpcArchetypeKind.AmateurBattler, 2, 6, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_water_thunder", NpcArchetypeKind.AmateurBattler, 2, 7, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_water_light", NpcArchetypeKind.AmateurBattler, 2, 8, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_water_shadow", NpcArchetypeKind.AmateurBattler, 2, 9, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_fire_earth", NpcArchetypeKind.AmateurBattler, 3, 4, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_fire_ice", NpcArchetypeKind.AmateurBattler, 3, 5, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_fire_wind", NpcArchetypeKind.AmateurBattler, 3, 6, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_fire_thunder", NpcArchetypeKind.AmateurBattler, 3, 7, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_fire_light", NpcArchetypeKind.AmateurBattler, 3, 8, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_fire_shadow", NpcArchetypeKind.AmateurBattler, 3, 9, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_earth_ice", NpcArchetypeKind.AmateurBattler, 4, 5, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_earth_wind", NpcArchetypeKind.AmateurBattler, 4, 6, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_earth_thunder", NpcArchetypeKind.AmateurBattler, 4, 7, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_earth_light", NpcArchetypeKind.AmateurBattler, 4, 8, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_earth_shadow", NpcArchetypeKind.AmateurBattler, 4, 9, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_ice_wind", NpcArchetypeKind.AmateurBattler, 5, 6, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_ice_thunder", NpcArchetypeKind.AmateurBattler, 5, 7, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_ice_light", NpcArchetypeKind.AmateurBattler, 5, 8, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_ice_shadow", NpcArchetypeKind.AmateurBattler, 5, 9, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wind_thunder", NpcArchetypeKind.AmateurBattler, 6, 7, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_wind_light", NpcArchetypeKind.AmateurBattler, 6, 8, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_wind_shadow", NpcArchetypeKind.AmateurBattler, 6, 9, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_thunder_light", NpcArchetypeKind.AmateurBattler, 7, 8, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_thunder_shadow", NpcArchetypeKind.AmateurBattler, 7, 9, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_light_shadow", NpcArchetypeKind.AmateurBattler, 8, 9, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_omni_01", NpcArchetypeKind.AmateurBattler, -1, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_omni_02", NpcArchetypeKind.AmateurBattler, -1, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_omni_03", NpcArchetypeKind.AmateurBattler, -1, -1, BlackHoleDept.None, NpcSex.Male),
            new NpcArchetypeEntry("amt_omni_04", NpcArchetypeKind.AmateurBattler, -1, -1, BlackHoleDept.None, NpcSex.Female),
            new NpcArchetypeEntry("amt_omni_05", NpcArchetypeKind.AmateurBattler, -1, -1, BlackHoleDept.None, NpcSex.Male),
        };

        /// <summary>All 40 Black Hole Party VillainGrunt archetypes: 4 depts × 10 elements (strictly 5M/5F per dept, 2M/2F per elem).</summary>
        public static readonly NpcArchetypeEntry[] VillainGruntCatalog =
        {
            new NpcArchetypeEntry("blk_vanguard_metal", NpcArchetypeKind.VillainGrunt, 0, -1, BlackHoleDept.Vanguard, NpcSex.Male),
            new NpcArchetypeEntry("blk_vanguard_wood", NpcArchetypeKind.VillainGrunt, 1, -1, BlackHoleDept.Vanguard, NpcSex.Female),
            new NpcArchetypeEntry("blk_vanguard_water", NpcArchetypeKind.VillainGrunt, 2, -1, BlackHoleDept.Vanguard, NpcSex.Male),
            new NpcArchetypeEntry("blk_vanguard_fire", NpcArchetypeKind.VillainGrunt, 3, -1, BlackHoleDept.Vanguard, NpcSex.Female),
            new NpcArchetypeEntry("blk_vanguard_earth", NpcArchetypeKind.VillainGrunt, 4, -1, BlackHoleDept.Vanguard, NpcSex.Male),
            new NpcArchetypeEntry("blk_vanguard_ice", NpcArchetypeKind.VillainGrunt, 5, -1, BlackHoleDept.Vanguard, NpcSex.Female),
            new NpcArchetypeEntry("blk_vanguard_wind", NpcArchetypeKind.VillainGrunt, 6, -1, BlackHoleDept.Vanguard, NpcSex.Male),
            new NpcArchetypeEntry("blk_vanguard_thunder", NpcArchetypeKind.VillainGrunt, 7, -1, BlackHoleDept.Vanguard, NpcSex.Female),
            new NpcArchetypeEntry("blk_vanguard_light", NpcArchetypeKind.VillainGrunt, 8, -1, BlackHoleDept.Vanguard, NpcSex.Male),
            new NpcArchetypeEntry("blk_vanguard_shadow", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.Vanguard, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_metal", NpcArchetypeKind.VillainGrunt, 0, -1, BlackHoleDept.Scout, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_wood", NpcArchetypeKind.VillainGrunt, 1, -1, BlackHoleDept.Scout, NpcSex.Male),
            new NpcArchetypeEntry("blk_scout_water", NpcArchetypeKind.VillainGrunt, 2, -1, BlackHoleDept.Scout, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_fire", NpcArchetypeKind.VillainGrunt, 3, -1, BlackHoleDept.Scout, NpcSex.Male),
            new NpcArchetypeEntry("blk_scout_earth", NpcArchetypeKind.VillainGrunt, 4, -1, BlackHoleDept.Scout, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_ice", NpcArchetypeKind.VillainGrunt, 5, -1, BlackHoleDept.Scout, NpcSex.Male),
            new NpcArchetypeEntry("blk_scout_wind", NpcArchetypeKind.VillainGrunt, 6, -1, BlackHoleDept.Scout, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_thunder", NpcArchetypeKind.VillainGrunt, 7, -1, BlackHoleDept.Scout, NpcSex.Male),
            new NpcArchetypeEntry("blk_scout_light", NpcArchetypeKind.VillainGrunt, 8, -1, BlackHoleDept.Scout, NpcSex.Female),
            new NpcArchetypeEntry("blk_scout_shadow", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.Scout, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_metal", NpcArchetypeKind.VillainGrunt, 0, -1, BlackHoleDept.Tech, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_wood", NpcArchetypeKind.VillainGrunt, 1, -1, BlackHoleDept.Tech, NpcSex.Female),
            new NpcArchetypeEntry("blk_tech_water", NpcArchetypeKind.VillainGrunt, 2, -1, BlackHoleDept.Tech, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_fire", NpcArchetypeKind.VillainGrunt, 3, -1, BlackHoleDept.Tech, NpcSex.Female),
            new NpcArchetypeEntry("blk_tech_earth", NpcArchetypeKind.VillainGrunt, 4, -1, BlackHoleDept.Tech, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_ice", NpcArchetypeKind.VillainGrunt, 5, -1, BlackHoleDept.Tech, NpcSex.Female),
            new NpcArchetypeEntry("blk_tech_wind", NpcArchetypeKind.VillainGrunt, 6, -1, BlackHoleDept.Tech, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_thunder", NpcArchetypeKind.VillainGrunt, 7, -1, BlackHoleDept.Tech, NpcSex.Female),
            new NpcArchetypeEntry("blk_tech_light", NpcArchetypeKind.VillainGrunt, 8, -1, BlackHoleDept.Tech, NpcSex.Male),
            new NpcArchetypeEntry("blk_tech_shadow", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.Tech, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_metal", NpcArchetypeKind.VillainGrunt, 0, -1, BlackHoleDept.Enforcer, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_wood", NpcArchetypeKind.VillainGrunt, 1, -1, BlackHoleDept.Enforcer, NpcSex.Male),
            new NpcArchetypeEntry("blk_enforcer_water", NpcArchetypeKind.VillainGrunt, 2, -1, BlackHoleDept.Enforcer, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_fire", NpcArchetypeKind.VillainGrunt, 3, -1, BlackHoleDept.Enforcer, NpcSex.Male),
            new NpcArchetypeEntry("blk_enforcer_earth", NpcArchetypeKind.VillainGrunt, 4, -1, BlackHoleDept.Enforcer, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_ice", NpcArchetypeKind.VillainGrunt, 5, -1, BlackHoleDept.Enforcer, NpcSex.Male),
            new NpcArchetypeEntry("blk_enforcer_wind", NpcArchetypeKind.VillainGrunt, 6, -1, BlackHoleDept.Enforcer, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_thunder", NpcArchetypeKind.VillainGrunt, 7, -1, BlackHoleDept.Enforcer, NpcSex.Male),
            new NpcArchetypeEntry("blk_enforcer_light", NpcArchetypeKind.VillainGrunt, 8, -1, BlackHoleDept.Enforcer, NpcSex.Female),
            new NpcArchetypeEntry("blk_enforcer_shadow", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.Enforcer, NpcSex.Male),
        };

        /// <summary>Builds a deterministic multi-race <see cref="NpcSpec"/> for one of the 60 AmateurBattler archetypes.</summary>
        public static NpcSpec SpecForAmateurBattler(int catalogIndex, ArchRegion region, ArchEra era, ulong seed)
        {
            Contract.Requires(catalogIndex >= 0 && catalogIndex < AmateurBattlerCatalog.Length, "catalogIndex in [0, 59]");
            return SpecForArchetypeEntry(AmateurBattlerCatalog[catalogIndex], catalogIndex >= 55 ? catalogIndex - 55 : 0, region, era, seed);
        }

        /// <summary>Builds a deterministic multi-race <see cref="NpcSpec"/> for an AmateurBattler by ID (e.g., "amt_fire", "amt_metal_fire").</summary>
        public static NpcSpec SpecForAmateurBattler(string archetypeId, ArchRegion region, ArchEra era, ulong seed)
        {
            for (int i = 0; i < AmateurBattlerCatalog.Length; i++)
            {
                if (string.Equals(AmateurBattlerCatalog[i].Id, archetypeId, StringComparison.Ordinal))
                {
                    return SpecForAmateurBattler(i, region, era, seed);
                }
            }
            throw new ArgumentException("Unknown AmateurBattler archetypeId: " + archetypeId, nameof(archetypeId));
        }

        /// <summary>Builds a deterministic multi-race <see cref="NpcSpec"/> for one of the 40 Black Hole Party VillainGrunt archetypes.</summary>
        public static NpcSpec SpecForVillainGrunt(int catalogIndex, ArchRegion region, ArchEra era, ulong seed)
        {
            Contract.Requires(catalogIndex >= 0 && catalogIndex < VillainGruntCatalog.Length, "catalogIndex in [0, 39]");
            return SpecForArchetypeEntry(VillainGruntCatalog[catalogIndex], 0, region, era, seed);
        }

        /// <summary>Builds a deterministic multi-race <see cref="NpcSpec"/> for a VillainGrunt by ID (e.g., "blk_vanguard_fire").</summary>
        public static NpcSpec SpecForVillainGrunt(string archetypeId, ArchRegion region, ArchEra era, ulong seed)
        {
            for (int i = 0; i < VillainGruntCatalog.Length; i++)
            {
                if (string.Equals(VillainGruntCatalog[i].Id, archetypeId, StringComparison.Ordinal))
                {
                    return SpecForVillainGrunt(i, region, era, seed);
                }
            }
            throw new ArgumentException("Unknown VillainGrunt archetypeId: " + archetypeId, nameof(archetypeId));
        }

        private static NpcSpec SpecForArchetypeEntry(in NpcArchetypeEntry entry, int omniVariant, ArchRegion region, ArchEra era, ulong seed)
        {
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region) && Enum.IsDefined(typeof(ArchEra), era),
                "region and era must be defined");
            ulong idHash = HashArchetypeId(entry.Id);
            var rng = new Pcg32(seed ^ idHash, entry.Kind == NpcArchetypeKind.VillainGrunt ? 0x424C4B47ul : 0x414D5442ul);
            var race = (NpcRace)rng.NextUInt((uint)RaceCount);
            float age01 = entry.Kind == NpcArchetypeKind.VillainGrunt
                ? 0.24f + rng.NextFloat() * 0.36f
                : 0.20f + rng.NextFloat() * 0.42f;
            float health01 = 0.85f + rng.NextFloat() * 0.15f;
            float statureZ = (rng.NextFloat() * 2f - 1f) * 1.15f;
            float bulkZ = (rng.NextFloat() * 2f - 1f) * 1.15f;
            var borrowRegion = (ArchRegion)rng.NextUInt(RegionCount);
            ArchEra borrowEra = WornEras[rng.NextUInt((uint)WornEras.Length)];
            float borrowShare = 0.12f + rng.NextFloat() * 0.18f;
            float textile01 = 0.45f + rng.NextFloat() * 0.40f;
            ulong culture = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();
            var archetype = new NpcArchetype(entry.Kind, entry.Id, entry.PrimaryElement, entry.SecondaryElement,
                entry.Department, entry.Sex, omniVariant);
            return new NpcSpec(race, NpcRole.Guard, entry.Sex, age01, health01, statureZ, bulkZ,
                region, era, borrowRegion, borrowEra, borrowShare, seed ^ idHash, textile01, culture,
                HeritageFor(race, region, era, seed ^ idHash), archetype);
        }

        private static ulong HashArchetypeId(string id)
        {
            ulong h = 14695981039346656037ul;
            if (id != null)
            {
                for (int i = 0; i < id.Length; i++)
                {
                    h ^= id[i];
                    h *= 1099511628211ul;
                }
            }
            return h;
        }

        // ---- PA-25 Clash Royale Archetype Palette Override ---------------------------------------------------

        private static void ApplyArchetypeTheme(in NpcSpec spec, ref Look l)
        {
            NpcArchetype a = spec.Archetype;
            if (!a.IsCustom)
            {
                return;
            }

            if (a.Kind == NpcArchetypeKind.AmateurBattler)
            {
                ElementPalette pal = a.PrimaryElement >= 0 && a.PrimaryElement < ElementPalettes.Length
                    ? ElementPalettes[a.PrimaryElement]
                    : OmniBattlerPalettes[math.clamp(a.OmniVariant, 0, OmniBattlerPalettes.Length - 1)];

                Color primary = SculptChroma(Hex(pal.Primary), 1.16f, 0.24f, 0.96f);
                Color secondary = SculptChroma(Hex(pal.Secondary), 1.08f, 0.14f, 0.88f);
                Color accent = SculptChroma(Hex(pal.Accent), 1.18f, 0.42f, 0.98f);
                Color glowCol = Hex(pal.Glow);

                if (a.SecondaryElement >= 0 && a.SecondaryElement < ElementPalettes.Length)
                {
                    // Dual-element battler: bold primary tunic + secondary-element sash, headband & bracer trim.
                    ElementPalette pal2 = ElementPalettes[a.SecondaryElement];
                    secondary = SculptChroma(Hex(pal2.Primary), 1.15f, 0.22f, 0.94f);
                    accent = SculptChroma(Hex(pal2.Accent), 1.18f, 0.40f, 0.98f);
                    glowCol = Color.Lerp(glowCol, Hex(pal2.Glow), 0.45f);
                }

                l.Cloth = primary;
                l.Cloth2 = secondary;
                l.Accent = accent;
                l.Leather = Hex(0x523426);
                l.Metal = Hex(0xDCE4F0);
                l.Glow = glowCol;
                l.Skirt = false;
                l.Hat = false;
                l.Piece = false;
                l.Cut = Cut.Tunic;
                SeparateGarmentLayers(ref l.Cloth, ref l.Cloth2, ref l.Accent);
            }
            else if (a.Kind == NpcArchetypeKind.VillainGrunt)
            {
                // Strict Black Hole Party uniform: 60% obsidian, 25% deep violet, 15% accretion gold.
                l.Cloth = Hex(BhObsidianHex);
                l.Cloth2 = Hex(BhVioletHex);
                l.Accent = Hex(BhGoldHex);
                l.Leather = Hex(BhCharcoalHex);
                l.Metal = Hex(BhGoldHex);

                Color elemGlow = a.PrimaryElement >= 0 && a.PrimaryElement < ElementPalettes.Length
                    ? Hex(ElementPalettes[a.PrimaryElement].Glow)
                    : Hex(BhGoldHex);
                Color deptGlow = Hex(BhDeptGlowHex[math.clamp((int)a.Department, 0, BhDeptGlowHex.Length - 1)]);
                // Tactical goggle visor blends elemental signature with bureau scanner hue.
                l.Glow = Color.Lerp(elemGlow, deptGlow, 0.35f);
                l.Skirt = false;
                l.Hat = false;
                l.Piece = false;
                l.Cut = Cut.Coat;
            }
        }

        // ---- PA-25 rev 2 AmateurBattler Clash Royale Miniature Sculpture Kit ----------------------------------
        // Layered martial shoulder pauldron + raised-rail diagonal battle sash + ornate elemental clasp +
        // sculpted waist obi with PrismFin tails + heroic headband with S-curved tails + flared bracers & boots.

        private static void DrawAmateurBattlerKit(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
        {
            float h = r.H, hr = r.HeadR;
            NpcArchetype a = spec.Archetype;
            Color sashCol = a.SecondaryElement >= 0 ? look.Cloth2 : look.Accent;
            Color trimCol = look.Accent;
            Color metalCol = DressWarmTop(look.Metal, 0.16f);
            Color metalFold = DressCoolFold(look.Metal, 0.22f);
            Color clothHi = DressWarmTop(sashCol, 0.16f);
            Color clothLo = DressCoolFold(sashCol, 0.24f);

            // 1. Asymmetric Clash Royale Martial Shoulder Pauldron (left shoulder anchoring the diagonal sash).
            b.Zone = ZoneSpine;
            glow.Zone = ZoneSpine;
            float3 shL = r.ShoulderL + new float3(-0.012f * h, 0.018f * h, 0f);
            float3 shInner = math.lerp(r.Neck, r.ShoulderL, 0.42f) + new float3(0f, 0.022f * h, 0f);
            // Layered double-tier beveled pauldron for unmistakable Supercell silhouette break.
            b.BevelSlab(shInner, shL + new float3(-0.032f * h, -0.018f * h, 0f), 0.088f * h, 0.036f * h, clothHi, 0.30f);
            b.BevelSlab(shInner + new float3(0f, 0.014f * h, 0f), shL + new float3(-0.018f * h, 0.004f * h, 0f),
                0.068f * h, 0.024f * h, metalCol, 0.28f);
            // Right shoulder subtle martial collar lapel tab for balanced readability.
            float3 shR = r.ShoulderR + new float3(0.008f * h, 0.014f * h, 0f);
            b.BevelSlab(math.lerp(r.Neck, r.ShoulderR, 0.48f) + new float3(0f, 0.016f * h, 0f), shR,
                0.052f * h, 0.020f * h, DressWarmTop(trimCol, 0.12f), 0.28f);

            // 2. Diagonal Cross-Body Battle Sash (left shoulder -> right hip) with raised piping & ornate clasp.
            float3 sTop = r.ShoulderL + new float3(0.012f * h, 0.024f * h, r.TrunkZ * 0.30f * fit);
            float3 sMid = math.lerp(r.Chest, r.Waist, 0.24f) + new float3(0.012f * h, 0f, r.TrunkZ * 1.22f * fit);
            float3 sBot = r.HipR + new float3(0.022f * h, 0.036f * h, r.TrunkZ * 0.90f * fit);
            b.Tube(sTop, sMid, 0.050f * h, 0.054f * h, clothHi, sashCol, 8);
            b.Tube(sMid, sBot, 0.054f * h, 0.048f * h, sashCol, clothLo, 8);
            // Raised metallic trim piping running parallel along sash edges.
            float3 pipeOff = new float3(0.024f * h, 0.018f * h, 0.012f * h);
            b.Tube(sTop + pipeOff * 0.7f, sMid + pipeOff, 0.011f * h, 0.012f * h, metalCol, metalFold, 6);
            b.Tube(sMid - pipeOff, sBot - pipeOff * 0.7f, 0.012f * h, 0.011f * h, metalCol, metalFold, 6);
            // Back diagonal strap completing the loop.
            float3 sBack = math.lerp(r.Chest, r.Waist, 0.28f) + new float3(-0.01f * h, 0f, -r.TrunkZ * 1.18f * fit);
            b.Tube(sTop + new float3(0f, -0.005f * h, -r.TrunkZ * 0.56f * fit), sBack, 0.044f * h, 0.046f * h,
                DressCoolFold(sashCol, 0.12f), DressCoolFold(sashCol, 0.26f), 7);
            b.Tube(sBack, r.HipR + new float3(0.022f * h, 0.036f * h, -r.TrunkZ * 0.74f * fit), 0.046f * h, 0.042f * h,
                DressCoolFold(sashCol, 0.22f), DressCoolFold(sashCol, 0.30f), 7);

            // Oversized Clash Royale beveled octagonal/diamond chest medallion clasp.
            b.BevelSlab(sMid - new float3(0f, 0.042f * h, -0.014f * h), sMid + new float3(0f, 0.042f * h, 0.014f * h),
                0.088f * h, 0.034f * h, metalCol, 0.32f);
            b.BevelSlab(sMid - new float3(0.038f * h, 0f, -0.010f * h), sMid + new float3(0.038f * h, 0f, 0.010f * h),
                0.056f * h, 0.038f * h, DressWarmTop(trimCol, 0.14f), 0.30f);
            glow.Ball(sMid + new float3(0f, 0f, 0.026f * h), new float3(0.024f, 0.028f, 0.014f) * h, look.Glow, 8, 4);
            if (a.SecondaryElement >= 0)
            {
                Color secGlow = Hex(ElementPalettes[a.SecondaryElement].Glow);
                glow.Ball(sMid + new float3(0.028f * h, 0.006f * h, 0.022f * h), new float3(0.016f, 0.018f, 0.011f) * h, secGlow, 6, 3);
            }

            // 3. Sculpted Martial Waist Obi + Chunky Buckle + Dynamic 3D PrismFin Hanging Hip Tails.
            float3 obiAt = r.Waist + new float3(0f, 0.010f * h, 0f);
            b.Hoop(obiAt, r.TrunkX * 1.12f * fit, 0.026f * h, clothHi, r.TrunkZ * 1.16f * fit);
            b.BevelSlab(obiAt + new float3(-0.046f * h, 0f, r.TrunkZ * 1.18f * fit),
                obiAt + new float3(0.046f * h, 0f, r.TrunkZ * 1.18f * fit),
                0.052f * h, 0.026f * h, metalCol, 0.30f);
            // Two dynamic 3D PrismFin cloth sash tails draping from the right hip knot.
            float3 hipKnot = r.HipR + new float3(0.032f * h, 0.024f * h, r.TrunkZ * 0.56f * fit);
            b.Ball(hipKnot, new float3(0.030f, 0.028f, 0.028f) * h, clothLo, 7, 4);
            b.PrismFin(hipKnot + new float3(0f, 0.012f * h, 0.016f * h), hipKnot + new float3(0f, -0.018f * h, -0.014f * h),
                hipKnot + new float3(0.068f * h, -0.175f * h, 0.048f * h), 0.018f * h, clothHi);
            b.PrismFin(hipKnot + new float3(0.010f * h, 0.008f * h, -0.012f * h), hipKnot + new float3(-0.010f * h, -0.016f * h, 0.012f * h),
                hipKnot + new float3(0.095f * h, -0.145f * h, -0.032f * h), 0.016f * h, DressWarmTop(trimCol, 0.10f));

            // 4. Heroic Athletic Headband + Sculpted Forehead Crest + Multi-Segment S-Curved PrismFin Tails.
            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;
            float3 bandAt = r.Head + new float3(0f, 0.36f * hr, 0f);
            b.Hoop(bandAt, hr * 1.05f, 0.028f * h, clothHi, hr * 1.07f);
            // Sculpted beveled forehead crest plate + glowing elemental gem inlay.
            float3 badgeAt = bandAt + new float3(0f, 0.02f * hr, hr * 1.06f);
            b.BevelSlab(badgeAt - new float3(0.36f * hr, 0f, 0f), badgeAt + new float3(0.36f * hr, 0f, 0f),
                0.26f * hr, 0.14f * hr, metalCol, 0.30f);
            glow.Ball(badgeAt + new float3(0f, 0f, 0.10f * hr), new float3(0.11f, 0.11f, 0.06f) * hr, look.Glow, 7, 4);
            // Back knot + sweeping multi-segment S-curved dual 3D PrismFin tails.
            float3 knotAt = bandAt + new float3(0f, -0.02f * hr, -hr * 1.06f);
            b.Ball(knotAt, new float3(0.22f, 0.19f, 0.19f) * hr, clothLo, 8, 5);
            float3 tailL1 = knotAt + new float3(-0.34f * hr, -0.44f * hr, -0.52f * hr);
            float3 tailL2 = knotAt + new float3(-0.56f * hr, -1.04f * hr, -0.78f * hr);
            b.PrismFin(knotAt + new float3(-0.08f * hr, 0.06f * hr, 0f), knotAt + new float3(0.06f * hr, -0.10f * hr, 0f),
                tailL1, 0.075f * hr, clothHi);
            b.PrismFin(tailL1 + new float3(-0.07f * hr, 0.08f * hr, 0f), tailL1 + new float3(0.07f * hr, -0.06f * hr, 0f),
                tailL2, 0.055f * hr, clothLo);
            float3 tailR1 = knotAt + new float3(0.30f * hr, -0.50f * hr, -0.48f * hr);
            float3 tailR2 = knotAt + new float3(0.54f * hr, -1.16f * hr, -0.68f * hr);
            b.PrismFin(knotAt + new float3(0.08f * hr, 0.06f * hr, 0f), knotAt + new float3(-0.06f * hr, -0.10f * hr, 0f),
                tailR1, 0.070f * hr, DressWarmTop(trimCol, 0.12f));
            b.PrismFin(tailR1 + new float3(0.06f * hr, 0.08f * hr, 0f), tailR1 + new float3(-0.06f * hr, -0.06f * hr, 0f),
                tailR2, 0.050f * hr, trimCol);

            // 5. Chunky Flared Clash Royale Battle Bracers & Knuckle Plates (ZoneHandL / ZoneHandR).
            for (int s = -1; s <= 1; s += 2)
            {
                b.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                glow.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                float3 elbow = s < 0 ? r.ElbowL : r.ElbowR;
                float3 hand = s < 0 ? r.HandL : r.HandR;
                float3 bStart = math.lerp(elbow, hand, 0.22f);
                float3 bEnd = math.lerp(elbow, hand, 0.86f);
                float3 bMid = math.lerp(bStart, bEnd, 0.5f);
                // Chunky flared bracer sleeve.
                b.Tube(bStart, bEnd, r.ForeR * 1.46f, r.WristR * 1.54f, clothHi, clothLo, 8);
                // Thick metallic flange rings at elbow & wrist.
                b.Tube(bStart - (bEnd - bStart) * 0.10f, bStart + (bEnd - bStart) * 0.14f,
                    r.ForeR * 1.60f, r.ForeR * 1.56f, metalCol, metalFold, 8);
                b.Tube(bEnd - (bEnd - bStart) * 0.16f, bEnd + (bEnd - bStart) * 0.08f,
                    r.WristR * 1.64f, r.WristR * 1.60f, metalCol, metalFold, 8);
                // Outer beveled forearm guard plate + elemental gem stud.
                float3 outDir = math.normalizesafe(new float3(s, 0f, 0.28f), new float3(s, 0f, 0f));
                b.BevelSlab(bStart + outDir * (r.ForeR * 1.38f), bEnd + outDir * (r.WristR * 1.42f),
                    r.ForeR * 1.12f, r.ForeR * 0.52f, DressWarmTop(trimCol, 0.14f), 0.30f);
                glow.Ball(bMid + outDir * (r.ForeR * 1.66f), new float3(0.011f, 0.014f, 0.011f) * h, look.Glow, 6, 3);
                // Sculpted battle-glove knuckle guard on fist.
                b.BevelSlab(hand + new float3(s * 0.012f * h, -0.012f * h, 0.016f * h),
                    hand + new float3(s * 0.012f * h, 0.014f * h, 0.022f * h),
                    r.WristR * 1.25f, r.WristR * 0.65f, metalCol, 0.28f);
            }

            // 6. Flanged Martial Shin Cuffs on Boots (grounded Clash Royale silhouette).
            for (int s = -1; s <= 1; s += 2)
            {
                b.Zone = ZoneDefault;
                b.Leg = s;
                float3 knee = s < 0 ? r.KneeL : r.KneeR;
                float3 ankle = s < 0 ? r.AnkleL : r.AnkleR;
                float3 cuffTop = math.lerp(ankle, knee, 0.66f);
                float3 cuffBot = math.lerp(ankle, knee, 0.44f);
                b.Tube(cuffBot, cuffTop, r.LegR * 1.16f, r.LegR * 1.30f, clothLo, clothHi, 8);
                b.Hoop(cuffTop, r.LegR * 1.32f, 0.013f * h, metalCol);
            }
            b.Leg = 0;
            b.Zone = ZoneDefault;
            glow.Zone = ZoneDefault;
        }

        // ---- PA-25 rev 2 Black Hole Party VillainGrunt Clash Royale Sculpted Uniform --------------------------
        // Mandatory 6-piece kit + bold 4-department Clash Royale silhouettes:
        //   1. Obsidian / Deep Violet / Accretion Gold armored greatcoat harness + utility pouches + gold boot cuffs
        //   2. Left-arm multi-tier uniform armband (ZoneArmL) + beveled chevron + elemental glow bar
        //   3. Oversized chest all-seeing black-hole double-ring emblem (ZoneSpine + GlowSubMesh pupil)
        //   4. Layered short tactical cape / mantle with gold shoulder clasps
        //   5. Sharp officer tactical peaked cap (ZoneHead) with gold singularity crest
        //   6. Chunky glowing tactical goggles (ZoneHead + GlowSubMesh lenses)
        //   + 4 Department Silhouettes (Vanguard pauldrons+bandolier / Scout antenna+monocle / Tech core-pack+holo / Enforcer collar+gauntlets)

        private static void DrawVillainGruntKit(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
        {
            float h = r.H, hr = r.HeadR;
            BlackHoleDept dept = spec.Archetype.Department;
            Color obsidian = Hex(BhObsidianHex);
            Color charcoal = Hex(BhCharcoalHex);
            Color violet = Hex(BhVioletHex);
            Color gold = Hex(BhGoldHex);
            Color goldTop = DressWarmTop(gold, 0.18f);
            Color goldFold = DressCoolFold(gold, 0.22f);
            Color violHi = DressWarmTop(violet, 0.16f);
            Color violLo = DressCoolFold(violet, 0.20f);
            Color charHi = DressWarmTop(charcoal, 0.14f);

            // 1. Armored Standing Collar + Sculpted Chest Harness + Tactical Utility Belt & Pouches + Flanged Boots.
            b.Zone = ZoneSpine;
            glow.Zone = ZoneSpine;
            float collarH = dept == BlackHoleDept.Enforcer ? 0.044f * h : 0.028f * h;
            float collarR = dept == BlackHoleDept.Enforcer ? 1.62f : 1.50f;
            b.Tube(r.Neck - new float3(0f, 0.022f * h, 0f), r.Neck + new float3(0f, collarH, 0f),
                r.NeckR * collarR * fit, r.NeckR * (collarR + 0.06f) * fit, DressCoolFold(obsidian, 0.16f), violHi, 10);
            b.Hoop(r.Neck + new float3(0f, collarH * 0.90f, 0f), r.NeckR * (collarR + 0.08f) * fit, 0.011f * h, goldTop);

            // Sculpted V-piping armored chest harness framing the chest emblem.
            for (int s = -1; s <= 1; s += 2)
            {
                float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                float3 hTop = math.lerp(r.Neck, sh, 0.52f) + new float3(0f, 0.004f * h, r.TrunkZ * 0.92f * fit);
                float3 hBot = r.Waist + new float3(s * r.TrunkX * 0.34f * fit, 0.018f * h, r.TrunkZ * 1.06f * fit);
                b.Tube(hTop, hBot, 0.016f * h, 0.014f * h, goldTop, goldFold, 6);
            }

            // Heavy tactical utility belt with sculpted side pouches & glowing accretion-gold buckle.
            float3 beltAt = r.Waist + new float3(0f, 0.008f * h, 0f);
            b.Hoop(beltAt, r.TrunkX * 1.14f * fit, 0.024f * h, DressCoolFold(charcoal, 0.12f), r.TrunkZ * 1.18f * fit);
            b.BevelSlab(beltAt + new float3(-0.044f * h, 0f, r.TrunkZ * 1.20f * fit),
                beltAt + new float3(0.044f * h, 0f, r.TrunkZ * 1.20f * fit),
                0.052f * h, 0.026f * h, goldTop, 0.30f);
            glow.Ball(beltAt + new float3(0f, 0f, r.TrunkZ * 1.28f * fit), new float3(0.012f, 0.012f, 0.008f) * h, look.Glow, 6, 3);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 pouch = beltAt + new float3(s * r.TrunkX * 1.12f * fit, -0.012f * h, 0.020f * h);
                b.BevelSlab(pouch - new float3(0f, 0.028f * h, 0f), pouch + new float3(0f, 0.028f * h, 0f),
                    0.044f * h, 0.036f * h, charHi, 0.28f);
                b.BevelSlab(pouch + new float3(0f, 0.018f * h, 0.016f * h), pouch + new float3(0f, 0.028f * h, 0.016f * h),
                    0.046f * h, 0.012f * h, goldTop, 0.26f);
            }

            // Chunky flanged tactical boots with accretion-gold cuff rings.
            for (int s = -1; s <= 1; s += 2)
            {
                b.Leg = s;
                float3 knee = s < 0 ? r.KneeL : r.KneeR;
                float3 ankle = s < 0 ? r.AnkleL : r.AnkleR;
                float3 bootTop = math.lerp(ankle, knee, 0.66f);
                float3 bootMid = math.lerp(ankle, knee, 0.38f);
                b.Tube(bootMid, bootTop, r.LegR * 1.15f, r.LegR * 1.28f, obsidian, charHi, 8);
                b.Hoop(bootTop, r.LegR * 1.32f, 0.013f * h, goldTop);
                if (dept == BlackHoleDept.Vanguard)
                {
                    // Heavy armored shin greave plate for Vanguard.
                    b.BevelSlab(bootMid + new float3(0f, 0f, r.LegR * 1.10f), bootTop + new float3(0f, 0.018f * h, r.LegR * 1.20f),
                        r.LegR * 1.45f, r.LegR * 0.45f, charHi, 0.28f);
                }
            }
            b.Leg = 0;

            // 2. Left-Arm Multi-Tier Uniform Armband (strictly left upper arm: ZoneArmL).
            b.Zone = ZoneArmL;
            glow.Zone = ZoneArmL;
            float3 armTop = math.lerp(r.ShoulderL, r.ElbowL, 0.20f);
            float3 armBot = math.lerp(r.ShoulderL, r.ElbowL, 0.64f);
            float3 armMid = math.lerp(armTop, armBot, 0.5f);
            b.Tube(armTop, armBot, r.ArmR * 1.72f, r.ArmR * 1.66f, violHi, violLo, 8);
            b.Tube(armTop + (armTop - armBot) * 0.08f, armTop - (armTop - armBot) * 0.16f, r.ArmR * 1.80f, r.ArmR * 1.78f, goldTop, goldFold, 8);
            b.Tube(armBot + (armTop - armBot) * 0.16f, armBot - (armTop - armBot) * 0.08f, r.ArmR * 1.74f, r.ArmR * 1.72f, goldTop, goldFold, 8);
            float3 leftOut = math.normalizesafe(new float3(-1f, 0f, 0.22f), new float3(-1f, 0f, 0f));
            b.BevelSlab(armMid + leftOut * (r.ArmR * 1.66f) + new float3(0f, -0.028f * h, 0f),
                armMid + leftOut * (r.ArmR * 1.66f) + new float3(0f, 0.028f * h, 0f),
                0.044f * h, 0.020f * h, goldTop, 0.30f);
            glow.Ball(armMid + leftOut * (r.ArmR * 1.86f), new float3(0.013f, 0.020f, 0.014f) * h, look.Glow, 7, 4);

            // 3. Oversized Chest All-Seeing Black-Hole Double-Ring Emblem (ZoneSpine).
            b.Zone = ZoneSpine;
            glow.Zone = ZoneSpine;
            float3 emb = r.Chest + new float3(0f, -0.032f * h, r.TrunkZ * 1.22f * fit);
            // Layered beveled obsidian-and-gold crest housing.
            b.BevelSlab(emb - new float3(0f, 0.056f * h, 0.008f * h), emb + new float3(0f, 0.056f * h, 0.008f * h),
                0.114f * h, 0.018f * h, DressCoolFold(charcoal, 0.16f), 0.32f);
            b.Ball(emb + new float3(0f, 0f, 0.012f * h), new float3(0.034f, 0.034f, 0.018f) * h, obsidian, 10, 6);
            // Bold counter-tilted accretion gold orbital double rings.
            DrawTiltedRing(b, emb + new float3(0f, 0f, 0.018f * h), 0.056f * h, 0.026f * h, 0.0095f * h, 0.34f, goldTop);
            DrawTiltedRing(b, emb + new float3(0f, 0f, 0.020f * h), 0.044f * h, 0.021f * h, 0.0082f * h, -0.34f, goldFold);
            // Glowing all-seeing singularity pupil core.
            glow.Ball(emb + new float3(0f, 0f, 0.028f * h), new float3(0.017f, 0.022f, 0.011f) * h, look.Glow, 8, 4);

            // 4. Layered Short Tactical Cape / Mantle with Twin Gold Shoulder Clasps.
            float capeFall = dept == BlackHoleDept.Enforcer ? 0.48f : dept == BlackHoleDept.Scout ? 0.36f : 0.42f;
            Cape(b, r, DressCoolFold(obsidian, 0.10f), violHi, capeFall, false);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 claspAt = r.Chest + new float3(s * r.TrunkX * 0.56f * fit, 0.012f * h, r.TrunkZ * 1.08f * fit);
                b.BevelSlab(claspAt - new float3(0f, 0.020f * h, 0f), claspAt + new float3(0f, 0.020f * h, 0f),
                    0.038f * h, 0.020f * h, goldTop, 0.30f);
            }

            // 5. Sharp Officer Tactical Peaked Cap (ZoneHead) — bold Supercell flared crown + gold crest.
            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;
            float3 capBase = r.Head + new float3(0f, 0.48f * hr, -0.02f * hr);
            b.Loft(new[]
            {
                new Ring(capBase - new float3(0f, 0.05f * hr, 0f), hr * 1.08f, hr * 1.13f, DressCoolFold(obsidian, 0.16f)),
                new Ring(capBase + new float3(0f, 0.10f * hr, 0f), hr * 1.13f, hr * 1.18f, violHi),
                new Ring(capBase + new float3(0f, 0.20f * hr, 0f), hr * 1.15f, hr * 1.20f, goldTop),
                new Ring(capBase + new float3(0f, 0.58f * hr, 0.06f * hr), hr * 1.16f, hr * 1.22f, charHi),
                new Ring(capBase + new float3(0f, 0.72f * hr, 0.04f * hr), hr * 0.84f, hr * 0.88f, DressWarmTop(charcoal, 0.22f)),
            }, 12, false, true);
            // Thick beveled glossy tactical visor bill.
            b.BevelSlab(capBase + new float3(0f, 0.03f * hr, 0.74f * hr),
                capBase + new float3(0f, -0.09f * hr, 1.66f * hr),
                1.56f * hr, 0.18f * hr, DressCoolFold(obsidian, 0.12f), 0.28f);
            // Sculpted winged accretion-gold singularity crest on cap crown.
            b.BevelSlab(capBase + new float3(0f, 0.24f * hr, 1.16f * hr),
                capBase + new float3(0f, 0.50f * hr, 1.14f * hr),
                0.38f * hr, 0.12f * hr, goldTop, 0.30f);
            glow.Ball(capBase + new float3(0f, 0.37f * hr, 1.22f * hr), new float3(0.09f, 0.09f, 0.06f) * hr, look.Glow, 6, 3);

            // 6. Chunky Glowing Tactical Goggles (ZoneHead + GlowSubMesh lenses + side sensor pods).
            float3 gogAt = r.Head + new float3(0f, 0.14f * hr, 0.86f * hr);
            b.Hoop(r.Head + new float3(0f, 0.14f * hr, 0f), hr * 1.04f, 0.018f * h, DressCoolFold(charcoal, 0.14f), hr * 1.05f);
            b.BevelSlab(gogAt + new float3(-0.82f * hr, 0f, -0.02f * hr), gogAt + new float3(0.82f * hr, 0f, -0.02f * hr),
                0.42f * hr, 0.28f * hr, charHi, 0.30f);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 lensPos = gogAt + new float3(s * 0.36f * hr, 0f, 0.07f * hr);
                b.Tube(lensPos - new float3(0f, 0f, 0.06f * hr), lensPos + new float3(0f, 0f, 0.16f * hr),
                    0.30f * hr, 0.27f * hr, goldFold, goldTop, 8);
                glow.Ball(lensPos + new float3(0f, 0f, 0.16f * hr), new float3(0.22f, 0.17f, 0.09f) * hr, look.Glow, 8, 4);
                // Side goggle sensor housing pod.
                b.BevelSlab(r.Head + new float3(s * 0.98f * hr, 0.14f * hr, 0.18f * hr),
                    r.Head + new float3(s * 1.12f * hr, 0.14f * hr, 0.26f * hr),
                    0.22f * hr, 0.24f * hr, goldFold, 0.26f);
            }
            b.BevelSlab(gogAt + new float3(-0.15f * hr, 0.02f * hr, 0.14f * hr),
                gogAt + new float3(0.15f * hr, 0.02f * hr, 0.14f * hr),
                0.14f * hr, 0.12f * hr, goldTop, 0.28f);

            // 7. Bold 4-Department Clash Royale Silhouette Equipment.
            b.Zone = ZoneSpine;
            glow.Zone = ZoneSpine;
            if (dept == BlackHoleDept.Vanguard)
            {
                // Massive layered angular double-pauldrons with gold ridges.
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                    float3 inner = math.lerp(r.Neck, sh, 0.34f) + new float3(0f, 0.018f * h, 0f);
                    b.BevelSlab(inner, sh + new float3(s * 0.044f * h, -0.014f * h, 0f), 0.104f * h, 0.044f * h, charHi, 0.30f);
                    b.BevelSlab(inner + new float3(0f, 0.018f * h, 0f), sh + new float3(s * 0.032f * h, 0.014f * h, 0f),
                        0.072f * h, 0.022f * h, goldTop, 0.28f);
                }
            }
            else if (dept == BlackHoleDept.Scout)
            {
                // Sleek asymmetric right-shoulder recon fin + tall head telemetry antenna with glowing beacon.
                float3 shR = r.ShoulderR;
                b.BevelSlab(math.lerp(r.Neck, shR, 0.40f) + new float3(0f, 0.014f * h, 0f),
                    shR + new float3(0.024f * h, 0.012f * h, 0f), 0.064f * h, 0.024f * h, goldTop, 0.28f);
                b.Zone = ZoneHead;
                glow.Zone = ZoneHead;
                float3 antBase = r.Head + new float3(1.06f * hr, 0.22f * hr, 0.04f * hr);
                float3 antTip = r.Head + new float3(1.18f * hr, 1.48f * hr, -0.06f * hr);
                b.Tube(antBase, antTip, 0.075f * hr, 0.038f * hr, goldFold, goldTop, 6);
                glow.Ball(antTip, new float3(0.12f, 0.12f, 0.12f) * hr, look.Glow, 7, 4);
                // Compact dual-vent recon pack on upper back.
                b.Zone = ZoneSpine;
                b.BevelSlab(r.Chest + new float3(0f, 0.010f * h, -r.TrunkZ * 1.24f * fit),
                    r.Waist + new float3(0f, 0.060f * h, -r.TrunkZ * 1.20f * fit),
                    0.130f * h, 0.056f * h, charHi, 0.30f);
            }
            else if (dept == BlackHoleDept.Tech)
            {
                // Multi-cell glowing archival data-core backpack + right-wrist holo-console.
                float3 packTop = r.Chest + new float3(0f, 0.036f * h, -r.TrunkZ * 1.32f * fit);
                float3 packBot = r.Waist + new float3(0f, 0.030f * h, -r.TrunkZ * 1.26f * fit);
                b.BevelSlab(packBot, packTop, 0.170f * h, 0.088f * h, charHi, 0.30f);
                b.Tube(packTop + new float3(-0.052f * h, 0f, 0f), packTop + new float3(-0.052f * h, 0.095f * h, 0f),
                    0.012f * h, 0.009f * h, goldFold, goldTop, 6);
                glow.Ball(math.lerp(packBot, packTop, 0.55f) + new float3(0f, 0f, -0.052f * h),
                    new float3(0.044f, 0.056f, 0.018f) * h, look.Glow, 8, 4);
                // Right-forearm holographic archive console.
                b.Zone = ZoneHandR;
                glow.Zone = ZoneHandR;
                float3 wMid = math.lerp(r.ElbowR, r.HandR, 0.56f);
                b.BevelSlab(wMid + new float3(r.ForeR * 1.36f, -0.026f * h, 0.010f * h),
                    wMid + new float3(r.ForeR * 1.36f, 0.026f * h, 0.010f * h),
                    0.044f * h, 0.028f * h, goldTop, 0.28f);
                glow.Ball(wMid + new float3(r.ForeR * 1.62f, 0f, 0.014f * h), new float3(0.012f, 0.022f, 0.016f) * h, look.Glow, 6, 3);
            }
            else if (dept == BlackHoleDept.Enforcer)
            {
                // Reinforced shoulder caps + massive armored shock-gauntlets with glowing elemental knuckle bars.
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Zone = ZoneSpine;
                    float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                    b.BevelSlab(math.lerp(r.Neck, sh, 0.38f) + new float3(0f, 0.016f * h, 0f),
                        sh + new float3(s * 0.022f * h, 0.006f * h, 0f), 0.074f * h, 0.030f * h, goldTop, 0.28f);
                    b.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                    glow.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                    float3 elbow = s < 0 ? r.ElbowL : r.ElbowR;
                    float3 hand = s < 0 ? r.HandL : r.HandR;
                    float3 gStart = math.lerp(elbow, hand, 0.18f);
                    float3 gEnd = math.lerp(elbow, hand, 0.90f);
                    b.Tube(gStart, gEnd, r.ForeR * 1.62f, r.WristR * 1.78f, charHi, obsidian, 8);
                    b.Tube(gStart, math.lerp(gStart, gEnd, 0.22f), r.ForeR * 1.72f, r.ForeR * 1.70f, goldTop, goldFold, 8);
                    glow.Ball(hand + new float3(s * 0.022f * h, 0f, 0.024f * h), new float3(0.018f, 0.016f, 0.014f) * h, look.Glow, 7, 4);
                }
            }

            b.Zone = ZoneDefault;
            glow.Zone = ZoneDefault;
        }

        // Draws a chunky tilted oval ring on the chest XY plane (used for the Black Hole double-ring emblem).
        private static void DrawTiltedRing(Fig b, float3 centre, float rx, float ry, float thick, float tiltRad, Color tone)
        {
            const int segs = 12;
            float ca = math.cos(tiltRad), sa = math.sin(tiltRad);
            float3 prev = float3.zero;
            for (int i = 0; i <= segs; i++)
            {
                float ang = i * (math.PI * 2f / segs);
                float lx = math.cos(ang) * rx;
                float ly = math.sin(ang) * ry;
                float3 cur = centre + new float3(lx * ca - ly * sa, lx * sa + ly * ca, math.sin(ang) * thick * 0.35f);
                if (i > 0)
                {
                    b.Tube(prev, cur, thick, thick, tone, tone, 5);
                }
                prev = cur;
            }
        }
    }
}
