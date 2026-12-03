using System;
using System.IO;
using System.Text.RegularExpressions;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class UiConsistencyAndPolishTests
    {
        private static readonly string[] ForbiddenUssProps =
        {
            @"\bgap\s*:",
            @"box-shadow\s*:",
            @"backdrop-filter\s*:",
            @"linear-gradient\s*\(",
        };

        [Test]
        public void All_uss_files_avoid_forbidden_properties_and_define_card_title()
        {
            string uiDir = Path.Combine(Application.dataPath, "_Project", "Bootstrap", "Resources", "UI");
            foreach (string name in new[] { "CosmimeraTheme.uss", "GameHud.uss", "AdventureHandbook.uss", "CreatureBox.uss", "GameOverlay.uss" })
            {
                string path = Path.Combine(uiDir, name);
                Assert.That(File.Exists(path), Is.True, path);
                string text = File.ReadAllText(path);
                foreach (string pattern in ForbiddenUssProps)
                {
                    Assert.That(Regex.IsMatch(text, pattern), Is.False, $"{name} contains forbidden UITK property matching '{pattern}'");
                }
            }

            string themeText = File.ReadAllText(Path.Combine(uiDir, "CosmimeraTheme.uss"));
            Assert.That(themeText, Does.Contain(".card-title"), "CosmimeraTheme.uss must define .card-title");
        }

        [Test]
        public void CreatureBoxView_contains_no_emoji_folder_glyphs()
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Bootstrap", "Demo", "UI", "CreatureBoxView.cs");
            Assert.That(File.Exists(path), Is.True);
            string text = File.ReadAllText(path);
            Assert.That(text, Does.Not.Contain("📁"));
            Assert.That(text, Does.Not.Contain("📂"));
        }

        [Test]
        public void Panel_settings_asset_and_theme_stylesheet_load_from_resources()
        {
            var settings = Resources.Load<PanelSettings>("UI/CosmimeraPanelSettings");
            Assert.That(settings, Is.Not.Null);
            Assert.That(settings.themeStyleSheet, Is.Not.Null);

            string tssPath = Path.Combine(Application.dataPath, "_Project", "Bootstrap", "Resources", "UI", "CosmimeraTheme.tss");
            Assert.That(File.Exists(tssPath), Is.True);
            string tss = File.ReadAllText(tssPath);
            Assert.That(tss, Does.Contain("unity-theme://default"));
            Assert.That(tss, Does.Contain("CosmimeraTheme.uss"));
        }

        [Test]
        public void Procedural_ui_art_generates_cached_textures_for_all_elements_vessels_icons_and_planets()
        {
            Assert.That(UiProceduralArt.WashiPaperTile(), Is.Not.Null);
            Assert.That(UiProceduralArt.InkBannerGradient(), Is.Not.Null);
            Assert.That(UiProceduralArt.GoldFrameTexture(), Is.Not.Null);
            Assert.That(UiProceduralArt.WashiFrameTexture(), Is.Not.Null);
            Assert.That(UiProceduralArt.DropShadowFrame(), Is.Not.Null);
            Assert.That(UiProceduralArt.BarSheenTexture(), Is.Not.Null);
            Assert.That(UiProceduralArt.WorldBarTrackTexture(), Is.Not.Null);

            foreach (Element el in (Element[])Enum.GetValues(typeof(Element)))
            {
                Texture2D badge = UiProceduralArt.ElementBadge(el);
                Assert.That(badge, Is.Not.Null, el.ToString());
                Assert.That(badge.width, Is.EqualTo(48));
                Assert.That(badge.height, Is.EqualTo(48));
                Assert.That(ReferenceEquals(badge, UiProceduralArt.ElementBadge(el)), Is.True);
            }

            foreach (VesselKind vessel in (VesselKind[])Enum.GetValues(typeof(VesselKind)))
            {
                Texture2D icon = UiProceduralArt.VesselIcon(vessel);
                Assert.That(icon, Is.Not.Null, vessel.ToString());
                Assert.That(icon.width, Is.EqualTo(40));
                Assert.That(icon.height, Is.EqualTo(40));
                Assert.That(ReferenceEquals(icon, UiProceduralArt.VesselIcon(vessel)), Is.True);
            }

            foreach (UiIconKind kind in (UiIconKind[])Enum.GetValues(typeof(UiIconKind)))
            {
                Texture2D icon = UiProceduralArt.Icon(kind);
                Assert.That(icon, Is.Not.Null, kind.ToString());
                Assert.That(icon.width, Is.EqualTo(40));
                Assert.That(icon.height, Is.EqualTo(40));
                Assert.That(ReferenceEquals(icon, UiProceduralArt.Icon(kind)), Is.True);
            }

            string[] planetIds =
            {
                "verdant_planet", "lava_planet", "ice_crystal_planet", "storm_planet", "mineral_planet",
                "twilight_planet", "ocean_planet", "gale_planet", "radiant_planet", "metropolis_planet",
            };
            foreach (string planetId in planetIds)
            {
                Texture2D globe = UiProceduralArt.PlanetGlobe(planetId, Element.Wood);
                Assert.That(globe, Is.Not.Null, planetId);
                Assert.That(globe.width, Is.EqualTo(64));
                Assert.That(globe.height, Is.EqualTo(64));
                Assert.That(ReferenceEquals(globe, UiProceduralArt.PlanetGlobe(planetId, Element.Wood)), Is.True);
            }
        }

        [Test]
        public void Hud_overlay_and_handbook_views_support_polished_cards_badges_and_thresholds_in_edit_mode()
        {
            using (var hud = new GameHudView(onOpenJournal: null))
            {
                hud.SetJournalButtonText("Handbook [I]");
                hud.SetPlayerStats("Lv.5", "EXP 10/50", 50, 100);
                hud.SetPlayerStats("Lv.5", "EXP 10/50", 15, 100);
                var team = new[]
                {
                    new GameHudView.TeamMemberDisplay("Spark", 18, 40, "Lv.5", true, Element.Fire),
                    new GameHudView.TeamMemberDisplay("Spark", 6, 40, "Lv.5", false, Element.Fire),
                };
                hud.SetTeam(team);
                hud.SetHomesteadBuildBar(true, "Blueprints", "Homestead Cottage", "Verdant · Mercantile · 45°", "Valid", true);
                hud.SetHomesteadBuildBar(true, "Blueprints", "Homestead Cottage", "Verdant · Mercantile · 45°", "Valid", true);
                hud.SetHomesteadBuildBar(false, null, null, null, null, false);
            }

            using (var overlay = new GameOverlayView())
            {
                overlay.Show("Portal", "Subtitle");
                overlay.SetTabs(("Rifts", true, () => { }), ("Homesteads", false, () => { }));
                overlay.AddCard("Heading", "Body", "OK", () => { });
                overlay.AddActionCardWithBadge(
                    "Rift", "Desc", UiProceduralArt.ElementBadge(Element.Fire), "Moon", "badge-info",
                    ("Launch", () => { }, true, true));
                overlay.AddRichPlanetCard(
                    "Ignis Rift", "Fire / Stone", UiProceduralArt.PlanetGlobe("lava_planet", Element.Fire),
                    "Small", "badge-warn",
                    new[] { (UiProceduralArt.ElementAccentColor(Element.Fire), 0.7f), (UiProceduralArt.ElementAccentColor(Element.Earth), 0.3f) },
                    ("Launch", () => { }, true, true));
                Assert.That(overlay.IsVisible, Is.True);
                overlay.Hide();
                Assert.That(overlay.IsVisible, Is.False);
            }

            var copy = new DemoCopy("en", "{}", "{\"entries\":[]}", "[]", "[]", "{\"steps\":[],\"chains\":[]}", "[]");
            using (var panel = new AdventurePanel(copy, AdventurePanel.Page.Quests))
            {
                panel.Draw(p =>
                {
                    p.BeginCard(accent: true);
                    p.Badge("MAIN", "badge-warn");
                    p.ProgressBar(0.6f, "Main 3/5");
                    p.EndCard();
                }, () => { });
            }
        }
    }
}
