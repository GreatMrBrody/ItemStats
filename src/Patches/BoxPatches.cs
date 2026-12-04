using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    /// <summary>
    /// Absorbing valuable box. Both absorbing and extraction are driven by the host
    /// (StartAbsorbLocal deletes the valuable on the host, OnExtracted is called by DestroyAllPhysObjectsInHaulList only on the host).
    /// </summary>
    [HarmonyPatch(typeof(ItemValuableBox))]
    internal static class ValuableBoxPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch("StartAbsorbLocal")]
        private static void StartAbsorbPrefix(ItemValuableBox __instance, PhysGrabObject target)
        {
            try
            {
                if (!LevelTracker.Active || target == null)
                    return;
                var valuable = target.GetComponent<ValuableObject>();
                if (valuable != null)
                    LevelTracker.OnAbsorbed(valuable, __instance);
            }
            catch (Exception e)
            {
                Errors.Report("ItemValuableBox.StartAbsorbLocal patch", e);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemValuableBox.OnExtracted))]
        private static void OnExtractedPrefix(ItemValuableBox __instance)
        {
            try
            {
                LevelTracker.OnBoxExtracted(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("ItemValuableBox.OnExtracted patch", e);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemValuableBox.ExplodeValuableBox))]
        private static void ExplodePrefix(ItemValuableBox __instance)
        {
            try
            {
                LevelTracker.OnBoxExploded(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("ItemValuableBox.ExplodeValuableBox patch", e);
            }
        }
    }

    /// <summary>Cosmetic boxes: presence in the level and extraction. Grabbing and destruction are handled by GrabPatches and DamagePatches.</summary>
    [HarmonyPatch(typeof(CosmeticWorldObject))]
    internal static class CosmeticPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch("Start")]
        private static void StartPostfix(CosmeticWorldObject __instance)
        {
            try
            {
                LevelTracker.RegisterCosmetic(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("CosmeticWorldObject.Start patch", e);
            }
        }

        /// <summary>Called by the host from the extraction point. The game counts the box only when it is in the extraction.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(CosmeticWorldObject.Extract))]
        private static void ExtractPrefix(CosmeticWorldObject __instance)
        {
            try
            {
                if (__instance.inExtraction)
                    LevelTracker.OnCosmeticExtracted(__instance);
            }
            catch (Exception e)
            {
                Errors.Report("CosmeticWorldObject.Extract patch", e);
            }
        }
    }
}
