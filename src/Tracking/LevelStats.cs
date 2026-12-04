using System.Collections.Generic;

namespace ItemStats.Tracking
{
    internal enum EndReason
    {
        Completed,
        Failed,
        Left,
        /// <summary>Dump during a level (F9).</summary>
        Manual,
    }

    /// <summary>
    /// Finished statistics of one level. Data only (names already resolved to text),
    /// so they can be shown after a scene change and sent to clients.
    /// </summary>
    internal sealed class LevelStats
    {
        public struct Bucket
        {
            public int Count;
            public float Value;

            public Bucket(int count, float value)
            {
                Count = count;
                Value = value;
            }
        }

        public sealed class CauseRow
        {
            public CauseKind Kind;
            /// <summary>Player name, only for <see cref="CauseKind.Player"/>.</summary>
            public string PlayerName;
            public float Value;
        }

        public sealed class PlayerRow
        {
            public string Name;
            public int Found;
            public float Extracted;
            public float Damage;
        }

        public EndReason Reason;

        /// <summary>Total in the level (original value).</summary>
        public Bucket Total;
        /// <summary>Extracted (value at the moment of sale).</summary>
        public Bucket Extracted;
        /// <summary>Destroyed (original value of the destroyed items).</summary>
        public Bucket Destroyed;
        /// <summary>Found, not extracted (current value).</summary>
        public Bucket FoundLeft;
        /// <summary>Not found (current value).</summary>
        public Bucket NotFound;
        /// <summary>How many of the not found items the players at least saw.</summary>
        public int NotFoundSeen;

        /// <summary>Damaged items and the total loss (including destroyed ones).</summary>
        public Bucket Damaged;
        public float Healed;

        public readonly List<CauseRow> DamageByCause = new List<CauseRow>();
        public readonly List<PlayerRow> Players = new List<PlayerRow>();

        /// <summary>Extracted items nobody held (only a cart etc.).</summary>
        public float ExtractedUnassigned;

        public Bucket Bonus;

        /// <summary>Monster orbs in total (original value). Not included in <see cref="Total"/>.</summary>
        public Bucket Orbs;
        /// <summary>Of the orbs: extracted (value at the moment of sale).</summary>
        public Bucket OrbsExtracted;

        /// <summary>
        /// Extra value extracted from contents carried over from the previous level (OrbTransmit). Not included in <see cref="Extracted"/>.
        /// </summary>
        public float Transferred;

        /// <summary>Of "found, not extracted": how much lies in an absorbing box (ItemValuableBox).</summary>
        public Bucket InBox;

        /// <summary>Cosmetic boxes (they have no $ value).</summary>
        public CosmeticStats Cosmetics;

        public struct CosmeticStats
        {
            public int Total;
            public int Extracted;
            public int Destroyed;
            public int FoundLeft;
            public int NotFound;
        }

        // ───────────── last result, survives a scene change ─────────────

        /// <summary>Statistics of the last finished level, or null.</summary>
        public static LevelStats Last { get; private set; }

        /// <summary>Increases with every new result; the overlay uses it to know it has something to show.</summary>
        public static int Revision { get; private set; }

        public static void Publish(LevelStats stats)
        {
            Last = stats;
            Revision++;
        }
    }
}
