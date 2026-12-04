using System;
using System.Collections.Generic;
using HarmonyLib;
using ItemStats.Tracking;
using UnityEngine;

namespace ItemStats.Patches
{
    /// <summary>
    /// The void staff shoots a SlowProjectile that knows the player. On impact the projectile spawns a field
    /// ("Slow Walker Attack Void Staff Edition": a SlowWalkerAttack without a monster) and passes nothing to it.
    /// The field pulls items in and hits them with its own HurtColliders. So the player is linked to the field here:
    /// the projectile remembers where it spawned something, and a monster-less SlowWalkerAttack that starts
    /// at that spot a moment later belongs to that player. Only on the host (the projectile spawns the field only there).
    /// </summary>
    internal static class VoidStaffState
    {
        /// <summary>SlowWalkerAttack.Start runs on the next frame after the spawn.</summary>
        private const float SpawnMatchSeconds = 1f;

        /// <summary>The field spawns at the impact point, slightly moved back along the projectile's path.</summary>
        private const float SpawnMatchDistance = 2f;

        private static readonly List<(PlayerAvatar Player, Vector3 Position, float Time)> RecentSpawns =
            new List<(PlayerAvatar, Vector3, float)>();

        private static readonly Dictionary<SlowWalkerAttack, PlayerAvatar> Fields =
            new Dictionary<SlowWalkerAttack, PlayerAvatar>();

        /// <summary>A projectile is about to spawn its on-hit object at <paramref name="position"/>.</summary>
        public static void OnProjectileHit(SlowProjectile projectile, Vector3 position)
        {
            if (!LevelTracker.Active || projectile.destroyed || projectile.playerCausingHurt == null ||
                !projectile.prefabToInstantiateOnHit.IsValid())
                return;
            RecentSpawns.RemoveAll(s => Time.time - s.Time > SpawnMatchSeconds);
            RecentSpawns.Add((projectile.playerCausingHurt, position, Time.time));
        }

        /// <summary>A SlowWalkerAttack started: if it has no monster and a projectile just hit here, it is a staff field.</summary>
        public static void OnFieldStart(SlowWalkerAttack field)
        {
            if (field.enemy != null || RecentSpawns.Count == 0)
                return;

            // Drop destroyed fields (Unity null) so the dictionary does not grow over the run.
            var dead = new List<SlowWalkerAttack>();
            foreach (var key in Fields.Keys)
                if (key == null)
                    dead.Add(key);
            foreach (var key in dead)
                Fields.Remove(key);

            int best = -1;
            float bestDistance = SpawnMatchDistance;
            Vector3 position = field.transform.position;
            for (int i = 0; i < RecentSpawns.Count; i++)
            {
                var spawn = RecentSpawns[i];
                if (Time.time - spawn.Time > SpawnMatchSeconds || spawn.Player == null)
                    continue;
                float distance = Vector3.Distance(spawn.Position, position);
                if (distance <= bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
            if (best < 0)
                return;

            var player = RecentSpawns[best].Player;
            RecentSpawns.RemoveAt(best);
            Fields[field] = player;
            if (LevelTracker.EventsOn)
                Plugin.Log.LogInfo($"[event] void staff field cast by {LevelTracker.Describe(new DamageCause(CauseKind.Player, LevelTracker.PlayerId(player)))}");
        }

        /// <summary>The player who cast the void staff field the HurtCollider belongs to, or null.</summary>
        public static PlayerAvatar FieldOwner(HurtCollider hurtCollider)
        {
            if (Fields.Count == 0)
                return null;
            var field = hurtCollider.GetComponentInParent<SlowWalkerAttack>();
            return FieldOwner(field);
        }

        public static PlayerAvatar FieldOwner(SlowWalkerAttack field)
        {
            if (field == null || field.enemy != null || !Fields.TryGetValue(field, out var player) || player == null)
                return null;
            return player;
        }
    }

    [HarmonyPatch(typeof(SlowProjectile))]
    internal static class SlowProjectilePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch("DestroyLogic")]
        private static void DestroyLogicPrefix(SlowProjectile __instance)
        {
            try
            {
                VoidStaffState.OnProjectileHit(__instance, __instance.transform.position);
            }
            catch (Exception e)
            {
                Errors.Report("SlowProjectile DestroyLogic patch", e);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch("ExplosionRPC")]
        private static void ExplosionRpcPrefix(SlowProjectile __instance, Vector3 _position)
        {
            try
            {
                VoidStaffState.OnProjectileHit(__instance, _position);
            }
            catch (Exception e)
            {
                Errors.Report("SlowProjectile ExplosionRPC patch", e);
            }
        }
    }

    [HarmonyPatch(typeof(SlowWalkerAttack))]
    internal static class SlowWalkerAttackPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch("Start")]
        private static void StartPostfix(SlowWalkerAttack __instance)
        {
            try
            {
                if (LevelTracker.Active)
                    VoidStaffState.OnFieldStart(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("SlowWalkerAttack Start patch", e);
            }
        }

        /// <summary>
        /// The field refreshes the list of pulled objects 5× per second. Their impacts while being pulled
        /// (into a wall, into each other) belong to the field's owner.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch("StandaloneSuckInUpdate")]
        private static void StandaloneSuckInUpdatePostfix(SlowWalkerAttack __instance)
        {
            try
            {
                if (!LevelTracker.Active)
                    return;
                var owner = VoidStaffState.FieldOwner(__instance);
                if (owner == null)
                    return;
                var cause = new DamageCause(CauseKind.Player, LevelTracker.PlayerId(owner));
                foreach (var grabObject in __instance.physGrabObjects)
                {
                    if (grabObject == null)
                        continue;
                    var valuable = grabObject.GetComponent<ValuableObject>();
                    if (valuable != null)
                        LevelTracker.OnPulled(valuable, cause);
                }
            }
            catch (Exception e)
            {
                Errors.Report("SlowWalkerAttack suck-in patch", e);
            }
        }
    }
}
