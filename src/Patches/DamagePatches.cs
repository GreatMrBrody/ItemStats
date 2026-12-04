using System;
using HarmonyLib;
using ItemStats.Tracking;
using UnityEngine;

namespace ItemStats.Patches
{
    /// <summary>
    /// Damage and destruction. Only one place lowers an item's value: BreakRPC.
    /// Exact loss = value before − value after (clamped to 0).
    /// </summary>
    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector))]
    internal static class DamagePatches
    {
        internal struct BreakState
        {
            public bool Track;
            public float Before;
            public DamageCause Cause;
            public string Source;
        }

        [HarmonyPrefix]
        [HarmonyPatch("BreakRPC")]
        private static void BreakRpcPrefix(PhysGrabObjectImpactDetector __instance, bool _loseValue, out BreakState __state)
        {
            __state = default;
            try
            {
                var valuable = __instance.valuableObject;
                if (!_loseValue || valuable == null || !LevelTracker.IsTracked(valuable))
                    return;

                __state.Before = valuable.dollarValueCurrent;
                __state.Cause = LevelTracker.ResolveCause(valuable, __instance.physGrabObject, out __state.Source);

                // DestroyObject may be called inside BreakRPC, so it should know the same cause.
                LevelTracker.CurrentBreakCause = __state.Cause;
                // Set last: if anything above fails, the postfix must not work with an incomplete state.
                __state.Track = true;
            }
            catch (Exception e)
            {
                Errors.Report("BreakRPC prefix", e);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("BreakRPC")]
        private static void BreakRpcPostfix(PhysGrabObjectImpactDetector __instance, BreakState __state)
        {
            LevelTracker.CurrentBreakCause = null;
            if (!__state.Track)
                return;
            try
            {
                var valuable = __instance.valuableObject;
                // On destruction OnDestroyed already booked the rest of the value; here only the difference down to zero.
                float after = Mathf.Max(valuable.dollarValueCurrent, 0f);
                LevelTracker.OnValueLost(valuable, __state.Before - after, __state.Cause);
                if (LevelTracker.EventsOn)
                    LevelTracker.LogEvent(valuable,
                        $"-${__state.Before - after:N0} ({__state.Before:N0} -> {after:N0}), " +
                        $"cause: {LevelTracker.Describe(__state.Cause)} [{__state.Source}]");
            }
            catch (Exception e)
            {
                Errors.Report("BreakRPC postfix", e);
            }
        }

        /// <summary>
        /// Always runs, even when the game's BreakRPC throws (then the postfix does not run).
        /// Otherwise CurrentBreakCause would stay set and the next destruction would get the old cause.
        /// </summary>
        [HarmonyFinalizer]
        [HarmonyPatch("BreakRPC")]
        private static void BreakRpcFinalizer()
        {
            LevelTracker.CurrentBreakCause = null;
        }

        /// <summary>Destruction: after damage, by falling into the void (y &lt; −50) or directly by an attack.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PhysGrabObjectImpactDetector.DestroyObject))]
        private static void DestroyObjectPrefix(PhysGrabObjectImpactDetector __instance, bool forced)
        {
            try
            {
                // Same conditions as the game: otherwise nothing gets destroyed.
                if (__instance.destroyDisable && !forced)
                    return;
                if (__instance.physGrabObject == null || __instance.physGrabObject.dead)
                    return;

                var valuable = __instance.valuableObject;
                if (valuable == null)
                {
                    var cosmetic = __instance.GetComponent<CosmeticWorldObject>();
                    if (cosmetic != null)
                        LevelTracker.OnCosmeticDestroyed(cosmetic);
                    return;
                }
                if (!LevelTracker.IsTracked(valuable))
                    return;

                string source = "BreakRPC";
                var cause = LevelTracker.CurrentBreakCause
                            ?? LevelTracker.ResolveCause(valuable, __instance.physGrabObject, out source);
                if (LevelTracker.CurrentBreakCause == null && LevelTracker.EventsOn)
                    LevelTracker.LogEvent(valuable,
                        $"destroyed without damage (fall/attack) [{source}], y={__instance.transform.position.y:F0}");
                LevelTracker.OnDestroyed(valuable, cause);
            }
            catch (Exception e)
            {
                Errors.Report("DestroyObject prefix", e);
            }
        }

        /// <summary>
        /// Contact with a monster's body (tag "Enemy"), e.g. when a monster walks past or knocks over a shelf.
        /// The game does not treat it as an attack; we remember it as the cause of the following damage.
        /// Runs every physics step while the item touches something, so only cheap checks.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch("OnCollisionStay")]
        private static void OnCollisionStayPrefix(PhysGrabObjectImpactDetector __instance, Collision collision)
        {
            try
            {
                if (!__instance.isValuable || collision == null || !collision.transform.CompareTag("Enemy"))
                    return;
                // A thrown or held item that hits a monster belongs to the player (the game sees it the same way).
                var grabObject = __instance.physGrabObject;
                if (grabObject == null || grabObject.playerGrabbing.Count > 0 || grabObject.lastPlayerGrabbing != null)
                    return;
                LevelTracker.OnEnemyContact(__instance.valuableObject);
            }
            catch (Exception e)
            {
                Errors.Report("OnCollisionStay prefix", e);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch("HealLogic")]
        private static void HealLogicPrefix(PhysGrabObjectImpactDetector __instance, out float? __state)
        {
            // null = the prefix did not finish, the postfix then computes nothing.
            __state = null;
            try
            {
                if (__instance.valuableObject != null)
                    __state = __instance.valuableObject.dollarValueCurrent;
            }
            catch (Exception e)
            {
                Errors.Report("HealLogic prefix", e);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("HealLogic")]
        private static void HealLogicPostfix(PhysGrabObjectImpactDetector __instance, float? __state)
        {
            if (!__state.HasValue)
                return;
            try
            {
                var valuable = __instance.valuableObject;
                if (valuable != null)
                    LevelTracker.OnHealed(valuable, valuable.dollarValueCurrent - __state.Value);
            }
            catch (Exception e)
            {
                Errors.Report("HealLogic postfix", e);
            }
        }
    }

    /// <summary>
    /// Monster attacks, traps and weapons go through HurtCollider. It only sets a "break impulse"
    /// and the actual damage happens on the next frame. That is why the cause is stored in advance.
    /// </summary>
    [HarmonyPatch(typeof(HurtCollider), "PhysObjectHurt")]
    internal static class HurtColliderPatch
    {
        private static void Prefix(HurtCollider __instance, PhysGrabObject physGrabObject, HurtCollider.BreakImpact impact)
        {
            try
            {
                if (impact != HurtCollider.BreakImpact.Light && impact != HurtCollider.BreakImpact.Medium &&
                    impact != HurtCollider.BreakImpact.Heavy)
                    return;
                if (physGrabObject == null || !LevelTracker.Active)
                    return;

                var valuable = physGrabObject.GetComponent<ValuableObject>();
                if (valuable == null)
                    return;

                var cause = CauseOf(__instance, out string via);
                LevelTracker.OnHurtColliderHit(valuable, cause);
                if (LevelTracker.EventsOn)
                    LevelTracker.LogEvent(valuable,
                        $"HurtCollider hit {__instance.name} on {__instance.transform.root.name} ({impact}, enemyHost: {__instance.enemyHost != null}) -> {LevelTracker.Describe(cause)} [{via}]");
            }
            catch (Exception e)
            {
                Errors.Report("HurtCollider patch", e);
            }
        }

        /// <summary>Who is behind a HurtCollider: the owner of a void staff field, a monster, a player (weapon) or a trap.</summary>
        internal static DamageCause CauseOf(HurtCollider hurtCollider, out string via)
        {
            // The void staff field is a Slow Walker attack without the monster and the game does not tell it who cast it.
            var staffOwner = VoidStaffState.FieldOwner(hurtCollider);
            if (staffOwner != null)
            {
                via = "void staff field";
                return new DamageCause(CauseKind.Player, LevelTracker.PlayerId(staffOwner));
            }

            // enemyHost is filled in by hand by the game's authors and is missing on some monster attacks.
            // So also check whether the collider belongs to a monster object.
            if (hurtCollider.enemyHost != null || hurtCollider.GetComponentInParent<EnemyParent>() != null)
            {
                via = "monster";
                return DamageCause.Monster;
            }
            if (hurtCollider.playerCausingHurt != null)
            {
                via = "playerCausingHurt";
                return new DamageCause(CauseKind.Player, LevelTracker.PlayerId(hurtCollider.playerCausingHurt));
            }
            via = "no owner";
            return DamageCause.Trap;
        }
    }

    /// <summary>
    /// A HurtCollider with physDestroy (the default) destroys a valuable directly via DestroyObject and never calls
    /// PhysObjectHurt (weapons, the void staff field…). CanHit runs right before that, so the cause is stored here.
    /// </summary>
    [HarmonyPatch(typeof(HurtCollider), "CanHit")]
    internal static class HurtColliderCanHitPatch
    {
        private static void Postfix(HurtCollider __instance, GameObject hitObject, HurtCollider.HitType hitType, bool __result)
        {
            try
            {
                // Death pits keep the old resolution (thrown by a player / environment), not "trap".
                if (!__result || hitType != HurtCollider.HitType.PhysObject || !__instance.physDestroy || __instance.deathPit)
                    return;
                if (hitObject == null || !LevelTracker.Active)
                    return;

                var valuable = hitObject.GetComponent<ValuableObject>();
                if (valuable == null || !LevelTracker.IsTracked(valuable))
                    return;

                var cause = HurtColliderPatch.CauseOf(__instance, out string via);
                LevelTracker.OnHurtColliderHit(valuable, cause);
                if (LevelTracker.EventsOn)
                    LevelTracker.LogEvent(valuable,
                        $"HurtCollider destroy hit {__instance.name} on {__instance.transform.root.name} -> {LevelTracker.Describe(cause)} [{via}]");
            }
            catch (Exception e)
            {
                Errors.Report("HurtCollider CanHit patch", e);
            }
        }
    }
}
