using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    /// <summary>A valuable's values before a patched call, passed from the prefix to the postfix.</summary>
    internal struct ValueSnapshot
    {
        /// <summary>The prefix finished and the values are valid.</summary>
        public bool Valid;
        public float Original;
        public float Current;
    }

    /// <summary>
    /// Other mods (e.g. Behemoths in the boss level ×1.25) reset a valuable's value via DollarValueSetRPC.
    /// It overwrites both the original and the current value. The game itself does not call it on the host, it only sends it to clients.
    /// </summary>
    [HarmonyPatch(typeof(ValuableObject), nameof(ValuableObject.DollarValueSetRPC))]
    internal static class DollarValueSetRpcPatch
    {
        private static void Prefix(ValuableObject __instance, out ValueSnapshot __state)
        {
            __state = default;
            try
            {
                __state.Original = __instance.dollarValueOriginal;
                __state.Current = __instance.dollarValueCurrent;
                __state.Valid = true;
            }
            catch (Exception e)
            {
                Errors.Report("ValuableObject.DollarValueSetRPC prefix", e);
            }
        }

        private static void Postfix(ValuableObject __instance, ValueSnapshot __state)
        {
            try
            {
                if (!__state.Valid ||
                    (__instance.dollarValueOriginal == __state.Original && __instance.dollarValueCurrent == __state.Current))
                    return;
                // haulGoalMax is adjusted (or not) by the calling mod; it adds nothing to our check.
                LevelTracker.OnValueReset(__instance, __state.Original, __state.Current, gameAddsOnlyIncrease: false);
            }
            catch (Exception e)
            {
                Errors.Report("ValuableObject.DollarValueSetRPC patch", e);
            }
        }
    }
}
