using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LostAndFound
{
    /// <summary>What the host remembers about one counted item. Held and managed are read from the game, never stored.</summary>
    internal sealed class Record
    {
        /// <summary>The item's instance id, still known after the item is gone.</summary>
        internal int Id;
        internal DynamicObject Item;
        internal WorldDynamicObject World;
        internal Rigidbody Body;
        internal string AssetId;
        internal float Half;

        internal Vector3 Origin;
        internal Quaternion OriginTurn;
        internal bool OriginSafe;
        internal bool FromScene;
        internal Scene OriginScene;

        internal bool Kept;
        internal bool KeepFailed;
        internal bool WasAllowed;
        internal bool Rescued;
        internal bool Dying;
        internal int DyingFrame;

        internal float LastRelease = float.NegativeInfinity;
        internal float LastHome;
        internal float LastRescue = float.NegativeInfinity;
        internal double Clock;

        internal readonly HashSet<Water> Waters = new HashSet<Water>();
        internal bool InMask;
        internal bool Wet;
        internal ModClaim Claim;
        internal DryTrail Trail = new DryTrail();
        internal DynamicObject Twin;

        /// <summary>When it was last moved home and not yet checked, 0 for no check due.</summary>
        internal float ReturnedAt;
        internal int ReturnTries;
        /// <summary>Since when it has been at rest at home, negative while it isn't.</summary>
        internal float AtRestSince = -1;

        internal bool Managed => !Game.IsOriginal(World);

        internal Vector3 Position => Body ? Body.transform.position : Item.transform.position;

        internal void DisposeClaim()
        {
            Claim?.Dispose();
            Claim = null;
        }
    }
}
