using System.Collections.Generic;
using System.Linq;

namespace ItemStats.Tracking
{
    /// <summary>
    /// Boxes: absorbing valuable boxes (ItemValuableBox) and cosmetic boxes (CosmeticWorldObject).
    /// </summary>
    internal static partial class LevelTracker
    {
        // ───────────────────────── absorbing boxes ─────────────────────────

        /// <summary>A box absorbed a valuable. The game deletes the valuable right away, the box carries its value on.</summary>
        public static void OnAbsorbed(ValuableObject valuable, ItemValuableBox box)
        {
            var record = Get(valuable);
            if (record == null || box == null || record.Fate != ItemFate.InLevel)
                return;

            record.Fate = ItemFate.InBox;
            record.BoxId = box.GetInstanceID();
            record.BoxValue = UnityEngine.Mathf.Max(valuable.dollarValueCurrent, 0f);
            if (EventsOn)
                LogEvent(valuable, $"absorbed by a box for ${record.BoxValue:N0}");
        }

        /// <summary>
        /// Extracted from boxes beyond this level's valuables (contents carried over from the previous level, OrbTransmit).
        /// </summary>
        public static float TransferredExtracted { get; private set; }

        private static List<ItemRecord> BoxContents(ItemValuableBox box)
        {
            int id = box.GetInstanceID();
            return Items.Values.Where(i => i.Fate == ItemFate.InBox && i.BoxId == id).ToList();
        }

        /// <summary>A box was extracted. Its value is split among its contents by the value each item entered with.</summary>
        public static void OnBoxExtracted(ItemValuableBox box)
        {
            if (!Active || box == null)
                return;

            var contents = BoxContents(box);
            float stored = contents.Sum(i => i.BoxValue);

            // Value beyond what went into the box in this level came from earlier
            // (OrbTransmit restores the Orb C.A.R.T. contents from the previous level). Not counted in the level's valuables.
            float transferred = UnityEngine.Mathf.Max(0f, box.ExtractionValue - stored);
            if (transferred < 1f)
                transferred = 0f;
            if (contents.Count == 0 && transferred == 0f)
                return;

            // The box clamps its value to its limit, hence a ratio instead of BoxValue directly.
            float factor = stored > 0f ? UnityEngine.Mathf.Min(1f, (box.ExtractionValue - transferred) / stored) : 0f;
            foreach (var item in contents)
            {
                item.Fate = ItemFate.Extracted;
                item.ExtractedValue = item.BoxValue * factor;
                Api.ItemStatsApi.RaiseExtracted(item);
            }
            TransferredExtracted += transferred;
            ExtractionCount++;

            if (EventsOn)
                Plugin.Log.LogInfo($"[event] box extracted for ${box.ExtractionValue:N0} ({contents.Count} valuables" +
                                   (transferred > 0f ? $", carried over from earlier ${transferred:N0})" : ")"));
        }

        /// <summary>A box exploded, its contents are lost.</summary>
        public static void OnBoxExploded(ItemValuableBox box)
        {
            if (!Active || box == null)
                return;

            var contents = BoxContents(box);
            if (contents.Count == 0)
                return;

            var cause = ResolveCause(box.GetInstanceID(), box.GetComponent<PhysGrabObject>(), out string source);
            foreach (var item in contents)
            {
                AddLoss(item, item.BoxValue, cause);
                item.Fate = ItemFate.Destroyed;
                Api.ItemStatsApi.RaiseDestroyed(item, cause);
            }

            if (EventsOn)
                Plugin.Log.LogInfo($"[event] box exploded, lost {contents.Count} valuables worth " +
                                   $"${contents.Sum(i => i.BoxValue):N0} ({Describe(cause)} [{source}])");
        }

        // ───────────────────────── cosmetic boxes ─────────────────────────

        private sealed class CosmeticRecord
        {
            public string Rarity;
            public ItemFate Fate = ItemFate.InLevel;
            public bool Found;
        }

        private static readonly Dictionary<int, CosmeticRecord> Cosmetics = new Dictionary<int, CosmeticRecord>();

        private static CosmeticRecord GetCosmetic(CosmeticWorldObject cosmetic)
        {
            if (!Active || cosmetic == null)
                return null;
            Cosmetics.TryGetValue(cosmetic.GetInstanceID(), out var record);
            return record;
        }

        public static void RegisterCosmetic(CosmeticWorldObject cosmetic)
        {
            if (!Active || cosmetic == null)
                return;

            EnsureCurrentLevel();
            int id = cosmetic.GetInstanceID();
            if (Cosmetics.ContainsKey(id))
                return;

            Cosmetics.Add(id, new CosmeticRecord { Rarity = cosmetic.rarity.ToString() });
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] cosmetic box in the level ({cosmetic.rarity})");
        }

        public static void OnCosmeticGrab(CosmeticWorldObject cosmetic)
        {
            var record = GetCosmetic(cosmetic);
            if (record == null || record.Found)
                return;
            record.Found = true;
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] cosmetic box ({record.Rarity}) picked up for the first time");
        }

        public static void OnCosmeticExtracted(CosmeticWorldObject cosmetic)
        {
            var record = GetCosmetic(cosmetic);
            if (record == null || record.Fate != ItemFate.InLevel)
                return;
            record.Fate = ItemFate.Extracted;
            ExtractionCount++;
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] cosmetic box ({record.Rarity}) extracted");
        }

        public static void OnCosmeticDestroyed(CosmeticWorldObject cosmetic)
        {
            var record = GetCosmetic(cosmetic);
            if (record == null || record.Fate != ItemFate.InLevel)
                return;
            record.Fate = ItemFate.Destroyed;
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] cosmetic box ({record.Rarity}) destroyed");
        }

        private static LevelStats.CosmeticStats BuildCosmeticStats()
        {
            var all = Cosmetics.Values.ToList();
            return new LevelStats.CosmeticStats
            {
                Total = all.Count,
                Extracted = all.Count(c => c.Fate == ItemFate.Extracted),
                Destroyed = all.Count(c => c.Fate == ItemFate.Destroyed),
                FoundLeft = all.Count(c => c.Fate == ItemFate.InLevel && c.Found),
                NotFound = all.Count(c => c.Fate == ItemFate.InLevel && !c.Found),
            };
        }

        /// <summary>Cosmetic boxes in the current level (for the panel during a level).</summary>
        public static bool TryGetCosmeticProgress(out LevelStats.CosmeticStats stats)
        {
            stats = default;
            if (!Active || _level == null || _level != LevelGenerator.Instance)
                return false;
            stats = BuildCosmeticStats();
            return true;
        }
    }
}
