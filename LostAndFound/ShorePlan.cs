using System;
using System.Collections.Generic;

namespace LostAndFound
{
    /// <summary>Where the ring search looks for dry ground. No Unity types: the offline tests link this file.</summary>
    internal static class ShorePlan
    {
        /// <summary>
        /// The columns around the contact point in search order, nearest ring first. ring is the index in
        /// Tuning.Rings.
        /// </summary>
        internal static IEnumerable<(double dx, double dz, int ring)> Columns()
        {
            for (int ring = 0; ring < Tuning.Rings.Length; ring++)
                for (int i = 0; i < Tuning.Directions; i++)
                {
                    double angle = 2 * Math.PI * i / Tuning.Directions;
                    yield return (Tuning.Rings[ring] * Math.Cos(angle), Tuning.Rings[ring] * Math.Sin(angle), ring);
                }
        }
    }
}
