using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ItemStats.Tracking
{
    /// <summary>
    /// Holds the data about the valuables of the current level. Runs only on the host (or in singleplayer).
    /// </summary>
    internal static partial class LevelTracker
    {
        /// <summary>How long a cause reported by a HurtCollider stays valid (the break is processed on the next frame).</summary>
        private const float PendingCauseSeconds = 0.5f;

        /// <summary>
        /// How long after a monster hit the damage of a dropped item is attributed to the monster.
        /// The game keeps lastPlayerGrabbing for the same time after letting go.
        /// </summary>
        private const float MonsterDropSeconds = 3f;

        /// <summary>
        /// How long after an attack hit (HurtCollider) the item's impacts are attributed to the attacker.
        /// The attack knocks the item away and it then hits a wall or the floor.
        /// </summary>
        private const float KnockbackSeconds = 3f;

        private static readonly Dictionary<int, ItemRecord> Items = new Dictionary<int, ItemRecord>();
        private static readonly Dictionary<int, string> PlayerNames = new Dictionary<int, string>();

        /// <summary>When a monster last hurt a player. Key = actor number.</summary>
        private static readonly Dictionary<int, float> MonsterHitTimes = new Dictionary<int, float>();

        /// <summary>Losses by cause ($).</summary>
        private static readonly Dictionary<DamageCause, float> DamageByCause = new Dictionary<DamageCause, float>();

        /// <summary>Causes reported by HurtColliders, waiting for BreakRPC. Key = InstanceID of the ValuableObject.</summary>
        private static readonly Dictionary<int, (DamageCause Cause, float Time)> PendingCauses =
            new Dictionary<int, (DamageCause, float)>();

        /// <summary>Last attack hit for each item. Unlike PendingCauses it is not consumed.</summary>
        private static readonly Dictionary<int, (DamageCause Cause, float Time)> RecentHits =
            new Dictionary<int, (DamageCause, float)>();

        /// <summary>
        /// How much more the game counts in haulGoalMax than we do, because it does not apply a value decrease
        /// (Cube of Knowledge) to haulGoalMax. Only for the check against the game.
        /// </summary>
        private static float _haulGoalOffset;

        /// <summary>When the item last touched a monster's body. Key = InstanceID of the ValuableObject.</summary>
        private static readonly Dictionary<int, float> EnemyContacts = new Dictionary<int, float>();

        /// <summary>Level generator the data belongs to. When it changes, the data is cleared.</summary>
        private static LevelGenerator _level;

        /// <summary>The data was already reported at the end of the level.</summary>
        private static bool _finished;

        /// <summary>LevelStarted was already raised for the current data.</summary>
        private static bool _startedRaised;

        internal static bool HasData => Items.Count > 0;

        internal static IEnumerable<ItemRecord> AllRecords() => Items.Values;

        /// <summary>Cause of the BreakRPC currently running. DestroyObject is called inside it.</summary>
        internal static DamageCause? CurrentBreakCause;

        internal static bool Active => SemiFunc.IsMasterClientOrSingleplayer() && SemiFunc.RunIsLevel();

        // ───────────────────────── registration ─────────────────────────

        public static void Register(ValuableObject valuable)
        {
            if (!Active)
                return;

            EnsureCurrentLevel();

            int id = valuable.GetInstanceID();
            if (Items.ContainsKey(id))
                return;

            var record = new ItemRecord
            {
                Valuable = valuable,
                InstanceId = id,
                Name = CleanName(valuable.name),
                OriginalValue = valuable.dollarValueOriginal,
                IsBonus = valuable.dollarValueOverride != 0,
                IsOrb = IsEnemyOrb(valuable),
            };
            Items.Add(id, record);

            if (!_startedRaised)
            {
                _startedRaised = true;
                Api.ItemStatsApi.RaiseLevelStarted();
            }

            if (record.IsBonus)
                Plugin.Log.LogDebug($"Bonus item (not counted): {record.Name} ${record.OriginalValue:N0}");
            else if (record.IsOrb && EventsOn)
                LogEvent(valuable, $"monster orb ${record.OriginalValue:N0} (tracked separately)");
        }

        private static bool IsEnemyOrb(ValuableObject valuable) =>
            valuable.GetComponent<EnemyValuable>() != null ||
            valuable.GetComponentInParent<EnemyValuable>() != null ||
            valuable.GetComponentInChildren<EnemyValuable>() != null;

        public static bool IsTracked(ValuableObject valuable) => Get(valuable) != null;

        private static ItemRecord Get(ValuableObject valuable)
        {
            if (!Active || valuable == null)
                return null;
            Items.TryGetValue(valuable.GetInstanceID(), out var record);
            return record;
        }

        /// <summary>When the level changed, drops the old data.</summary>
        private static void EnsureCurrentLevel()
        {
            if (_level == LevelGenerator.Instance)
                return;

            Reset();
            _level = LevelGenerator.Instance;
            Plugin.Log.LogDebug("New level, data reset");
        }

        /// <summary>End of a level: reports the summary only once and only when there is data.</summary>
        public static void Finish(EndReason reason)
        {
            if (_finished || Items.Count == 0)
                return;
            var stats = BuildStats(reason);
            LogStats(stats);
            LevelStats.Publish(stats);
            _finished = true;
            Network.StatsSync.Send(stats);
            Api.ItemStatsApi.RaiseLevelEnded();
        }

        public static void Reset()
        {
            _finished = false;
            _startedRaised = false;
            Items.Clear();
            PlayerNames.Clear();
            DamageByCause.Clear();
            PendingCauses.Clear();
            RecentHits.Clear();
            EnemyContacts.Clear();
            MonsterHitTimes.Clear();
            Cosmetics.Clear();
            ExtractionCount = 0;
            TransferredExtracted = 0f;
            _haulGoalOffset = 0f;
            // Every level gets a fresh error limit, so later errors do not stay hidden.
            Errors.ResetCounts();
            CurrentBreakCause = null;
            _level = null;
        }

        // ───────────────────────── players ─────────────────────────

        /// <summary>Returns the player's ID (Photon actor number) and remembers their name.</summary>
        public static int PlayerId(PlayerAvatar avatar)
        {
            if (avatar == null)
                return -1;

            int id = avatar.photonView != null ? avatar.photonView.OwnerActorNr : 0;

            string name = null;
            try { name = SemiFunc.PlayerGetName(avatar); } catch { /* no name yet */ }
            if (string.IsNullOrWhiteSpace(name))
                name = avatar.playerName;

            if (!string.IsNullOrWhiteSpace(name))
                PlayerNames[id] = name;
            else if (!PlayerNames.ContainsKey(id))
                PlayerNames[id] = $"Player {id}";

            return id;
        }

        private static string PlayerName(int id) =>
            PlayerNames.TryGetValue(id, out var n) ? n : $"Player {id}";

        // ───────────────────────── events ─────────────────────────

        public static void OnGrab(ValuableObject valuable, PlayerAvatar avatar)
        {
            var record = Get(valuable);
            if (record == null || avatar == null)
                return;

            int id = PlayerId(avatar);
            record.Holders.Add(id);
            if (record.FirstGrabber < 0)
            {
                record.FirstGrabber = id;
                if (EventsOn)
                    LogEvent(valuable, $"first picked up by {PlayerName(id)}");
                Api.ItemStatsApi.RaiseFound(record, id);
            }
        }

        /// <summary>A monster hurt a player. Remembers when.</summary>
        public static void OnPlayerHurtByMonster(PlayerAvatar avatar)
        {
            if (avatar == null)
                return;
            int id = PlayerId(avatar);
            MonsterHitTimes[id] = Time.time;
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] a monster hurt player {PlayerName(id)}");
        }

        /// <summary>The item touches a monster's body. Called every physics step of the contact.</summary>
        public static void OnEnemyContact(ValuableObject valuable)
        {
            if (Get(valuable) == null)
                return;
            EnemyContacts[valuable.GetInstanceID()] = Time.time;
        }

        /// <summary>A HurtCollider (monster attack, trap, weapon) just hit the item. The break comes on the next frame.</summary>
        public static void OnHurtColliderHit(ValuableObject valuable, DamageCause cause)
        {
            if (Get(valuable) == null)
                return;
            PendingCauses[valuable.GetInstanceID()] = (cause, Time.time);
            RecentHits[valuable.GetInstanceID()] = (cause, Time.time);
        }

        /// <summary>
        /// Something is pulling the item (void staff field). Its impacts in the next seconds belong to that cause,
        /// like after a hit. Not a pending cause: no break is expected right away.
        /// </summary>
        public static void OnPulled(ValuableObject valuable, DamageCause cause)
        {
            if (Get(valuable) == null)
                return;
            RecentHits[valuable.GetInstanceID()] = (cause, Time.time);
        }

        /// <summary>Determines the cause of a value loss: a pending HurtCollider cause, otherwise who held the item.</summary>
        /// <param name="source">How the cause was determined (for the debug log).</param>
        public static DamageCause ResolveCause(ValuableObject valuable, PhysGrabObject grabObject, out string source) =>
            ResolveCause(valuable.GetInstanceID(), grabObject, out source);

        /// <summary>Determines the cause by InstanceID, so it works for objects that are not valuables (absorbing boxes).</summary>
        /// <param name="id">InstanceID of the object under which a HurtCollider cause may be pending.</param>
        public static DamageCause ResolveCause(int id, PhysGrabObject grabObject, out string source)
        {
            if (PendingCauses.TryGetValue(id, out var pending))
            {
                PendingCauses.Remove(id);
                if (Time.time - pending.Time <= PendingCauseSeconds)
                {
                    source = "HurtCollider";
                    return pending.Cause;
                }
            }

            if (grabObject != null)
            {
                var grabber = grabObject.playerGrabbing.FirstOrDefault(g => g != null && g.playerAvatar != null);
                if (grabber != null)
                {
                    source = "held";
                    return new DamageCause(CauseKind.Player, PlayerId(grabber.playerAvatar));
                }
            }

            // An attack (monster, trap, weapon) hit the item a moment ago and knocked it away → the impact is its consequence.
            if (RecentHits.TryGetValue(id, out var hit) && Time.time - hit.Time <= KnockbackSeconds)
            {
                source = "knocked away by a hit < 3 s";
                return hit.Cause;
            }

            // The item touched a monster's body a moment ago (nobody held or threw it).
            if (EnemyContacts.TryGetValue(id, out float contactTime) && Time.time - contactTime <= KnockbackSeconds)
            {
                source = "bumped into a monster < 3 s";
                return DamageCause.Monster;
            }

            if (grabObject != null)
            {
                // The game keeps lastPlayerGrabbing for 3 s after letting go (throw, drop).
                if (grabObject.lastPlayerGrabbing != null)
                {
                    int playerId = PlayerId(grabObject.lastPlayerGrabbing);

                    // A monster hurt the player a moment ago → the item was most likely dropped because of it.
                    if (MonsterHitTimes.TryGetValue(playerId, out float hitTime) &&
                        Time.time - hitTime <= MonsterDropSeconds)
                    {
                        source = "dropped after a monster hit";
                        return DamageCause.Monster;
                    }

                    source = "let go < 3 s";
                    return new DamageCause(CauseKind.Player, playerId);
                }
            }

            source = "nothing";
            return DamageCause.Environment;
        }

        /// <summary>Log events? Callers check this before building the text (saves allocations).</summary>
        public static bool EventsOn => PluginConfig.LogEvents.Value;

        /// <summary>Debug log of one event (Info, so it shows in the console).</summary>
        public static void LogEvent(ValuableObject valuable, string what)
        {
            if (!EventsOn)
                return;
            var record = Get(valuable);
            if (record != null)
                Plugin.Log.LogInfo($"[event] {record.Name}: {what}");
        }

        public static void OnValueLost(ValuableObject valuable, float amount, DamageCause cause) =>
            AddLoss(Get(valuable), amount, cause);

        private static void AddLoss(ItemRecord record, float amount, DamageCause cause)
        {
            if (record == null || amount <= 0f)
                return;

            record.Damage += amount;
            Api.ItemStatsApi.RaiseDamaged(record, amount, cause);
            // Causes only for regular valuables, so they add up to the "Damaged" total.
            if (!record.Counted)
                return;
            DamageByCause.TryGetValue(cause, out float sum);
            DamageByCause[cause] = sum + amount;
        }

        /// <summary>
        /// The item was given a new value outright (Cube of Knowledge, another mod via DollarValueSetRPC).
        /// New original value; the loss so far stays attributed to whoever caused it and also counts as restored.
        /// </summary>
        /// <param name="gameAddsOnlyIncrease">The game adds only an increase to haulGoalMax (Cube of Knowledge).</param>
        public static void OnValueReset(ValuableObject valuable, float oldOriginal, float oldCurrent,
            bool gameAddsOnlyIncrease = true)
        {
            var record = Get(valuable);
            if (record == null || record.Fate != ItemFate.InLevel)
                return;

            // The game adds only an increase to haulGoalMax (Max(0, new − old)), not a decrease.
            // Our sums do decrease, so the difference is remembered for the check against the game.
            if (gameAddsOnlyIncrease)
                _haulGoalOffset += Mathf.Max(0f, oldOriginal - valuable.dollarValueOriginal);

            record.OriginalValue = valuable.dollarValueOriginal;
            float netLoss = Mathf.Max(0f, oldOriginal - Mathf.Max(oldCurrent, 0f));
            record.Healed += netLoss;
            if (EventsOn)
                LogEvent(valuable, $"new value ${record.OriginalValue:N0} (was ${oldOriginal:N0}, " +
                    $"current ${oldCurrent:N0}, restored ${netLoss:N0})");
        }

        public static void OnHealed(ValuableObject valuable, float amount)
        {
            var record = Get(valuable);
            if (record == null || amount <= 0f)
                return;
            record.Healed += amount;
        }

        /// <summary>The item was destroyed. The rest of its value is a loss.</summary>
        public static void OnDestroyed(ValuableObject valuable, DamageCause cause)
        {
            var record = Get(valuable);
            if (record == null || record.Fate != ItemFate.InLevel)
                return;

            OnValueLost(valuable, Mathf.Max(valuable.dollarValueCurrent, 0f), cause);
            record.Fate = ItemFate.Destroyed;
            if (EventsOn)
                LogEvent(valuable, $"DESTROYED ({Describe(cause)})");
            Api.ItemStatsApi.RaiseDestroyed(record, cause);
        }

        public static void OnExtracted(int instanceId, float value)
        {
            if (!Active || !Items.TryGetValue(instanceId, out var record) || record.Fate != ItemFate.InLevel)
                return;

            record.Fate = ItemFate.Extracted;
            record.ExtractedValue = value;
            ExtractionCount++;
            if (EventsOn)
                Plugin.Log.LogInfo($"[event] {record.Name}: extracted for ${value:N0}");
            Api.ItemStatsApi.RaiseExtracted(record);
        }

        // ───────────────────────── reporting ─────────────────────────

        /// <summary>
        /// Count and value of the current level's valuables (without bonus items). False when the data belongs to another level
        /// or is not here (a client in multiplayer).
        /// </summary>
        public static bool TryGetLevelTotals(out LevelStats.Bucket totals)
        {
            totals = default;
            if (!Active || _level == null || _level != LevelGenerator.Instance)
                return false;
            var counted = Items.Values.Where(i => i.Counted).ToList();
            totals = new LevelStats.Bucket(counted.Count, counted.Sum(i => i.OriginalValue));
            return counted.Count > 0;
        }

        /// <summary>Number of extractions in the current level. The overlay uses it to know it should recalculate what is left.</summary>
        public static int ExtractionCount { get; private set; }

        /// <summary>
        /// Level progress: what has been extracted so far and what is left in the level (current value, without destroyed and bonus items).
        /// </summary>
        public static bool TryGetProgress(out LevelStats.Bucket extracted, out LevelStats.Bucket remaining)
        {
            extracted = default;
            remaining = default;
            if (!Active || _level == null || _level != LevelGenerator.Instance)
                return false;

            var counted = Items.Values.Where(i => i.Counted).ToList();
            var done = counted.Where(i => i.Fate == ItemFate.Extracted).ToList();
            var left = counted.Where(i => (i.Fate == ItemFate.InLevel && i.Valuable != null) || i.Fate == ItemFate.InBox).ToList();
            extracted = new LevelStats.Bucket(done.Count, done.Sum(i => i.ExtractedValue));
            remaining = new LevelStats.Bucket(left.Count, left.Sum(CurrentValue));
            return true;
        }

        /// <summary>Monster orbs in the current level: total and extracted.</summary>
        public static bool TryGetOrbProgress(out LevelStats.Bucket total, out LevelStats.Bucket extracted)
        {
            total = default;
            extracted = default;
            if (!Active || _level == null || _level != LevelGenerator.Instance)
                return false;
            var orbs = Items.Values.Where(i => i.IsOrb && !i.IsBonus).ToList();
            var done = orbs.Where(i => i.Fate == ItemFate.Extracted).ToList();
            total = new LevelStats.Bucket(orbs.Count, orbs.Sum(i => i.OriginalValue));
            extracted = new LevelStats.Bucket(done.Count, done.Sum(i => i.ExtractedValue));
            return true;
        }

        public static LevelStats BuildStats(EndReason reason)
        {
            var counted = Items.Values.Where(i => i.Counted).ToList();
            var bonus = Items.Values.Where(i => i.IsBonus).ToList();
            var orbs = Items.Values.Where(i => i.IsOrb && !i.IsBonus).ToList();
            var orbsExtracted = orbs.Where(i => i.Fate == ItemFate.Extracted).ToList();

            var extracted = counted.Where(i => i.Fate == ItemFate.Extracted).ToList();
            var destroyed = counted.Where(i => i.Fate == ItemFate.Destroyed).ToList();
            var remaining = counted.Where(i => i.Fate == ItemFate.InLevel || i.Fate == ItemFate.InBox).ToList();
            // Whatever is in an absorbing box must have been found by someone, even if they did not pick it up themselves.
            var foundLeft = remaining.Where(i => i.WasGrabbed || i.Fate == ItemFate.InBox).ToList();
            var notFound = remaining.Where(i => !i.WasGrabbed && i.Fate != ItemFate.InBox).ToList();
            var inBox = remaining.Where(i => i.Fate == ItemFate.InBox).ToList();
            var damaged = counted.Where(i => i.Damage > 0f).ToList();

            var stats = new LevelStats
            {
                Reason = reason,
                Total = new LevelStats.Bucket(counted.Count, counted.Sum(i => i.OriginalValue)),
                Extracted = new LevelStats.Bucket(extracted.Count, extracted.Sum(i => i.ExtractedValue)),
                Destroyed = new LevelStats.Bucket(destroyed.Count, destroyed.Sum(i => i.OriginalValue)),
                FoundLeft = new LevelStats.Bucket(foundLeft.Count, foundLeft.Sum(CurrentValue)),
                NotFound = new LevelStats.Bucket(notFound.Count, notFound.Sum(CurrentValue)),
                NotFoundSeen = notFound.Count(i => i.Valuable != null && i.Valuable.discovered),
                Damaged = new LevelStats.Bucket(damaged.Count, counted.Sum(i => i.Damage)),
                Healed = counted.Sum(i => i.Healed),
                ExtractedUnassigned = extracted.Where(i => i.Holders.Count == 0).Sum(i => i.ExtractedValue),
                Bonus = new LevelStats.Bucket(bonus.Count, bonus.Sum(i => i.OriginalValue)),
                InBox = new LevelStats.Bucket(inBox.Count, inBox.Sum(CurrentValue)),
                Orbs = new LevelStats.Bucket(orbs.Count, orbs.Sum(i => i.OriginalValue)),
                OrbsExtracted = new LevelStats.Bucket(orbsExtracted.Count, orbsExtracted.Sum(i => i.ExtractedValue)),
                Transferred = TransferredExtracted,
                Cosmetics = BuildCosmeticStats(),
            };

            foreach (var kv in DamageByCause.OrderByDescending(kv => kv.Value))
                stats.DamageByCause.Add(new LevelStats.CauseRow
                {
                    Kind = kv.Key.Kind,
                    PlayerName = kv.Key.Kind == CauseKind.Player ? PlayerName(kv.Key.PlayerId) : null,
                    Value = kv.Value,
                });

            foreach (int id in PlayerNames.Keys)
            {
                DamageByCause.TryGetValue(new DamageCause(CauseKind.Player, id), out float dmg);
                stats.Players.Add(new LevelStats.PlayerRow
                {
                    Name = PlayerName(id),
                    Found = counted.Count(i => i.FirstGrabber == id),
                    Extracted = extracted.Where(i => i.Holders.Contains(id))
                        .Sum(i => i.ExtractedValue / i.Holders.Count),
                    Damage = dmg,
                });
            }
            stats.Players.Sort((a, b) => b.Extracted.CompareTo(a.Extracted));

            return stats;
        }

        public static void LogSummary() => LogStats(BuildStats(EndReason.Manual));

        private static void LogStats(LevelStats s)
        {
            var log = Plugin.Log;

            log.LogInfo($"=== ItemStats ({s.Reason}) ===");
            log.LogInfo($"Total in level:          {s.Total.Count,3} pcs  ${s.Total.Value:N0}");
            log.LogInfo($"  Extracted:             {s.Extracted.Count,3} pcs  ${s.Extracted.Value:N0}");
            if (s.Transferred > 0f)
                log.LogInfo($"    + carried over from the previous level:  ${s.Transferred:N0}");
            log.LogInfo($"  Destroyed:             {s.Destroyed.Count,3} pcs  (originally ${s.Destroyed.Value:N0})");
            log.LogInfo($"  Found, not extracted:  {s.FoundLeft.Count,3} pcs  ${s.FoundLeft.Value:N0}" +
                        (s.InBox.Count > 0 ? $"  (of which in a box: {s.InBox.Count} pcs ${s.InBox.Value:N0})" : ""));
            log.LogInfo($"  Not found:             {s.NotFound.Count,3} pcs  ${s.NotFound.Value:N0}  (of which seen: {s.NotFoundSeen})");
            log.LogInfo($"Damaged:                 {s.Damaged.Count,3} pcs  loss ${s.Damaged.Value:N0}" +
                        (s.Healed > 0f ? $"  (restored ${s.Healed:N0})" : ""));

            foreach (var c in s.DamageByCause)
                log.LogInfo($"  {(c.Kind == CauseKind.Player ? "Player " + c.PlayerName : c.Kind.ToString())}: ${c.Value:N0}");

            if (s.Players.Count > 0)
            {
                log.LogInfo("Per player:");
                foreach (var p in s.Players)
                    log.LogInfo($"  {p.Name}: found {p.Found} pcs, extracted ${p.Extracted:N0}, damaged ${p.Damage:N0}");
            }

            if (s.ExtractedUnassigned > 0f)
                log.LogInfo($"  Extracted without a carrier (unassigned): ${s.ExtractedUnassigned:N0}");

            if (s.Orbs.Count > 0)
                log.LogInfo($"Monster orbs (separate): {s.Orbs.Count} pcs ${s.Orbs.Value:N0}, " +
                            $"extracted {s.OrbsExtracted.Count} pcs ${s.OrbsExtracted.Value:N0}");

            if (s.Bonus.Count > 0)
                log.LogInfo($"Bonus (not counted): {s.Bonus.Count} pcs, ${s.Bonus.Value:N0}");

            var cos = s.Cosmetics;
            if (cos.Total > 0)
                log.LogInfo($"Cosmetic boxes: {cos.Total} pcs (extracted {cos.Extracted}, destroyed {cos.Destroyed}, " +
                            $"found and not extracted {cos.FoundLeft}, not found {cos.NotFound})");

            var counted = Items.Values.Where(i => i.Counted).ToList();
            var remaining = counted.Where(i => i.Fate == ItemFate.InLevel).ToList();

            // Check: the game sums the value of all items (bonus ones too) into haulGoalMax.
            if (RoundDirector.instance != null)
            {
                int game = RoundDirector.instance.haulGoalMax;
                float ours = Items.Values.Sum(i => i.OriginalValue) + _haulGoalOffset;
                log.LogInfo($"Check against the game (haulGoalMax): game ${game:N0}, ours ${ours:N0} → {((int)ours == game ? "OK" : "MISMATCH")}");
            }

            // Check: an item disappeared but we do not know how (a patch is missing).
            int vanished = remaining.Count(i => i.Valuable == null);
            if (vanished > 0)
                log.LogWarning($"{vanished} items disappeared without a record (neither extracted nor destroyed)");

            foreach (var item in counted.Where(i => i.Damage > 0f || i.Fate != ItemFate.InLevel))
                log.LogDebug($"  {item.Name}: ${item.OriginalValue:N0}, {item.Fate}, loss ${item.Damage:N0}, holders {item.Holders.Count}");
        }

        private static float CurrentValue(ItemRecord item)
        {
            if (item.Fate == ItemFate.InBox)
                return item.BoxValue;
            return item.Valuable != null ? Mathf.Max(item.Valuable.dollarValueCurrent, 0f) : 0f;
        }

        public static string Describe(DamageCause cause)
        {
            switch (cause.Kind)
            {
                case CauseKind.Player: return $"Player {PlayerName(cause.PlayerId)}";
                case CauseKind.Monster: return "Monsters";
                case CauseKind.Trap: return "Traps";
                default: return "Environment";
            }
        }

        /// <summary>"Valuable Vase(Clone)" → "Vase".</summary>
        private static string CleanName(string name)
        {
            return name.Replace("(Clone)", "").Replace("Valuable ", "").Trim();
        }
    }
}
