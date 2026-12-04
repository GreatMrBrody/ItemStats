using System;
using ExitGames.Client.Photon;
using ItemStats.Tracking;
using Photon.Pun;
using Photon.Realtime;

namespace ItemStats.Network
{
    /// <summary>
    /// After a level ends, the host sends the finished statistics to the others (Photon RaiseEvent); a client with the mod shows them.
    /// A client without the mod ignores the event (the game only reacts to its own codes 123, 124, 199).
    /// </summary>
    internal static class StatsSync
    {
        /// <summary>Event code. The game uses 123, 124 and 199.</summary>
        private const byte EventCode = 176;

        /// <summary>Data format version. Increase when the message content changes.</summary>
        private const int FormatVersion = 1;

        /// <summary>The host sent data in a different format (different mod version). Otherwise null.</summary>
        public static string IncompatibleHost { get; private set; }

        /// <summary>Event code for the level progress (at the start and after every extraction).</summary>
        private const byte ProgressEventCode = 177;

        /// <summary>Level progress as the host sees it. The client shows it in the F8 panel and in the level start info.</summary>
        public struct LevelProgress
        {
            /// <summary>Which level (see <see cref="CurrentLevelTag"/>), so the client does not show data from another one.</summary>
            public string Tag;
            public LevelStats.Bucket StartTotals, Extracted, Remaining, Orbs, OrbsExtracted;
            /// <summary>Extracted from contents carried over from the previous level (OrbTransmit).</summary>
            public float Transferred;
            public LevelStats.CosmeticStats StartCosmetics, Cosmetics;
            /// <summary>On the client: sequence number of the received message, so the overlay recognizes a new one.</summary>
            public int Revision;
        }

        private static LevelProgress _clientProgress;
        private static bool _hasClientProgress;
        private static int _progressRevision;
        private static Room _progressRoom;
        private static int _progressFrom = -1;
        private static bool _wasInLevel;

        /// <summary>Tag of the current level, the same on the host and the clients (the game syncs both parts).</summary>
        public static string CurrentLevelTag()
        {
            var run = RunManager.instance;
            if (run == null || run.levelCurrent == null)
                return null;
            return run.levelsCompleted + "|" + run.levelCurrent.name;
        }

        /// <summary>Progress from the host for the level we are currently in.</summary>
        public static bool TryGetClientProgress(out LevelProgress progress)
        {
            progress = _clientProgress;
            var master = PhotonNetwork.MasterClient;
            return _hasClientProgress && _clientProgress.Tag != null && _clientProgress.Tag == CurrentLevelTag() &&
                   _progressRoom == PhotonNetwork.CurrentRoom && master != null && _progressFrom == master.ActorNumber;
        }

        /// <summary>Key in the player properties (Photon custom properties): the player has ItemStats, value = version.</summary>
        private const string PropKey = "ItemStats";

        private static bool _registered;
        private static Room _announcedIn;
        private static Room _statsReceivedIn;
        private static int _statsReceivedFrom = -1;

