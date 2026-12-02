using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Save.Tests
{
    public sealed class CreatureBoxTests
    {
        private sealed class FakeRelations : IRelationGraph
        {
            private readonly HashSet<(string, string)> _edges = new HashSet<(string, string)>();

            public void Connect(string a, string b)
            {
                _edges.Add((a, b));
                _edges.Add((b, a));
            }

            public bool AreRelated(string a, string b) => _edges.Contains((a, b));
        }

        private sealed class FakeSpecies : ISpeciesLookup
        {
            private readonly Dictionary<string, SpeciesInfo> _map = new Dictionary<string, SpeciesInfo>(StringComparer.Ordinal);

            public void Add(string id, CreatureStage stage, FieldUtility utility = FieldUtility.None)
            {
                _map[id] = new SpeciesInfo(id, "m_" + id, "t_" + id, stage, utility);
            }

            public bool TryGet(string speciesId, out SpeciesInfo info) => _map.TryGetValue(speciesId, out info);
        }

        private static Progression TestProgression() =>
            Progression.FromJson(File.ReadAllText(
                Path.Combine(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..")), "Data", "balance.json")));

        [Test]
        public void Directory_create_rename_move_delete_and_depth_rules_work()
        {
            var dir = new CreatureBoxDirectory();

            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "火系主力", out BoxFolder fire), Is.True);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "  探索隊  ", out BoxFolder explore), Is.True);
            Assert.That(explore.Name, Is.EqualTo("探索隊"));

            // Case-insensitive sibling collision rejected; same name under different parent allowed.
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "exploration", out _), Is.True);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "EXPLORATION", out _), Is.False);
            Assert.That(dir.TryCreateFolder(fire.Id, "探索隊", out BoxFolder nestedExplore), Is.True);

            // Invalid names rejected.
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "", out _), Is.False);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "   ", out _), Is.False);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "a/b", out _), Is.False);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "a\\b", out _), Is.False);
            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, new string('x', BoxFolder.MaxNameLength + 1), out _), Is.False);

            // MaxDepth = 5 enforced.
            Assert.That(dir.TryCreateFolder(nestedExplore.Id, "D3", out BoxFolder d3), Is.True);
            Assert.That(dir.TryCreateFolder(d3.Id, "D4", out BoxFolder d4), Is.True);
            Assert.That(dir.TryCreateFolder(d4.Id, "D5", out BoxFolder d5), Is.True);
            Assert.That(dir.DepthOf(d5.Id), Is.EqualTo(BoxFolder.MaxDepth));
            Assert.That(dir.TryCreateFolder(d5.Id, "D6", out _), Is.False);
            Assert.That(dir.FormatPath(d5.Id), Is.EqualTo("/火系主力/探索隊/D3/D4/D5"));

            // Rename validation.
            Assert.That(dir.TryRenameFolder(fire.Id, "火系精選"), Is.True);
            Assert.That(dir.TryRenameFolder(fire.Id, "探索隊"), Is.False);
            Assert.That(dir.TryRenameFolder(999, "nope"), Is.False);

            // Move cycle & depth overflow prevented.
            Assert.That(dir.TryMoveFolder(fire.Id, fire.Id), Is.False);
            Assert.That(dir.TryMoveFolder(fire.Id, d4.Id), Is.False);
            Assert.That(dir.TryMoveFolder(d4.Id, explore.Id), Is.True);
            Assert.That(dir.FormatPath(d5.Id), Is.EqualTo("/探索隊/D4/D5"));

            // Deleting a folder reparents creatures & child folders cleanly without losing creatures.
            Assert.That(dir.TryMoveCreature(1, explore.Id), Is.True);
            Assert.That(dir.TryMoveCreature(2, d4.Id), Is.True);
            Assert.That(dir.TryDeleteFolder(explore.Id), Is.True);
            Assert.That(dir.HasFolder(explore.Id), Is.False);
            Assert.That(dir.FolderOf(1), Is.EqualTo(BoxFolder.RootId));
            Assert.That(dir.FolderOf(2), Is.EqualTo(d4.Id));
            Assert.That(dir.TryGetFolder(d4.Id, out BoxFolder d4After) && d4After.ParentId == BoxFolder.RootId, Is.True);
        }

        [Test]
        public void Directory_capacity_limit_and_contracts_enforced()
        {
            var dir = new CreatureBoxDirectory();
            for (int i = 0; i < BoxFolder.MaxFolders; i++)
            {
                Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "F_" + i, out _), Is.True);
            }

            Assert.That(dir.TryCreateFolder(BoxFolder.RootId, "Overflow", out _), Is.False);
            Assert.Throws<ContractException>(() => dir.FolderOf(0));
            Assert.Throws<ContractException>(() => dir.TryMoveCreature(0, BoxFolder.RootId));
            Assert.Throws<ContractException>(() => dir.PathTo(9999));
            Assert.Throws<ContractException>(() => new BoxFolder(0, 0, "Bad"));
            Assert.Throws<ContractException>(() => new BoxFolder(1, 1, "SelfParent"));
            Assert.Throws<ContractException>(() => new BoxFolder(1, 0, "bad/slash"));
        }

        [Test]
        public void LobbySave_v26_roundtrips_creature_box_and_migrates_v25()
        {
            var prog = TestProgression();
            var save = new LobbySave();
            OwnedCreature c1 = save.Add("sun_cub", VesselKind.TalismanCard, prog.XpThreshold(15));
            OwnedCreature c2 = save.Add("moon_pup", VesselKind.GlassBead, prog.XpThreshold(20));

            Assert.That(save.CreatureBox.TryCreateFolder(BoxFolder.RootId, "主戰", out BoxFolder mainF), Is.True);
            Assert.That(save.CreatureBox.TryCreateFolder(mainF.Id, "火系", out BoxFolder fireF), Is.True);
            Assert.That(save.CreatureBox.MoveCreatures(new[] { c1.InstanceId, c2.InstanceId }, fireF.Id), Is.EqualTo(2));

            LobbySave cloned = save.Clone();
            Assert.That(cloned.CreatureBox.Folders.Count, Is.EqualTo(2));
            Assert.That(cloned.CreatureBox.FolderOf(c2.InstanceId), Is.EqualTo(fireF.Id));
            Assert.That(cloned.CreatureBox.TryMoveCreature(c2.InstanceId, BoxFolder.RootId), Is.True);
            Assert.That(save.CreatureBox.FolderOf(c2.InstanceId), Is.EqualTo(fireF.Id), "Clone must be independent");

            string json = save.ToJson();
            LobbySave reloaded = LobbySave.FromJson(json, prog, _ => CreatureStage.Juvenile);
            Assert.That(reloaded.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            Assert.That(reloaded.CreatureBox.Folders.Count, Is.EqualTo(2));
            Assert.That(reloaded.CreatureBox.FormatPath(fireF.Id), Is.EqualTo("/主戰/火系"));
            Assert.That(reloaded.CreatureBox.FolderOf(c1.InstanceId), Is.EqualTo(fireF.Id));
            Assert.That(reloaded.CreatureBox.FolderOf(c2.InstanceId), Is.EqualTo(fireF.Id));

            // v25 migration loads empty folders cleanly.
            string v25Json = new LobbySave().ToJson().Replace("\"version\": " + LobbySave.FormatVersion, "\"version\": 25");
            LobbySave migrated = LobbySave.FromJson(v25Json, prog, _ => CreatureStage.Juvenile);
            Assert.That(migrated.LoadedFormatVersion, Is.EqualTo(25));
            Assert.That(migrated.CreatureBox.Folders.Count, Is.EqualTo(0));

            // Malformed v26 JSON checks.
            string missingParent = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":0}]," +
                "\"box_next_folder_id\":2,\"box_folders\":[{\"id\":1,\"parent_id\":99,\"name\":\"Orphan\"}],\"box_assignments\":[]}";
            Assert.Throws<InvalidDataException>(() => LobbySave.FromJson(missingParent, prog, _ => CreatureStage.Juvenile));

            string badAssign = "{\"version\":" + LobbySave.FormatVersion +
                ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":0}]," +
                "\"box_next_folder_id\":1,\"box_folders\":[],\"box_assignments\":[{\"instance_id\":1,\"folder_id\":5}]}";
            Assert.Throws<InvalidDataException>(() => LobbySave.FromJson(badAssign, prog, _ => CreatureStage.Juvenile));
        }

        [Test]
        public void Query_supports_folders_smart_folders_filters_keywords_and_all_sort_keys()
        {
            var prog = TestProgression();
            var save = new LobbySave();
            var affix = new CreatureAffix(CreatureAffixCategory.Weapon, 3, null,
                new[] { new CreatureAffixEffect(EffectType.CritRateMod, false, default, 8) });

            OwnedCreature a = save.Add("alpha_fox", VesselKind.TalismanCard, prog.XpThreshold(40), "n1", Habit.Tolerant, null, null, affix);
            OwnedCreature b = save.Add("beta_turtle", VesselKind.GlassBead, prog.XpThreshold(15));
            OwnedCreature c = save.Add("gamma_owl", VesselKind.MagicCube, prog.XpThreshold(28));
            save.SetParty(new[] { a.InstanceId });
            save.SetPartners(new[] { new PartnerPair(a.InstanceId, b.InstanceId) });

            save.CreatureBox.TryCreateFolder(BoxFolder.RootId, "TeamA", out BoxFolder fA);
            save.CreatureBox.TryCreateFolder(fA.Id, "SubA", out BoxFolder fSub);
            save.CreatureBox.TryMoveCreature(a.InstanceId, fA.Id);
            save.CreatureBox.TryMoveCreature(c.InstanceId, fSub.Id);

            CreatureBoxSpeciesMeta Meta(string sid) => sid switch
            {
                "alpha_fox" => new CreatureBoxSpeciesMeta("烈焰狐", "line_fox", CreatureStage.Adult, Element.Fire,
                    (1u << (int)Element.Fire) | (1u << (int)Element.Light), 600, "火 熾焰突擊"),
                "beta_turtle" => new CreatureBoxSpeciesMeta("玄武龜", "line_turtle", CreatureStage.Juvenile, Element.Water,
                    1u << (int)Element.Water, 320, "水 硬化護甲"),
                _ => new CreatureBoxSpeciesMeta("風鳴梟", "line_owl", CreatureStage.Adolescent, Element.Wind,
                    1u << (int)Element.Wind, 480, "風 疾風羽翼"),
            };

            List<CreatureBoxItem> all = CreatureBoxQuery.BuildItems(save, prog, Meta, "/", v => v switch
            {
                VesselKind.TalismanCard => "符籙卡片",
                VesselKind.GlassBead => "琉璃珠",
                _ => "魔術方塊",
            });
            Assert.That(all.Count, Is.EqualTo(3));

            List<CreatureBoxItem> vesselKwHits = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.All, keyword: "琉璃珠"));
            Assert.That(vesselKwHits.Count, Is.EqualTo(1));
            Assert.That(vesselKwHits[0].Creature.InstanceId, Is.EqualTo(b.InstanceId));

            // Folder direct vs recursive subtree.
            List<CreatureBoxItem> direct = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.None, fA.Id, includeSubfolders: false, searchEntireBox: false));
            Assert.That(direct.Count, Is.EqualTo(1));
            Assert.That(direct[0].Creature.InstanceId, Is.EqualTo(a.InstanceId));

            List<CreatureBoxItem> subtree = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.None, fA.Id, includeSubfolders: true, searchEntireBox: false));
            Assert.That(subtree.Count, Is.EqualTo(2));

            // Smart folders.
            Assert.That(CreatureBoxQuery.Execute(all, save.CreatureBox, new CreatureBoxFilter(BoxSmartFolder.Party)).Count, Is.EqualTo(1));
            Assert.That(CreatureBoxQuery.Execute(all, save.CreatureBox, new CreatureBoxFilter(BoxSmartFolder.Partners)).Count, Is.EqualTo(1));
            Assert.That(CreatureBoxQuery.Execute(all, save.CreatureBox, new CreatureBoxFilter(BoxSmartFolder.Affixed)).Count, Is.EqualTo(1));
            Assert.That(CreatureBoxQuery.Execute(all, save.CreatureBox, new CreatureBoxFilter(BoxSmartFolder.Uncategorized)).Count, Is.EqualTo(1));

            // Secondary element & multi-token keyword search.
            List<CreatureBoxItem> lightHits = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.All, element: Element.Light));
            Assert.That(lightHits.Count, Is.EqualTo(1));
            Assert.That(lightHits[0].Creature.InstanceId, Is.EqualTo(a.InstanceId));

            List<CreatureBoxItem> kwHits = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.All, keyword: "疾風 SubA"));
            Assert.That(kwHits.Count, Is.EqualTo(1));
            Assert.That(kwHits[0].Creature.InstanceId, Is.EqualTo(c.InstanceId));

            // Every sort key executes cleanly in both directions.
            foreach (BoxSortKey key in Enum.GetValues(typeof(BoxSortKey)))
            {
                List<CreatureBoxItem> asc = CreatureBoxQuery.Execute(all, save.CreatureBox,
                    new CreatureBoxFilter(BoxSmartFolder.All, sortBy: key, descending: false));
                List<CreatureBoxItem> desc = CreatureBoxQuery.Execute(all, save.CreatureBox,
                    new CreatureBoxFilter(BoxSmartFolder.All, sortBy: key, descending: true));
                Assert.That(asc.Count, Is.EqualTo(3));
                Assert.That(desc.Count, Is.EqualTo(3));
            }

            List<CreatureBoxItem> byLvDesc = CreatureBoxQuery.Execute(all, save.CreatureBox,
                new CreatureBoxFilter(BoxSmartFolder.All, sortBy: BoxSortKey.Level, descending: true));
            Assert.That(byLvDesc[0].Level, Is.EqualTo(40));
            Assert.That(byLvDesc[1].Level, Is.EqualTo(28));
            Assert.That(byLvDesc[2].Level, Is.EqualTo(15));
        }

        [Test]
        public void AutoLoadout_with_allowed_creature_subset_restricts_party_and_partners_to_folder()
        {
            var save = new LobbySave();
            var rel = new FakeRelations();
            var sp = new FakeSpecies();
            sp.Add("sp_a", CreatureStage.Adult);
            sp.Add("sp_b", CreatureStage.Juvenile);
            sp.Add("sp_c", CreatureStage.Adult);
            rel.Connect("sp_a", "sp_b");

            OwnedCreature outside = save.Add("sp_c", VesselKind.TalismanCard, 0);
            OwnedCreature in1 = save.Add("sp_a", VesselKind.TalismanCard, 0);
            OwnedCreature in2 = save.Add("sp_b", VesselKind.GlassBead, 0);

            var allowed = new[] { in1.InstanceId, in2.InstanceId };
            var catalog = new CraftCatalog("[]", "[]");
            PlayerAutoLoadoutResult res = PlayerAutoLoadoutRules.TryApply(
                save,
                777UL,
                catalog,
                rel,
                sp,
                unlockedSubsPerMain: 2,
                options: PlayerAutoLoadoutOptions.PartyAndPartnersOnly,
                allowedCreatureIds: allowed);

            Assert.That(res.Applied, Is.True);
            Assert.That(save.Party, Has.No.Member(outside.InstanceId));
            foreach (int pid in save.Party)
            {
                Assert.That(allowed, Has.Member(pid));
            }
            foreach (PartnerPair pair in save.Partners)
            {
                Assert.That(allowed, Has.Member(pair.MainInstanceId));
                Assert.That(allowed, Has.Member(pair.SubInstanceId));
            }

            // Empty allowed subset fails cleanly without touching save.
            LobbySave before = save.Clone();
            PlayerAutoLoadoutResult emptyRes = PlayerAutoLoadoutRules.TryApply(
                save,
                777UL,
                catalog,
                rel,
                sp,
                unlockedSubsPerMain: 2,
                options: PlayerAutoLoadoutOptions.PartyAndPartnersOnly,
                allowedCreatureIds: Array.Empty<int>());
            Assert.That(emptyRes.Applied, Is.False);
            Assert.That(save.ToJson(), Is.EqualTo(before.ToJson()));
        }
    }
}
