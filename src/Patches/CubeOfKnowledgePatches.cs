using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    /// <summary>
    /// Secret: the Cube of Knowledge gets a new value in the right place (e.g. $250,000).
    /// The game overwrites both dollarValueOriginal and dollarValueCurrent and adds the difference to haulGoalMax.
    /// </summary>
    [HarmonyPatch(typeof(ValuableCubeOfKnowledge), "FinalBurstApply")]
    internal static class CubeOfKnowledgePatch
    {
        private static void Prefix(ValuableCubeOfKnowledge __instance, out ValueSnapshot __state)
        {
            __state = default;
            try
            {
                var valuable = __instance.valuableObject;
                if (valuable == null)
                    return;
                __state.Original = valuable.dollarValueOriginal;
                __state.Current = valuable.dollarValueCurrent;
                __state.Valid = true;
            }
            catch (Exception e)
            {
                Errors.Report("ValuableCubeOfKnowledge.FinalBurstApply prefix", e);
            }
        }

        private static void Postfix(ValuableCubeOfKnowledge __instance, ValueSnapshot __state)
        {
            try
            {
                if (!__state.Valid)
                    return;
                var valuable = __instance.valuableObject;
                // The game always sets both the original and the current value. Even when the new value equals the original,
                // the current one may have changed (a damaged cube gets repaired).
                if (valuable == null ||
                    (valuable.dollarValueOriginal == __state.Original && valuable.dollarValueCurrent == __state.Current))
                    return;
                LevelTracker.OnValueReset(valuable, __state.Original, __state.Current);
            }
            catch (Exception e)
            {
                Errors.Report("ValuableCubeOfKnowledge.FinalBurstApply patch", e);
            }
        }
    }
}