        /// <summary>Called from Update once the game is running.</summary>
        public static void Tick()
        {
            if (!_registered)
            {
                PhotonNetwork.NetworkingClient.EventReceived += OnEvent;
                _registered = true;
            }

            // After leaving a level (truck, shop, menu, new run), drop the old progress data.
            bool inLevel = SemiFunc.RunIsLevel();
            if (_wasInLevel && !inLevel)
                _hasClientProgress = false;
            _wasInLevel = inLevel;

            bool dormant = HostLacksMod;
            if (dormant != Dormant)
            {
                Dormant = dormant;
                if (dormant)
                    Plugin.Log.LogError("The host does not have ItemStats, the mod is going dormant in this room");
                else
                    Plugin.Log.LogInfo("ItemStats is active again");
            }
            if (dormant)
                return;

            // Let the others know we have the mod (once per room). Players without the mod ignore the key.
            var room = PhotonNetwork.CurrentRoom;
            if (room != null && room != _announcedIn && PhotonNetwork.LocalPlayer != null)
            {
                _announcedIn = room;
                PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { PropKey, Plugin.PluginVersion } });
            }
        }

        /// <summary>
        /// We are a client in multiplayer and the host does not have ItemStats: it has no key in its properties
        /// and has not sent us statistics in this room either (that would be a host with an older version without the key).
        /// </summary>
        public static bool HostLacksMod
        {
            get
            {
                if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient)
                    return false;
                var master = PhotonNetwork.MasterClient;
                if (master == null || master.CustomProperties.ContainsKey(PropKey))
                    return false;
                return !(_statsReceivedIn == PhotonNetwork.CurrentRoom && _statsReceivedFrom == master.ActorNumber);
            }
        }

        /// <summary>
        /// The mod does nothing (no overlay, no F9 dump, no announcing): we are a client and the host does not have ItemStats.
        /// Updated in <see cref="Tick"/>; the event listener stays, so a host with an old version (without the key) can still wake it up.
        /// The patches need no check, they only run on the host (<see cref="LevelTracker.Active"/>).
        /// </summary>
        public static bool Dormant { get; private set; }

        /// <summary>The host's ItemStats version from its properties, or null (no mod / older than 0.2.3).</summary>
        public static string HostModVersion
        {
            get
            {
                if (!PhotonNetwork.InRoom)
                    return null;
                var master = PhotonNetwork.MasterClient;
                return master != null && master.CustomProperties.TryGetValue(PropKey, out var v) ? v as string : null;
            }
        }

        /// <summary>The host sends the level progress (event 177) only since version 0.2.4.</summary>
        public static bool HostSendsProgress
        {
            get
            {
                var v = HostModVersion;
                return v == null || !System.Version.TryParse(v, out var parsed) || parsed >= new System.Version(0, 2, 4);
            }
        }

        // ───────────────────────── host → clients ─────────────────────────

        public static void Send(LevelStats s)
        {
            try
            {
                if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom)
                    return;

                var options = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                bool ok = PhotonNetwork.RaiseEvent(EventCode, Serialize(s), options, SendOptions.SendReliable);
                Plugin.Log.LogInfo(ok ? "Statistics sent to the other players" : "Failed to send the statistics");
            }
            catch (Exception e)
            {
                Errors.Report("StatsSync.Send", e);
            }
        }

        public static void SendProgress(LevelProgress p)
        {
            try
            {
                if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom)
                    return;
                p.Tag = CurrentLevelTag();
                if (p.Tag == null)
                    return;
                int[] counts =
                {
                    p.StartTotals.Count, p.Extracted.Count, p.Remaining.Count, p.Orbs.Count, p.OrbsExtracted.Count,
                    p.StartCosmetics.Total, p.Cosmetics.Total, p.Cosmetics.Extracted,
                };
                float[] values =
                {
                    p.StartTotals.Value, p.Extracted.Value, p.Remaining.Value, p.Orbs.Value, p.OrbsExtracted.Value,
                    // 0.2.6+: appended at the end, older clients ignore it
                    p.Transferred,
                };
                var data = new object[] { FormatVersion, Plugin.PluginVersion, p.Tag, counts, values };
                var options = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
                PhotonNetwork.RaiseEvent(ProgressEventCode, data, options, SendOptions.SendReliable);
            }
            catch (Exception e)
            {
                Errors.Report("StatsSync.SendProgress", e);
            }
        }

        private static void OnProgress(object[] d, int sender)
        {
            if (d.Length < 5 || !(d[3] is int[] counts) || !(d[4] is float[] values) ||
                counts.Length < 8 || values.Length < 5)
            {
                Plugin.Log.LogWarning("Level progress from the host has an unknown format");
                return;
            }
            _clientProgress = new LevelProgress
            {
                Tag = d[2] as string,
                StartTotals = new LevelStats.Bucket(counts[0], values[0]),
                Extracted = new LevelStats.Bucket(counts[1], values[1]),
                Remaining = new LevelStats.Bucket(counts[2], values[2]),
                Orbs = new LevelStats.Bucket(counts[3], values[3]),
                OrbsExtracted = new LevelStats.Bucket(counts[4], values[4]),
                Transferred = values.Length > 5 ? values[5] : 0f,
                StartCosmetics = new LevelStats.CosmeticStats { Total = counts[5] },
                Cosmetics = new LevelStats.CosmeticStats { Total = counts[6], Extracted = counts[7] },
                Revision = ++_progressRevision,
            };
            _hasClientProgress = true;
            _progressRoom = PhotonNetwork.CurrentRoom;
            _progressFrom = sender;
            IncompatibleHost = null;
        }

        private static object[] Serialize(LevelStats s)
        {
            var c = s.Cosmetics;
            int[] counts =
            {
                s.Total.Count, s.Extracted.Count, s.Destroyed.Count, s.FoundLeft.Count, s.NotFound.Count,
                s.NotFoundSeen, s.Damaged.Count, s.Bonus.Count, s.InBox.Count, s.Orbs.Count, s.OrbsExtracted.Count,
                c.Total, c.Extracted, c.Destroyed, c.FoundLeft, c.NotFound,
            };
            float[] values =
            {
                s.Total.Value, s.Extracted.Value, s.Destroyed.Value, s.FoundLeft.Value, s.NotFound.Value,
                s.Damaged.Value, s.Healed, s.ExtractedUnassigned, s.Bonus.Value, s.InBox.Value,
                s.Orbs.Value, s.OrbsExtracted.Value,
                // 0.2.6+: appended at the end, older clients ignore it
                s.Transferred,
            };

            int nc = s.DamageByCause.Count;
            var causeKinds = new int[nc];
            var causeNames = new string[nc];
            var causeValues = new float[nc];
            for (int i = 0; i < nc; i++)
            {
                var row = s.DamageByCause[i];
                causeKinds[i] = (int)row.Kind;
                causeNames[i] = row.PlayerName ?? ""; // Photon cannot send null inside string[]
                causeValues[i] = row.Value;
            }

            int np = s.Players.Count;
            var names = new string[np];
            var found = new int[np];
            var extracted = new float[np];
            var damage = new float[np];
            for (int i = 0; i < np; i++)
            {
                var p = s.Players[i];
                names[i] = p.Name ?? "";
                found[i] = p.Found;
                extracted[i] = p.Extracted;
                damage[i] = p.Damage;
            }

            return new object[]
            {
                FormatVersion, Plugin.PluginVersion, (int)s.Reason, counts, values,
                causeKinds, causeNames, causeValues, names, found, extracted, damage,
            };
        }

        // ───────────────────────── client ─────────────────────────

        private static void OnEvent(EventData e)
        {
            if (e.Code != EventCode && e.Code != ProgressEventCode)
                return;
            try
            {
                // Only from the host, and only when we are not the host.
                if (PhotonNetwork.IsMasterClient || PhotonNetwork.MasterClient == null ||
                    e.Sender != PhotonNetwork.MasterClient.ActorNumber)
                    return;
                _statsReceivedIn = PhotonNetwork.CurrentRoom;
                _statsReceivedFrom = e.Sender;

                if (!(e.CustomData is object[] data) || data.Length < 2 || !(data[0] is int version))
                {
                    Plugin.Log.LogWarning("Statistics from the host have an unknown format");
                    IncompatibleHost = "?";
                    return;
                }

                if (version != FormatVersion)
                {
                    IncompatibleHost = data[1] as string ?? "?";
                    Plugin.Log.LogWarning($"The host has a different ItemStats version ({IncompatibleHost}, format {version}), " +
                                          $"we have {Plugin.PluginVersion} (format {FormatVersion}). Statistics will not be shown.");
                    return;
                }

                if (e.Code == ProgressEventCode)
                {
                    OnProgress(data, e.Sender);
                    return;
                }

                var stats = Deserialize(data);
                IncompatibleHost = null;
                LevelStats.Publish(stats);
                Plugin.Log.LogInfo($"Statistics received from the host: {stats.Total.Count} pcs ${stats.Total.Value:N0}");
            }
            catch (Exception ex)
            {
                Errors.Report("StatsSync.OnEvent", ex);
            }
        }

        private static LevelStats Deserialize(object[] d)
        {
            var counts = (int[])d[3];
            var values = (float[])d[4];

            var s = new LevelStats
            {
                Reason = (EndReason)(int)d[2],
                Total = new LevelStats.Bucket(counts[0], values[0]),
                Extracted = new LevelStats.Bucket(counts[1], values[1]),
                Destroyed = new LevelStats.Bucket(counts[2], values[2]),
                FoundLeft = new LevelStats.Bucket(counts[3], values[3]),
                NotFound = new LevelStats.Bucket(counts[4], values[4]),
                NotFoundSeen = counts[5],
                Damaged = new LevelStats.Bucket(counts[6], values[5]),
                Healed = values[6],
                ExtractedUnassigned = values[7],
                Bonus = new LevelStats.Bucket(counts[7], values[8]),
                InBox = new LevelStats.Bucket(counts[8], values[9]),
                Orbs = new LevelStats.Bucket(counts[9], values[10]),
                OrbsExtracted = new LevelStats.Bucket(counts[10], values[11]),
                Transferred = values.Length > 12 ? values[12] : 0f,
                Cosmetics = new LevelStats.CosmeticStats
                {
                    Total = counts[11],
                    Extracted = counts[12],
                    Destroyed = counts[13],
                    FoundLeft = counts[14],
                    NotFound = counts[15],
                },
            };

            var causeKinds = (int[])d[5];
            var causeNames = (string[])d[6];
            var causeValues = (float[])d[7];
            for (int i = 0; i < causeKinds.Length; i++)
            {
                var kind = (CauseKind)causeKinds[i];
                s.DamageByCause.Add(new LevelStats.CauseRow
                {
                    Kind = kind,
                    PlayerName = kind == CauseKind.Player ? causeNames[i] : null,
                    Value = causeValues[i],
                });
            }

            var names = (string[])d[8];
            var found = (int[])d[9];
            var extracted = (float[])d[10];
            var damage = (float[])d[11];
            for (int i = 0; i < names.Length; i++)
                s.Players.Add(new LevelStats.PlayerRow
                {
                    Name = names[i],
                    Found = found[i],
                    Extracted = extracted[i],
                    Damage = damage[i],
                });

            return s;
        }
    }
}
