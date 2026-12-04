using System;
using System.Collections.Generic;

namespace ItemStats
{
    /// <summary>
    /// Error reporting for patches and UI. An error must never crash the game, nor flood the log:
    /// the same place with the same error type is logged at most <see cref="MaxReportsPerPlace"/>× per level,
    /// then suppressed. The counters are reset at the start of every level.
    /// </summary>
    internal static class Errors
    {
        private const int MaxReportsPerPlace = 3;

        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

        public static void Report(string place, Exception e)
        {
            try
            {
                string key = place + "|" + e.GetType().Name;
                Counts.TryGetValue(key, out int count);
                // Stop counting once the limit is reached, otherwise the counter could overflow in a long session.
                if (count >= MaxReportsPerPlace)
                    return;

                count++;
                Counts[key] = count;

                Plugin.Log.LogError($"{place}: {e}");
                if (count == MaxReportsPerPlace)
                    Plugin.Log.LogWarning($"{place}: further {e.GetType().Name} errors from this place will not be logged in this level.");
            }
            catch
            {
                // Not even logging may crash anything.
            }
        }

        /// <summary>New level: allow error logging again.</summary>
        public static void ResetCounts() => Counts.Clear();
    }
}
