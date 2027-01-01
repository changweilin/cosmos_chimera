using System;
using System.IO;
using System.Reflection;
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
                    new GameHudView.TeamMemberDisplay("★ Spark LV10", 18, 40, "Lv.10", true, Element.Fire),
                    new GameHudView.TeamMemberDisplay("● Aqua LV9", 24, 30, "Lv.9", true, Element.Water),
                    new GameHudView.TeamMemberDisplay("○ Terra LV8", 0, 35, "KO", false, Element.Earth),
                    new GameHudView.TeamMemberDisplay("○ Gale LV8", 22, 22, "Lv.8", false, Element.Wind),
                    new GameHudView.TeamMemberDisplay("○ Bench1 LV7", 20, 20, "Lv.7", false, Element.Light),
                    new GameHudView.TeamMemberDisplay("○ Bench2 LV7", 0, 20, "KO", false, Element.Shadow),
                };
                hud.SetTeam(team);
                hud.SetPlayerPoolHp("◆ HP 64/127", "Roll [Shift] Ready", 64, 127, new[]
                {
                    new GameHudView.PoolHpSegmentDisplay(18, 40, true, false, true, Element.Fire),
                    new GameHudView.PoolHpSegmentDisplay(24, 30, false, false, true, Element.Water),
                    new GameHudView.PoolHpSegmentDisplay(0, 35, false, true, true, Element.Earth),
                    new GameHudView.PoolHpSegmentDisplay(22, 22, false, false, true, Element.Wind),
                });
                hud.SetStatusBadges(new[]
                {
                    new GameHudView.StatusBadgeDisplay("料理增益 ×1", GameHudView.StatusBadgeTone.Buff),
                    new GameHudView.StatusBadgeDisplay("灼燒", GameHudView.StatusBadgeTone.Ailment),
                    new GameHudView.StatusBadgeDisplay("暴雪", GameHudView.StatusBadgeTone.Hazard),
                });
                hud.SetQuestCompact(true);
                hud.SetCombatSkillBar(
                    true,
                    false,
                    "X",
                    "支援:自由",
                    true,
                    true,
                    false,
                    "V",
                    new[]
                    {
                        new GameHudView.MoveSlotDisplay("LMB", "Ember", Element.Fire, 0f, 3f, true),
                        new GameHudView.MoveSlotDisplay("1", "Flame", Element.Fire, 1.4f, 4f, false),
                    },
                    new GameHudView.FrozenPartnerDisplay(true, "Aqua", "Tab", Element.Water, true, 0b10, 3, 1.2f));
                hud.SetQuickWheel(true, "W/S · Enter", new[]
                {
                    new GameHudView.QuickWheelEntryDisplay("Gale", 22, 22, true, Element.Wind, true),
                });
                hud.SetCombatSkillBar(false, true, null, null, false, false, false, null, null, default);
                hud.SetQuickWheel(false, null, null);
                hud.SetQuestCompact(false);
                hud.SetHomesteadBuildBar(true, "Blueprints", "Homestead Cottage", "Verdant · Mercantile · 45°", "Valid", true);
                hud.SetHomesteadBuildBar(true, "Blueprints", "Homestead Cottage", "Verdant · Mercantile · 45°", "Valid", true);
                hud.SetHomesteadBuildBar(false, null, null, null, null, false);

                using (var minimap = new SphericalMinimapRenderer())
                {
                    Assert.That(minimap.Texture, Is.Not.Null);
                    Assert.That(minimap.Texture.width, Is.EqualTo(SphericalMinimapRenderer.Size));
                    Assert.That(minimap.Texture.height, Is.EqualTo(SphericalMinimapRenderer.Size));
                    minimap.Render(new Unity.Mathematics.float3(0f, 1f, 0f), new Unity.Mathematics.float3(0f, 0f, 1f), 800f, 110f, null, true);
                    hud.SetMinimap(minimap.Texture, 0f, 1f, true, true, 0.5f, 0.5f, true, new[]
                    {
                        new GameHudView.MinimapMarkerDisplay(0.2f, -0.3f, GameHudView.MinimapMarkerKind.Wild),
                        new GameHudView.MinimapMarkerDisplay(-0.4f, 0.4f, GameHudView.MinimapMarkerKind.Boss),
                    });
                }

                hud.SetEnvironmentGauges("星夜", "雨雪 30s", true, 1, true, "潛行隱蔽");
                hud.SetQuickDock(true, 1, "Tab", "X/B", "RMB", UiProceduralArt.VesselIcon(VesselKind.TalismanCard), "符卡", "可收服 72%", true);
                hud.SetQuickDock(false, 1, null, null, null, null, null, null, false);
                hud.SetCharacterArcs(true, 420f, 280f, true, 0.5f, true, 0.8f, "架勢", true, true, true, 0.4f);
                hud.SetCharacterArcs(false, 0f, 0f, false, 0f, false, 0f, null, false, false, false, 0f);
                hud.SetKeyPromptPulse(true);
                hud.SetKeyPromptPulse(false);
                hud.SetProHud(true);
                hud.SetProHud(false);

                // GD-03: context-driven auto-fade & UITK-migrated world/screen overlays.
                hud.SetHudContextState(inCombat: false, inSafeZone: false, playerNeedsAttention: false, partyNeedsAttention: false, promptsPulsing: false);
                Assert.That(hud.RightColFadedForTests, Is.True);
                Assert.That(hud.PlayerCardQuietForTests, Is.True);
                Assert.That(hud.MinimapEnvVisibleForTests, Is.True);

                hud.SetHudContextState(inCombat: true, inSafeZone: false, playerNeedsAttention: true, partyNeedsAttention: true, promptsPulsing: true);
                Assert.That(hud.RightColFadedForTests, Is.True);
                Assert.That(hud.PlayerCardQuietForTests, Is.False);
                Assert.That(hud.MinimapEnvVisibleForTests, Is.False);

                hud.SetWorldBars(new[]
                {
                    new GameHudView.WorldBarDisplay(640f, 300f, "!", true, 0.7f, "◈ Elite", "Spark", true, 0.5f, true, true, 0.4f, false, "75% · Talisman", Color.green),
                });
                Assert.That(hud.WorldBarActiveCountForTests, Is.EqualTo(1));
                hud.SetWorldBars(Array.Empty<GameHudView.WorldBarDisplay>());
                Assert.That(hud.WorldBarActiveCountForTests, Is.EqualTo(0));

                hud.SetLockMarker(true, 640f, 220f, "LV5 ! 弱:水");
                Assert.That(hud.LockMarkerVisibleForTests, Is.True);
                hud.SetLockMarker(false, 0f, 0f, null);
                Assert.That(hud.LockMarkerVisibleForTests, Is.False);

                hud.SetOxygenHud(true, 660f, 320f, 0.2f, 20, lowWarning: true, flashPhase: true);
                Assert.That(hud.OxygenVisibleForTests, Is.True);
                hud.SetOxygenHud(false, 0f, 0f, 0f, 0, lowWarning: false, flashPhase: false);
                Assert.That(hud.OxygenVisibleForTests, Is.False);

                hud.SetFloatingTexts(new[]
                {
                    new GameHudView.FloatingTextDisplay(640f, 260f, "CRIT 42", Color.yellow, 0.9f, large: true),
                });
                Assert.That(hud.FloatingTextActiveCountForTests, Is.EqualTo(1));
                hud.SetFloatingTexts(Array.Empty<GameHudView.FloatingTextDisplay>());
                Assert.That(hud.FloatingTextActiveCountForTests, Is.EqualTo(0));

                hud.SetScreenOverlays(0.35f, UiProceduralArt.BarSheenTexture(), 0.5f);
                hud.SetScreenOverlays(0f, null, 0f);

                hud.SetInteractMenu(true, "Spark", new (string, Action)[] { ("Observe", () => { }), ("Provoke", () => { }) }, null, "Hello", selectedIndex: 1);
                hud.SetInteractMenu(false, null, null);

                Assert.That(
                    typeof(RunSession).GetMethod("OnGUI", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public),
                    Is.Null,
                    "GD-03: RunSession must not define runtime OnGUI()");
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
