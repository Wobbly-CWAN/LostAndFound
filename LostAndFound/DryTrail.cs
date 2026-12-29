namespace LostAndFound
{
    /// <summary>A point in the world, y up.</summary>
    internal readonly struct P3
    {
        internal readonly double X, Y, Z;

        internal P3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>
    /// The last few dry places an item has been, with their times. No Unity types: the offline tests link
    /// this file.
    /// </summary>
    internal sealed class DryTrail
    {
        private readonly P3[] points = new P3[Tuning.TrailPoints];
        private readonly double[] times = new double[Tuning.TrailPoints];
        private int next, count;

        internal void Add(P3 point, double now)
        {
            points[next] = point;
            times[next] = now;
            next = (next + 1) % points.Length;
            if (count < points.Length) count++;
        }

        /// <summary>The newest point, null while there is none.</summary>
        internal P3? Newest => count == 0 ? (P3?)null : points[Back(1)];

        /// <summary>The newest point at least minAge old and within maxDistance of from.</summary>
        internal bool Pick(double now, double minAge, P3 from, double maxDistance, out P3 point)
        {
            for (int i = 1; i <= count; i++)
            {
                int at = Back(i);
                if (now - times[at] < minAge) continue;
                double x = points[at].X - from.X, y = points[at].Y - from.Y, z = points[at].Z - from.Z;
                if (x * x + y * y + z * z > maxDistance * maxDistance) continue;
                point = points[at];
                return true;
            }
            point = default;
            return false;
        }

        // The slot of the i-th newest point, from 1.
        private int Back(int i) => (next - i + points.Length) % points.Length;
    }
}
