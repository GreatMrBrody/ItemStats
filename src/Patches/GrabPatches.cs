using System;
using HarmonyLib;
using ItemStats.Tracking;
using Photon.Pun;

namespace ItemStats.Patches
{
    /// <summary>A player started holding an item. The host sends the RPC to everyone; we handle it on the host.</summary>
    [HarmonyPatch(typeof(PhysGrabObject), "GrabPlayerAddRPC")]
    internal static class GrabPatch
    {
        private static void Postfix(PhysGrabObject __instance, int photonViewID)
        {
            try
            {
                if (!LevelTracker.Active)
                    return;

                var view = PhotonView.Find(photonViewID);
                var grabber = view != null ? view.GetComponent<PhysGrabber>() : null;
                if (grabber == null || !__instance.playerGrabbing.Contains(grabber))
                    return;

                GrabStartedPatch.OnGrab(__instance, grabber);
            }
            catch (Exception e)
            {
                Errors.Report("GrabPlayerAddRPC patch", e);
            }
        }
    }

    /// <summary>Singleplayer: the game adds the player to playerGrabbing directly, without an RPC.</summary>
    [HarmonyPatch(typeof(PhysGrabObject), nameof(PhysGrabObject.GrabStarted))]
    internal static class GrabStartedPatch
    {
        private static void Postfix(PhysGrabObject __instance, PhysGrabber player)
        {
            try
            {
                if (!LevelTracker.Active || player == null || !__instance.playerGrabbing.Contains(player))
                    return;

                OnGrab(__instance, player);
            }
            catch (Exception e)
            {
                Errors.Report("GrabStarted patch", e);
            }
        }

        /// <summary>A valuable, or a cosmetic box.</summary>
        internal static void OnGrab(PhysGrabObject grabObject, PhysGrabber player)
        {
            var valuable = grabObject.GetComponent<ValuableObject>();
            if (valuable != null)
            {
                LevelTracker.OnGrab(valuable, player.playerAvatar);
                return;
            }

            var cosmetic = grabObject.GetComponent<CosmeticWorldObject>();
            if (cosmetic != null)
                LevelTracker.OnCosmeticGrab(cosmetic);
        }
    }
}
