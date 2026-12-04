using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ItemStats.Tracking;
using UnityEngine;

namespace ItemStats.Patches
{
    /// <summary>
    /// The actual sale: the game adds dollarValueCurrent to totalHaul and removes the item from dollarHaulList.
    /// The list is remembered before the call and compared afterwards to see what disappeared from it.
    /// </summary>
    [HarmonyPatch]
    internal static class ExtractionPatches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ExtractionPoint), "DestroyTheFirstPhysObjectsInHaulList");
            yield return AccessTools.Method(typeof(ExtractionPoint), "DestroyAllPhysObjectsInHaulList");
        }

        private static void Prefix(out List<(int Id, GameObject Go, float Value)> __state)
        {
            __state = null;
            try
            {
                if (!LevelTracker.Active || RoundDirector.instance == null)
                    return;

                __state = new List<(int, GameObject, float)>();
                foreach (GameObject go in RoundDirector.instance.dollarHaulList)
                {
                    if (go == null || go.GetComponent<PhysGrabObject>() == null)
                        continue;
                    var valuable = go.GetComponent<ValuableObject>();
                    if (valuable != null)
                        __state.Add((valuable.GetInstanceID(), go, valuable.dollarValueCurrent));
                }
            }
            catch (Exception e)
            {
                Errors.Report("Extraction prefix", e);
            }
        }

        private static void Postfix(List<(int Id, GameObject Go, float Value)> __state)
        {
            if (__state == null)
                return;
            try
            {
                var list = RoundDirector.instance.dollarHaulList;
                foreach (var (id, go, value) in __state)
                {
                    if (go == null || !list.Contains(go))
                        LevelTracker.OnExtracted(id, value);
                }
            }
            catch (Exception e)
            {
                Errors.Report("Extraction postfix", e);
            }
        }
    }
}
