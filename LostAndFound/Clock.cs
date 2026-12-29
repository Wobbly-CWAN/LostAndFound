namespace LostAndFound
{
    /// <summary>What the tracker knows about one item at a decide.</summary>
    internal struct Facts
    {
        internal bool Managed;
        internal bool Held;
        internal bool Home;
        internal bool HomeAtRest;
        internal bool Wet;
        internal bool Rescued;
        internal bool AreaLoaded;
        internal bool OriginAreaLoaded;
        internal bool Kept;
        internal bool KeepFailed;
        internal bool FromScene;
        internal bool TwinAlive;
        /// <summary>Infinite with no player positions.</summary>
        internal double NearestPlayerToItem;
        internal bool PlayerAtOrigin;
        internal double Clock;
        internal double Dt;
        internal double Timeout;
    }

    internal enum ClockStep { Reset, Run }

    internal enum Verdict { Nothing, Hold, Release, GoHome }

    internal enum HomeStep { Move, DestroyOurs, GiveUp }

    /// <summary>When a lost item goes home. No Unity types: the offline tests link this file.</summary>
    internal static class Clock
    {
        /// <summary>What the clock of lost time does now: it runs or it is zero.</summary>
        internal static ClockStep ClockRule(in Facts f)
        {
            if (f.Held || f.Home) return ClockStep.Reset;
            if (f.NearestPlayerToItem <= Tuning.NearItem) return ClockStep.Reset;   // rule 1
            return f.AreaLoaded ? ClockStep.Reset : ClockStep.Run;                  // rule 2
        }

        /// <summary>The first thing to do for an item, and its clock after this decide.</summary>
        internal static Verdict Decide(in Facts f, out double newClock)
        {
            // Read first: newClock may be the very field f.Clock.
            double clock = f.Clock;
            newClock = 0;
            if (!f.Managed) return Verdict.Nothing;
            if (ClockRule(f) == ClockStep.Run) newClock = clock + f.Dt;

            bool away = !f.Home;
            bool near = f.NearestPlayerToItem <= Tuning.NearItem;
            if (!f.Kept && !f.KeepFailed && (!f.FromScene || away)) return Verdict.Hold;
            if (f.Kept && f.FromScene && f.HomeAtRest) return Verdict.Release;

            bool lost = away && !f.Held && (f.Wet || f.Rescued || !f.AreaLoaded);
            if (f.TwinAlive && !f.Held && !near && (lost || f.Home)) return Verdict.GoHome;

            if (newClock >= f.Timeout) return Verdict.GoHome;                        // rule 2
            if (away && !f.Held && !near && f.PlayerAtOrigin && f.OriginAreaLoaded) return Verdict.GoHome;   // rule 3
            return Verdict.Nothing;
        }

        /// <summary>How an item goes home.</summary>
        /// <param name="originSafe">An unsafe origin is one that no dry trail point has replaced yet.</param>
        internal static HomeStep HomeAction(bool twinAlive, bool fromScene, bool originSceneLoaded, bool originSafe)
        {
            if (twinAlive) return HomeStep.DestroyOurs;
            if (fromScene && !originSceneLoaded) return HomeStep.DestroyOurs;
            if (!originSafe) return HomeStep.GiveUp;
            return HomeStep.Move;
        }
    }
}
