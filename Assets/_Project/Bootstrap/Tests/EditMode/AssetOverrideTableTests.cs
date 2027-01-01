using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class AssetOverrideTableTests
    {
        private AssetOverrideTable _table;
        private readonly List<Object> _owned = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            _table = ScriptableObject.CreateInstance<AssetOverrideTable>();
            _owned.Add(_table);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] != null)
                {
                    Object.DestroyImmediate(_owned[i]);
                }
            }

            _owned.Clear();
        }

        private GameObject MakeDummyPrefab(string name)
        {
            var go = new GameObject(name);
            _owned.Add(go);
            return go;
        }

        [Test]
        public void EntryConstructor_RejectsInvalidPreconditions()
        {
            GameObject prefab = MakeDummyPrefab("p");
            Assert.Throws<ContractException>(() =>
                new AssetOverrideEntry(AssetDomain.FloraRocks, "", "any", "any", 0, prefab, 1f, 1f, 0f));
            Assert.Throws<ContractException>(() =>
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Broadleaf", "any", "any", -1, prefab, 1f, 1f, 0f));
            Assert.Throws<ContractException>(() =>
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Broadleaf", "any", "any", 0, prefab, -1f, 1f, 0f));
            Assert.Throws<ContractException>(() =>
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Broadleaf", "any", "any", 0, prefab, 1f, -0.1f, 0f));
        }

        [Test]
        public void TryResolve_RejectsNegativeLodLevel()
        {
            Assert.Throws<ContractException>(() =>
                _table.TryResolve(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", -1, out _));
        }

        [Test]
        public void TryResolve_FollowsFourTierPriorityOrder()
        {
            GameObject exact = MakeDummyPrefab("exact");
            GameObject regionOnly = MakeDummyPrefab("regionOnly");
            GameObject eraOnly = MakeDummyPrefab("eraOnly");
            GameObject anyAny = MakeDummyPrefab("anyAny");

            _table.SetEntries(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.Settlements, "GuildHall", "any", "any", 0, anyAny, 5f, 3f, 0f),
                new AssetOverrideEntry(AssetDomain.Settlements, "GuildHall", "any", "Medieval/Fantasy", 0, eraOnly, 5f, 3f, 0f),
                new AssetOverrideEntry(AssetDomain.Settlements, "GuildHall", "ArchRegion.Verdant", "any", 0, regionOnly, 5f, 3f, 0f),
                new AssetOverrideEntry(AssetDomain.Settlements, "GuildHall", "Verdant", "Medieval", 0, exact, 5f, 3f, 0f),
            });

            Assert.That(_table.TryResolve(AssetDomain.Settlements, "GuildHall", "Verdant", "Medieval", 0, out AssetOverrideEntry hit), Is.True);
            Assert.That(hit.prefab, Is.SameAs(exact));

            Assert.That(_table.TryResolve(AssetDomain.Settlements, "GuildHall", "Verdant", "Future", 0, out hit), Is.True);
            Assert.That(hit.prefab, Is.SameAs(regionOnly));

            Assert.That(_table.TryResolve(AssetDomain.Settlements, "GuildHall", "Ice", "Fantasy", 0, out hit), Is.True);
            Assert.That(hit.prefab, Is.SameAs(eraOnly));

            Assert.That(_table.TryResolve(AssetDomain.Settlements, "GuildHall", "Ice", "Future", 0, out hit), Is.True);
            Assert.That(hit.prefab, Is.SameAs(anyAny));
        }

        [Test]
        public void TryResolve_DoesNotLeakMismatchedRegionOrLod()
        {
            GameObject iceOnly = MakeDummyPrefab("iceOnly");
            _table.SetEntries(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Conifer", "Ice", "any", 0, iceOnly, 7f, 2f, 0f),
            });

            Assert.That(_table.TryResolve(AssetDomain.FloraRocks, "Conifer", "Lava", "any", 0, out _), Is.False);
            Assert.That(_table.TryResolve(AssetDomain.FloraRocks, "Conifer", "Ice", "any", 1, out _), Is.False);
            Assert.That(_table.TryResolve(AssetDomain.FloraRocks, "Conifer", "Ice", "any", 0, out AssetOverrideEntry hit), Is.True);
            Assert.That(hit.prefab, Is.SameAs(iceOnly));
        }

        [Test]
        public void TryResolveVariant_IsDeterministicAndCoversMultipleVariants()
        {
            GameObject oak = MakeDummyPrefab("oak");
            GameObject banyan = MakeDummyPrefab("banyan");
            _table.SetEntries(new List<AssetOverrideEntry>
            {
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", 0, oak, 7f, 3f, 0f),
                new AssetOverrideEntry(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", 0, banyan, 7f, 3f, 0f),
            });

            Assert.That(_table.TryResolveVariant(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", 0, 0u, out AssetOverrideEntry a), Is.True);
            Assert.That(_table.TryResolveVariant(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", 0, 0u, out AssetOverrideEntry a2), Is.True);
            Assert.That(_table.TryResolveVariant(AssetDomain.FloraRocks, "Broadleaf", "Verdant", "any", 0, 1u, out AssetOverrideEntry b), Is.True);

            Assert.That(a.prefab, Is.SameAs(a2.prefab));
            Assert.That(a.prefab, Is.Not.SameAs(b.prefab));
        }

        [Test]
        public void InstantiateVisual_StripsCollidersScalesGroundsAndPicksStage()
        {
            GameObject prefab = MakeDummyPrefab("crop_prefab");
            prefab.AddComponent<BoxCollider>();
            GameObject sprout = new GameObject("Stage_Sprout");
            sprout.transform.SetParent(prefab.transform, false);
            GameObject mature = new GameObject("Stage_Mature");
            mature.transform.SetParent(prefab.transform, false);
            mature.AddComponent<SphereCollider>();

            GameObject parent = MakeDummyPrefab("parent");
            var entry = new AssetOverrideEntry(AssetDomain.Crops, "crop_star_wheat", "any", "any", 0, prefab, 2f, 0.5f, -0.25f);

            GameObject visual = AssetOverrideTable.InstantiateVisual(entry, parent.transform, "Mesh", 4f, 0f, "Stage_Mature");
            _owned.Add(visual);

            Assert.That(visual.name, Is.EqualTo("Mesh"));
            Assert.That(visual.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            Assert.That(visual.transform.localScale.y, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(visual.transform.localPosition.y, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(visual.transform.Find("Stage_Sprout").gameObject.activeSelf, Is.False);
            Assert.That(visual.transform.Find("Stage_Mature").gameObject.activeSelf, Is.True);
        }

        [Test]
        public void Builder_IndexesAllSixDeliveredWorldPropDomains()
        {
            AssetOverrideTable built = AssetOverrideTableBuilder.Build();
            Assert.That(built, Is.Not.Null);
            // >= 67 delivered baseline; modular landmark kits append cleanly.
            Assert.That(built.Entries.Count, Is.GreaterThanOrEqualTo(67));

            var domains = new HashSet<AssetDomain>();
            int lod1Count = 0;
            for (int i = 0; i < built.Entries.Count; i++)
            {
                AssetOverrideEntry e = built.Entries[i];
                domains.Add(e.domain);
                if (e.lodLevel == 1) lod1Count++;
                Assert.That(e.prefab, Is.Not.Null, $"Entry {e.domain}/{e.key} missing prefab");
                Assert.That(e.naturalHeightM, Is.GreaterThan(0f), $"Entry {e.domain}/{e.key} has zero height");
            }

            Assert.That(domains.Contains(AssetDomain.FloraRocks), Is.True);
            Assert.That(domains.Contains(AssetDomain.DungeonWalls), Is.True);
            Assert.That(domains.Contains(AssetDomain.Landmarks), Is.True);
            Assert.That(domains.Contains(AssetDomain.Gear), Is.True);
            Assert.That(domains.Contains(AssetDomain.Crops), Is.True);
            Assert.That(domains.Contains(AssetDomain.Settlements), Is.True);
            Assert.That(lod1Count, Is.GreaterThan(0), "Expected delivered _lod1.glb variants to be indexed");
        }

        [Test]
        public void DungeonWallKitAdapter_SpawnsModularGlbWallsAndFallsBackWhenNull()
        {
            AssetOverrideTable built = AssetOverrideTableBuilder.Build();
            var config = new PlanetConfig(640f, 12345UL);
            RoomDungeon dungeon = RoomDungeonPlanner.Generate(12345UL, "laboratory", PlanetSize.Moon, new[] { "swift" });
            RoomDungeonGeometry geometry = RoomDungeonGeometry.Build(dungeon, config.Radius, new float3(0f, 1f, 0f));
            GameObject parent = MakeDummyPrefab("DungeonParent");
            var owned = new List<Object>();

            Assert.That(DungeonDressing.TryInstantiateWallKit(geometry, "laboratory", config, _ => 0f, parent.transform, null, owned),
                Is.False);

            Assert.That(DungeonDressing.TryInstantiateWallKit(geometry, "laboratory", config, _ => 0f, parent.transform, built, owned),
                Is.True);
            Assert.That(parent.transform.childCount, Is.EqualTo(1));
            Transform kitRoot = parent.transform.GetChild(0);
            Assert.That(kitRoot.childCount, Is.GreaterThan(0));
            Assert.That(kitRoot.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            foreach (Object o in owned)
            {
                if (o != null) _owned.Add(o);
            }
        }

        [Test]
        public void GearMount_UsesGlbOverrideForAllSevenSlotsAndFallsBackWhenNull()
        {
            AssetOverrideTable built = AssetOverrideTableBuilder.Build();
            GameObject modelRoot = MakeDummyPrefab("ModelRoot");
            GameObject gearRoot = MakeDummyPrefab("GearRoot");
            var ownedMeshes = new List<Mesh>();
            var mix = new ArchMix(ArchRegion.Verdant, ArchEra.Mercantile, 0f, 0f, 0f);
            GearLookSpec spec = GearLooks.Sample(GearKind.Sword, GearContext.Combat, ArchRegion.Verdant, ArchEra.Mercantile, mix, 42UL);

            string[] slots =
            {
                EquipmentSlots.MainHand, EquipmentSlots.OffHand, EquipmentSlots.Head,
                EquipmentSlots.Upper, EquipmentSlots.Hands, EquipmentSlots.Lower, EquipmentSlots.Accessory,
            };

            foreach (string slot in slots)
            {
                GameObject go = CreatureGearAttachments.Mount(modelRoot.transform, gearRoot.transform, spec, null,
                    Vector3.zero, Quaternion.identity, Vector3.one, null, ownedMeshes, built, slot);
                _owned.Add(go);
                Assert.That(go, Is.Not.Null, $"Slot {slot} failed to mount GLB override");
                Assert.That(go.name, Is.EqualTo("Gear_" + slot));
                Assert.That(go.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            }

            Assert.That(ownedMeshes.Count, Is.EqualTo(0), "GLB overrides should not allocate procedural GearMeshes");

            // Fallback path when provider is null allocates procedural mesh.
            GameObject fallback = CreatureGearAttachments.Mount(modelRoot.transform, gearRoot.transform, spec, null,
                Vector3.zero, Quaternion.identity, Vector3.one, null, ownedMeshes, null, EquipmentSlots.MainHand);
            _owned.Add(fallback);
            Assert.That(ownedMeshes.Count, Is.EqualTo(1));
            foreach (Mesh m in ownedMeshes) _owned.Add(m);
        }

        [Test]
        public void BuiltTable_ResolvesEraAndTraditionOverridesAndHasCleanGeometryEntries()
        {
            AssetOverrideTable built = AssetOverrideTableBuilder.Build();
            // >= 67 delivered baseline; modular landmark kits append cleanly.
            Assert.That(built.Entries.Count, Is.GreaterThanOrEqualTo(67));
            Assert.That(AssetOverrideTableBuilder.IsSolidBlobCanopyGlb(
                "Assets/_Project/Art/WorldProps/flora_rocks/bush_flowering_cluster.glb"), Is.True);
            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "Shrub", "Verdant", AssetOverrideTable.AnyHint, 0, out _), Is.False);
            for (int i = 0; i < built.Entries.Count; i++)
            {
                string path = UnityEditor.AssetDatabase.GetAssetPath(built.Entries[i].prefab);
                Assert.That(AssetOverrideTableBuilder.HasEmbeddedGlbImages(path), Is.False,
                    $"Legacy UV-projected image GLB should be excluded: {path}");
                Assert.That(AssetOverrideTableBuilder.IsSolidBlobCanopyGlb(path), Is.False,
                    $"Solid-blob-canopy GLB should be excluded: {path}");
            }

            Assert.That(built.TryResolve(AssetDomain.Landmarks, "Stargate", "Verdant", "Ancient", 0, out AssetOverrideEntry stargate), Is.True);
            Assert.That(stargate.regionHint, Is.EqualTo(AssetOverrideTable.AnyHint));
            Assert.That(stargate.eraHint, Is.EqualTo("Ancient"));
            Assert.That(built.TryResolve(AssetDomain.Landmarks, "Stargate", "Verdant", "Future", 0, out _), Is.False);

            Assert.That(built.TryResolve(AssetDomain.Landmarks, "SkyshipWreck", "Storm", "Steampunk", 0, out AssetOverrideEntry wreck), Is.True);
            Assert.That(wreck.regionHint, Is.EqualTo(AssetOverrideTable.AnyHint));
            Assert.That(wreck.eraHint, Is.EqualTo("Steampunk"));

            Assert.That(built.TryResolve(AssetDomain.Landmarks, "Observatory", "Metropolis", "Future", 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.Landmarks, "SunAltar", "Radiant", "Agrarian", 0, out _), Is.True);

            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "Baobab", "Gale", AssetOverrideTable.AnyHint, 0, out _), Is.False);
            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "CaneClump", "Ocean", AssetOverrideTable.AnyHint, 0, out _), Is.True);

            // AG-01 modular flora/rocks keys
            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "flora_tree_broadleaf_Trunk", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "flora_tree_broadleaf_Canopy", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.FloraRocks, "rock_tor", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);

            // AG-02 era-specific settlements
            Assert.That(built.TryResolve(AssetDomain.Settlements, "GuildHall", AssetOverrideTable.AnyHint, "Steampunk", 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.Settlements, "GuildHall", AssetOverrideTable.AnyHint, "Future", 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.Settlements, "GuildHall", AssetOverrideTable.AnyHint, "Wasteland", 0, out _), Is.True);

            // AG-03 modular weapon parts
            Assert.That(built.TryResolve(AssetDomain.Gear, "Sword_Grip", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.Gear, "Sword_Guard", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);
            Assert.That(built.TryResolve(AssetDomain.Gear, "Sword_Head", AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _), Is.True);

            // AG-04 FieldForm vehicle aliases
            foreach (string formKey in new[] { "Wagon", "Sled", "MineCart", "SteamCar", "Skiff", "Balloon" })
            {
                Assert.That(built.TryResolve(AssetDomain.Vehicles, formKey, AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _),
                    Is.True, $"Missing AG-04 vehicle alias {formKey}");
            }

            // AG-05 props furniture runtime keys
            foreach (string propKey in new[] { "props.Table", "props.Forge", "props.Lantern", "props.Barrel" })
            {
                Assert.That(built.TryResolve(AssetDomain.Settlements, propKey, AssetOverrideTable.AnyHint, AssetOverrideTable.AnyHint, 0, out _),
                    Is.True, $"Missing AG-05 prop key {propKey}");
            }
        }
    }
}
