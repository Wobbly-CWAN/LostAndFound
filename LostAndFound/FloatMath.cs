using System;

namespace LostAndFound
{
    /// <summary>A vector, y up.</summary>
    internal readonly struct V3
    {
        internal readonly double X, Y, Z;

        internal V3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>One step's push on a floating item, on top of gravity.</summary>
    internal readonly struct FloatPush
    {
        /// <summary>For ForceMode.Acceleration.</summary>
        internal readonly V3 Acceleration;

        internal readonly V3 AngularAcceleration;

        /// <summary>The part of the item under water, 0 to 1. At 0 there is nothing to apply.</summary>
        internal readonly double Share;

        internal FloatPush(V3 acceleration, V3 angularAcceleration, double share)
        {
            Acceleration = acceleration;
            AngularAcceleration = angularAcceleration;
            Share = share;
        }
    }

    /// <summary>The floating force. No Unity types: the offline tests link this file.</summary>
    internal static class FloatMath
    {
        /// <param name="half">The item's half height, held within HalfMin and HalfMax.</param>
        /// <param name="gravity">The size of gravity, positive.</param>
        internal static FloatPush Step(double surface, double centreY, double half, V3 velocity, V3 spin, double gravity)
        {
            double h = Math.Max(Tuning.HalfMin, Math.Min(Tuning.HalfMax, half));
            double depth = surface - centreY;
            double s = Math.Max(0, Math.Min(1, (depth + h) / (2 * h)));
            if (depth > Tuning.MaxDepth || s <= 0) return default;

            // The vertical damping is not scaled by s, or a small item leaves the water on the way up.
            var push = new V3(
                -Tuning.DampFlat * velocity.X * s,
                gravity * Tuning.Lift * s - Tuning.DampUp * velocity.Y,
                -Tuning.DampFlat * velocity.Z * s);
            var turn = new V3(-Tuning.DampSpin * spin.X * s, -Tuning.DampSpin * spin.Y * s, -Tuning.DampSpin * spin.Z * s);
            return new FloatPush(push, turn, s);
        }

        /// <summary>Whether the overlap test still counts: the game's field hasn't had its trigger pass yet.</summary>
        internal static bool HintFresh(double fixedTime, double readAt, double step) =>
            fixedTime <= readAt + Tuning.MaskHintSteps * step;

        /// <summary>In a dry room below the water line: the hint while it is fresh, then the game's own field.</summary>
        internal static bool Masked(bool hint, bool hintFresh, bool field) => hintFresh ? hint : field;
    }
}
