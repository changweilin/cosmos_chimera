using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.GameData
{
    /// <summary>Injury marks a wild individual carries; kept as appearance only after capture.</summary>
    /// <remarks>REQ: docs/design/planet-world.md#自然生物 (疤痕／缺角). Pre: none. Post: stable values (saved). Side effects: none.</remarks>
    [Flags]
    public enum InjuryMarks
    {
        None = 0,
        Scar = 1,
        ChippedHorn = 2,
    }

    /// <summary>
    /// Cosmetic traits of one creature individual (body size, coat shade, injury marks). Shared by world generation,
    /// combat views and the save, so it lives below all of them. REQ: docs/design/planet-world.md#自然生物.
    /// </summary>
    /// <remarks>
    /// Pre: construct through the constructor or <see cref="Neutral"/>; default(IndividualLook) has SizePermille 0 and is
    ///      not a valid look.
    /// Post: immutable; SizePermille in [MinSizePermille, MaxSizePermille], ShadePermille in [-MaxShadePermille,
    ///       MaxShadePermille], Marks a combination of defined flags.
    /// Side effects: none.
    /// </remarks>
    public readonly struct IndividualLook : IEquatable<IndividualLook>
    {
        /// <summary>Smallest body size (‰ of the species size): −8 %.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MinSizePermille = 920;

        /// <summary>Largest body size (‰ of the species size): +8 %.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxSizePermille = 1080;

        /// <summary>Largest coat lightening/darkening magnitude (‰ toward white or black).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxShadePermille = 120;

        private const InjuryMarks AllMarks = InjuryMarks.Scar | InjuryMarks.ChippedHorn;

        /// <summary>Creates a look from already-drawn values (generation, saves, tests).</summary>
        /// <remarks>
        /// Pre: sizePermille in [MinSizePermille, MaxSizePermille]; |shadePermille| &lt;= MaxShadePermille; marks uses only
        ///      defined flags.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public IndividualLook(int sizePermille, int shadePermille, InjuryMarks marks)
        {
            Contract.Requires(IsValid(sizePermille, shadePermille, marks), "individual look out of range");
            SizePermille = sizePermille;
            ShadePermille = shadePermille;
            Marks = marks;
        }

        /// <summary>The species-average look: full size, base coat, no marks.</summary>
        /// <remarks>Pre: none. Post: SizePermille 1000, ShadePermille 0, Marks None. Side effects: none.</remarks>
        public static IndividualLook Neutral => new IndividualLook(1000, 0, InjuryMarks.None);

        /// <summary>Body size in ‰ of the species size (scales the model only; hit volumes are untouched).</summary>
        /// <remarks>Pre: none. Post: in [MinSizePermille, MaxSizePermille] for a constructed value. Side effects: none.</remarks>
        public int SizePermille { get; }

        /// <summary>Coat shade: positive lightens toward white, negative darkens toward black (‰ of the blend).</summary>
        /// <remarks>Pre: none. Post: |value| &lt;= MaxShadePermille. Side effects: none.</remarks>
        public int ShadePermille { get; }

        /// <summary>Injury marks (scar, chipped horn).</summary>
        /// <remarks>Pre: none. Post: only defined flags. Side effects: none.</remarks>
        public InjuryMarks Marks { get; }

        /// <summary>Whether the values would form a valid look (used by save loading to refuse bad data in every build).</summary>
        /// <remarks>Pre: none. Post: true iff the constructor's Pre holds. Side effects: none.</remarks>
        public static bool IsValid(int sizePermille, int shadePermille, InjuryMarks marks)
            => sizePermille >= MinSizePermille && sizePermille <= MaxSizePermille &&
                shadePermille >= -MaxShadePermille && shadePermille <= MaxShadePermille &&
                (marks & ~AllMarks) == 0;

        /// <inheritdoc/>
        public bool Equals(IndividualLook other)
            => SizePermille == other.SizePermille && ShadePermille == other.ShadePermille && Marks == other.Marks;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is IndividualLook other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => (SizePermille * 397) ^ (ShadePermille * 31) ^ (int)Marks;
    }
}
