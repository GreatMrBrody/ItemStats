using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    [HarmonyPatch(typeof(ValuableObject))]
    internal static class ValuablePatches
    {
        /// <summary>
        /// On the host, this is where a valuable gets its value. Before this call the value is 0,
        /// so the item is registered only now.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ValuableObject.DollarValueSetLogic))]
        private static void DollarValueSetLogicPostfix(ValuableObject __instance)
        {
            try
            {
                if (__instance.dollarValueSet)
                    LevelTracker.Register(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("DollarValueSetLogic patch", e);
            }
        }
    }
}
