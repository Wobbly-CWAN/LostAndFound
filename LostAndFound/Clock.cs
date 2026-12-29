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
        internal bool SquareLoaded;
        internal bool Kept;
        internal bool KeepFailed;
        internal bool FromScene;
        internal bool TwinAlive;
        internal double SinceAway;
        /// <summary>Infinite with no player positions.</summary>
        internal double NearestPlayerToItem;
        internal bool PlayerAtOrigin;
        internal double Clock;
        internal double Dt;
        internal double Timeout;
    }

    internal enum ClockStep { Reset, Pause, Run }

    internal enum Verdict { Nothing, Hold, Release, GoHome }

    internal enum HomeStep { Move, DestroyOurs, GiveUp }

    /// <summary>When a lost item goes home. No Unity types: the offline tests link this file.</summary>
    internal static class Clock
    {
        /// <summary>What the clock of lost time does now. A different ruling on the clock changes only this.</summary>
        internal static ClockStep ClockRule(in Facts f)
        {
            if (f.Held || f.Home) return ClockStep.Reset;
            bool near = f.NearestPlayerToItem <= Tuning.NearHold;
            if (f.Wet) return near && Tuning.NearHoldsWet ? ClockStep.Pause : ClockStep.Run;
            if (f.Rescued) return near && Tuning.NearHoldsRescued ? ClockStep.Pause : ClockStep.Run;
            if (!f.SquareLoaded) return ClockStep.Run;
            // Dry land in a loaded area.
            return Tuning.DryLandRuns && !near ? ClockStep.Run : ClockStep.Pause;
        }

        /// <summary>The first thing to do for an item, and its clock after this decide.</summary>
        internal static Verdict Decide(in Facts f, out double newClock)
        {
            // Read first: newClock may be the very field f.Clock.
            double clock = f.Clock;
            newClock = 0;
            if (!f.Managed) return Verdict.Nothing;

            var step = ClockRule(f);
            if (step == ClockStep.Pause) newClock = clock;
            else if (step == ClockStep.Run) newClock = clock + f.Dt;

            bool away = !f.Home;
            if (!f.Kept && !f.KeepFailed && (!f.FromScene || away)) return Verdict.Hold;
            if (f.Kept && f.FromScene && f.HomeAtRest) return Verdict.Release;

            bool lost = away && !f.Held && (f.Wet || f.Rescued || !f.SquareLoaded);
            if (f.TwinAlive && !f.Held && f.NearestPlayerToItem > Tuning.NearHold && (lost || f.Home)) return Verdict.GoHome;

            if (newClock >= f.Timeout) return Verdict.GoHome;

            // A player is back where the item was found. A floating or rescued item doesn't wait for them to step back.
            bool nearBlocks = f.NearestPlayerToItem <= Tuning.NearHold && !f.Wet && !f.Rescued;
            if (away && !f.Held && f.SinceAway >= Tuning.ReleaseGrace && f.PlayerAtOrigin && !nearBlocks) return Verdict.GoHome;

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
