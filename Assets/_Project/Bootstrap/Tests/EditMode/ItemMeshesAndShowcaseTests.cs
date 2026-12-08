using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class ItemMeshesAndShowcaseTests
    {
        private readonly List<Object> _toDestroy = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _toDestroy.Count - 1; i >= 0; i--)
            {
                if (_toDestroy[i] != null)
                {
                    Object.DestroyImmediate(_toDestroy[i]);
                }
            }
            _toDestroy.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) _toDestroy.Add(obj);
            return obj;
        }

        private static void AssertValidVertexColoredMesh(Mesh mesh, string label)
        {
            Assert.That(mesh, Is.Not.Null, label);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0), $"{label} vertexCount");
            Assert.That(mesh.triangles.Length, Is.GreaterThan(0), $"{label} triangles");
            Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount), $"{label} vertex colors");
        }

        [Test]
        public void ItemMeshes_builds_deterministic_non_empty_meshes_for_all_item_categories()
        {
            foreach (VesselKind kind in (VesselKind[])Enum.GetValues(typeof(VesselKind)))
            {
                Mesh m1 = Track(ItemMeshes.BuildVessel(kind, Element.Fire, 2));
                Mesh m2 = Track(ItemMeshes.BuildVessel(kind, Element.Fire, 2));
                AssertValidVertexColoredMesh(m1, $"Vessel.{kind}");
                Assert.That(m2.vertexCount, Is.EqualTo(m1.vertexCount));
                Assert.That(m2.triangles.Length, Is.EqualTo(m1.triangles.Length));
            }

            var effect = new FoodEffectSpec(40, 20, 0, false, 0, 0, 0, 0);
            foreach (CookingMethod method in (CookingMethod[])Enum.GetValues(typeof(CookingMethod)))
            {
                var food = new FoodItemSpec($"dish_{method}", method, FoodTarget.PlayerAndParty, Element.Light, 2, effect);
                Mesh dish = Track(ItemMeshes.BuildDish(food));
                AssertValidVertexColoredMesh(dish, $"Dish.{method}");
            }

            var dubious = new FoodItemSpec("dubious_food", null, FoodTarget.Party, Element.Shadow, 1, effect);
            AssertValidVertexColoredMesh(Track(ItemMeshes.BuildDish(dubious)), "Dish.Dubious");

            foreach (IngredientCategory cat in (IngredientCategory[])Enum.GetValues(typeof(IngredientCategory)))
            {
                var raw = new IngredientSpec($"raw_{cat}", cat, FoodAcquisitionMethod.ForageBerries, Element.Wood, 1, 10);
                var processed = new IngredientSpec(
                    $"proc_{cat}",
                    cat,
                    FoodAcquisitionMethod.ForageBerries,
                    Element.Wood,
                    2,
                    20,
                    CuisineTraits.FromCategory(cat, 20),
                    isProcessed: true);
                AssertValidVertexColoredMesh(Track(ItemMeshes.BuildIngredient(raw)), $"Ingredient.Raw.{cat}");
                AssertValidVertexColoredMesh(Track(ItemMeshes.BuildIngredient(processed)), $"Ingredient.Processed.{cat}");
            }

            CraftCatalog catalog = CraftJournal.LoadCatalog();
            Assert.That(catalog.Items.Count, Is.GreaterThan(0));
            foreach (CraftItem item in catalog.Items)
            {
                AssertValidVertexColoredMesh(Track(ItemMeshes.BuildCraftItem(item)), $"CraftItem.{item.Id}");
            }

            foreach (Element elem in new[] { Element.Fire, Element.Water, Element.Wood, Element.Light, Element.Shadow })
            {
                for (int tier = 1; tier <= 3; tier++)
                {
                    AssertValidVertexColoredMesh(
                        Track(ItemMeshes.BuildElementalMaterial(new MaterialKey(elem, tier))),
                        $"ElementalMat.{elem}.T{tier}");
                }
            }

            AssertValidVertexColoredMesh(Track(ItemMeshes.BuildEgg("egg_starter_sun", ready: false, Element.Light)), "Egg.Unready");
            AssertValidVertexColoredMesh(Track(ItemMeshes.BuildEgg("egg_starter_sun", ready: true, Element.Light)), "Egg.Ready");

            Mesh h1 = Track(ItemMeshes.BuildHarvestBundle(12345UL));
            Mesh h2 = Track(ItemMeshes.BuildHarvestBundle(12345UL));
            AssertValidVertexColoredMesh(h1, "HarvestBundle");
            Assert.That(h2.vertexCount, Is.EqualTo(h1.vertexCount));
            Assert.That(h2.triangles.Length, Is.EqualTo(h1.triangles.Length));
        }

        [Test]
        public void Character_id_aliases_resolve_in_model_and_portrait_tables()
        {
            Assert.That(CharacterModelTable.CanonicalAssetId("ye_chengxi"), Is.EqualTo("chr_yeh_chengxi"));
            Assert.That(CharacterModelTable.CanonicalAssetId("luo_en"), Is.EqualTo("chr_roen"));
            Assert.That(CharacterModelTable.CanonicalAssetId("yumori_sumiha"), Is.EqualTo("chr_amemori_sumiha"));
            Assert.That(CharacterModelTable.CanonicalAssetId("chr_roen"), Is.EqualTo("chr_roen"));

            var modelTable = Track(ScriptableObject.CreateInstance<CharacterModelTable>());
            var portraitTable = Track(ScriptableObject.CreateInstance<ConceptPortraitTable>());
            var prefabA = Track(new GameObject("PrefYe"));
            var prefabB = Track(new GameObject("PrefLuo"));
            var prefabC = Track(new GameObject("PrefYumori"));
            var texA = Track(new Texture2D(8, 8));
            var texB = Track(new Texture2D(8, 8));
            var texC = Track(new Texture2D(8, 8));

            modelTable.SetEntries(new List<CharacterModelEntry>
            {
                new CharacterModelEntry("chr_yeh_chengxi", "葉澄曦", prefabA, null, true, "t1"),
                new CharacterModelEntry("chr_roen", "羅恩", prefabB, null, true, "t2"),
                new CharacterModelEntry("chr_amemori_sumiha", "雨森澄羽", prefabC, null, true, "t3"),
            });
            portraitTable.SetEntries(new List<CharacterPortraitEntry>
            {
                new CharacterPortraitEntry("chr_yeh_chengxi", texA),
                new CharacterPortraitEntry("chr_roen", texB),
                new CharacterPortraitEntry("chr_amemori_sumiha", texC),
            }, null);

            Assert.That(modelTable.TryFind("ye_chengxi", out CharacterModelEntry e1), Is.True);
            Assert.That(e1.prefab, Is.SameAs(prefabA));
            Assert.That(modelTable.TryFind("luo_en", out CharacterModelEntry e2), Is.True);
            Assert.That(e2.prefab, Is.SameAs(prefabB));
            Assert.That(modelTable.TryFind("yumori_sumiha", out CharacterModelEntry e3), Is.True);
            Assert.That(e3.prefab, Is.SameAs(prefabC));

            Assert.That(portraitTable.FindCharacter("ye_chengxi"), Is.SameAs(texA));
            Assert.That(portraitTable.FindCharacter("luo_en"), Is.SameAs(texB));
            Assert.That(portraitTable.FindCharacter("yumori_sumiha"), Is.SameAs(texC));
        }

        [Test]
        public void PreviewThumbnailStudio_caches_non_null_thumbnails_for_all_visual_kinds()
        {
            Shader toon = Shader.Find("Cosmimera/ToonOutlined");
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            var charTable = Track(ScriptableObject.CreateInstance<CharacterModelTable>());
            var charPref = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            charTable.SetEntries(new List<CharacterModelEntry>
            {
                new CharacterModelEntry("chr_yeh_chengxi", "葉澄曦", charPref, null, true, "t1"),
            });

            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            Assert.That(db, Is.Not.Null);
            CreatureDef starter = null;
            foreach (GameDef def in db.All)
            {
                if (def is CreatureDef c && c.Stage == CreatureStage.Juvenile)
                {
                    starter = c;
                    break;
                }
            }
            Assert.That(starter, Is.Not.Null);

            CraftCatalog catalog = CraftJournal.LoadCatalog();
            CraftItem firstCraft = catalog.Items[0];
            var food = new FoodItemSpec(
                "test_dish",
                CookingMethod.StirFry,
                FoodTarget.PlayerAndParty,
                Element.Fire,
                1,
                new FoodEffectSpec(30, 15, 0, false, 0, 0, 0, 0));
            var ing = new IngredientSpec("test_ing", IngredientCategory.BerryHerb, FoodAcquisitionMethod.ForageBerries, Element.Wood, 1, 10);
            var blueprint = new HomesteadBlueprintSpec("camp_hub", BuildingKind.House, "營地", 6f, 6f, 1);

            using (var studio = new PreviewThumbnailStudio(toon, scenery, charTable, null, null))
            {
                Texture2D ch1 = studio.GetCharacter("ye_chengxi");
                Texture2D ch2 = studio.GetCharacter("ye_chengxi");
                Assert.That(ch1, Is.Not.Null);
                Assert.That(ch2, Is.SameAs(ch1));

                Texture2D cr1 = studio.GetCreature(starter);
                Texture2D cr2 = studio.GetCreature(starter);
                Assert.That(cr1, Is.Not.Null);
                Assert.That(cr2, Is.SameAs(cr1));

                Assert.That(studio.GetCraftItem(firstCraft), Is.Not.Null);
                Assert.That(studio.GetVessel(VesselKind.GlassBead, Element.Water, 1), Is.Not.Null);
                Assert.That(studio.GetFood(food), Is.Not.Null);
                Assert.That(studio.GetIngredient(ing), Is.Not.Null);
                Assert.That(studio.GetElementalMaterial(new MaterialKey(Element.Fire, 2)), Is.Not.Null);
                Assert.That(studio.GetEgg("egg_starter_sun", ready: true, Element.Light), Is.Not.Null);
                Assert.That(studio.GetBuilding(blueprint, ArchRegion.Verdant, ArchEra.Mercantile), Is.Not.Null);
                Assert.That(studio.GetEverydayObject("lantern_post", ArchRegion.Verdant, ArchEra.Mercantile), Is.Not.Null);
            }
        }

        [Test]
        public void ModelShowcaseStage_supports_three_characters_and_three_starters_with_click_selection()
        {
            Shader toon = Shader.Find("Cosmimera/ToonOutlined");
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");

            var charTable = Track(ScriptableObject.CreateInstance<CharacterModelTable>());
            var prefA = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            var prefB = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            var prefC = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            charTable.SetEntries(new List<CharacterModelEntry>
            {
                new CharacterModelEntry("chr_yeh_chengxi", "葉澄曦", prefA, null, true, "t1"),
                new CharacterModelEntry("chr_roen", "羅恩", prefB, null, true, "t2"),
                new CharacterModelEntry("chr_amemori_sumiha", "雨森澄羽", prefC, null, true, "t3"),
            });

            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            Assert.That(db, Is.Not.Null);
            var starters = new List<CreatureDef>(3);
            foreach (GameDef def in db.All)
            {
                if (def is CreatureDef c && c.Stage == CreatureStage.Juvenile
                    && (c.LineId == "starter_sun_line" || c.LineId == "starter_moon_line" || c.LineId == "starter_star_line"))
                {
                    starters.Add(c);
                }
            }
            Assert.That(starters.Count, Is.EqualTo(3));

            using (var stage = new ModelShowcaseStage(toon, scenery, null))
            {
                stage.SetupCharacters(charTable, new[] { "ye_chengxi", "luo_en", "yumori_sumiha" });
                Assert.That(stage.SlotCount, Is.EqualTo(3));
                Assert.That(stage.Texture, Is.Not.Null);

                stage.SelectIndex(1);
                Assert.That(stage.SelectedIndex, Is.EqualTo(1));
                stage.SetHoveredIndex(2);
                Assert.That(stage.HoveredIndex, Is.EqualTo(2));
                stage.RotateSelected(45f);
                stage.Tick(0.016f);

                int centerHit = stage.PickSlotAtViewport(0.5f, 0.45f);
                Assert.That(centerHit, Is.GreaterThanOrEqualTo(0));
                Assert.That(centerHit, Is.LessThan(3));

                stage.SetupStarters(starters);
                Assert.That(stage.SlotCount, Is.EqualTo(3));
                stage.SelectIndex(2);
                Assert.That(stage.SelectedIndex, Is.EqualTo(2));
                stage.Tick(0.016f);

                int starterHit = stage.PickSlotAtViewport(0.5f, 0.35f);
                Assert.That(starterHit, Is.GreaterThanOrEqualTo(0));
                Assert.That(starterHit, Is.LessThan(3));
            }
        }

        [Test]
        public void Overlay_and_handbook_visual_and_dialogue_builders_render_without_error()
        {
            Shader toon = Shader.Find("Cosmimera/ToonOutlined");
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            Texture2D badge = UiProceduralArt.ElementBadge(Element.Fire);

            using (var stage = new ModelShowcaseStage(toon, scenery, null))
            using (var overlay = new GameOverlayView())
            {
                stage.SetupCharacters(null, new[] { "ye_chengxi", "luo_en", "yumori_sumiha" });
                overlay.Show("角色選擇", "點擊 3D 模型選擇角色");
                overlay.AddShowcaseStage(
                    stage,
                    new[]
                    {
                        new GameOverlayView.ShowcaseSlotLabel("葉澄曦", "玻璃珠"),
                        new GameOverlayView.ShowcaseSlotLabel("羅恩", "魔方"),
                        new GameOverlayView.ShowcaseSlotLabel("雨森澄羽", "符卡"),
                    },
                    0,
                    _ => { },
                    "葉澄曦",
                    "確認由我出發冒險嗎？",
                    badge,
                    ("確認出發", () => { }, true, true));
                overlay.AddDialogueBox("同伴", "準備好出發了嗎？", badge);
                overlay.AddChoiceDialog("抉擇", "請選擇下一步。", badge, ("確認", () => { }, true, true), ("取消", () => { }, true, false));
                overlay.AddVisualActionCard("道具卡片", "包含縮圖的操作卡片", badge, "NEW", "badge-info", ("使用", () => { }, true, false));
                Assert.That(overlay.IsVisible, Is.True);
                overlay.Hide();
            }

            var copy = new DemoCopy("en", "{}", "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            using (var panel = new AdventurePanel(copy, AdventurePanel.Page.Items))
            {
                panel.Draw(p =>
                {
                    p.DialogBox("道具對話框", "挑選你要查看或使用的道具。", badge);
                    p.BeginVisualCard(badge, "視覺卡片", "副標題", accent: true);
                    p.Label("卡片內文");
                    p.EndCard();
                }, () => { });
            }
        }
    }
}
