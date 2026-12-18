using System;

namespace Cosmimera.Lobby
{
    /// <summary>Boolean story flag ids from docs/story/STORY_FLAG_REGISTRY.md (SSOT); stored as LobbySave story events.</summary>
    /// <remarks>
    /// Pre: none. Post: every constant is a snake_case id of at most 64 chars and appears in <see cref="All"/>.
    /// Side effects: none. Enum/counter vars (var_*, bq_*, story_rival_finale) are not booleans and live elsewhere.
    /// </remarks>
    public static class StoryFlags
    {
// REQ: docs/story/STORY_FLAG_REGISTRY.md
        public const string NewGameStart = "new_game_start";
        public const string SysAsteroid1starUnlocked = "flag_sys_asteroid_1star_unlocked";
        public const string SysDwarf2starUnlocked = "flag_sys_dwarf_2star_unlocked";
        public const string SysPlanet3starUnlocked = "flag_sys_planet_3star_unlocked";
        public const string Sys2v2FollowersUnlocked = "flag_sys_2v2_followers_unlocked";
        public const string SysVesselConvertUnlocked = "flag_sys_vessel_convert_unlocked";
        public const string StoryPart1Cleared = "story_part1_cleared";
        public const string HomesteadSlot1Unlocked = "homestead_slot_1_unlocked";
        public const string HomesteadSlot2Unlocked = "homestead_slot_2_unlocked";
        public const string Ch10S01SecondPoleCaptured = "flag_ch10_s01_second_pole_captured";
        public const string HomesteadSlot3Unlocked = "homestead_slot_3_unlocked";
        public const string Story100PercentComplete = "flag_story_100_percent_complete";
        public const string Ch00S01Awakened = "flag_ch00_s01_awakened";
        public const string Ch00S02StarterPicked = "flag_ch00_s02_starter_picked";
        public const string Ch00S03SparDone = "flag_ch00_s03_spar_done";
        public const string Ch00S04CaptureDone = "flag_ch00_s04_capture_done";
        public const string Ch00S05Ridge2v2Done = "flag_ch00_s05_ridge_2v2_done";
        public const string Ch00S06LandedShiomi = "flag_ch00_s06_landed_shiomi";
        public const string Ch01S01ShiomiArrived = "flag_ch01_s01_shiomi_arrived";
        public const string Ch01S02RiftDived = "flag_ch01_s02_rift_dived";
        public const string Ch01S03FoodQuestDone = "flag_ch01_s03_food_quest_done";
        public const string Ch01S04FjordSparDone = "flag_ch01_s04_fjord_spar_done";
        public const string Ch01S05BaiyeDefeated = "flag_ch01_s05_baiye_defeated";
        public const string Ch01S06NoahTest1Done = "flag_ch01_s06_noah_test1_done";
        public const string Ch02S01AndesRivalMet = "flag_ch02_s01_andes_rival_met";
        public const string Ch02S02BarbaDefeated = "flag_ch02_s02_barba_defeated";
        public const string Ch02S03TrialMetal = "flag_ch02_s03_trial_metal";
        public const string Ch02S04TrialWood = "flag_ch02_s04_trial_wood";
        public const string Ch02S05TrialWater = "flag_ch02_s05_trial_water";
        public const string Ch02S06TrialFire = "flag_ch02_s06_trial_fire";
        public const string Ch02S07TrialEarth = "flag_ch02_s07_trial_earth";
        public const string Ch02S08EvelynDefeated = "flag_ch02_s08_evelyn_defeated";
        public const string KeyVeilCoords = "flag_key_veil_coords";
        public const string Ch03S01WindwatchArrived = "flag_ch03_s01_windwatch_arrived";
        public const string Ch03S02MigratoryLearned = "flag_ch03_s02_migratory_learned";
        public const string KeyMigratoryReturn = "flag_key_migratory_return";
        public const string Ch03S03CradleReunionDone = "flag_ch03_s03_cradle_reunion_done";
        public const string Ch04A1IronHearthRival = "flag_ch04_a1_iron_hearth_rival";
        public const string Ch04A2WeaponChainDone = "flag_ch04_a2_weapon_chain_done";
        public const string Ch04B2ArmorChainDone = "flag_ch04_b2_armor_chain_done";
        public const string Ch04B1BloomLoomSpar = "flag_ch04_b1_bloom_loom_spar";
        public const string Ch05S01PortRivalMet = "flag_ch05_s01_port_rival_met";
        public const string Ch05S02TrialWind = "flag_ch05_s02_trial_wind";
        public const string Ch05S03TrialIce = "flag_ch05_s03_trial_ice";
        public const string Ch05S04TrialThunder = "flag_ch05_s04_trial_thunder";
        public const string ItemDawitBeacon = "flag_item_dawit_beacon";
        public const string Ch05S05RaidEvidence = "flag_ch05_s05_raid_evidence";
        public const string Ch05S06SaraDefeated = "flag_ch05_s06_sara_defeated";
        public const string Ch06A1SolsticeVisited = "flag_ch06_a1_solstice_visited";
        public const string Ch06A2TrialLight = "flag_ch06_a2_trial_light";
        public const string MythicThunderCaptured = "flag_mythic_thunder_captured";
        public const string Ch06B1PolarNightVisited = "flag_ch06_b1_polar_night_visited";
        public const string Ch06B2TrialShadow = "flag_ch06_b2_trial_shadow";
        public const string MythicShadowCaptured = "flag_mythic_shadow_captured";
        public const string ItemShadowPassageCoords = "flag_item_shadow_passage_coords";
        public const string Ch06S05NoahTest2Done = "flag_ch06_s05_noah_test2_done";
        public const string Ch07S01DomeInfiltrated = "flag_ch07_s01_dome_infiltrated";
        public const string Ch07S02Phase1Cleared = "flag_ch07_s02_phase1_cleared";
        public const string Ch07S03Phase2Cleared = "flag_ch07_s03_phase2_cleared";
        public const string Ch07S04NoxRevealed = "flag_ch07_s04_nox_revealed";
        public const string Ch07S05VeilShattered = "flag_ch07_s05_veil_shattered";
        public const string Ch08S01WorldTourDone = "flag_ch08_s01_world_tour_done";
        public const string Ch08S02CradleSunriseDone = "flag_ch08_s02_cradle_sunrise_done";
        public const string Ch08S03Homestead1Done = "flag_ch08_s03_homestead1_done";
        public const string Ch09A1ScrollsSalvaged = "flag_ch09_a1_scrolls_salvaged";
        public const string Ch09A2PhantomsCleared = "flag_ch09_a2_phantoms_cleared";
        public const string Ch09A3BrokenTideTruth = "flag_ch09_a3_broken_tide_truth";
        public const string Ch09B1PylonsCleared = "flag_ch09_b1_pylons_cleared";
        public const string Ch09B2VirajDuelDone = "flag_ch09_b2_viraj_duel_done";
        public const string Ch09B3LeylineRestored = "flag_ch09_b3_leyline_restored";
        public const string Ch09C1WiretapPurged = "flag_ch09_c1_wiretap_purged";
        public const string Ch09C2WarningGridLive = "flag_ch09_c2_warning_grid_live";
        public const string Ch09C3DoubleTrialDone = "flag_ch09_c3_double_trial_done";
        public const string Ch09D1LighthouseRebuilt = "flag_ch09_d1_lighthouse_rebuilt";
        public const string Ch09D2MicroplanetSaved = "flag_ch09_d2_microplanet_saved";
        public const string Ch09D3EscortOathDone = "flag_ch09_d3_escort_oath_done";
        public const string Ch09E1HomeworldScar = "flag_ch09_e1_homeworld_scar";
        public const string Ch09E2ZeroLightSecret = "flag_ch09_e2_zero_light_secret";
        public const string Ch10S02WindFireCaptured = "flag_ch10_s02_wind_fire_captured";
        public const string Ch10S03MountainForestCaptured = "flag_ch10_s03_mountain_forest_captured";
        public const string Ch10SixMythicsCollected = "flag_ch10_six_mythics_collected";
        public const string Ch10S04Homestead2Done = "flag_ch10_s04_homestead2_done";
        public const string Ch10S05Homestead3Done = "flag_ch10_s05_homestead3_done";
        public const string Ch11S01AstrolabeOpened = "flag_ch11_s01_astrolabe_opened";
        public const string Ch11S02ArtOfWarDefeated = "flag_ch11_s02_art_of_war_defeated";
        public const string Ch11S03ArtOfWarCaptured = "flag_ch11_s03_art_of_war_captured";
        public const string Ch11S03EpilogueCompleted = "flag_ch11_s03_epilogue_completed";
        public const string Ch11S04NoxInvitationReady = "flag_ch11_s04_nox_invitation_ready";
        public const string Ch11S04NoxExhibitionCleared = "flag_ch11_s04_nox_exhibition_cleared";
        public const string SideAStage1Packed = "flag_side_a_stage1_packed";
        public const string SideAStage2WhaleboneTransit = "flag_side_a_stage2_whalebone_transit";
        public const string SideACompleted = "flag_side_a_completed";
        public const string SideBStage1SteleDamaged = "flag_side_b_stage1_stele_damaged";
        public const string SideBStage2TaxForged = "flag_side_b_stage2_tax_forged";
        public const string SideBCompleted = "flag_side_b_completed";
        public const string SideCStage1CipherPacked = "flag_side_c_stage1_cipher_packed";
        public const string SideCStage2WindowCrossed = "flag_side_c_stage2_window_crossed";
        public const string SideCCompleted = "flag_side_c_completed";
        public const string SideDNorthLampLit = "flag_side_d_north_lamp_lit";
        public const string SideDSouthTideEchoed = "flag_side_d_south_tide_echoed";
        public const string SideDCompleted = "flag_side_d_completed";
        public const string Egg01LicuiyunBaiyeSeen = "flag_egg_01_licuiyun_baiye_seen";
        public const string Egg02VirajBarbaSeen = "flag_egg_02_viraj_barba_seen";
        public const string Egg03Ch05Triggered = "flag_egg_03_ch05_triggered";
        public const string Egg03DawitSaraSeen = "flag_egg_03_dawit_sara_seen";
        public const string Egg04NadiaDomeSeen = "flag_egg_04_nadia_dome_seen";
        public const string Egg05RivalSeen = "flag_egg_05_rival_seen";
        public const string Egg05EvelynSeen = "flag_egg_05_evelyn_seen";
        public const string Egg05BarbaSeen = "flag_egg_05_barba_seen";
        public const string Egg05BaiyeSeen = "flag_egg_05_baiye_seen";
        public const string Egg05SaraSeen = "flag_egg_05_sara_seen";
        public const string FollowerRivalUnlocked = "flag_follower_rival_unlocked";
        public const string FollowerKassimUnlocked = "flag_follower_kassim_unlocked";
        public const string FollowerLicuiyunUnlocked = "flag_follower_licuiyun_unlocked";
        public const string FollowerTaraniUnlocked = "flag_follower_tarani_unlocked";
        public const string FollowerKalduUnlocked = "flag_follower_kaldu_unlocked";
        public const string FollowerVirajUnlocked = "flag_follower_viraj_unlocked";
        public const string FollowerSierraUnlocked = "flag_follower_sierra_unlocked";
        public const string FollowerAstridUnlocked = "flag_follower_astrid_unlocked";
        public const string FollowerDawitUnlocked = "flag_follower_dawit_unlocked";
        public const string FollowerArjunUnlocked = "flag_follower_arjun_unlocked";
        public const string FollowerNadiaUnlocked = "flag_follower_nadia_unlocked";
        public const string FollowerEvelynUnlocked = "flag_follower_evelyn_unlocked";
        public const string FollowerBarbaUnlocked = "flag_follower_barba_unlocked";
        public const string FollowerBaiyeUnlocked = "flag_follower_baiye_unlocked";
        public const string FollowerSaraUnlocked = "flag_follower_sara_unlocked";
        public const string FollowerNoxUnlocked = "flag_follower_nox_unlocked";

