using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json.Linq;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Parsed runtime representation of <c>Data/audio/audio-manifest.json</c> (P7-03 / SM-24).
    /// Exposes memory budgets and default bus gains without modifying pure audio routing rules.
    /// </summary>
    /// <remarks>
    /// Pre: constructed via <see cref="FromJson"/> with schema-valid manifest JSON.
    /// Post: immutable runtime metadata.
    /// Side effects: none.
    /// </remarks>
    public sealed class AudioManifestRuntime
    {
        /// <summary>Canonical specification identifier for runtime audio manifests.</summary>
        /// <remarks>Pre: none. Post: constant "cosmimera-audio-manifest/1". Side effects: none.</remarks>
        public const string ExpectedSpec = "cosmimera-audio-manifest/1";

        private readonly Dictionary<string, int> _busDefaultGainMb;

        private AudioManifestRuntime(
            string schemaVersion,
            string spec,
            float totalAudioRamBudgetMb,
            int warningThresholdPercent,
            Dictionary<string, int> busDefaultGainMb,
            int routingStateCount,
            int bgmTrackCount)
        {
            SchemaVersion = schemaVersion;
            Spec = spec;
            TotalAudioRamBudgetMb = totalAudioRamBudgetMb;
            WarningThresholdPercent = warningThresholdPercent;
            _busDefaultGainMb = busDefaultGainMb;
            RoutingStateCount = routingStateCount;
            BgmTrackCount = bgmTrackCount;
        }

        /// <summary>Semantic version of the manifest schema.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string SchemaVersion { get; }

        /// <summary>Specification identifier string.</summary>
        /// <remarks>Pre: initialized. Post: equals <see cref="ExpectedSpec"/>. Side effects: none.</remarks>
        public string Spec { get; }

        /// <summary>Total resident audio RAM budget in MiB (e.g., 64 MB on Steam Deck).</summary>
        /// <remarks>Pre: initialized. Post: &gt; 0. Side effects: none.</remarks>
        public float TotalAudioRamBudgetMb { get; }

        /// <summary>Memory budget warning threshold percentage (0..100).</summary>
        /// <remarks>Pre: initialized. Post: in 1..100. Side effects: none.</remarks>
        public int WarningThresholdPercent { get; }

        /// <summary>Number of configured audio mixer buses.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int BusCount => _busDefaultGainMb.Count;

        /// <summary>Number of configured audio routing states.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoutingStateCount { get; }

        /// <summary>Number of cataloged BGM tracks.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int BgmTrackCount { get; }

        /// <summary>Parses a schema-valid <c>audio-manifest.json</c> string.</summary>
        /// <remarks>
        /// Pre: <paramref name="json"/> is non-whitespace and specifies <see cref="ExpectedSpec"/>.
        /// Post: returns immutable <see cref="AudioManifestRuntime"/>.
        /// Side effects: none.
        /// </remarks>
        public static AudioManifestRuntime FromJson(string json)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(json), "audio manifest json is required");
            JObject root = JObject.Parse(json);

            string spec = (string)root["spec"] ?? string.Empty;
            Contract.Requires(string.Equals(spec, ExpectedSpec, StringComparison.Ordinal),
                $"audio manifest spec must be '{ExpectedSpec}'");
            string schemaVersion = (string)root["schema_version"] ?? "1.0.0";

            JObject policy = (JObject)root["memory_budget_policy"];
            float totalRamMb = (float?)policy?["total_audio_ram_budget_mb"] ?? 64f;
            int warnPct = (int?)policy?["warning_threshold_percent"] ?? 85;
            Contract.Requires(totalRamMb > 0f, "total_audio_ram_budget_mb must be > 0");
            Contract.Requires(warnPct >= 1 && warnPct <= 100, "warning_threshold_percent must be in 1..100");

            var busGains = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (root["buses"] is JArray buses)
            {
                for (int i = 0; i < buses.Count; i++)
                {
                    if (buses[i] is JObject b)
                    {
                        string id = (string)b["id"];
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            busGains[id.Trim()] = (int?)b["default_gain_mb"] ?? 0;
                        }
                    }
                }
            }

            int routingStates = (root["routing_states"] as JArray)?.Count ?? 0;
            int bgmTracks = (root["bgm_tracks"] as JArray)?.Count ?? 0;

            return new AudioManifestRuntime(
                schemaVersion,
                spec,
                totalRamMb,
                warnPct,
                busGains,
                routingStates,
                bgmTracks);
        }

        /// <summary>Looks up a bus's default gain in millibels.</summary>
        /// <remarks>Pre: <paramref name="busId"/> may be null/empty. Post: returns true iff found. Side effects: none.</remarks>
        public bool TryGetBusDefaultGainMb(string busId, out int gainMb)
        {
            if (string.IsNullOrWhiteSpace(busId))
            {
                gainMb = 0;
                return false;
            }

            return _busDefaultGainMb.TryGetValue(busId.Trim(), out gainMb);
        }
    }
}
