using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    [HarmonyPatch(typeof(RunManager))]
    internal static class LevelPatches
    {
        /// <summary>End of a level. Called before the game throws the level away.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(RunManager.ChangeLevel))]
        private static void ChangeLevelPrefix(RunManager __instance, bool _completedLevel, bool _levelFailed)
        {
            try
            {
                // The game calls ChangeLevel repeatedly (e.g. while waiting for a restart after a loss).
                if (__instance.restarting || !SemiFunc.IsMasterClientOrSingleplayer() || !SemiFunc.RunIsLevel())
                    return;

                var reason = _levelFailed ? EndReason.Failed : _completedLevel ? EndReason.Completed : EndReason.Left;
                LevelTracker.Finish(reason);
            }
            catch (Exception e)
            {
                Errors.Report("ChangeLevel patch", e);
            }
        }
    }
}