        /// <summary>Every registered boolean flag id.</summary>
        /// <remarks>Pre: none. Post: no duplicates. Side effects: none.</remarks>
        public static readonly string[] All =
        {
            NewGameStart,
            SysAsteroid1starUnlocked,
            SysDwarf2starUnlocked,
            SysPlanet3starUnlocked,
            Sys2v2FollowersUnlocked,
            SysVesselConvertUnlocked,
            StoryPart1Cleared,
            HomesteadSlot1Unlocked,
            HomesteadSlot2Unlocked,
            Ch10S01SecondPoleCaptured,
            HomesteadSlot3Unlocked,
            Story100PercentComplete,
            Ch00S01Awakened,
            Ch00S02StarterPicked,
            Ch00S03SparDone,
            Ch00S04CaptureDone,
            Ch00S05Ridge2v2Done,
            Ch00S06LandedShiomi,
            Ch01S01ShiomiArrived,
            Ch01S02RiftDived,
            Ch01S03FoodQuestDone,
            Ch01S04FjordSparDone,
            Ch01S05BaiyeDefeated,
            Ch01S06NoahTest1Done,
            Ch02S01AndesRivalMet,
            Ch02S02BarbaDefeated,
            Ch02S03TrialMetal,
            Ch02S04TrialWood,
            Ch02S05TrialWater,
            Ch02S06TrialFire,
            Ch02S07TrialEarth,
            Ch02S08EvelynDefeated,
            KeyVeilCoords,
            Ch03S01WindwatchArrived,
            Ch03S02MigratoryLearned,
            KeyMigratoryReturn,
            Ch03S03CradleReunionDone,
            Ch04A1IronHearthRival,
            Ch04A2WeaponChainDone,
            Ch04B2ArmorChainDone,
            Ch04B1BloomLoomSpar,
            Ch05S01PortRivalMet,
            Ch05S02TrialWind,
            Ch05S03TrialIce,
            Ch05S04TrialThunder,
            ItemDawitBeacon,
            Ch05S05RaidEvidence,
            Ch05S06SaraDefeated,
            Ch06A1SolsticeVisited,
            Ch06A2TrialLight,
            MythicThunderCaptured,
            Ch06B1PolarNightVisited,
            Ch06B2TrialShadow,
            MythicShadowCaptured,
            ItemShadowPassageCoords,
            Ch06S05NoahTest2Done,
            Ch07S01DomeInfiltrated,
            Ch07S02Phase1Cleared,
            Ch07S03Phase2Cleared,
            Ch07S04NoxRevealed,
            Ch07S05VeilShattered,
            Ch08S01WorldTourDone,
            Ch08S02CradleSunriseDone,
            Ch08S03Homestead1Done,
            Ch09A1ScrollsSalvaged,
            Ch09A2PhantomsCleared,
            Ch09A3BrokenTideTruth,
            Ch09B1PylonsCleared,
            Ch09B2VirajDuelDone,
            Ch09B3LeylineRestored,
            Ch09C1WiretapPurged,
            Ch09C2WarningGridLive,
            Ch09C3DoubleTrialDone,
            Ch09D1LighthouseRebuilt,
            Ch09D2MicroplanetSaved,
            Ch09D3EscortOathDone,
            Ch09E1HomeworldScar,
            Ch09E2ZeroLightSecret,
            Ch10S02WindFireCaptured,
            Ch10S03MountainForestCaptured,
            Ch10SixMythicsCollected,
            Ch10S04Homestead2Done,
            Ch10S05Homestead3Done,
            Ch11S01AstrolabeOpened,
            Ch11S02ArtOfWarDefeated,
            Ch11S03ArtOfWarCaptured,
            Ch11S03EpilogueCompleted,
            Ch11S04NoxInvitationReady,
            Ch11S04NoxExhibitionCleared,
            SideAStage1Packed,
            SideAStage2WhaleboneTransit,
            SideACompleted,
            SideBStage1SteleDamaged,
            SideBStage2TaxForged,
            SideBCompleted,
            SideCStage1CipherPacked,
            SideCStage2WindowCrossed,
            SideCCompleted,
            SideDNorthLampLit,
            SideDSouthTideEchoed,
            SideDCompleted,
            Egg01LicuiyunBaiyeSeen,
            Egg02VirajBarbaSeen,
            Egg03Ch05Triggered,
            Egg03DawitSaraSeen,
            Egg04NadiaDomeSeen,
            Egg05RivalSeen,
            Egg05EvelynSeen,
            Egg05BarbaSeen,
            Egg05BaiyeSeen,
            Egg05SaraSeen,
            FollowerRivalUnlocked,
            FollowerKassimUnlocked,
            FollowerLicuiyunUnlocked,
            FollowerTaraniUnlocked,
            FollowerKalduUnlocked,
            FollowerVirajUnlocked,
            FollowerSierraUnlocked,
            FollowerAstridUnlocked,
            FollowerDawitUnlocked,
            FollowerArjunUnlocked,
            FollowerNadiaUnlocked,
            FollowerEvelynUnlocked,
            FollowerBarbaUnlocked,
            FollowerBaiyeUnlocked,
            FollowerSaraUnlocked,
            FollowerNoxUnlocked,
        };
    }
}
