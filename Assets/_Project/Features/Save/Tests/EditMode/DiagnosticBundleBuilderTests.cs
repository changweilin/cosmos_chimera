using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Save.Tests
{
    public sealed class DiagnosticBundleBuilderTests
    {
        [Test]
        public void RingBuffer_evicts_oldest_entries_and_returns_chronological_snapshot()
        {
            var buffer = new DiagnosticErrorRingBuffer(capacity: 3);
            buffer.Record(new DiagnosticErrorEntry("2026-12-14T08:00:01Z", DiagnosticSeverity.Info, "Save", "msg-1"));
            buffer.Record(new DiagnosticErrorEntry("2026-12-14T08:00:02Z", DiagnosticSeverity.Warning, "Save", "msg-2"));
            buffer.Record(new DiagnosticErrorEntry("2026-12-14T08:00:03Z", DiagnosticSeverity.Error, "WorldGen", "msg-3"));
            buffer.Record(new DiagnosticErrorEntry("2026-12-14T08:00:04Z", DiagnosticSeverity.Fatal, "Net", "msg-4"));

            Assert.That(buffer.Count, Is.EqualTo(3));
            Assert.That(buffer.TotalRecordedCount, Is.EqualTo(4));
            Assert.That(buffer.DroppedCount, Is.EqualTo(1));

            IReadOnlyList<DiagnosticErrorEntry> snap = buffer.SnapshotChronological();
            Assert.That(snap.Count, Is.EqualTo(3));
            Assert.That(snap[0].Message, Is.EqualTo("msg-2"));
            Assert.That(snap[1].Message, Is.EqualTo("msg-3"));
            Assert.That(snap[2].Message, Is.EqualTo("msg-4"));
        }

        [Test]
        public void PiiRedactor_masks_windows_macos_linux_paths_emails_ips_steamids_tokens_and_usernames()
        {
            string raw =
                @"Failed reading C:\Users\AliceChen\AppData\LocalLow\Cosmimera\slot_0.json " +
                "and D:/Users/Bob/save.json and /Users/charlie/Library/Logs/game.log " +
                "and /home/deck/.local/share/Cosmimera/settings.json " +
                @"and \\FILESRV01\private\dump.bin " +
                "for alice.chen@example.com from 192.168.1.42 / 2001:db8::1 " +
                "steam=76561198012345678 Bearer eyJhbGciOiJIUzI1NiJ9.payload " +
                "by player AliceChen on DESKTOP-HOME99.";

            var ctx = new DiagnosticRedactionContext(
                knownUsernames: new[] { "AliceChen" },
                knownHostnames: new[] { "DESKTOP-HOME99" });

            string scrubbed = DiagnosticPiiRedactor.Redact(raw, ctx, out DiagnosticRedactionStats stats);

            Assert.That(scrubbed, Does.Not.Contain("AliceChen"));
            Assert.That(scrubbed, Does.Not.Contain("Bob"));
            Assert.That(scrubbed, Does.Not.Contain("charlie"));
            Assert.That(scrubbed, Does.Not.Contain("deck"));
            Assert.That(scrubbed, Does.Not.Contain("FILESRV01"));
            Assert.That(scrubbed, Does.Not.Contain("alice.chen@example.com"));
            Assert.That(scrubbed, Does.Not.Contain("192.168.1.42"));
            Assert.That(scrubbed, Does.Not.Contain("2001:db8::1"));
            Assert.That(scrubbed, Does.Not.Contain("76561198012345678"));
            Assert.That(scrubbed, Does.Not.Contain("eyJhbGciOiJIUzI1NiJ9"));
            Assert.That(scrubbed, Does.Not.Contain("DESKTOP-HOME99"));

            Assert.That(scrubbed, Does.Contain("<USER_DIR>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_UNC_PATH>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_EMAIL>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_IP>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_STEAM_ID>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_TOKEN>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_USER>"));
            Assert.That(scrubbed, Does.Contain("<REDACTED_HOST>"));

            Assert.That(stats.PathsRedacted, Is.EqualTo(5));
            Assert.That(stats.EmailsRedacted, Is.EqualTo(1));
            Assert.That(stats.IpsRedacted, Is.EqualTo(2));
            Assert.That(stats.SteamIdsRedacted, Is.EqualTo(1));
            Assert.That(stats.TokensRedacted, Is.EqualTo(1));
            Assert.That(stats.UsernamesRedacted, Is.EqualTo(1));
            Assert.That(stats.HostnamesRedacted, Is.EqualTo(1));
            Assert.That(stats.TotalRedactions, Is.EqualTo(12));
        }

        [Test]
        public void Build_packages_seed_versions_hardware_and_redacted_errors_as_valid_json()
        {
            var session = new DiagnosticSessionMetadata(
                worldSeed: 9876543210123UL,
                generatorVersion: "wg-2.4.1",
                saveFormatVersion: 29,
                loadedSaveFormatVersion: 27,
                appVersion: "0.9.16-rc1",
                activeSlotIndex: 0,
                currentZone: "mother_planet/settlement_01",
                capturedAtUtc: "2026-12-14T09:30:00Z",
                extraTags: new Dictionary<string, string>
                {
                    ["save_path"] = @"C:\Users\Tester01\AppData\LocalLow\Cosmimera\saves\slot_0.json",
                    ["locale"] = "zh-TW",
                });

            var hardware = new DiagnosticHardwareSummary(
                osFamily: "Linux",
                osVersion: "SteamOS 3.6",
                cpuArchitecture: "x64",
                logicalCoreCount: 8,
                systemMemoryMb: 16384,
                gpuVendor: "AMD",
                gpuRenderer: "AMD Custom GPU 0405",
                displayResolution: "1280x800",
                isSteamDeck: true);

            var buffer = new DiagnosticErrorRingBuffer(capacity: 4);
            buffer.Record(new DiagnosticErrorEntry(
                "2026-12-14T09:29:50Z",
                DiagnosticSeverity.Error,
                "Save",
                "Failed to load /home/deck/saves/slot_0.json; contact support@example.org",
                "at LoadSlot() in /Users/devuser/src/SaveSlotStore.cs:line 88\nquote:\"ok\""));

            var redactionCtx = new DiagnosticRedactionContext(knownUsernames: new[] { "Tester01" });
            DiagnosticBundleResult bundle = DiagnosticBundleBuilder.Build(session, hardware, buffer, redactionCtx);

            Assert.That(bundle.IncludedErrorCount, Is.EqualTo(1));
            Assert.That(bundle.DroppedErrorCount, Is.EqualTo(0));
            Assert.That(bundle.RedactionStats.PathsRedacted, Is.EqualTo(3));
            Assert.That(bundle.RedactionStats.EmailsRedacted, Is.EqualTo(1));

            string json = bundle.JsonPayload;
            Assert.That(json, Does.Contain("\"schema_version\": 1"));
            Assert.That(json, Does.Contain("\"seed\": 9876543210123"));
            Assert.That(json, Does.Contain("\"generator_version\": \"wg-2.4.1\""));
            Assert.That(json, Does.Contain("\"save_format_version\": 29"));
            Assert.That(json, Does.Contain("\"loaded_save_format_version\": 27"));
            Assert.That(json, Does.Contain("\"is_steam_deck\": true"));
            Assert.That(json, Does.Contain("\\\"ok\\\""));
            Assert.That(json, Does.Not.Contain("Tester01"));
            Assert.That(json, Does.Not.Contain("/home/deck"));
            Assert.That(json, Does.Not.Contain("/Users/devuser"));
            Assert.That(json, Does.Not.Contain("support@example.org"));
        }

        [Test]
        public void Invalid_arguments_throw_contract_exception()
        {
            Assert.Throws<ContractException>(() => new DiagnosticErrorRingBuffer(0));
            Assert.Throws<ContractException>(() => new DiagnosticErrorRingBuffer(513));
            Assert.Throws<ContractException>(() => new DiagnosticHardwareSummary("Linux", "3.6", "x64", 0, 1024, "AMD", "GPU", "1280x800", false));
            Assert.Throws<ContractException>(() => new DiagnosticSessionMetadata(1UL, "", 29, 29, "1.0", 0, "lobby", "2026-12-14T00:00:00Z"));
            Assert.Throws<ContractException>(() => DiagnosticBundleBuilder.Build(null, default, new DiagnosticErrorRingBuffer()));
        }
    }
}
