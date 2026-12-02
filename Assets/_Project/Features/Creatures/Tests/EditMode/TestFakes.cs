using System;
using System.Collections.Generic;
using Cosmimera.GameData;

namespace Cosmimera.Creatures.Tests
{
    internal sealed class FakeRelationGraph : IRelationGraph
    {
        private readonly HashSet<string> _edges = new HashSet<string>();

        public int Calls { get; private set; }

        public string LastA { get; private set; }

        public string LastB { get; private set; }

        public FakeRelationGraph Relate(string a, string b)
        {
            _edges.Add(Key(a, b));
            return this;
        }

        public FakeRelationGraph Unrelate(string a, string b)
        {
            _edges.Remove(Key(a, b));
            return this;
        }

        public bool AreRelated(string speciesIdA, string speciesIdB)
        {
            Calls++;
            LastA = speciesIdA;
            LastB = speciesIdB;
            return _edges.Contains(Key(speciesIdA, speciesIdB));
        }

        private static string Key(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
    }

    internal sealed class FakeSpeciesLookup : ISpeciesLookup
    {
        private readonly Dictionary<string, SpeciesInfo> _species = new Dictionary<string, SpeciesInfo>();

        public FakeSpeciesLookup Add(string speciesId, string moveId, string traitId, FieldUtility utility = FieldUtility.None)
        {
            _species[speciesId] = new SpeciesInfo(speciesId, moveId, traitId, CreatureStage.Juvenile, utility);
            return this;
        }

        public FakeSpeciesLookup AddUtility(string speciesId, FieldUtility utility)
        {
            _species[speciesId] = new SpeciesInfo(speciesId, "move_" + speciesId, "trait_" + speciesId, CreatureStage.Juvenile, utility);
            return this;
        }

        public bool TryGet(string speciesId, out SpeciesInfo info) => _species.TryGetValue(speciesId, out info);
    }

    /// Partner-rule tests that are not about stages: every species is known, at DefaultStage unless overridden.
    internal sealed class FakeStages : ISpeciesLookup
    {
        private readonly Dictionary<string, CreatureStage> _overrides = new Dictionary<string, CreatureStage>();
        private readonly Dictionary<string, (int[] Resist, int[] Mastery)> _stats = new Dictionary<string, (int[], int[])>();

        public CreatureStage DefaultStage { get; set; } = CreatureStage.Juvenile;

        public FakeStages Set(string speciesId, CreatureStage stage)
        {
            _overrides[speciesId] = stage;
            return this;
        }

        public FakeStages SetStats(string speciesId, int[] resist, int[] mastery)
        {
            _stats[speciesId] = (resist, mastery);
            return this;
        }

        public bool TryGet(string speciesId, out SpeciesInfo info)
        {
            CreatureStage stage = _overrides.TryGetValue(speciesId, out CreatureStage s) ? s : DefaultStage;
            if (_stats.TryGetValue(speciesId, out (int[] Resist, int[] Mastery) stats))
            {
                info = new SpeciesInfo(speciesId, "move_" + speciesId, "trait_" + speciesId, stage, FieldUtility.None, stats.Resist, stats.Mastery);
                return true;
            }

            info = new SpeciesInfo(speciesId, "move_" + speciesId, "trait_" + speciesId, stage);
            return true;
        }
    }

    internal static class Make
    {
        public static OwnedCreature Creature(int id, string species, VesselKind vessel = VesselKind.GlassBead, int exp = 0)
            => new OwnedCreature(id, species, vessel, exp);

        public static Func<int, string> SpeciesOf(Dictionary<int, string> table) => id => table[id];

        /// The approved curve from Data/balance.json, so level-gate tests use the real T(L) table.
        public static readonly Progression Progression = Cosmimera.Creatures.Progression.FromJson(System.IO.File.ReadAllText(
            System.IO.Path.Combine(System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath, "..")),
                "Data", "balance.json")));
    }
}
