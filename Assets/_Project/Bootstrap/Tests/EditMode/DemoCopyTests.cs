using Cosmimera.Bootstrap.Demo;
using NUnit.Framework;
using Cosmimera.WorldGen;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class DemoCopyTests
    {
        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_weather_copy_resolves_every_profile_and_control_message(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            foreach (WeatherProfile weather in WeatherProfiles.All)
            {
                string key = "ui.weather." + weather.Kind.ToString().ToLowerInvariant();
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key));
                Assert.That(copy.Ui(key), Is.Not.Empty);
            }
            foreach (string name in new[] { "status", "natural", "controlled", "movement", "title", "visibility", "creatures",
                         "territory", "stealth", "element", "no_element_effects", "control", "cooldown", "applied", "missing_skill", "on_cooldown" })
            {
                string key = "ui.weather." + name;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key));
                Assert.That(copy.Ui(key), Is.Not.Empty);
            }
            foreach (string name in new[] { "banner", "planet_tag", "hint_lobby" })
            {
                string key = "ui.beginner_quest." + name;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key));
                Assert.That(copy.Ui(key), Is.Not.Empty);
            }
        }

        [Test]
        public void Japanese_names_use_translation_or_english_fallback()
        {
            var copy = new DemoCopy("ja", "{}",
                "{\"entries\":[{\"id\":\"creature\",\"zh\":\"\u7378\",\"en\":\"Beast\",\"ja\":\"\u7363\"},{\"id\":\"move\",\"en\":\"Move\"},{\"id\":\"trait\",\"en\":\"Trait\",\"ja\":\"\"}]}",
                "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            Assert.That(copy.Name("creature"), Is.EqualTo("\u7363"));
            Assert.That(copy.Name("move"), Is.EqualTo("Move"));
            Assert.That(copy.Name("trait"), Is.EqualTo("Trait"));
            Assert.That(copy.Name("unknown"), Is.EqualTo("unknown"));
        }

        [Test]
        public void Japanese_falls_back_per_entry_to_English()
        {
            var copy = new DemoCopy("ja", "{\"translated\":{\"en\":\"English\",\"ja\":\"日本語\"},\"missing\":{\"en\":\"Fallback\"}}",
                "{\"entries\":[{\"id\":\"creature\",\"en\":\"Companion\"},{\"id\":\"move\",\"en\":\"Strike\",\"ja\":\"技\"}]}",
                "[{\"id\":\"affix\",\"name\":{\"en\":\"Name\"},\"desc\":{\"en\":\"Description\"}}]",
                "[{\"id\":\"theme\",\"name\":{\"en\":\"Theme\"}}]",
                "{\"steps\":[{\"type\":\"step\",\"variants\":[{\"en\":\"Step\"}]}],\"chains\":[{\"id\":\"chain\",\"title\":{\"en\":\"Chain\"}}]}",
                "[{\"planet_type\":\"planet\",\"epithets\":[{\"en\":\"Epithet\"}]}]");
            Assert.That(copy.Ui("translated"), Is.EqualTo("日本語"));
            Assert.That(copy.Ui("missing"), Is.EqualTo("Fallback"));
            Assert.That(copy.Name("creature"), Is.EqualTo("Companion"));
            Assert.That(copy.Name("move"), Is.EqualTo("技"));
            Assert.That(copy.AffixName("affix"), Is.EqualTo("Name"));
            Assert.That(copy.AffixDesc("affix"), Is.EqualTo("Description"));
            Assert.That(copy.Theme("theme"), Is.EqualTo("Theme"));
            Assert.That(copy.Step("step", 0), Is.EqualTo("Step"));
            Assert.That(copy.ChainTitle("chain"), Is.EqualTo("Chain"));
            Assert.That(copy.Epithet("planet", 0), Is.EqualTo("Epithet"));
        }

        [TestCase("zh-TW", "的", "星")]
        [TestCase("en", " ", "Planet")]
        [TestCase("ja", "の", "星")]
        public void Shipped_planet_affixes_generate_diverse_names_for_all_planet_types(string language, string mid, string suffix)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            string[] types =
            {
                "verdant_planet", "lava_planet", "ice_crystal_planet",
                "storm_planet", "mineral_planet", "twilight_planet",
            };
            foreach (string planetType in types)
            {
                var seen = new HashSet<string>();
                for (ulong seed = 0; seed < 40; seed++)
                {
                    string a = copy.PlanetName(planetType, seed);
                    string b = copy.PlanetName(planetType, seed);
                    Assert.That(b, Is.EqualTo(a), "deterministic");
                    Assert.That(a, Does.Contain(mid));
                    Assert.That(a, Does.EndWith(suffix));
                    seen.Add(a);
                }

                Assert.That(seen.Count, Is.GreaterThanOrEqualTo(30), planetType);
            }

            Assert.That(copy.PlanetName("unknown_planet", 1), Is.EqualTo(copy.Planet("unknown_planet")));
        }

        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_traversal_and_return_copy_resolves(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            foreach (string key in new[]
                     {
                         "utility.Swim", "utility.Dive", "utility.Fly", "utility.Levitate", "utility.ReturnVillage",
                         "utility.desc.Swim", "utility.desc.Dive", "utility.desc.Fly", "utility.desc.Levitate", "utility.desc.ReturnVillage",
                         "ui.skills.returned", "ui.skills.return_needs_dive", "ui.skills.return_start",
                         "ui.skills.return_sky", "ui.skills.return_deep_sea", "ui.skills.return_island", "ui.skills.return_village",
                     })
            {
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }
        }

        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_trainer_copy_resolves_all_professions_duties_functions_and_hud_keys(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            foreach (TrainerProfessionSpec prof in TrainerPlanner.AllProfessions)
            {
                string key = "ui.trainer.prof." + prof.Id;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (TrainerDutySpec duty in TrainerPlanner.AllDuties)
            {
                string key = "ui.trainer.duty." + duty.Id;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (TrainerFunction fn in (TrainerFunction[])System.Enum.GetValues(typeof(TrainerFunction)))
            {
                string key = "ui.trainer.fn." + fn.ToString().ToLowerInvariant();
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (string key in new[]
                     {
                         "ui.trainer.interact_prompt", "ui.trainer.spotted", "ui.trainer.evaded",
                         "ui.trainer.challenge", "ui.trainer.victory", "ui.trainer.defeat",
                     })
            {
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }
        }

        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_quests_and_navigation_copy_resolves(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            foreach (string key in new[]
                     {
                         "ui.journal.tab.Quests", "ui.quests.main_tab", "ui.quests.side_tab",
                         "ui.quests.track_btn", "ui.quests.tracking", "ui.quests.auto_track",
                         "ui.quests.hints_heading", "ui.quests.arrived",
                         "ui.hud.quest_main_tag", "ui.hud.quest_side_tag",
                     })
            {
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }
        }

        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_box_portal_homestead_and_quest_detail_copy_resolves(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");

            foreach (string key in new[]
                     {
                         "ui.quests.auto_mode", "ui.quests.manual_mode", "ui.quests.current_objective",
                         "ui.quests.nav_location", "ui.quests.view_active_hints", "ui.quests.view_hints",
                         "ui.quests.hide_hints", "ui.quests.status_done", "ui.quests.status_active",
                         "ui.quests.status_locked", "ui.quests.status_available", "ui.quests.main_list_heading",
                         "ui.quests.side_filter_heading", "ui.quests.search_prompt", "ui.quests.filter_all_status",
                         "ui.quests.filter_all_categories", "ui.quests.page_info", "ui.quests.kind_move",
                         "ui.quests.kind_trait", "ui.quests.giver_line", "ui.quests.tracking_pin_btn",
                         "ui.quests.nav_updated", "ui.quests.nav_restored", "ui.quests.cross_planet_tag",
                         "ui.box.sort_prefix", "ui.box.stage_prefix", "ui.box.vessel_prefix", "ui.box.elem_prefix",
                         "ui.box.all_option", "ui.box.batch_count", "ui.box.fill_party", "ui.box.select_page",
                         "ui.box.clear_selection", "ui.box.col_name", "ui.box.col_folder", "ui.box.col_role",
                         "ui.box.col_lv", "ui.box.col_elem", "ui.box.col_vessel", "ui.box.col_stats",
                         "ui.box.role_main", "ui.box.role_sub", "ui.box.role_idle", "ui.box.carried_count",
                         "ui.box.select_btn", "ui.box.main_subs_heading", "ui.box.cannot_sub", "ui.box.swap_main",
                         "ui.box.assign_sub", "ui.box.move_to_folder", "ui.box.unequip_all", "ui.box.folder_default",
                         "ui.box.folder_create_fail", "ui.box.folder_created", "ui.box.folder_rename_fail",
                         "ui.box.folder_renamed", "ui.box.folder_deleted", "ui.box.folder_moved_single",
                         "ui.box.folder_moved_batch", "ui.box.party_filled", "ui.box.stats_summary",
                         "ui.box.vessel_short_talisman", "ui.box.vessel_short_bead", "ui.box.vessel_short_cube",
                         "ui.portal.tab_rifts", "ui.portal.tab_homestead", "ui.portal.rift_card_body",
                         "ui.portal.custom_seed_body", "ui.portal.custom_seed_cycle", "ui.portal.custom_seed_launch",
                         "ui.portal.custom_seed_invalid", "ui.portal.custom_seed_type_invalid", "ui.portal.resolve_type_failed",
                         "ui.homestead.card_body", "ui.homestead.here_suffix", "ui.homestead.already_here",
                         "ui.homestead.liberate_confirm_title", "ui.homestead.liberate_confirm_body",
                         "ui.homestead.liberate_confirm_btn", "ui.homestead.cancel_btn", "ui.homestead.manage_title",
                         "ui.homestead.back_to_list", "ui.homestead.guardian_title", "ui.homestead.guardian_peace_desc",
                         "ui.homestead.guardian_aggro_desc", "ui.homestead.guardian_recall", "ui.homestead.guardian_station",
                         "ui.homestead.open_box_btn", "ui.homestead.warehouse_title", "ui.homestead.warehouse_empty",
                         "ui.homestead.warehouse_claim", "ui.homestead.warehouse_overflow", "ui.homestead.auto_assign_btn",
                         "ui.homestead.auto_assign_empty", "ui.homestead.worker_guardian_tag", "ui.homestead.worker_job_line",
                         "ui.homestead.worker_cycle_job", "ui.homestead.worker_recall", "ui.homestead.candidate_title",
                         "ui.homestead.candidate_body", "ui.homestead.claim_card_body", "ui.homestead.claim_liberate_title",
                         "ui.homestead.claim_liberate_body", "ui.homestead.claim_liberate_btn", "ui.homestead.tab_buildings",
                         "ui.homestead.tab_objects", "ui.homestead.palette_subtitle", "ui.homestead.palette_settings_title",
                         "ui.homestead.palette_settings_body", "ui.homestead.palette_region_btn", "ui.homestead.palette_era_btn",
                         "ui.homestead.palette_rotate_btn", "ui.homestead.palette_place_now", "ui.homestead.palette_progress_title",
                         "ui.homestead.palette_progress_body", "ui.homestead.palette_assist_btn", "ui.homestead.palette_demolish_btn",
                         "ui.homestead.palette_size_meta", "ui.homestead.palette_selected", "ui.homestead.palette_select_bp",
                         "ui.homestead.palette_object_desc", "ui.homestead.palette_select_place", "ui.homestead.palette_selected_place",
                         "ui.homestead.build_hud_valid", "ui.homestead.build_hud_invalid", "ui.homestead.build_prompt_place",
                         "ui.homestead.build_prompt_demolish", "ui.homestead.build_prompt_item", "ui.homestead.build_prompt_rotate",
                         "ui.homestead.build_prompt_cat", "ui.homestead.build_prompt_palette", "ui.homestead.build_prompt_exit",
                     })
            {
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (var bp in Cosmimera.Lobby.HomesteadPlacementRules.Buildings)
            {
                string key = "ui.homestead.building." + bp.CatalogId;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (string objId in Cosmimera.Lobby.HomesteadPlacementRules.CuratedEverydayObjects)
            {
                string key = "ui.homestead.object." + objId;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (ArchRegion region in (ArchRegion[])System.Enum.GetValues(typeof(ArchRegion)))
            {
                string key = "ui.arch.region." + region;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            foreach (ArchEra era in (ArchEra[])System.Enum.GetValues(typeof(ArchEra)))
            {
                string key = "ui.arch.era." + era;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }
        }

        [TestCase("zh-TW")]
        [TestCase("en")]
        [TestCase("ja")]
        public void Shipped_p3_26_and_p3_41_copy_resolves_all_keys(string language)
        {
            string strings = File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", "Copy", "strings.json"));
            var copy = new DemoCopy(language, strings, "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");

            string[] p326Keys =
            {
                "ing_spring_blossom", "ing_summer_berry", "ing_autumn_truffle", "ing_winter_frostleaf",
                "food_spring_blossom_tea", "food_summer_berry_compote", "food_autumn_truffle_soup", "food_winter_frostleaf_brew",
            };
            foreach (string key in p326Keys)
            {
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), key);
                Assert.That(copy.Ui(key), Is.Not.Empty, key);
            }

            string p341Path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data", "l10n", "p3_41_settlement_terrain_l10n_draft.json"));
            var p341 = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(p341Path));
            var zhMap = (Newtonsoft.Json.Linq.JObject)p341["l10n_flat"]["zh-Hant"];
            Assert.That(zhMap.Count, Is.EqualTo(64));
            foreach (var prop in zhMap.Properties())
            {
                string key = prop.Name;
                Assert.That(copy.Ui(key), Is.Not.EqualTo(key), $"{language}: {key}");
                Assert.That(copy.Ui(key), Is.Not.Empty, $"{language}: {key}");
            }
        }
    }
}
