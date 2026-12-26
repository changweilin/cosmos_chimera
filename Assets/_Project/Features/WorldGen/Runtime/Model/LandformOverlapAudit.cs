using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Normalized species overlap and differentiation record for one unordered pair of general landforms (P3-49).</summary>
    /// <remarks>Pre: constructed by <see cref="LandformOverlapAudit"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LandformPairOverlap
    {
        /// <summary>Creates a pair overlap record.</summary>
        /// <remarks>Pre: landformA and landformB non-empty; permille values in [0, 1000]. Post: fields initialized. Side effects: none.</remarks>
        public LandformPairOverlap(
            string landformA,
            string landformB,
            int canopyOverlapPermille,
            int understoryOverlapPermille,
            bool dualLayerFlagged,
            bool singleLayerHighOverlap,
            string navigationCueA,
            string navigationCueB,
            string differentiationNote)
        {
            Contract.Requires(!string.IsNullOrEmpty(landformA) && !string.IsNullOrEmpty(landformB), "landform ids required");
            LandformA = landformA;
            LandformB = landformB;
            CanopyOverlapPermille = canopyOverlapPermille;
            UnderstoryOverlapPermille = understoryOverlapPermille;
            DualLayerFlagged = dualLayerFlagged;
            SingleLayerHighOverlap = singleLayerHighOverlap;
            NavigationCueA = navigationCueA ?? string.Empty;
            NavigationCueB = navigationCueB ?? string.Empty;
            DifferentiationNote = differentiationNote ?? string.Empty;
        }

        /// <summary>First canonical landform id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string LandformA { get; }

        /// <summary>Second canonical landform id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string LandformB { get; }

        /// <summary>Normalized canopy-layer overlap (0..1000 permille).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int CanopyOverlapPermille { get; }

        /// <summary>Normalized understory-layer overlap (0..1000 permille).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int UnderstoryOverlapPermille { get; }

        /// <summary>True when both canopy and understory exceed 65% (650 permille).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool DualLayerFlagged { get; }

        /// <summary>True when canopy &gt;= 75% or understory &gt;= 80%.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool SingleLayerHighOverlap { get; }

        /// <summary>Navigation decision cue for <see cref="LandformA"/>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string NavigationCueA { get; }

        /// <summary>Navigation decision cue for <see cref="LandformB"/>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string NavigationCueB { get; }

        /// <summary>Concise note documenting silhouette/substrate/activity differentiation.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string DifferentiationNote { get; }
    }

    /// <summary>Realized post-geology/habitat-filtered scatter census for one general landform (P3-49).</summary>
    /// <remarks>Pre: constructed by <see cref="LandformOverlapAudit"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LandformRealizedCensus
    {
        /// <summary>Creates a realized scatter census record.</summary>
        /// <remarks>Pre: landformId non-empty. Post: fields initialized. Side effects: none.</remarks>
        public LandformRealizedCensus(string landformId, int totalItems, IReadOnlyDictionary<string, int> speciesCounts)
        {
            LandformId = landformId;
            TotalItems = totalItems;
            SpeciesCounts = speciesCounts;
        }

        /// <summary>Canonical landform id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string LandformId { get; }

        /// <summary>Total realized scatter items sampled in this landform.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalItems { get; }

        /// <summary>Counts keyed by realized species id.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyDictionary<string, int> SpeciesCounts { get; }
    }

    /// <summary>Complete 276-pair overlap audit report across the 24 canonical general landforms (P3-49).</summary>
    /// <remarks>Pre: built by <see cref="LandformOverlapAudit.BuildFull276PairReport"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class LandformOverlapReport
    {
        /// <summary>Creates an overlap audit report.</summary>
        /// <remarks>Pre: pairs non-null. Post: summary counts computed deterministically. Side effects: none.</remarks>
        public LandformOverlapReport(IReadOnlyList<LandformPairOverlap> pairs, IReadOnlyList<LandformRealizedCensus> census = null)
        {
            Contract.Requires(pairs != null, "pairs must not be null");
            Pairs = pairs;
            Census = census ?? Array.Empty<LandformRealizedCensus>();

            int dual = 0;
            int single = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].DualLayerFlagged) dual++;
                if (pairs[i].SingleLayerHighOverlap) single++;
            }

            DualLayerFlaggedCount = dual;
            SingleLayerHighOverlapCount = single;
        }

        /// <summary>All unordered landform pairs (276 for 24 canonical landforms).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<LandformPairOverlap> Pairs { get; }

        /// <summary>Optional realized post-filter scatter census per landform.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<LandformRealizedCensus> Census { get; }

        /// <summary>Number of pairs exceeding 65% in both canopy and understory layers.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DualLayerFlaggedCount { get; }

        /// <summary>Number of pairs exceeding single-layer high-overlap thresholds (canopy &gt;= 75% or understory &gt;= 80%).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SingleLayerHighOverlapCount { get; }

        /// <summary>Serializes the report as deterministic JSON.</summary>
        /// <remarks>Pre: none. Post: valid JSON object. Side effects: none.</remarks>
        public string ToJson()
        {
            var sb = new StringBuilder(32768);
            sb.Append("{\n");
            sb.Append("  \"pairCount\": ").Append(Pairs.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"dualLayerThresholdPermille\": ")
                .Append(GeneralLandformRules.ManualOverlapReviewThresholdPermille.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"dualLayerFlaggedCount\": ").Append(DualLayerFlaggedCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"singleLayerHighOverlapCount\": ").Append(SingleLayerHighOverlapCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"pairs\": [\n");
            for (int i = 0; i < Pairs.Count; i++)
            {
                LandformPairOverlap p = Pairs[i];
                sb.Append("    {\"a\": \"").Append(Escape(p.LandformA))
                    .Append("\", \"b\": \"").Append(Escape(p.LandformB))
                    .Append("\", \"canopyPermille\": ").Append(p.CanopyOverlapPermille.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"understoryPermille\": ").Append(p.UnderstoryOverlapPermille.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"dualFlagged\": ").Append(p.DualLayerFlagged ? "true" : "false")
                    .Append(", \"singleHigh\": ").Append(p.SingleLayerHighOverlap ? "true" : "false")
                    .Append(", \"note\": \"").Append(Escape(p.DifferentiationNote)).Append("\"}");
                sb.Append(i + 1 < Pairs.Count ? ",\n" : "\n");
            }

            sb.Append("  ],\n");
            sb.Append("  \"realizedCensus\": [\n");
            for (int i = 0; i < Census.Count; i++)
            {
                LandformRealizedCensus c = Census[i];
                sb.Append("    {\"landform\": \"").Append(Escape(c.LandformId))
                    .Append("\", \"totalItems\": ").Append(c.TotalItems.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"species\": {");
                int k = 0;
                var keys = new List<string>(c.SpeciesCounts.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string sp in keys)
                {
                    if (k++ > 0) sb.Append(", ");
                    sb.Append('"').Append(Escape(sp)).Append("\": ")
                        .Append(c.SpeciesCounts[sp].ToString(CultureInfo.InvariantCulture));
                }

                sb.Append("}}");
                sb.Append(i + 1 < Census.Count ? ",\n" : "\n");
            }

            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>Serializes a human-readable Markdown summary focusing on flagged dual-layer and single-layer pairs.</summary>
        /// <remarks>Pre: none. Post: valid Markdown string. Side effects: none.</remarks>
        public string ToMarkdownSummary()
        {
            var sb = new StringBuilder(8192);
            sb.Append("# P3-49 24 Landforms 276-Pair Overlap Audit\n\n");
            sb.Append("- Total pairs: ").Append(Pairs.Count).Append('\n');
            sb.Append("- Dual-layer flagged (> 65% both): ").Append(DualLayerFlaggedCount).Append('\n');
            sb.Append("- Single-layer high overlap (canopy >= 75% or understory >= 80%): ").Append(SingleLayerHighOverlapCount).Append("\n\n");
            sb.Append("## Dual-Layer Flagged Pairs (> 650 permille both)\n\n");
            sb.Append("| Pair | Canopy | Understory | Differentiation |\n|---|---|---|---|\n");
            for (int i = 0; i < Pairs.Count; i++)
            {
                LandformPairOverlap p = Pairs[i];
                if (!p.DualLayerFlagged) continue;
                sb.Append("| `").Append(p.LandformA).Append("` / `").Append(p.LandformB)
                    .Append("` | ").Append(p.CanopyOverlapPermille).Append("‰ | ")
                    .Append(p.UnderstoryOverlapPermille).Append("‰ | ")
                    .Append(p.DifferentiationNote).Append(" |\n");
            }

            sb.Append("\n## Single-Layer High Overlap Pairs\n\n");
            sb.Append("| Pair | Canopy | Understory | Dual Flag | Differentiation |\n|---|---|---|---|---|\n");
            for (int i = 0; i < Pairs.Count; i++)
            {
                LandformPairOverlap p = Pairs[i];
                if (!p.SingleLayerHighOverlap || p.DualLayerFlagged) continue;
                sb.Append("| `").Append(p.LandformA).Append("` / `").Append(p.LandformB)
                    .Append("` | ").Append(p.CanopyOverlapPermille).Append("‰ | ")
                    .Append(p.UnderstoryOverlapPermille).Append("‰ | No | ")
                    .Append(p.DifferentiationNote).Append(" |\n");
            }

            return sb.ToString();
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        }
    }

    /// <summary>Computes the full 276-pair species overlap audit across all 24 canonical general landforms (P3-49).</summary>
    /// <remarks>
    /// REQ: docs/design/landform-identity.md#辨識驗收.
    /// Pre: none. Post: pure deterministic report from live <see cref="ScatterBiomes"/> tables. Side effects: none.
    /// </remarks>
    public static class LandformOverlapAudit
    {
        /// <summary>Builds the complete 276-pair overlap report over <see cref="EnvironmentCompatibilityRules.CanonicalLandformIds"/>.</summary>
        /// <remarks>Pre: none. Post: report.Pairs.Count == 276. Side effects: allocates report collections.</remarks>
        public static LandformOverlapReport BuildFull276PairReport(IReadOnlyList<LandformRealizedCensus> realizedCensus = null)
        {
            IReadOnlyList<string> ids = EnvironmentCompatibilityRules.CanonicalLandformIds;
            var pairs = new List<LandformPairOverlap>(ids.Count * (ids.Count - 1) / 2);

            for (int i = 0; i < ids.Count; i++)
            {
                string a = ids[i];
                GeneralLandformRules.TryGetProfile(a, out LandformRuleProfile profA);
                for (int j = i + 1; j < ids.Count; j++)
                {
                    string b = ids[j];
                    GeneralLandformRules.TryGetProfile(b, out LandformRuleProfile profB);

                    int canopy = ScatterBiomes.ComputeOverlapPermille(a, b, understory: false);
                    int under = ScatterBiomes.ComputeOverlapPermille(a, b, understory: true);
                    bool dual = GeneralLandformRules.RequiresManualOverlapReview(canopy, under);
                    bool singleHigh = canopy >= 750 || under >= 800;
                    string note = BuildDifferentiationNote(a, b, profA, profB);

                    pairs.Add(new LandformPairOverlap(
                        a, b, canopy, under, dual, singleHigh,
                        profA.NavigationCue, profB.NavigationCue, note));
                }
            }

            return new LandformOverlapReport(pairs, realizedCensus);
        }

        private static string BuildDifferentiationNote(string a, string b, in LandformRuleProfile profA, in LandformRuleProfile profB)
        {
            string key = string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;
            return key switch
            {
                "basalt_terrace|volcano_foothills" => "Stepped polygon column terraces with zero self-ash vs radial active cone with cooled ridges and ash",
                "basalt_terrace|rift_valley" => "Multi-level basalt steps vs parallel fault-scarp graben flanking a narrow lake basin",
                "cirque|mountain" => "Three-walled armchair bowl cradling a tarn with outlet saddle vs intersecting sharp ridge peaks",
                "rift_valley|volcano_foothills" => "Parallel graben cliffs and valley-floor lake vs radial volcanic cone with fresh/cooled lava flows",
                "cavern_outer|karst" => "Overhanging rock shelves and spring-fed ordinary cave mouths vs dolines, tiankeng shafts, and return ramps",
                "glacier|ice_field" => "Broad continuous ice dome with sparse nunataks vs confined blue U-trough ice tongue, transverse crevasses, and lateral moraines",
                "forest|karst" => "Dense continuous canopy hills and stream clearings vs pale limestone dolines, tiankeng collapse shafts, and stone-forest spires",
                "archipelago|granite_domes" => "Fragmented low islands linked by shallow wading shoals and salt spray vs inland bare steep-rimmed granite domes and core stones",
                _ => profA.Group == profB.Group
                    ? $"Same group ({profA.Group}); distinct silhouette & navigation cues"
                    : $"Distinct groups ({profA.Group} vs {profB.Group})",
            };
        }
    }
}
