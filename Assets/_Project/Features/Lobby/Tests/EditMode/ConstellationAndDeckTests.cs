using System;
using System.IO;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class ConstellationAndDeckTests
    {
        [Test]
        public void All_ten_planet_types_have_constellations_and_localized_strings()
        {
            string[] planetTypes =
            {
                "verdant_planet", "lava_planet", "ice_crystal_planet", "storm_planet", "mineral_planet",
                "twilight_planet", "ocean_planet", "gale_planet", "radiant_planet", "metal_planet",
            };
            string strings = File.ReadAllText(ResolveStringsJsonPath());

            Assert.That(ConstellationCatalog.All.Count, Is.EqualTo(10));
            foreach (string id in planetTypes)
            {
                Assert.That(ConstellationCatalog.TryGet(id, out ConstellationSpec spec), Is.True, id);
                Assert.That(spec.Stars.Count, Is.GreaterThanOrEqualTo(3), id);
                Assert.That(strings, Does.Contain("\"" + spec.CopyKey + "\""), spec.CopyKey);
            }

            Assert.That(ConstellationCatalog.TryGet("unknown_planet", out _), Is.False);
            Assert.That(ConstellationCatalog.TryGet(null, out _), Is.False);
        }

        [Test]
        public void SteamDeckCompliance_detects_deck_applies_budgets_and_evaluates_verified_checklist()
        {
            Assert.That(SteamDeckCompliance.IsSteamDeckEnvironment("1", "Windows 10", 1920, 1080), Is.True);
            Assert.That(SteamDeckCompliance.IsSteamDeckEnvironment(null, "SteamOS 3.5", 1280, 800), Is.True);
            Assert.That(SteamDeckCompliance.IsSteamDeckEnvironment(null, "Windows 11", 1920, 1080), Is.False);

            Assert.That(SteamDeckCompliance.DefaultPresetFor(true), Is.EqualTo(PerformancePreset.SteamDeck800p));
            Assert.That(SteamDeckCompliance.DefaultPresetFor(false), Is.EqualTo(PerformancePreset.Desktop60));

            PerformanceBudget deck = SteamDeckCompliance.BudgetFor(PerformancePreset.SteamDeck800p);
            Assert.That(deck.TargetFps, Is.InRange(30, 40));
            Assert.That(deck.MaxAdditionalLights, Is.LessThanOrEqualTo(4));
            Assert.That(deck.MinFontPx, Is.GreaterThanOrEqualTo(SteamDeckCompliance.VerifiedMinFontPx));

            DeckVerificationReport pass = SteamDeckCompliance.Evaluate(1280, 800, 14, true,
                PerformancePreset.SteamDeck800p, "/home/deck/.local/share/cosmimera/lobby.json");
            Assert.That(pass.Passed, Is.True);

            DeckVerificationReport failFont = SteamDeckCompliance.Evaluate(1280, 800, 10, true,
                PerformancePreset.SteamDeck800p, "/home/deck/lobby.json");
            Assert.That(failFont.Passed, Is.False);
            Assert.That(failFont.LegibleFontSize, Is.False);

            var clamped = new AccessibilitySettings(-2f, false, 200);
            Assert.That(clamped.ShakeIntensity, Is.EqualTo(0f));
            Assert.That(clamped.HitFlashEnabled, Is.False);
            Assert.That(clamped.UiTextScalePercent, Is.EqualTo(135));

            Assert.Throws<ContractException>(() => SteamDeckCompliance.Evaluate(0, 800, 14, true,
                PerformancePreset.SteamDeck800p, "/home/deck/lobby.json"));
        }

        private static string ResolveStringsJsonPath()
        {
            string relative = Path.Combine("Assets", "_Project", "Data", "Copy", "strings.json");
            string[] roots = { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                DirectoryInfo dir = new DirectoryInfo(root);
                while (dir != null)
                {
                    string candidate = Path.Combine(dir.FullName, relative);
                    if (File.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }
            return Path.GetFullPath(relative);
        }
    }
}
