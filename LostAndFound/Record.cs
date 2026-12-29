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
        internal string Name;
        internal Vector3 LastSeen;
        internal float Half;

        internal Vector3 Origin;
        /// <summary>Where it was first seen, which Origin may replace. A reloaded scene's original appears here.</summary>
        internal Vector3 Spawn;
        internal Quaternion OriginTurn;
        internal bool OriginSafe;
        internal bool FromScene;
        internal Scene OriginScene;
        /// <summary>The scene of its own (a cave, an interior) the origin is in, null for none.</summary>
        internal string OriginAreaPath;
        /// <summary>The scene of its own the item lies in, null for none.</summary>
        internal string AreaPath;
        /// <summary>The scene of its own the newest dry trail point is in, null for none.</summary>
        internal string TrailAreaPath;

        /// <summary>Held still while its room is unloaded, and what to give back afterwards.</summary>
        internal bool Parked;
        internal bool ParkKinematic;
        internal bool ParkMoveScene;
        /// <summary>Decides in a row a parked item's room has been loaded.</summary>
        internal int RoomSeen;

        internal bool Kept;
        internal bool KeepFailed;
        internal bool WasAllowed;
        internal bool Rescued;
        internal bool Dying;
        internal int DyingFrame;

        internal float LastRescue = float.NegativeInfinity;
        internal double Clock;

        internal readonly HashSet<Water> Waters = new HashSet<Water>();
        /// <summary>What the overlap test said when the mod last moved or read the item.</summary>
        internal bool MaskHint;
        /// <summary>Time.fixedTime of that read.</summary>
        internal float MaskHintAt = float.NegativeInfinity;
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
