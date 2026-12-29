namespace LostAndFound
{
    /// <summary>
    /// Every number the mod goes by. Metres, seconds and 1/second. No Unity types: the offline tests link
    /// this file.
    /// </summary>
    internal static class Tuning
    {
        // Home and the clock
        internal const double HomeRadius = 3;
        internal const double NearItem = 30;
        internal const double OriginNear = 30;
        internal const double AreaRay = 3;

        // Floating
        internal const double Lift = 2;
        internal const double DampUp = 6;
        internal const double DampFlat = 2;
        internal const double DampSpin = 2;
        internal const double HalfMin = 0.1;
        internal const double HalfMax = 0.5;
        internal const double WetShare = 0.4;
        internal const double MaxDepth = 60;
        /// <summary>Physics steps the overlap test stands in for the game's own mask field after the mod moved an item:
        /// the field follows at the next trigger pass.</summary>
        internal const double MaskHintSteps = 2.5;

        // Dry trail and rescue
        internal const int TrailPoints = 8;
        internal const double TrailEvery = 0.5;
        internal const double TrailAge = 2;
        internal const double TrailNear = 16;
        internal const double TrailMax = 150;
        internal static readonly int[] Rings = { 4, 8, 16, 32, 64, 128 };
        internal const int Directions = 12;
        internal const int MaxChecks = 12;
        internal const double ReturnCheck = 3;
        internal const double ReturnMiss = 5;
        internal const double BarrierLoop = 10;

        // Tracking
        internal const double TwinRadius = 0.5;
        internal const double DecideEvery = 0.5;
        internal const double GraveAge = 30;
        internal const double PlaceClear = 1;

        /// <summary>Seconds in place of the setting, 0 for off. Only the self-test sets it.</summary>
        internal static double TimeoutOverride = 0;

        /// <summary>How long an item may be lost, in seconds, for the setting's whole minutes.</summary>
        internal static double TimeoutSeconds(int minutes) => TimeoutOverride > 0 ? TimeoutOverride : System.Math.Max(1, minutes) * 60.0;
    }
}
