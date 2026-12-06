using Cosmimera.Core.Contracts;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Z-A style segmented overload gauge spent to upgrade moves into Plus Moves.
    /// REQ: docs/design/combat.md#強化招式.
    /// </summary>
    /// <remarks>
    /// Pre: max >= 1; 1 &lt;= segmentCost &lt;= max.
    /// Post: Current stays in 0..Max; deterministic and allocation-free after construction.
    /// Side effects: mutates Current on Add, TryConsumeSegment, and Reset.
    /// </remarks>
    public sealed class OverloadGauge
    {
        /// <summary>Creates a new gauge starting at 0.</summary>
        /// <remarks>
        /// Pre: max >= 1; 1 &lt;= segmentCost &lt;= max.
        /// Post: Current == 0; Max == max; SegmentCost == segmentCost.
        /// Side effects: allocates this instance.
        /// </remarks>
        public OverloadGauge(int max = 1000, int segmentCost = 250)
        {
            Contract.Requires(max >= 1, "max must be >= 1");
            Contract.Requires(segmentCost >= 1 && segmentCost <= max, "segmentCost must be 1..max");
            Max = max;
            SegmentCost = segmentCost;
        }

        /// <summary>Maximum gauge value.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int Max { get; }

        /// <summary>Gauge cost of one Plus Move segment.</summary>
        /// <remarks>Pre: none. Post: 1..Max. Side effects: none.</remarks>
        public int SegmentCost { get; }

        /// <summary>Current accumulated gauge value.</summary>
        /// <remarks>Pre: none. Post: 0..Max. Side effects: none.</remarks>
        public int Current { get; private set; }

        /// <summary>Number of whole segments ready to spend.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int AvailableSegments => Current / SegmentCost;

        /// <summary>Whether the gauge is at maximum capacity.</summary>
        /// <remarks>Pre: none. Post: true iff Current >= Max. Side effects: none.</remarks>
        public bool IsFull => Current >= Max;

        /// <summary>Adds <paramref name="amount"/> to the gauge, clamped at <see cref="Max"/>.</summary>
        /// <remarks>
        /// Pre: amount >= 0.
        /// Post: Current == min(Max, old Current + amount).
        /// Side effects: mutates Current.
        /// </remarks>
        public void Add(int amount)
        {
            Contract.Requires(amount >= 0, "amount must be >= 0");
            if (amount == 0 || Current >= Max)
            {
                return;
            }

            long next = (long)Current + amount;
            Current = next > Max ? Max : (int)next;
        }

        /// <summary>Attempts to spend one segment (<see cref="SegmentCost"/>) for a Plus Move.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true and subtracts SegmentCost iff old Current >= SegmentCost; otherwise returns false and leaves Current unchanged.
        /// Side effects: mutates Current on success.
        /// </remarks>
        public bool TryConsumeSegment()
        {
            if (Current < SegmentCost)
            {
                return false;
            }

            Current -= SegmentCost;
            return true;
        }

        /// <summary>Resets the gauge to 0 (on battle end or disengage).</summary>
        /// <remarks>Pre: none. Post: Current == 0. Side effects: mutates Current.</remarks>
        public void Reset()
        {
            Current = 0;
        }
    }
}
