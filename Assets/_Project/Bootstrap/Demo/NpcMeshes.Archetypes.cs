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
        ChairGuard = 5,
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
            0xBEACFF, // ChairGuard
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
            new NpcArchetypeEntry("blk_sp_vanguard_horn", NpcArchetypeKind.VillainGrunt, 3, -1, BlackHoleDept.Vanguard, NpcSex.Male), // 鳴堡號手
            new NpcArchetypeEntry("blk_sp_vanguard_ram", NpcArchetypeKind.VillainGrunt, 0, -1, BlackHoleDept.Vanguard, NpcSex.Female), // 破陣翼騎
            new NpcArchetypeEntry("blk_sp_scout_echo", NpcArchetypeKind.VillainGrunt, 6, -1, BlackHoleDept.Scout, NpcSex.Male), // 回聲測向員
            new NpcArchetypeEntry("blk_sp_scout_fin", NpcArchetypeKind.VillainGrunt, 1, -1, BlackHoleDept.Scout, NpcSex.Female), // 剪頻哨兵
            new NpcArchetypeEntry("blk_sp_tech_chart", NpcArchetypeKind.VillainGrunt, 7, -1, BlackHoleDept.Tech, NpcSex.Male), // 星圖刪修師
            new NpcArchetypeEntry("blk_sp_tech_scroll", NpcArchetypeKind.VillainGrunt, 2, -1, BlackHoleDept.Tech, NpcSex.Female), // 汞卷封存員
            new NpcArchetypeEntry("blk_sp_enforcer_seal", NpcArchetypeKind.VillainGrunt, 4, -1, BlackHoleDept.Enforcer, NpcSex.Male), // 三衡壓印官
            new NpcArchetypeEntry("blk_sp_enforcer_tide", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.Enforcer, NpcSex.Female), // 潮汐配重官
            new NpcArchetypeEntry("blk_sp_chairguard_rook", NpcArchetypeKind.VillainGrunt, 9, -1, BlackHoleDept.ChairGuard, NpcSex.Male), // 王車禁衛
            new NpcArchetypeEntry("blk_sp_chairguard_eclipse", NpcArchetypeKind.VillainGrunt, 5, -1, BlackHoleDept.ChairGuard, NpcSex.Female), // 蝕翼禁衛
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
            Contract.Requires(catalogIndex >= 0 && catalogIndex < VillainGruntCatalog.Length, "catalogIndex in [0, 49]");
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
                if (a.ArchetypeId?.StartsWith("blk_sp_", StringComparison.Ordinal) == true)
                {
                    Color dye = SpecialistDye(a);
                    l.Cloth = Color.Lerp(l.Cloth, dye, .40f);
                    l.Cloth2 = dye;
                    l.Glow = Color.Lerp(dye, elemGlow, .55f);
                }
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
            BlackHoleDept spDept = spec.Archetype.Department;
            if (spec.Archetype.ArchetypeId?.StartsWith("blk_sp_", StringComparison.Ordinal) == true &&
                spDept != BlackHoleDept.None && (int)spDept <= 5)
            {
                DrawSpecialistKit(b, glow, spec, r, look, fit);
                return;
            }
            DrawLegacyVillainGruntKit(b, glow, spec, r, look, fit);
        }

        private static void DrawLegacyVillainGruntKit(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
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

        /// <summary>Uniform choice among the ten specialists. A supplied bureau restricts the draw to its pair.</summary>
        public static NpcSpec SpecForBlackHoleSpecialist(ArchRegion region, ArchEra era, ulong seed,
            BlackHoleDept department = BlackHoleDept.None)
        {
            Contract.Requires((int)department <= 5, "Unknown bureau");
            var draw = new Pcg32(seed, 0x42485350ul);
            int slot = department == BlackHoleDept.None ? (int)draw.NextUInt(10u)
                : 2 * ((int)department - 1) + (int)draw.NextUInt(2u);
            return SpecForVillainGrunt(40 + slot, region, era, seed);
        }

        private static Color SpecialistDye(NpcArchetype a)
        {
            bool m = a.AssignedSex == NpcSex.Male;
            switch (a.Department)
            {
                case BlackHoleDept.Vanguard: return Hex(m ? 0xBD3023 : 0xFC5330);
                case BlackHoleDept.Scout: return Hex(m ? 0x116A78 : 0x0BB89A);
                case BlackHoleDept.Tech: return Hex(m ? 0x6342BE : 0x3165DD);
                case BlackHoleDept.Enforcer: return Hex(m ? 0xCF681D : 0xC72D68);
                default: return Hex(m ? 0x461A68 : 0x9361DF);
            }
        }

        // Offsets in thousandths of stature; milliradii for head-mounted parts.
        private static void DrawSpecialistKit(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
        {
            NpcArchetype a = spec.Archetype;
            if (a.Department == BlackHoleDept.None || (int)a.Department > 5)
            {
                DrawLegacyVillainGruntKit(b, glow, spec, r, look, fit);
                return;
            }
            int k = ((int)a.Department - 1) * 2 + (a.AssignedSex == NpcSex.Female ? 1 : 0);
            float q = r.H * .001f, u = r.HeadR * .001f;
            float3 head = r.Head, waist = r.Waist;
            Color dye = SpecialistDye(a), dark = Hex(0x171526), steel = Hex(0x413953);
            Color gold = Hex(0xFFBF43), brass = Hex(0xAF5622), pearl = Hex(0xFFF1CC);
            Color light = look.Glow, shade = DressCoolFold(dye, .38f);
            float3 V(float x, float y, float z) => new float3(x,y,z)*q;
            float3 H(float x, float y, float z) => head + new float3(x,y,z)*u;
            void Rod(float3 p, float3 t, float x, float y, Color c, Color d, int sides = 8)
                => b.Tube(p,t,x*q,y*q,c,d,sides);
            void Plate(float3 p, float3 t, float w, float depth, Color c)
                => b.BevelSlab(p,t,w*q,depth*q,c,.26f);
            void Orb(float3 p, float x, float y, float z, Color c)
                => b.Ball(p,V(x,y,z),c,10,6);
            void Jewel(float3 p, float x) => glow.Ball(p,V(x,x,x*.72f),light,8,4);
            void Wheel(float3 p, float radius, float thick, Color c)
                => DrawTiltedRing(b,p,radius*q,radius*q,thick*q,0f,c);
            Ring Crown(float y, float x, float z, Color c, float shift = 0)
                => new Ring(H(shift,y,0),x*u,z*u,c);
            void Hat(params Ring[] levels) => b.Loft(levels,12,true,true);

            b.Zone = glow.Zone = ZoneSpine;
            float xw = r.TrunkX*fit, zw = r.TrunkZ*fit;
            float drop, spread;
            switch (k)
            {
                case 0: drop=128; spread=1.56f; break;
                case 1: drop=77; spread=1.33f; break;
                case 2: drop=208; spread=1.51f; break;
                case 3: drop=62; spread=1.39f; break;
                case 4: drop=295; spread=1.60f; break;
                case 5: drop=213; spread=1.89f; break;
                case 6: drop=96; spread=1.49f; break;
                case 7: drop=141; spread=1.95f; break;
                case 8: drop=242; spread=1.52f; break;
                default: drop=112; spread=1.76f; break;
            }
            // Each hem, lapel and chest piece follows the wearer's trunk.
            b.Loft(new[] {
                new Ring(waist+V(0,-drop,0),spread*xw,1.48f*zw,dark),
                new Ring(waist+V(0,12-drop,0),spread*xw,1.49f*zw,gold),
                new Ring(waist+V(0,21-drop,0),(spread-.035f)*xw,1.47f*zw,shade),
                new Ring(waist,xw*1.14f,zw*1.23f,k==8 ? dark : dye)
            },12,true,true);
            float3 crest = r.Chest+new float3(0,-28*q,zw*1.41f);
            b.Hoop(waist,xw*1.18f,32*q,dark,zw*1.3f);
            Orb(waist+new float3(0,0,zw*1.34f),35,23,13,gold);
            for (int s=-1;s<=1;s+=2)
            {
                float3 sh = s<0 ? r.ShoulderL : r.ShoulderR;
                float3 flank = sh + V(0,4,0);
                float3 lapel = math.lerp(sh,r.Neck,.38f)+new float3(0,0,zw*1.04f);
                if (k==7 || k==9)
                {
                    Plate(lapel,crest,64,25,k==9 ? pearl : dye);
                    Rod(lapel+V(0,0,15),crest+V(0,0,14),8,6,gold,brass);
                }
                if (k==0)
                {
                    Orb(flank,111,87,106,dye);
                    b.Hoop(flank,113*q,22*q,gold,107*q);
                    Rod(flank,flank+V(s*115,82,0),51,4,brass,pearl,6);
                }
                if (k==1 || k==9)
                {
                    for (int i=0;i<(k==1?3:5);i++)
                    {
                        float3 tip=sh+V(s*(k==1?146-i*23:157-i*17), (k==1?90:192)-i*67,-65);
                        Rod(sh+V(0,0,-48),tip,45,2,i%2==0?dye:dark,k==1?gold:pearl,5);
                    }
                    Orb(sh,58,44,61,gold);
                }
                if (k==2 || k==3)
                {
                    Rod(r.Neck,sh+V(s*29,-29,0),77,35,shade,dye);
                    if (s<0)
                    {
                        float3 tail=sh+V(-221,k==2?-316:113,-48);
                        Rod(sh,tail,49,12,dye,light,5);
                        Rod(sh,tail+V(25,-70,-23),36,2,shade,dye,5);
                    }
                }
                if (k==4 || k==5)
                {
                    float3 elbow=s<0?r.ElbowL:r.ElbowR;
                    b.Zone=s<0?ZoneArmL:ZoneArmR;
                    Rod(sh,elbow,52,k==4?98:73,dye,k==4?shade:pearl);
                    Rod(math.lerp(sh,elbow,.84f),elbow,k==4?94:70,k==4?101:76,brass,gold);
                    b.Zone=ZoneSpine;
                    if (k==4)
                    {
                        for(int i=0;i<3;i++)
                        {
                            float3 page=sh+V(s*(58+i*44),185-i*51,-110);
                            Plate(sh+V(0,-80,-100),page,49,32,i==1?dye:pearl);
                            Plate(page-V(s*9,22,0),page,52,38,gold);
                        }
                    }
                    else
                    {
                        float3 trail=waist+V(s*254,-331,-120);
                        Rod(waist+V(s*82,0,-60),trail,56,4,dye,pearl,5);
                    }
                }
                if (k==6 || k==8)
                {
                    float3 end=flank+V(s*72,0,0);
                    Plate(flank-V(s*66,0,0),end, k==6?156:121,179,k==6?steel:gold);
                    Plate(end-V(s*23,0,0),end+V(s*5,0,0),k==6?161:126,183,k==6?dye:brass);
                    if(k==8)
                        for(int j=-1;j<=1;j++)
                        {
                            float3 tooth=flank+V(j*45,40,0);
                            Plate(tooth,tooth+V(0,j==0?37:72,0),36,93,gold);
                        }
                    else
                        for(int j=-1;j<=1;j++) Orb(flank+V(j*39,0,90),11,11,8,gold);
                }
                if(k==7)
                {
                    Orb(sh,69,62,76,shade);
                    Wheel(sh+V(0,0,61),41,9,gold);
                    Jewel(sh+V(0,0,68),22);
                }
                if(k==4 || k==8 || k==0)
                {
                    float3 tab=waist+new float3(s*xw*.44f,-4*q,zw*1.36f);
                    float3 hem=tab+V(s*25,-drop-34,22);
                    Plate(tab,hem,76,14,k==4?pearl:k==8?dye:dark);
                    Plate(hem,hem+V(0,17,0),78,17,gold);
                }
                b.Leg=s;
                float3 ankle=s<0?r.AnkleL:r.AnkleR, knee=s<0?r.KneeL:r.KneeR;
                float3 cuff=math.lerp(ankle,knee,k==3||k==1||k==9?.94f:.63f);
                Rod(ankle,cuff,57,k==6?83:64,dark,k==8?brass:shade);
                Rod(math.lerp(ankle,cuff,.86f),cuff,k==6?82:65,k==6?86:69,brass,gold);
                b.Leg=0;
            }
            // Separate garment silhouettes above the belt, even without headgear.
            if(k==0 || k==6)
            {
                for(int i=0;i<3;i++)
                {
                    float3 at=crest+V(0,27-i*42,-19);
                    float3 edge=V(133-i*11,0,0);
                    Plate(at-edge,at+edge,56,41,i==1?shade:k==0?dye:steel);
                    Plate(at-edge-V(0,18,-19),at+edge-V(0,18,-19),11,9,gold);
                }
                crest+=V(0,0,22);
            }
            if(k==1 || k==3)
            {
                float3 from=r.ShoulderL+V(16,15,111), to=waist+V(113,9,127);
                Plate(from,to,67,25,shade);
                for(int i=1;i<6;i++)
                {
                    float3 stud=math.lerp(from,to,i*.16f)+V(0,0,18);
                    Rod(stud-V(12,16,0),stud+V(12,16,0),8,8,brass,gold);
                }
                crest=from+V(20,-27,26);
            }
            if(k==2 || k==3)
            {
                Orb(r.Neck+V(0,-19,0),k==2?181:141,k==2?74:48,137,shade);
                b.Hoop(r.Neck+V(0,-33,0),k==2?177*q:139*q,22*q,dye,137*q);
                if(k==2)
                {
                    Orb(r.ShoulderL,85,68,89,dye);
                    Orb(r.ShoulderR,85,68,89,dye);
                    crest+=V(0,-16,0);
                }
            }
            if(k==4 || k==5)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    float3 collar=r.Neck+V(j*71,-10,102);
                    Plate(collar,waist+V(-j*75,5,129+j*10),64,18,j<0?pearl:dye);
                }
                crest=waist+V(0,13,154);
            }
            if(k==7 || k==9)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    float3 seam=waist+V(j*83,0,111);
                    Plate(seam,crest+V(j*95,39,-18),55,25,k==7?shade:pearl);
                    Rod(seam+V(0,0,14),crest+V(j*57,0,0),9,8,brass,gold);
                    if(k==9)
                    {
                        float3 tail=waist+V(j*240,-383,-117);
                        Rod(waist+V(j*63,10,-25),tail,83,5,dye,pearl,5);
                        Rod(waist+V(j*101,0,-34),tail+V(j*39,74,0),48,3,shade,gold,5);
                    }
                }
                if(k==7) b.Hoop(waist+V(0,36,0),xw*1.26f,52*q,shade,zw*1.37f);
            }
            if(k==8)
            {
                Plate(crest-V(0,95,0),crest+V(0,81,0),197,47,brass);
                Plate(crest-V(0,86,-24),crest+V(0,65,24),171,17,dark);
                crest+=V(0,0,32);
            }
            Orb(crest,49,49,20,dark);
            DrawTiltedRing(b,crest+V(0,0,19),60*q,24*q,8*q,.43f,gold);
            Jewel(crest+V(0,0,27),17);

            b.Zone=glow.Zone=ZoneHead;
            switch(k)
            {
                case 0: // Boar helm with tusks and central ridge
                    Hat(Crown(246,1080,1090,dark),Crown(390,1160,1150,gold),Crown(825,932,954,dye),Crown(1090,360,407,shade));
                    Rod(H(0,885,40),H(0,1460,-370),67,6,dye,gold,5);
                    for(int s=-1;s<=1;s+=2)
                    {
                        float3 p=H(s*1230,299,420);
                        Rod(H(s*881,395,400),p,51,37,brass,gold);
                        Rod(p,H(s*1470,1010,244),37,3,gold,pearl);
                    }
                    break;
                case 1: // Swept plume and open diadem
                    Hat(Crown(300,1060,1080,gold),Crown(508,1070,1070,dye),Crown(638,992,1000,gold));
                    Orb(H(0,918,-185),57,58,58,gold);
                    Rod(H(0,990,-205),H(-790,1360,-390),63,85,dye,dye);
                    Rod(H(-790,1360,-390),H(-1810,829,-405),85,3,dye,gold,6);
                    for(int s=-1;s<=1;s+=2)
                        Rod(H(0,350,1060),H(s*1200,864,466),30,2,gold,pearl,5);
                    break;
                case 2: // Deep hood, large receiver and monocle
                    Hat(Crown(238,1160,1160,shade),Crown(527,1220,1220,dye),Crown(999,804,943,shade,-200),Crown(1375,81,80,dark,-685));
                    Orb(H(-1090,26,0),62,75,67,dark);
                    Wheel(H(-1140,80,340),59,10,gold);
                    Wheel(H(-370,66,991),46,10,gold);
                    Jewel(H(-370,66,980),34);
                    Rod(H(-1180,230,0),H(-1530,1309,0),12,5,gold,pearl);
                    Jewel(H(-1530,1309,0),18);
                    break;
                case 3: // Forked listening ears
                    for(int s=-1;s<=1;s+=2)
                    {
                        Orb(H(s*1000,120,0),41,58,54,dark);
                        Rod(H(s*970,212,0),H(s*1350,1785,-300),49,4,shade,gold,5);
                        Rod(H(s*994,291,202),H(s*1320,1480,-39),23,2,dye,pearl,5);
                    }
                    Plate(H(-850,300,670),H(850,300,670),35,43,dye);
                    break;
                case 4: // Scholar's tower hat
                    Hat(Crown(380,1340,1330,gold),Crown(495,1370,1330,dark),Crown(542,940,960,dye),Crown(1350,714,740,shade),Crown(1430,806,820,gold));
                    Plate(H(0,531,965),H(0,1440,804),55,16,pearl);
                    Jewel(H(0,974,920),19);
                    break;
                case 5: // Wide silver ink parasol
                    Hat(Crown(408,1690,1670,shade),Crown(480,1720,1690,gold),Crown(859,1040,1080,dye),Crown(1165,302,310,pearl));
                    Orb(H(0,1200,0),30,30,30,gold);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Rod(H(s*1430,466,601),H(s*1430,-340,601),6,6,gold,brass);
                        Jewel(H(s*1430,-348,601),18);
                    }
                    break;
                case 6: // Square press helmet
                    Plate(H(0,260,0),H(0,1180,0),342,320,steel);
                    Plate(H(0,1030,0),H(0,1190,0),366,348,brass);
                    Plate(H(0,313,0),H(0,486,0),365,344,dye);
                    for(int i=-1;i<=1;i++) Plate(H(i*380,520,1040),H(i*380,880,1040),30,12,gold);
                    break;
                case 7: // Two orbiting weights
                    for(int s=-1;s<=1;s+=2)
                    {
                        Orb(H(s*872,723,-24),75,76,73,shade);
                        Wheel(H(s*872,723,248),69,10,gold);
                        Jewel(H(s*872,723,436),27);
                        Rod(H(0,255,1040),H(s*700,608,746),17,14,brass,gold);
                    }
                    break;
                case 8: // Crenellated rook helmet with face guard
                    Hat(Crown(128,1120,1120,dark),Crown(291,1120,1120,gold),Crown(965,1030,1030,dark),Crown(1120,1110,1110,gold));
                    for(int j=0;j<8;j++)
                    {
                        float t=j*math.PI*.25f;
                        float3 p=H(944*math.cos(t),1080,944*math.sin(t));
                        Plate(p,p+V(0,61,0),69,54,gold);
                    }
                    for(int j=-2;j<=2;j++)
                        Plate(H(j*233,-556,967),H(j*243,-92,1020),23,18,gold);
                    break;
                case 9: // Broken eclipse halo
                    Wheel(H(0,368,-766),201,13,gold);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Rod(H(0,194,1130),H(s*957,661,660),24,14,gold,pearl,5);
                        Rod(H(s*810,595,693),H(s*684,1430,240),33,2,pearl,gold,5);
                    }
                    Jewel(H(0,283,1090),26);
                    break;
            }

            // Grip pivots stay on the original hand zones for stride deformation.
            for(int s=-1;s<=1;s+=2)
            {
                b.Zone=glow.Zone=s<0?ZoneHandL:ZoneHandR;
                float3 hand=s<0?r.HandL:r.HandR;
                float3 elbow=s<0?r.ElbowL:r.ElbowR;
                Rod(math.lerp(hand,elbow,.24f),math.lerp(hand,elbow,.76f),53,62,dark,shade);
                Rod(math.lerp(hand,elbow,.68f),math.lerp(hand,elbow,.82f),63,64,brass,gold);
                float3 grip=hand+V(s*22,0,54);
                if (k==0 && s==1) // Bell cannon
                {
                    float3 muzzle=hand+V(120,163,218);
                    Rod(elbow,hand,77,93,dark,steel);
                    Rod(hand,muzzle,62,121,brass,gold,10);
                    float3 rim=muzzle+V(13,17,23);
                    Rod(muzzle,rim,129,130,brass,gold,10);
                    Rod(rim,rim+V(2,3,4),110,103,dark,dark,10);
                    Jewel(rim+V(4,5,5),53);
                }
                if (k==1) // Paired flame sabres
                {
                    float3 guard=grip+V(s*57,64,12);
                    Rod(grip-V(s*36,49,0),guard,15,15,dark,gold);
                    Rod(guard+V(-s*54,37,0),guard+V(s*54,-37,0),13,16,gold,gold);
                    float3 bend=guard+V(s*95,143,0);
                    Rod(guard,bend,26,48,brass,dye,4);
                    Rod(bend,bend+V(s*17,149,0),48,2,dye,pearl,4);
                    Jewel(guard+V(0,0,18),16);
                }
                if (k==2 && s==1) // Resonance fork
                {
                    float3 hub=grip+V(74,240,0);
                    Rod(grip-V(59,203,0),hub,16,20,brass,gold);
                    Wheel(hub,62,14,gold);
                    for(int j=-1;j<=1;j+=2)
                    {
                        float3 tine=hub+V(j*61,0,0);
                        Rod(tine,tine+V(31,200,0),19,13,dye,gold);
                    }
                    Jewel(hub,37);
                }
                if (k==3) // Twin signal chakrams
                {
                    float3 hub=grip+V(s*63,s*27,34);
                    Rod(hand,hub,17,15,dark,gold);
                    Wheel(hub,102,15,pearl);
                    Wheel(hub,76,7,dye);
                    for(int i=0;i<4;i++)
                    {
                        float t=math.PI*i*.5f;
                        Rod(hub+V(96*math.cos(t),96*math.sin(t),0),
                            hub+V(145*math.cos(t+.43f),145*math.sin(t+.43f),0),26,2,dye,gold,5);
                    }
                }
                if (k==4 && s==1) // Calligraphy spear
                {
                    float3 tip=grip+V(75,381,0);
                    Rod(grip-V(61,293,0),tip,15,23,dark,dye);
                    Rod(tip-V(11,52,0),tip,32,35,brass,gold);
                    Rod(tip,tip+V(13,76,0),34,56,pearl,pearl);
                    Rod(tip+V(13,76,0),tip+V(62,216,0),56,1,pearl,dark);
                }
                if(k==4 && s==-1)
                {
                    Plate(grip-V(12,95,0),grip+V(12,95,0),142,53,brass);
                    Plate(grip-V(12,87,-16),grip+V(12,87,16),125,49,shade);
                    Jewel(grip+V(0,0,47),24);
                }
                if (k==5 && s==-1) // Bladed paper fan
                {
                    for(int i=0;i<7;i++)
                    {
                        float angle=-.99f+i*.235f;
                        float3 edge=grip+V(249*math.sin(angle),249*math.cos(angle),i*4+37);
                        Rod(grip,edge,6,34,i%2==0?dark:shade,i%2==0?pearl:dye,5);
                        Rod(math.lerp(grip,edge,.9f),edge,32,35,brass,gold,5);
                    }
                    Jewel(grip+V(0,0,19),19);
                }
                if (k==6 && s==1) // Gravity stamp sledge
                {
                    float3 headAt=grip+V(76,310,18);
                    Rod(grip-V(52,195,0),headAt,20,23,brass,gold);
                    Plate(headAt-V(115,-24,0),headAt+V(115,-24,0),160,157,steel);
                    for(int j=-1;j<=1;j+=2)
                        Plate(headAt+V(j*72,-j*15,0),headAt+V(j*119,-j*25,0),189,186,dye);
                    for(int i=-1;i<=1;i++)
                        Plate(headAt+V(-44,10+i*33,84),headAt+V(44,-10+i*33,84),16,12,gold);
                }
                if (k==7) // Weighted flails
                {
                    float3 bob=grip+V(s*73,-193,25);
                    Rod(hand,grip+V(s*38,0,0),19,21,dark,gold);
                    for(int j=0;j<4;j++)
                    {
                        float3 p=math.lerp(grip+V(s*38,0,0),bob,j*.22f);
                        Orb(p,16,26,16,j%2==0?brass:gold);
                    }
                    Orb(bob,87,87,87,steel);
                    Wheel(bob+V(0,0,59),58,12,gold);
                    Jewel(bob+V(0,0,80),34);
                }
                if (k==8 && s==-1) // Tower shield
                {
                    float3 face=grip+V(0,0,70);
                    Rod(hand,face,29,30,steel,steel);
                    Plate(face-V(0,226,0),face+V(0,263,0),274,69,gold);
                    face+=V(0,0,37);
                    Plate(face-V(0,204,0),face+V(0,244,0),240,18,dark);
                    Plate(face-V(0,138,-16),face+V(0,173,16),35,15,gold);
                    Wheel(face+V(0,42,33),77,16,gold);
                    Orb(face+V(0,42,52),48,48,25,shade);
                    Jewel(face+V(0,42,74),22);
                }
                if (k==8 && s==1)
                {
                    float3 guard=grip+V(24,92,0);
                    Rod(grip-V(25,95,0),guard,22,22,dye,gold);
                    Plate(guard-V(104,-22,0),guard+V(104,-22,0),38,43,gold);
                    Rod(guard,guard+V(97,482,0),63,2,pearl,gold,4);
                    Jewel(guard+V(0,0,24),19);
                }
                if (k==9 && s==1) // Crescent glaive
                {
                    float3 hub=grip+V(158,484,49);
                    Rod(grip-V(95,294,0),hub,13,17,steel,gold);
                    Jewel(hub,29);
                    for(int j=-1;j<=1;j+=2)
                    {
                        float3 bend=hub+V(52,j*74,0);
                        Rod(hub,bend,33,47,dye,pearl,5);
                        Rod(bend,hub+V(-87,j*193,0),47,1,pearl,gold,5);
                    }
                }
            }
            b.Zone=glow.Zone=ZoneDefault;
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
