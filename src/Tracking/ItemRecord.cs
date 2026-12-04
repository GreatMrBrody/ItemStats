using System.Collections.Generic;

namespace ItemStats.Tracking
{
    internal enum ItemFate
    {
        InLevel,
        Extracted,
        Destroyed,
        /// <summary>Absorbed by a valuable box (ItemValuableBox). The game deleted the item, the box carries its value.</summary>
        InBox,
    }

    /// <summary>Record of one valuable in the level.</summary>
    internal sealed class ItemRecord
    {
        public ValuableObject Valuable;
        public int InstanceId;
        public string Name;

        /// <summary>Value after spawning (already rounded by the game).</summary>
        public float OriginalValue;

        /// <summary>
        /// Bonus item spawned during the level with a fixed value
        /// (tax refund, Spinny's bag, Halloween pumpkin). Not counted in the categories.
        /// </summary>
        public bool IsBonus;

        /// <summary>Orb from a dead monster (EnemyValuable). Tracked separately, not counted in the categories.</summary>
        public bool IsOrb;

        /// <summary>Counted in the regular categories (neither a bonus nor an orb).</summary>
        public bool Counted => !IsBonus && !IsOrb;

        public ItemFate Fate = ItemFate.InLevel;

        /// <summary>InstanceID of the box that absorbed the item (only for <see cref="ItemFate.InBox"/>).</summary>
        public int BoxId;

        /// <summary>Value the item had when it entered the box.</summary>
        public float BoxValue;

        /// <summary>Value at the moment of sale (only for extracted items).</summary>
        public float ExtractedValue;

        /// <summary>Sum of all value losses (including the remainder on destruction).</summary>
        public float Damage;

        /// <summary>Sum of restored value (the game can "heal" value).</summary>
        public float Healed;

        /// <summary>Players (actor number) who held the item at least once.</summary>
        public readonly HashSet<int> Holders = new HashSet<int>();

        /// <summary>The first player who picked the item up (= found it), or -1.</summary>
        public int FirstGrabber = -1;

        public bool WasGrabbed => FirstGrabber >= 0;
    }
}
