using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using ItemStats.Tracking;
using ItemStats.UI;
using UnityEngine;

namespace ItemStats
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "ItemStats";
        public const string PluginName = "ItemStats";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Log;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;

            PluginConfig.Bind(Config);
            gameObject.AddComponent<StatsOverlay>();

            _harmony = new Harmony(PluginGuid);
            ApplyPatches();
            Log.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        /// <summary>
        /// Patches every class separately: when one patch fails after a game update, the others keep working.
        /// </summary>
        private void ApplyPatches()
        {
            int ok = 0, failed = 0;
            foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0)
                    continue;
                try
                {
                    _harmony.CreateClassProcessor(type).Patch();
                    ok++;
                }
                catch (System.Exception e)
                {
                    failed++;
                    Log.LogError($"Patch {type.Name} failed: {e.GetBaseException().Message}");
                }
            }
            Log.LogInfo($"Patches: {ok} OK, {failed} failed");
        }

        private void Update()
        {
            try
            {
                // Only once the game is running: PhotonNetwork must not be initialized before the game does it.
                if (RunManager.instance != null)
                    Network.StatsSync.Tick();
            }
            catch (System.Exception e)
            {
                Errors.Report("StatsSync.Tick", e);
            }

            try
            {
                if (!Network.StatsSync.Dormant && PluginConfig.DumpKey.Value.IsDown())
                    LevelTracker.LogSummary();
            }
            catch (System.Exception e)
            {
                Errors.Report("F9 dump", e);
            }
        }
    }
}
