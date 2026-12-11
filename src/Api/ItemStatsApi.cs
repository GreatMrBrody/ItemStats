using System;
using System.Collections.Generic;
using System.Linq;
using ItemStats.Tracking;

namespace ItemStats.Api
{
    /// <summary>What happened to a valuable.</summary>
    public enum ValuableFate
    {
        InLevel,
        Extracted,
        Destroyed,
        /// <summary>Absorbed by a valuable box; the box carries its value.</summary>
        InBox,
    }

    /// <summary>Who or what caused a loss of value (inferred by ItemStats, the game does not report it).</summary>
    public enum DamageSource
    {
        Player,
        Monster,
        Trap,
        Environment,
    }

    /// <summary>Immutable snapshot of one tracked valuable.</summary>
    public readonly struct ValuableInfo
    {
        public readonly int InstanceId;
        public readonly string Name;
        /// <summary>The game object, or null if it no longer exists when the snapshot is taken. The reference is never cleared by the mod, so a snapshot from an event raised before the game removes the object (extracted, destroyed, absorbed by a box) can still hold it, and it then becomes a destroyed Unity object later: check it with Unity's null check before use.</summary>
        public readonly ValuableObject Valuable;
        public readonly float OriginalValue;
        /// <summary>Total value lost so far.</summary>
        public readonly float Damage;
        public readonly ValuableFate Fate;
        /// <summary>Photon actor number of the first player who picked it up, or -1.</summary>
        public readonly int FirstGrabberActor;
        public readonly bool IsOrb;
        public readonly bool IsBonus;
        /// <summary>Value at the moment of sale (only meaningful when Fate is Extracted).</summary>
        public readonly float ExtractedValue;

        public ValuableInfo(int instanceId, string name, ValuableObject valuable, float originalValue, float damage,
            ValuableFate fate, int firstGrabberActor, bool isOrb, bool isBonus, float extractedValue)
        {
            InstanceId = instanceId;
            Name = name;
            Valuable = valuable;
            OriginalValue = originalValue;
            Damage = damage;
            Fate = fate;
            FirstGrabberActor = firstGrabberActor;
            IsOrb = isOrb;
            IsBonus = isBonus;
            ExtractedValue = extractedValue;
        }
    }

    /// <summary>
    /// Read-only API for other mods. Data exists only on the host (or in singleplayer).
    /// Events are raised on the main thread; an exception in a subscriber is logged and does not affect ItemStats.
    /// </summary>
    public static class ItemStatsApi
    {
        public const int Version = 1;

        /// <summary>True while ItemStats tracks the current level (host or singleplayer, inside a level).</summary>
        public static bool IsTracking => LevelTracker.Active && LevelTracker.HasData;

        /// <summary>Snapshot of all records, including bonus items and orbs (see IsBonus / IsOrb).</summary>
        public static IReadOnlyList<ValuableInfo> GetValuables() =>
            LevelTracker.Active ? LevelTracker.AllRecords().Select(From).ToList() : new List<ValuableInfo>();

        /// <summary>First valuable registered in a new level.</summary>
        public static event Action LevelStarted;
        /// <summary>The level ended and the summary was produced.</summary>
        public static event Action LevelEnded;
        /// <summary>A valuable was picked up for the first time (info, actor number).</summary>
        public static event Action<ValuableInfo, int> Found;
        /// <summary>A valuable lost value (info, amount lost, source, actor number or -1). Also fires for orbs and bonus items: filter on IsOrb/IsBonus.</summary>
        public static event Action<ValuableInfo, float, DamageSource, int> Damaged;
        /// <summary>A valuable was extracted.</summary>
        public static event Action<ValuableInfo> Extracted;
        /// <summary>A valuable was destroyed (info, source, actor number or -1).</summary>
        public static event Action<ValuableInfo, DamageSource, int> Destroyed;

        internal static ValuableInfo From(ItemRecord r) => new ValuableInfo(
            r.InstanceId, r.Name, r.Valuable != null ? r.Valuable : null, r.OriginalValue, r.Damage,
            MapFate(r.Fate), r.FirstGrabber, r.IsOrb, r.IsBonus, r.ExtractedValue);

        private static ValuableFate MapFate(ItemFate fate)
        {
            switch (fate)
            {
                case ItemFate.Extracted: return ValuableFate.Extracted;
                case ItemFate.Destroyed: return ValuableFate.Destroyed;
                case ItemFate.InBox: return ValuableFate.InBox;
                default: return ValuableFate.InLevel;
            }
        }

        private static DamageSource MapSource(DamageCause cause)
        {
            switch (cause.Kind)
            {
                case CauseKind.Player: return DamageSource.Player;
                case CauseKind.Monster: return DamageSource.Monster;
                case CauseKind.Trap: return DamageSource.Trap;
                default: return DamageSource.Environment;
            }
        }

        private static int Actor(DamageCause cause) => cause.Kind == CauseKind.Player ? cause.PlayerId : -1;

        // ───────────── raising (internal, called by LevelTracker) ─────────────

        internal static void RaiseLevelStarted() => Safe("LevelStarted", LevelStarted);

        internal static void RaiseLevelEnded() => Safe("LevelEnded", LevelEnded);

        internal static void RaiseFound(ItemRecord r, int actor) =>
            Safe("Found", Found, From(r), actor);

        internal static void RaiseDamaged(ItemRecord r, float amount, DamageCause cause) =>
            Safe("Damaged", Damaged, From(r), amount, MapSource(cause), Actor(cause));

        internal static void RaiseExtracted(ItemRecord r) =>
            Safe("Extracted", Extracted, From(r));

        internal static void RaiseDestroyed(ItemRecord r, DamageCause cause) =>
            Safe("Destroyed", Destroyed, From(r), MapSource(cause), Actor(cause));

        /// <summary>Invokes every subscriber separately, so one throwing does not skip the rest.</summary>
        private static void Safe(string name, Delegate handlers, params object[] args)
        {
            if (handlers == null)
                return;
            foreach (var handler in handlers.GetInvocationList())
            {
                try
                {
                    handler.DynamicInvoke(args);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"ItemStatsApi.{name} subscriber threw: {(e.InnerException ?? e)}");
                }
            }
        }
    }
}
