#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Lobby;
using Cosmimera.Save;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SettingsAndSaveSlotsPlayTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static object Field(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);

        [UnityTest]
        public IEnumerator FirstRun_Title_SaveSlots_And_Recovery_Overlays_OpenCleanly()
        {
            SceneManager.LoadScene("Demo");
            yield return null;
            var game = Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null);

            if (Field(game, "_run") is RunSession autoRun && autoRun != null)
            {
                Object.DestroyImmediate(autoRun.gameObject);
                Set(game, "_run", null);
            }

            game.OpenFirstRunOverlay();
            yield return null;
            var overlay = (GameOverlayView)Field(game, "_overlay");
            Assert.That(overlay, Is.Not.Null);
            Assert.That(overlay.IsVisible, Is.True);

            game.OpenTitleOverlay();
            yield return null;
            Assert.That(overlay.IsVisible, Is.True);

            game.OpenSaveSlotsOverlay();
            yield return null;
            Assert.That(overlay.IsVisible, Is.True);

            Set(game, "_lastSaveLoadOutcome", SaveLoadOutcome.RecoveredFromBackup);
            Set(game, "_lastRecoveredFromPath", "saves/slot_0.json.bak1");
            game.OpenSaveRecoveryOverlay();
            yield return null;
            Assert.That(overlay.IsVisible, Is.True);

            Set(game, "_lastSaveLoadOutcome", SaveLoadOutcome.CorruptedUnrecoverable);
            game.OpenSaveRecoveryOverlay();
            yield return null;
            Assert.That(overlay.IsVisible, Is.True);

            overlay.Hide();
            Assert.That(overlay.IsVisible, Is.False);
        }

        [UnityTest]
        public IEnumerator SystemSettingsPanel_DrawsAllSectionsWithoutError()
        {
            SceneManager.LoadScene("Demo");
            yield return null;
            var game = Object.FindFirstObjectByType<DemoGame>();
            Assert.That(game, Is.Not.Null);

            if (Field(game, "_run") is RunSession autoRun && autoRun != null)
            {
                Object.DestroyImmediate(autoRun.gameObject);
                Set(game, "_run", null);
            }

            Invoke(game, "OpenJournalAt", AdventurePanel.Page.System);
            yield return null;

            var journal = (AdventurePanel)Field(game, "_journal");
            Assert.That(journal, Is.Not.Null);
            Assert.That(journal.Current, Is.EqualTo(AdventurePanel.Page.System));

            var panel = (SystemSettingsPanel)Field(game, "_systemSettingsPanel");
            Assert.That(panel, Is.Not.Null);

            foreach (SystemSettingsPanel.Section sec in new[]
            {
                SystemSettingsPanel.Section.Display,
                SystemSettingsPanel.Section.Audio,
                SystemSettingsPanel.Section.Accessibility,
                SystemSettingsPanel.Section.Controls,
                SystemSettingsPanel.Section.System,
            })
            {
                panel.SetSection(sec);
                Invoke(game, "DrawJournal", journal);
                yield return null;
                Assert.That(panel.CurrentSection, Is.EqualTo(sec));
            }

            Invoke(game, "CloseJournal");
            Assert.That(Field(game, "_journal"), Is.Null);
        }
    }
}
#endif
