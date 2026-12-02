using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Creatures
{
    /// <summary>The slice of a creature form the partner rules need: what a sub-partner can provide.</summary>
    /// <remarks>
    /// Pre: construct through the public constructor. Post: immutable; all ids non-empty.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SpeciesInfo
    {
        /// <summary>Number of elements in the game (Element.Metal..Element.Shadow).</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int ElementCount = 10;

        /// <summary>Default innate resistance when constructed without element stats (100 = 1x neutral).</summary>
        /// <remarks>Pre: none. Post: constant 100. Side effects: none.</remarks>
        public const int DefaultResist = 100;

        private static readonly int[] DefaultResists =
        {
            DefaultResist, DefaultResist, DefaultResist, DefaultResist, DefaultResist,
            DefaultResist, DefaultResist, DefaultResist, DefaultResist, DefaultResist,
        };

        private static readonly int[] DefaultMasteries = new int[ElementCount];

        private readonly int[] _resist;
        private readonly int[] _mastery;

        /// <summary>Creates the info with no field utility and neutral default resist/mastery.</summary>
        /// <remarks>Pre: all three ids non-empty; stage is a defined CreatureStage. Post: properties equal the arguments; FieldUtility == None; resist 100, mastery 0. Side effects: none.</remarks>
        public SpeciesInfo(string speciesId, string signatureMoveId, string traitId, CreatureStage stage)
            : this(speciesId, signatureMoveId, traitId, stage, FieldUtility.None)
        {
        }

        /// <summary>Creates the info with neutral default resist/mastery.</summary>
        /// <remarks>Pre: all three ids non-empty; stage is a defined CreatureStage; fieldUtility is a defined FieldUtility. Post: properties equal the arguments; resist 100, mastery 0. Side effects: none.</remarks>
        public SpeciesInfo(string speciesId, string signatureMoveId, string traitId, CreatureStage stage, FieldUtility fieldUtility)
        {
            Contract.Requires(!string.IsNullOrEmpty(speciesId), "speciesId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(signatureMoveId), "signatureMoveId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(traitId), "traitId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(CreatureStage), stage), "stage must be a defined CreatureStage");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), fieldUtility), "fieldUtility must be a defined FieldUtility");
            SpeciesId = speciesId;
            SignatureMoveId = signatureMoveId;
            TraitId = traitId;
            Stage = stage;
            FieldUtility = fieldUtility;
            _resist = DefaultResists;
            _mastery = DefaultMasteries;
        }

        /// <summary>Creates the info with innate elemental resistances and masteries.</summary>
        /// <remarks>
        /// Pre: all three ids non-empty; stage and fieldUtility defined; resist != null &amp;&amp; resist.Count == ElementCount;
        ///      mastery != null &amp;&amp; mastery.Count == ElementCount; all mastery entries &gt;= 0.
        /// Post: properties equal the arguments; resist and mastery are defensively copied so mutating the inputs has no effect.
        /// Side effects: allocates defensive copies of resist and mastery.
        /// </remarks>
        public SpeciesInfo(
            string speciesId,
            string signatureMoveId,
            string traitId,
            CreatureStage stage,
            FieldUtility fieldUtility,
            IReadOnlyList<int> resist,
            IReadOnlyList<int> mastery)
        {
            Contract.Requires(!string.IsNullOrEmpty(speciesId), "speciesId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(signatureMoveId), "signatureMoveId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(traitId), "traitId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(CreatureStage), stage), "stage must be a defined CreatureStage");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtility), fieldUtility), "fieldUtility must be a defined FieldUtility");
            Contract.Requires(resist != null && resist.Count == ElementCount, "resist must have 10 entries");
            Contract.Requires(mastery != null && mastery.Count == ElementCount, "mastery must have 10 entries");

            var resistCopy = new int[ElementCount];
            var masteryCopy = new int[ElementCount];
            for (int i = 0; i < ElementCount; i++)
            {
                Contract.Requires(mastery[i] >= 0, "mastery entries must be >= 0");
                resistCopy[i] = resist[i];
                masteryCopy[i] = mastery[i];
            }

            SpeciesId = speciesId;
            SignatureMoveId = signatureMoveId;
            TraitId = traitId;
            Stage = stage;
            FieldUtility = fieldUtility;
            _resist = resistCopy;
            _mastery = masteryCopy;
        }

        /// <summary>CreatureDef id.</summary>
        /// <remarks>Pre: none. Post: non-empty unless default(SpeciesInfo) (then null). Side effects: none.</remarks>
        public string SpeciesId { get; }

        /// <summary>The species' only move in data (CreatureDef.SignatureMove).</summary>
        /// <remarks>Pre: none. Post: non-empty unless default(SpeciesInfo) (then null). Side effects: none.</remarks>
        public string SignatureMoveId { get; }

        /// <summary>The species' trait (CreatureDef.Trait).</summary>
        /// <remarks>Pre: none. Post: non-empty unless default(SpeciesInfo) (then null). Side effects: none.</remarks>
        public string TraitId { get; }

        /// <summary>Evolution stage of this form (CreatureDef.Stage); the partner rules require sub stage &lt;= main stage.</summary>
        /// <remarks>Pre: none. Post: a defined CreatureStage (Juvenile for default(SpeciesInfo)). Side effects: none.</remarks>
        public CreatureStage Stage { get; }

        /// <summary>Single life/field utility move or trait for this form (CreatureDef.FieldUtility).</summary>
        /// <remarks>Pre: none. Post: a defined FieldUtility (None for default(SpeciesInfo)). Side effects: none.</remarks>
        public FieldUtility FieldUtility { get; }

        /// <summary>Innate elemental resistance for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element is a defined Element. Post: innate resist value (100 for default(SpeciesInfo)). Side effects: none.</remarks>
        public int GetResist(Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be a defined Element");
            return (_resist ?? DefaultResists)[(int)element];
        }

        /// <summary>Innate elemental mastery for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element is a defined Element. Post: &gt;= 0 (0 for default(SpeciesInfo)). Side effects: none.</remarks>
        public int GetMastery(Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be a defined Element");
            return (_mastery ?? DefaultMasteries)[(int)element];
        }
    }

    /// <summary>Species data access for the partner rules; an interface so tests need no ScriptableObjects.</summary>
    /// <remarks>
    /// Pre: implementations are read-only views over data.
    /// Post: see <see cref="TryGet"/>.
    /// Side effects: none.
    /// </remarks>
    public interface ISpeciesLookup
    {
        /// <summary>Finds a species by id.</summary>
        /// <remarks>
        /// Pre: speciesId non-null.
        /// Post: true iff the species exists, then info describes it; false (info default) otherwise.
        /// Side effects: none (may build a cache on first use).
        /// </remarks>
        bool TryGet(string speciesId, out SpeciesInfo info);
    }
}
