using System;
using HarmonyLib;
using ItemStats.Tracking;

namespace ItemStats.Patches
{
    /// <summary>
    /// A monster hurt a player (enemyIndex ≥ 0). An item the player drops because of it and that breaks
    /// is then attributed to the monster, not the player.
    /// Hurt runs on the player's owner (the host for itself), HurtOther is called by the attacker (the host for monsters) for the others.
    /// </summary>
    [HarmonyPatch(typeof(PlayerHealth))]
    internal static class PlayerHurtPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.Hurt))]
        private static void HurtPrefix(PlayerHealth __instance, int damage, int enemyIndex) =>
            Record(__instance, damage, enemyIndex);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.HurtOther))]
        private static void HurtOtherPrefix(PlayerHealth __instance, int damage, int enemyIndex) =>
            Record(__instance, damage, enemyIndex);

        private static void Record(PlayerHealth health, int damage, int enemyIndex)
        {
            try
            {
                if (enemyIndex < 0 || damage <= 0 || !LevelTracker.Active || health == null)
                    return;
                LevelTracker.OnPlayerHurtByMonster(health.playerAvatar);
            }
            catch (Exception e)
            {
                Errors.Report("PlayerHealth.Hurt patch", e);
            }
        }
    }
}
