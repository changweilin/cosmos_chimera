using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class HomesteadSaveTests
    {
        private static readonly Progression Progression = Progression.FromJson(
            File.ReadAllText(Path.Combine(Application.dataPath, "../Data/balance.json")));

        private static LobbySave Load(string json) =>
            LobbySave.FromJson(json, Progression, _ => CreatureStage.Juvenile);

        private static LobbySave CreateNgPlusSave(out OwnedCreature starter, out OwnedCreature boss1, out OwnedCreature box1)
        {
            var save = new LobbySave();
            starter = save.ChooseStarter("starter_sun_line", "sun_mirror_chick", 5000);
            boss1 = save.Add("cr_fire_wisp_adult", VesselKind.MagicCube, 20000);
            box1 = save.Add("cr_aqua_slime_juvenile", VesselKind.GlassBead, 3000);
            save.CompleteTutorial("ye_chengxi", "luo_en", "yumori_sumiha", "moon_night_pup", "star_blaze_foal");
            save.CompleteRivalQuest(); // sets NgPlusUnlocked = true
            return save;
        }

        [Test]
        public void Slot_unlock_progression_scales_0_to_3_across_ng_plus_story_flags()
        {
            var preNg = new LobbySave();
            Assert.That(preNg.NgPlusUnlocked, Is.False);
            Assert.That(preNg.UnlockedHomesteadSlotCount(), Is.EqualTo(0));

            LobbySave ng = CreateNgPlusSave(out _, out _, out _);
            Assert.That(ng.NgPlusUnlocked, Is.True);
            Assert.That(ng.UnlockedHomesteadSlotCount(), Is.EqualTo(1));

            ng.SetHomesteadSlotUnlocked(2, true);
            Assert.That(ng.HomesteadSlot2Unlocked, Is.True);
            Assert.That(ng.UnlockedHomesteadSlotCount(), Is.EqualTo(2));

            ng.SetHomesteadSlotUnlocked(3, true);
            Assert.That(ng.HomesteadSlot3Unlocked, Is.True);
            Assert.That(ng.UnlockedHomesteadSlotCount(), Is.EqualTo(3));

            ng.SetHomesteadSlotUnlocked(2, false);
            Assert.That(ng.UnlockedHomesteadSlotCount(), Is.EqualTo(2));
        }

        [Test]
        public void Creating_homestead_stations_guardian_boss_and_enforces_cap_until_liberated()
        {
            LobbySave save = CreateNgPlusSave(out _, out OwnedCreature boss1, out OwnedCreature boss2);
            OwnedCreature boss3 = save.Add("cr_earth_golem_adult", VesselKind.TalismanCard, 25000);
            Assert.That(save.UnlockedHomesteadSlotCount(), Is.EqualTo(1));

            HomesteadPlanet h1 = save.CreateHomestead(
                "翡翠家園", 101UL, "verdant_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wood, boss1.InstanceId);
            Assert.That(h1.IsGuardianPresent, Is.True);
            Assert.That(save.Party, Has.No.Member(boss1.InstanceId));
            Assert.That(save.FindHomesteadIdOfCreature(boss1.InstanceId), Is.EqualTo(h1.HomesteadId));

            // Slot cap 1 reached -> cannot create a 2nd without unlocking or liberating.
            Assert.Throws<ContractException>(() => save.CreateHomestead(
                "熔岩家園", 202UL, "lava_planet", PlanetSize.Planet, CreatureStage.Adult, Element.Fire, boss2.InstanceId));

            // Liberating frees the slot and keeps stationed creatures safely owned in the box.
            Assert.That(save.LiberateHomestead(h1.HomesteadId), Is.True);
            Assert.That(save.Homesteads, Is.Empty);
            Assert.That(save.Get(boss1.InstanceId).InstanceId, Is.EqualTo(boss1.InstanceId));

            HomesteadPlanet h2 = save.CreateHomestead(
                "熔岩家園", 202UL, "lava_planet", PlanetSize.Planet, CreatureStage.Adult, Element.Fire, boss2.InstanceId);
            Assert.That(save.Homesteads.Count, Is.EqualTo(1));
            Assert.That(h2.IsGuardianPresent, Is.True);

            // Unlock slots 2 and 3 up to max 3.
            save.SetHomesteadSlotUnlocked(2, true);
            save.SetHomesteadSlotUnlocked(3, true);
            save.CreateHomestead("冰晶家園", 303UL, "ice_crystal_planet", PlanetSize.Supergiant, CreatureStage.Adult, Element.Ice, boss1.InstanceId);
            save.CreateHomestead("風暴家園", 404UL, "storm_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wind, boss3.InstanceId);
            Assert.That(save.Homesteads.Count, Is.EqualTo(3));
        }

        [Test]
        public void Moving_guardian_boss_to_party_or_partners_immediately_clears_guardian_present()
        {
            LobbySave save = CreateNgPlusSave(out OwnedCreature starter, out OwnedCreature boss1, out OwnedCreature box1);
            HomesteadPlanet h1 = save.CreateHomestead(
                "翡翠家園", 101UL, "verdant_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wood, boss1.InstanceId);
            Assert.That(h1.IsGuardianPresent, Is.True);

            // Withdraw into active party -> IsGuardianPresent becomes false.
            save.SetParty(new[] { starter.InstanceId, boss1.InstanceId });
            Assert.That(h1.IsGuardianPresent, Is.False);
            Assert.That(save.FindHomesteadIdOfCreature(boss1.InstanceId), Is.EqualTo(0));

            // Re-station guardian -> IsGuardianPresent becomes true again.
            save.AssignCreatureToHomestead(h1.HomesteadId, boss1.InstanceId, HomesteadJob.Idle);
            Assert.That(h1.IsGuardianPresent, Is.True);
            Assert.That(save.Party, Has.No.Member(boss1.InstanceId));

            // Move guardian into sub-partner slot -> IsGuardianPresent becomes false.
            save.SetPartners(new[] { new PartnerPair(starter.InstanceId, boss1.InstanceId) });
            Assert.That(h1.IsGuardianPresent, Is.False);

            // Preset application that restores party containing boss1 also removes boss1 from homestead.
            save.SetPartners(System.Array.Empty<PartnerPair>());
            save.SetParty(new[] { starter.InstanceId, boss1.InstanceId });
            save.SavePreset(0, "BossParty");
            save.AssignCreatureToHomestead(h1.HomesteadId, boss1.InstanceId, HomesteadJob.Idle);
            Assert.That(h1.IsGuardianPresent, Is.True);

            var catalog = new CraftCatalog("[]", "[]", "[]");
            PresetApplyResult presetRes = save.TryApplyPreset(0, catalog);
            Assert.That(presetRes.Applied, Is.True);
            HomesteadPlanet refreshed = save.FindHomestead(h1.HomesteadId);
            Assert.That(refreshed.IsGuardianPresent, Is.False);
            Assert.That(save.Party, Contains.Item(boss1.InstanceId));
        }

        [Test]
        public void Format_27_round_trips_homesteads_coordinates_jobs_and_pending_production_and_migrates_v26()
        {
            Assert.That(LobbySave.FormatVersion, Is.GreaterThanOrEqualTo(27));
            LobbySave save = CreateNgPlusSave(out _, out OwnedCreature boss1, out OwnedCreature box1);
            save.SetHomesteadSlotUnlocked(2, true);
            HomesteadPlanet h1 = save.CreateHomestead(
                "翡翠家園", 555UL, "verdant_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wood, boss1.InstanceId);
            save.AssignCreatureToHomestead(h1.HomesteadId, box1.InstanceId, HomesteadJob.Hatching);
            HomesteadPlacedItem bldg = save.PlaceHomesteadItem(
                h1.HomesteadId, HomesteadItemKind.Building, "hatchery", 0, 2, 0.3f, 0.9f, 0.2f, 405f, 350_000);
            HomesteadPlacedItem prop = save.PlaceHomesteadItem(
                h1.HomesteadId, HomesteadItemKind.EverydayObject, "lantern", 2, 5, -0.1f, 0.98f, 0.1f, -30f,
                HomesteadPlacedItem.FullBuildProgressPpm);
            Assert.That(bldg.YawDeg, Is.EqualTo(45f).Within(0.01f));
            Assert.That(prop.YawDeg, Is.EqualTo(330f).Within(0.01f));
            Assert.That(save.AdvanceHomesteadItemProgress(h1.HomesteadId, bldg.PlacementId, 200_000), Is.True);

            save.AddHomesteadPendingProduction(
                h1.HomesteadId,
                new[] { new MaterialStack(new MaterialKey(Element.Wood, 1), 3) },
                new[] { new CraftStack("raw_stone", 4) });

            LobbySave cloned = save.Clone();
            Assert.That(cloned.ToJson(), Is.EqualTo(save.ToJson()));

            LobbySave loaded = Load(save.ToJson());
            Assert.That(loaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(loaded.Homesteads.Count, Is.EqualTo(1));
            HomesteadPlanet lh = loaded.Homesteads[0];
            Assert.That(lh.DisplayName, Is.EqualTo("翡翠家園"));
            Assert.That(lh.IsGuardianPresent, Is.True);
            Assert.That(lh.Assignments.Count, Is.EqualTo(2));
            Assert.That(lh.PlacedItems.Count, Is.EqualTo(2));
            Assert.That(lh.PlacedItems[0].BuildProgressPpm, Is.EqualTo(550_000));
            Assert.That(lh.PendingMaterials.Count, Is.EqualTo(1));
            Assert.That(lh.PendingCraftItems.Count, Is.EqualTo(1));

            // Claiming transfers pending items atomically into save stocks.
            Assert.That(loaded.ClaimHomesteadProduction(lh.HomesteadId, out _), Is.True);
            Assert.That(loaded.Materials.Count(new MaterialKey(Element.Wood, 1)), Is.EqualTo(3));
            Assert.That(loaded.CraftStock.Count("raw_stone"), Is.EqualTo(4));
            Assert.That(lh.PendingMaterials, Is.Empty);
            Assert.That(lh.PendingCraftItems, Is.Empty);

            // Overflow check leaves pending untouched.
            loaded.Materials.Add(new MaterialKey(Element.Fire, 1), int.MaxValue - 1);
            loaded.AddHomesteadPendingProduction(
                lh.HomesteadId,
                new[] { new MaterialStack(new MaterialKey(Element.Fire, 1), 5) },
                null);
            Assert.That(loaded.ClaimHomesteadProduction(lh.HomesteadId, out MaterialKey overflowKey), Is.False);
            Assert.That(overflowKey, Is.EqualTo(new MaterialKey(Element.Fire, 1)));
            Assert.That(lh.PendingMaterials.Count, Is.EqualTo(1));

            // v26 legacy save migrates cleanly with 0 homesteads.
            string v26Json = new LobbySave().ToJson().Replace(
                "\"version\": " + LobbySave.FormatVersion,
                "\"version\": 26");
            LobbySave migrated = Load(v26Json);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(26));
            Assert.That(migrated.Homesteads, Is.Empty);
        }

        [Test]
        public void Invalid_preconditions_and_corrupted_homestead_json_are_rejected()
        {
            LobbySave save = CreateNgPlusSave(out OwnedCreature starter, out OwnedCreature boss1, out _);
            save.SetParty(new[] { starter.InstanceId });
            Assert.Throws<ContractException>(() => save.SetHomesteadSlotUnlocked(1, true));
            Assert.Throws<ContractException>(() => save.CreateHomestead(
                "Bad", 1UL, "verdant_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wood, starter.InstanceId));
            Assert.Throws<ContractException>(() => new HomesteadPlacedItem(
                1, HomesteadItemKind.Building, "camp_hub", 0, 0, float.NaN, 1f, 0f, 0f, 0));

            string badCoords = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":3,\"party\":[1,2],\"owned\":[" +
                "{\"instance_id\":1,\"species_id\":\"sun_mirror_chick\",\"vessel\":0,\"visual_vessel\":0,\"exp\":0}," +
                "{\"instance_id\":2,\"species_id\":\"cr_fire_wisp_adult\",\"vessel\":2,\"visual_vessel\":2,\"exp\":0}" +
                "],\"homestead_next_id\":2,\"homesteads\":[{\"homestead_id\":1,\"display_name\":\"H\",\"seed\":10,\"planet_type_id\":\"verdant_planet\",\"planet_size\":1,\"boss_stage\":2,\"main_element\":\"wood\",\"guardian_boss_instance_id\":2,\"next_placement_id\":2,\"placed_items\":[{\"placement_id\":1,\"kind\":0,\"catalog_id\":\"camp_hub\",\"arch_region\":0,\"arch_era\":0,\"dir_x\":0,\"dir_y\":0,\"dir_z\":0,\"yaw_deg\":0,\"build_progress_ppm\":0}]}]}";
            Assert.Throws<InvalidDataException>(() => Load(badCoords));
        }

        // REQ: docs/roadmap/phase-4.md (P4-13) — 3 max-capacity homesteads (3x128 placed items, 3x24 stationed workers)
        // enforce hard caps, stay within save payload budget, round-trip losslessly, reject over-cap JSON, and liberate cleanly.
        [Test]
        public void Max_capacity_save_enforces_caps_stays_under_payload_budget_and_round_trips_cleanly()
        {
            LobbySave save = CreateNgPlusSave(out _, out OwnedCreature boss1, out _);
            save.SetHomesteadSlotUnlocked(2, true);
            save.SetHomesteadSlotUnlocked(3, true);

            var guardians = new[]
            {
                boss1,
                save.Add("cr_earth_golem_adult", VesselKind.TalismanCard, 25000),
                save.Add("cr_aqua_slime_juvenile", VesselKind.GlassBead, 25000),
            };
            var planetTypes = new[] { "verdant_planet", "lava_planet", "ice_crystal_planet" };
            var elements = new[] { Element.Wood, Element.Fire, Element.Ice };
            var buildingIds = new[] { "camp_hub", "hatchery", "workshop", "cottage", "watchtower", "grand_hall" };
            var objectIds = new[] { "barrel", "crate", "lantern", "table", "chair", "signpost" };

            for (int slot = 0; slot < HomesteadPlanet.MaxHomesteadSlots; slot++)
            {
                HomesteadPlanet h = save.CreateHomestead(
                    $"滿配家園{slot + 1}",
                    (ulong)(1000 + slot),
                    planetTypes[slot],
                    PlanetSize.Supergiant,
                    CreatureStage.Overload,
                    elements[slot],
                    guardians[slot].InstanceId);

                // Fill up to MaxStationedCreatures (24, including the guardian boss already stationed).
                for (int w = 1; w < HomesteadPlanet.MaxStationedCreatures; w++)
                {
                    OwnedCreature worker = save.Add("cr_aqua_slime_juvenile", VesselKind.GlassBead, 5000);
                    save.AssignCreatureToHomestead(h.HomesteadId, worker.InstanceId, (HomesteadJob)(w % 4));
                }
                Assert.That(h.Assignments.Count, Is.EqualTo(HomesteadPlanet.MaxStationedCreatures));

                // 25th stationed creature must fail precondition.
                OwnedCreature extraWorker = save.Add("cr_aqua_slime_juvenile", VesselKind.GlassBead, 1000);
                Assert.Throws<ContractException>(() =>
                    save.AssignCreatureToHomestead(h.HomesteadId, extraWorker.InstanceId, HomesteadJob.Production));

                // Fill up to MaxPlacedItems (128: 64 buildings + 64 everyday objects).
                for (int i = 0; i < HomesteadPlanet.MaxPlacedItems; i++)
                {
                    bool isBldg = (i & 1) == 0;
                    float theta = (i + 1) * 0.17f;
                    float phi = (i % 16) * 0.39f;
                    float dx = Mathf.Sin(theta) * Mathf.Cos(phi);
                    float dy = Mathf.Cos(theta);
                    float dz = Mathf.Sin(theta) * Mathf.Sin(phi);
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) + Mathf.Abs(dz) < 0.01f) dy = 1f;
                    save.PlaceHomesteadItem(
                        h.HomesteadId,
                        isBldg ? HomesteadItemKind.Building : HomesteadItemKind.EverydayObject,
                        isBldg ? buildingIds[i % buildingIds.Length] : objectIds[i % objectIds.Length],
                        i % 10,
                        i % 8,
                        dx, dy, dz,
                        (i * 15f) % 360f,
                        (i % 4 == 0) ? 500_000 : HomesteadPlacedItem.FullBuildProgressPpm);
                }
                Assert.That(h.PlacedItems.Count, Is.EqualTo(HomesteadPlanet.MaxPlacedItems));

                // 129th placed item must fail precondition.
                Assert.Throws<ContractException>(() => save.PlaceHomesteadItem(
                    h.HomesteadId, HomesteadItemKind.EverydayObject, "barrel", 0, 0, 0f, 1f, 0f, 0f, 0));

                save.AddHomesteadPendingProduction(
                    h.HomesteadId,
                    new[] { new MaterialStack(new MaterialKey(elements[slot], 1), 12) },
                    new[] { new CraftStack("raw_stone", 8) });
            }

            // 4th homestead exceeds MaxHomesteadSlots.
            OwnedCreature extraBoss = save.Add("cr_fire_wisp_adult", VesselKind.MagicCube, 30000);
            Assert.Throws<ContractException>(() => save.CreateHomestead(
                "超額家園", 9999UL, "storm_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wind, extraBoss.InstanceId));

            // Verify serialized JSON size stays well under 512 KB for a fully maxed 3-homestead save.
            string fullJson = save.ToJson();
            int byteCount = System.Text.Encoding.UTF8.GetByteCount(fullJson);
            Assert.That(byteCount, Is.LessThan(512 * 1024), $"Max 3-homestead save JSON was {byteCount} bytes");

            // Lossless round-trip of all 3x128 = 384 placed items and 3x24 = 72 stationed assignments.
            LobbySave loaded = Load(fullJson);
            Assert.That(loaded.Homesteads.Count, Is.EqualTo(HomesteadPlanet.MaxHomesteadSlots));
            int totalPlaced = 0;
            int totalAssigned = 0;
            for (int slot = 0; slot < loaded.Homesteads.Count; slot++)
            {
                totalPlaced += loaded.Homesteads[slot].PlacedItems.Count;
                totalAssigned += loaded.Homesteads[slot].Assignments.Count;
                Assert.That(loaded.Homesteads[slot].IsGuardianPresent, Is.True);
            }
            Assert.That(totalPlaced, Is.EqualTo(HomesteadPlanet.MaxHomesteadSlots * HomesteadPlanet.MaxPlacedItems));
            Assert.That(totalAssigned, Is.EqualTo(HomesteadPlanet.MaxHomesteadSlots * HomesteadPlanet.MaxStationedCreatures));

            // Tampered JSON exceeding MaxPlacedItems (129 items) is rejected by FromJson.
            int pendingIdx = fullJson.IndexOf("\"pending_materials\"", System.StringComparison.Ordinal);
            Assert.That(pendingIdx, Is.GreaterThan(0));
            int placedCloseIdx = fullJson.LastIndexOf(']', pendingIdx);
            Assert.That(placedCloseIdx, Is.GreaterThan(0));
            string overCapJson = fullJson.Insert(placedCloseIdx,
                ",{\"placement_id\":999,\"kind\":1,\"catalog_id\":\"barrel\",\"arch_region\":0,\"arch_era\":0,\"dir_x\":0.0,\"dir_y\":1.0,\"dir_z\":0.0,\"yaw_deg\":0.0,\"build_progress_ppm\":0}");
            Assert.Throws<InvalidDataException>(() => Load(overCapJson));

            // Liberating a max-capacity homestead preserves all 24 stationed creatures in Owned and shrinks save payload.
            int ownedBefore = loaded.Owned.Count;
            int liberatedId = loaded.Homesteads[0].HomesteadId;
            Assert.That(loaded.LiberateHomestead(liberatedId), Is.True);
            Assert.That(loaded.Homesteads.Count, Is.EqualTo(2));
            Assert.That(loaded.Owned.Count, Is.EqualTo(ownedBefore), "liberating must never delete stationed creatures");
            int afterBytes = System.Text.Encoding.UTF8.GetByteCount(loaded.ToJson());
            Assert.That(afterBytes, Is.LessThan(byteCount), "liberating a full homestead must shrink save payload");
        }
    }
}
