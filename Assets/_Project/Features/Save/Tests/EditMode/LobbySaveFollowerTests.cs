using System;
using System.IO;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Core;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    // REQ: docs/design/combat.md#角色追隨者與雙打 (P2-24, format 28).
    public sealed class LobbySaveFollowerTests
    {
        private static readonly Progression Progression = Progression.FromJson(
            File.ReadAllText(Path.Combine(Application.dataPath, "../Data/balance.json")));

        private static LobbySave Load(string json) =>
            LobbySave.FromJson(json, Progression, _ => CreatureStage.Juvenile);

        [Test]
        public void Double_battle_unlocks_only_after_friend_character_codex_reaches_complete()
        {
            Assert.That(LobbySave.FormatVersion, Is.GreaterThanOrEqualTo(28));

            var save = new LobbySave();
            save.CompleteTutorial("chr_yeh_chengxi", "chr_roen", "chr_amemori_sumiha", "starter_fire", "starter_wood");

            Assert.That(save.IsDoubleBattleUnlocked, Is.False);
            Assert.That(save.CanAssignCharacterFollower("chr_roen"), Is.False);
            Assert.That(save.GetEligibleFollowerCharacterIds(), Is.Empty);
            Assert.That(save.TrySetCharacterFollower("chr_roen", FollowerLoadoutMode.Native), Is.False);
            Assert.That(save.ActiveFollower.HasFollower, Is.False);

            // Dialogue (Basic) is not sufficient to unlock 2v2 or assign as follower.
            save.Codex.Record(CodexEvent.Dialogue, "chr_roen");
            Assert.That(save.IsDoubleBattleUnlocked, Is.False);
            Assert.That(save.CanAssignCharacterFollower("chr_roen"), Is.False);

            // Completing friend character quest unlocks 2v2 and makes friend eligible.
            save.Codex.Record(CodexEvent.CharacterQuest, "chr_roen");
            Assert.That(save.IsDoubleBattleUnlocked, Is.True);
            Assert.That(save.CanAssignCharacterFollower("chr_roen"), Is.True);
            Assert.That(save.CanAssignCharacterFollower("chr_yeh_chengxi"), Is.False); // cannot assign self

            // Another character at Basic is not eligible, but at Complete is eligible.
            save.Codex.Record(CodexEvent.Dialogue, "chr_amemori_sumiha");
            Assert.That(save.CanAssignCharacterFollower("chr_amemori_sumiha"), Is.False);
            save.Codex.Record(CodexEvent.CharacterQuest, "chr_amemori_sumiha");
            Assert.That(save.CanAssignCharacterFollower("chr_amemori_sumiha"), Is.True);

            CollectionAssert.AreEquivalent(
                new[] { "chr_amemori_sumiha", "chr_roen" },
                save.GetEligibleFollowerCharacterIds());
        }

        [Test]
        public void Native_and_custom_follower_loadouts_enforce_pool_quota_and_serialize_round_trip()
        {
            var save = new LobbySave();
            save.CompleteTutorial("chr_yeh_chengxi", "chr_roen", "chr_amemori_sumiha", "starter_fire", "starter_wood");
            OwnedCreature owned = save.Add("starter_wood", VesselKind.TalismanCard, 0);
            save.Codex.Record(CodexEvent.CharacterQuest, "chr_roen");

            // Native mode occupies 1 of 4 battle combos, leaving 3 for player.
            Assert.That(save.TrySetCharacterFollower("chr_roen", FollowerLoadoutMode.Native), Is.True);
            Assert.That(save.ActiveFollower.HasFollower, Is.True);
            Assert.That(save.ActiveFollower.CharacterId, Is.EqualTo("chr_roen"));
            Assert.That(save.ActiveFollower.LoadoutMode, Is.EqualTo(FollowerLoadoutMode.Native));
            Assert.That(save.ActiveFollower.EffectivePlayerPoolLimit, Is.EqualTo(3));

            LobbySave reloadedNative = Load(save.ToJson());
            Assert.That(reloadedNative.ActiveFollower.HasFollower, Is.True);
            Assert.That(reloadedNative.ActiveFollower.CharacterId, Is.EqualTo("chr_roen"));
            Assert.That(reloadedNative.ActiveFollower.LoadoutMode, Is.EqualTo(FollowerLoadoutMode.Native));
            Assert.That(reloadedNative.ActiveFollower.EffectivePlayerPoolLimit, Is.EqualTo(3));

            // Custom mode rejects unowned creature instance id.
            Assert.That(save.TrySetCharacterFollower("chr_roen", FollowerLoadoutMode.Custom, 999), Is.False);

            // Custom mode accepts owned creature + player-supplied gear and keeps 4 player slots.
            var customGear = new[]
            {
                new EquippedItem(0, "main_hand", "craft_sword_iron", ItemLook.Default("craft_sword_iron", 0)),
                new EquippedItem(0, "upper", "craft_tunic_linen", ItemLook.Default("craft_tunic_linen", 0)),
            };
            Assert.That(save.TrySetCharacterFollower("chr_roen", FollowerLoadoutMode.Custom, owned.InstanceId, customGear), Is.True);
            Assert.That(save.ActiveFollower.LoadoutMode, Is.EqualTo(FollowerLoadoutMode.Custom));
            Assert.That(save.ActiveFollower.CustomCreatureInstanceId, Is.EqualTo(owned.InstanceId));
            Assert.That(save.ActiveFollower.CustomEquipment.Count, Is.EqualTo(2));
            Assert.That(save.ActiveFollower.EffectivePlayerPoolLimit, Is.EqualTo(4));

            LobbySave cloned = save.Clone();
            Assert.That(cloned.ToJson(), Is.EqualTo(save.ToJson()));

            LobbySave reloadedCustom = Load(save.ToJson());
            Assert.That(reloadedCustom.ActiveFollower.CharacterId, Is.EqualTo("chr_roen"));
            Assert.That(reloadedCustom.ActiveFollower.LoadoutMode, Is.EqualTo(FollowerLoadoutMode.Custom));
            Assert.That(reloadedCustom.ActiveFollower.CustomCreatureInstanceId, Is.EqualTo(owned.InstanceId));
            Assert.That(reloadedCustom.ActiveFollower.CustomEquipment.Count, Is.EqualTo(2));

            save.ClearCharacterFollower();
            Assert.That(save.ActiveFollower.HasFollower, Is.False);
            Assert.That(save.ActiveFollower.EffectivePlayerPoolLimit, Is.EqualTo(4));
            Assert.That(cloned.ActiveFollower.HasFollower, Is.True); // clone unaffected
        }

        [Test]
        public void Native_scaled_level_computes_clamped_half_up_average_and_checks_preconditions()
        {
            Assert.That(CharacterFollowerConfig.ComputeNativeScaledLevel(null), Is.EqualTo(10));
            Assert.That(CharacterFollowerConfig.ComputeNativeScaledLevel(Array.Empty<int>()), Is.EqualTo(10));
            Assert.That(CharacterFollowerConfig.ComputeNativeScaledLevel(new[] { 10, 11 }), Is.EqualTo(11)); // 10.5 -> 11
            Assert.That(CharacterFollowerConfig.ComputeNativeScaledLevel(new[] { 20, 30, 40 }), Is.EqualTo(30));
            Assert.That(CharacterFollowerConfig.ComputeNativeScaledLevel(new[] { 150 }), Is.EqualTo(100));

            Assert.Throws<ContractException>(() =>
                CharacterFollowerConfig.ComputeNativeScaledLevel(new[] { 0 }));
        }

        [Test]
        public void Preconditions_reject_invalid_follower_config_arguments()
        {
            var save = new LobbySave();
            Assert.Throws<ContractException>(() => new CharacterFollowerConfig("", FollowerLoadoutMode.Native));
            Assert.Throws<ContractException>(() => new CharacterFollowerConfig("chr_roen", (FollowerLoadoutMode)99));
            Assert.Throws<ContractException>(() => new CharacterFollowerConfig("chr_roen", FollowerLoadoutMode.Custom, -1));
            Assert.Throws<ContractException>(() => save.TrySetCharacterFollower("chr_roen", (FollowerLoadoutMode)99));
            Assert.Throws<ContractException>(() => save.TrySetCharacterFollower("chr_roen", FollowerLoadoutMode.Custom, -1));
        }

        [Test]
        public void Legacy_v27_save_migrates_with_empty_character_follower()
        {
            var save = new LobbySave();
            string v27Json = System.Text.RegularExpressions.Regex.Replace(
                save.ToJson(), "\"version\"\\s*:\\s*" + LobbySave.FormatVersion, "\"version\": 27");
            LobbySave migrated = Load(v27Json);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(27));
            Assert.That(migrated.ActiveFollower.HasFollower, Is.False);
        }
    }
}
