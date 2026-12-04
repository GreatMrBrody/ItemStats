using System.Collections.Generic;
using ItemStats.Tracking;
using UnityEngine;

namespace ItemStats.UI
{
    /// <summary>
    /// The mod's panels (IMGUI). They only draw and have no controls, so they never take the mouse or keyboard.
    /// - Summary of the last level: shows up by itself in the truck or shop, the key hides it or brings it back.
    /// - Level start info: number and value of the valuables, disappears after a while.
    /// </summary>
    internal sealed class StatsOverlay : MonoBehaviour
    {
        /// <summary>Design resolution; the panels scale with the screen height.</summary>
        private const float DesignHeight = 1080f;
        private const float PanelWidth = 470f;
        /// <summary>Explanation column added to the right of the panel (ExplainKey).</summary>
        private const float ExplainWidth = 400f;
        private const float Margin = 40f;

        private const float ColName = 250f;
        private const float ColCount = 60f;
        private const float ColValue = 120f;

        /// <summary>How long to wait after the level is generated until all valuables have their value.</summary>
        private const float LevelStartDelay = 2f;
        /// <summary>How long the level start info takes to fade out.</summary>
        private const float FadeSeconds = 1f;

        // summary after a level
        private bool _visible;
        /// <summary>Statistics revision that was already shown automatically.</summary>
        private int _shownRevision;
        /// <summary>Level in which the panel was shown. When another level starts, the panel hides.</summary>
        private LevelGenerator _shownIn;

        // level start info
        private LevelGenerator _startLevel;
        private float _startLevelSeenAt;
        private bool _startInfoDone;
        private LevelStats.Bucket _startTotals;
        private float _startInfoUntil;

        // level progress for the panel during a level
        private bool _inLevel;
        private bool _levelInfoReady;
        private int _seenExtractions;
        private int _seenClientRevision;
        private LevelStats.Bucket _levelExtracted;
        private LevelStats.Bucket _levelRemaining;
        private LevelStats.Bucket _levelOrbs;
        private LevelStats.Bucket _levelOrbsExtracted;
        private float _levelTransferred;
        private LevelStats.CosmeticStats _startCosmetics;
        private bool _startHostMissing;
        private LevelStats.CosmeticStats _levelCosmetics;

        /// <summary>Explanations of the rows (ExplainKey), only while the panel is shown.</summary>
        private bool _explain;

        /// <summary>Damage rows built for these statistics (see <see cref="DrawDamageCauses"/>).</summary>
        private LevelStats _causeRowsFor;
        private readonly List<(LevelStats.CauseRow Cause, float Value)> _causeRows =
            new List<(LevelStats.CauseRow, float)>();

        private GUIStyle _box, _title, _subtitle, _label, _right, _hint, _big, _explainStyle;
        private Texture2D _background;
        private bool _stylesReady;

        private void Update()
        {
            try
            {
                if (Network.StatsSync.Dormant)
                {
                    _visible = false;
                    _startInfoUntil = 0f;
                    return;
                }
                UpdateState();
            }
            catch (System.Exception e)
            {
                Errors.Report("Overlay Update", e);
            }
        }

        private void UpdateState()
        {
            if (PluginConfig.ToggleKey.Value.IsDown())
            {
                _visible = !_visible;
                _shownIn = LevelGenerator.Instance;
            }
            else if (_visible && PluginConfig.ExplainKey.Value.IsDown())
                _explain = !_explain;

            bool inMenu = SemiFunc.MenuLevel();
            bool inLevel = SemiFunc.RunIsLevel();
            _inLevel = inLevel;
            var generator = LevelGenerator.Instance;
            bool levelReady = generator != null && generator.Generated;

            // New statistics: wait until the truck/shop is loaded, then show them.
            if (LevelStats.Revision != _shownRevision && levelReady && !inLevel && !inMenu)
            {
                _shownRevision = LevelStats.Revision;
                if (PluginConfig.AutoShow.Value)
                {
                    _visible = true;
                    _shownIn = generator;
                }
            }

            // The next level started or we are in the menu → hide.
            if (_visible && (inMenu || (inLevel && generator != _shownIn)))
                _visible = false;

            UpdateLevelStart(inLevel && levelReady, generator);
        }

        /// <summary>After a level starts, waits a moment, sums up the valuables and shows the info.</summary>
        private void UpdateLevelStart(bool levelReady, LevelGenerator generator)
        {
            if (!levelReady)
            {
                _startInfoUntil = 0f;
                _levelInfoReady = false;
                return;
            }

            if (generator != _startLevel)
            {
                _startLevel = generator;
                _startLevelSeenAt = Time.time;
                _startInfoDone = false;
                _levelInfoReady = false;
            }

            if (IsClient)
            {
                UpdateLevelStartClient();
                return;
            }

            if (!_startInfoDone && Time.time - _startLevelSeenAt >= LevelStartDelay)
            {
                _startInfoDone = true;
                _levelInfoReady = LevelTracker.TryGetLevelTotals(out _startTotals);
                if (_levelInfoReady)
                {
                    LevelTracker.TryGetCosmeticProgress(out _startCosmetics);
                    RefreshProgress();
                }
                _startHostMissing = false;
                if (_levelInfoReady && PluginConfig.LevelStartInfo.Value)
                    _startInfoUntil = Time.time + PluginConfig.LevelStartSeconds.Value;
                SendProgressToClients();
            }

            // After an extraction, recalculate what is left. In multiplayer the host always recalculates,
            // the clients decide whether to show it based on their own config.
            if (_levelInfoReady && LevelTracker.ExtractionCount != _seenExtractions &&
                (PluginConfig.UpdateAfterExtraction.Value || SemiFunc.IsMultiplayer()))
            {
                RefreshProgress();
                SendProgressToClients();
            }
        }

        /// <summary>Client: does not compute the data, takes it from the host (StatsSync, event 177).</summary>
        private void UpdateLevelStartClient()
        {
            bool hasProgress = Network.StatsSync.TryGetClientProgress(out var p);

            if (!_startInfoDone)
            {
                if (Time.time - _startLevelSeenAt < LevelStartDelay)
                    return;
                if (hasProgress)
                {
                    _startInfoDone = true;
                    _startHostMissing = false;
                    ApplyProgress(p);
                }
                else if (Network.StatsSync.HostLacksMod)
                {
                    _startInfoDone = true;
                    _startHostMissing = true;
                }
                // otherwise wait until the host sends the data

                if (_startInfoDone && PluginConfig.LevelStartInfo.Value)
                    _startInfoUntil = Time.time + PluginConfig.LevelStartSeconds.Value;
                return;
            }

            // After an extraction the host sends new numbers. A host with the mod may respond even after the warning.
            if (hasProgress && p.Revision != _seenClientRevision)
            {
                _startHostMissing = false;
                ApplyProgress(p);
            }
        }

        private void ApplyProgress(Network.StatsSync.LevelProgress p)
        {
            _seenClientRevision = p.Revision;
            _startTotals = p.StartTotals;
            _startCosmetics = p.StartCosmetics;
            _levelExtracted = p.Extracted;
            _levelRemaining = p.Remaining;
            _levelOrbs = p.Orbs;
            _levelOrbsExtracted = p.OrbsExtracted;
            _levelTransferred = p.Transferred;
            _levelCosmetics = p.Cosmetics;
            _levelInfoReady = true;
        }

        /// <summary>Host: send the clients what it shows in its own panel.</summary>
        private void SendProgressToClients()
        {
            if (!_levelInfoReady || !SemiFunc.IsMultiplayer() || !SemiFunc.IsMasterClientOrSingleplayer())
                return;
            Network.StatsSync.SendProgress(new Network.StatsSync.LevelProgress
            {
                StartTotals = _startTotals,
                Extracted = _levelExtracted,
                Remaining = _levelRemaining,
                Orbs = _levelOrbs,
                OrbsExtracted = _levelOrbsExtracted,
                Transferred = _levelTransferred,
                StartCosmetics = _startCosmetics,
                Cosmetics = _levelCosmetics,
            });
        }

        private void RefreshProgress()
        {
            _seenExtractions = LevelTracker.ExtractionCount;
            if (!LevelTracker.TryGetProgress(out _levelExtracted, out _levelRemaining))
                _levelInfoReady = false;
            LevelTracker.TryGetCosmeticProgress(out _levelCosmetics);
            LevelTracker.TryGetOrbProgress(out _levelOrbs, out _levelOrbsExtracted);
            _levelTransferred = LevelTracker.TransferredExtracted;
        }

        private void OnGUI()
        {
            bool startInfo = Time.time < _startInfoUntil;
            if (!_visible && !startInfo)
                return;

            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            try
            {
                EnsureStyles();

                float scale = Screen.height / DesignHeight * PluginConfig.Scale.Value;
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                float width = Screen.width / scale;
                float height = Screen.height / scale;

                if (startInfo)
                    DrawLevelStart(width);

                if (_visible)
                    DrawSummaryPanel(height);
            }
            catch (ExitGUIException)
            {
                // Unity uses this to control IMGUI, it must propagate.
                throw;
            }
            catch (System.Exception e)
            {
                Errors.Report("Overlay OnGUI", e);
                // The panel was not finished (BeginArea/BeginVertical left open). Hide it so the error does not
                // repeat every frame, and hand control back to Unity, which cleans up IMGUI after ExitGUI.
                _visible = false;
                _startInfoUntil = 0f;
                GUIUtility.ExitGUI();
            }
            finally
            {
                GUI.color = oldColor;
                GUI.matrix = oldMatrix;
            }
        }

        // ───────────────────────── level start info ─────────────────────────

        private void DrawLevelStart(float screenWidth)
        {
            float left = _startInfoUntil - Time.time;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left / FadeSeconds));

            const float width = 520f;
            GUILayout.BeginArea(new Rect((screenWidth - width) / 2f, 90f, width, 200f));
            GUILayout.BeginVertical(_box);
            if (_startHostMissing)
            {
                GUILayout.Label("ItemStats", _subtitle);
                GUILayout.Label(HostMissingText, _label);
                GUILayout.EndVertical();
                GUILayout.EndArea();
                GUI.color = Color.white;
                return;
            }
            GUILayout.Label(Tr.T(TextId.ValuablesInLevel), _subtitle);
            GUILayout.Label($"{Tr.Pieces(_startTotals.Count)}   ·   <color=#7ee07e>{Tr.Money(_startTotals.Value)}</color>", _big);
            if (_startCosmetics.Total > 0)
                GUILayout.Label($"+ {Tr.T(TextId.CosmeticBoxes)}: {_startCosmetics.Total}", _subtitle);
            GUILayout.EndVertical();
            GUILayout.EndArea();

            GUI.color = Color.white;
        }

        // ───────────────────────── summary after a level ─────────────────────────

        private void DrawSummaryPanel(float screenHeight)
        {
            float width = _explain ? PanelWidth + ExplainWidth : PanelWidth;
            GUILayout.BeginArea(new Rect(Margin, 0f, width, screenHeight));
            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical(_box);

            var stats = LevelStats.Last;
            if (_inLevel)
                DrawLevelInfo();
            else if (stats == null)
                DrawEmpty();
            else
                DrawStats(stats);

            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.EndArea();
        }

        /// <summary>Panel during a level: valuables at the start, optionally the progress after extractions.</summary>
        private void DrawLevelInfo()
        {
            GUILayout.Label(Tr.T(TextId.ValuablesInLevel), _title);

            if (!_levelInfoReady)
            {
                if (IsClient && Network.StatsSync.HostLacksMod)
                    GUILayout.Label(HostMissingText, _label);
                else if (IsClient && Network.StatsSync.IncompatibleHost != null)
                    GUILayout.Label(IncompatibleHostText, _label);
                else
                {
                    GUILayout.Label(Tr.T(TextId.NoDataYet), _label);
                    if (IsClient && !Network.StatsSync.HostSendsProgress)
                        GUILayout.Label(Tr.T(TextId.HostOlderVersion, Network.StatsSync.HostModVersion), _subtitle);
                    else if (IsClient)
                        GUILayout.Label(Tr.T(TextId.WaitingForHost), _subtitle);
                }
                DrawHint();
                return;
            }

            bool update = PluginConfig.UpdateAfterExtraction.Value;
            GUILayout.Label(update
                ? Tr.T(TextId.UpdatedAfterExtraction)
                : Tr.T(TextId.StateAtStart), _subtitle);
            GUILayout.Space(8f);

            Row($"<b>{Tr.T(TextId.AtStart)}</b>", _startTotals.Count, _startTotals.Value, bold: true, explain: TextId.ExplAtStart);
            if (update && _levelOrbs.Count > 0)
            {
                OrbRow(_levelOrbs, explain: TextId.ExplMonsterOrbs);
                TotalRow(_startTotals, _levelOrbs, explain: TextId.ExplTotalWithOrbs);
            }
            if (update)
            {
                Row($"<color=#7ee07e>{Tr.T(TextId.Extracted)}</color>", _levelExtracted.Count, _levelExtracted.Value, explain: TextId.ExplExtracted);
                if (_levelOrbsExtracted.Count > 0)
                    OrbRow(_levelOrbsExtracted);
                if (_levelTransferred > 0f)
                    TransferredRow(_levelTransferred, explain: TextId.ExplTransferred);
                if (_levelOrbsExtracted.Count > 0 || _levelTransferred > 0f)
                    TotalRow(_levelExtracted, _levelOrbsExtracted, _levelTransferred, explain: TextId.ExplTotalExtracted);
                Row($"<color=#ffd35c>{Tr.T(TextId.LeftInLevel)}</color>", _levelRemaining.Count, _levelRemaining.Value, explain: TextId.ExplLeftInLevel);
            }

            if (_startCosmetics.Total > 0)
            {
                GUILayout.Space(10f);
                Row($"<b>{Tr.T(TextId.CosmeticBoxes)}</b>", _startCosmetics.Total, null, explain: TextId.ExplCosmetic);
                if (update)
                    Row($"   <color=#7ee07e>{Tr.T(TextId.Extracted)}</color>", _levelCosmetics.Extracted, null);
            }

            DrawHint(canExplain: true);
        }

        private void DrawEmpty()
        {
            GUILayout.Label("ItemStats", _title);
            if (IsClient && Network.StatsSync.HostLacksMod)
            {
                GUILayout.Label(HostMissingText, _label);
                DrawHint();
                return;
            }
            GUILayout.Label(Tr.T(TextId.NoStatsYet), _label);
            if (Network.StatsSync.IncompatibleHost != null)
                GUILayout.Label(IncompatibleHostText, _subtitle);
            DrawHint();
        }

        private static string HostMissingText => "<color=#ff6b6b>" + Tr.T(TextId.HostMissing) + "</color>";

        private static string IncompatibleHostText =>
            "<color=#ff6b6b>" + Tr.T(TextId.HostIncompatible, Network.StatsSync.IncompatibleHost) + "</color>";

        private static bool IsClient => SemiFunc.IsMultiplayer() && !SemiFunc.IsMasterClientOrSingleplayer();

        private void DrawStats(LevelStats s)
        {
            GUILayout.Label(Tr.T(TextId.LevelStatistics), _title);
            string reason = Tr.Reason(s.Reason);
            GUILayout.Label(s.Reason == EndReason.Failed ? $"<color=#ff6b6b>{reason}</color>" : reason, _subtitle);
            GUILayout.Space(8f);

            Row($"<b>{Tr.T(TextId.TotalInLevel)}</b>", s.Total.Count, s.Total.Value, bold: true, explain: TextId.ExplTotalInLevel);
            if (s.Orbs.Count > 0)
            {
                OrbRow(s.Orbs, explain: TextId.ExplMonsterOrbs);
                TotalRow(s.Total, s.Orbs, explain: TextId.ExplTotalWithOrbs);
            }
            Row($"<color=#7ee07e>{Tr.T(TextId.Extracted)}</color>", s.Extracted.Count, s.Extracted.Value, explain: TextId.ExplExtracted);
            if (s.OrbsExtracted.Count > 0)
                OrbRow(s.OrbsExtracted);
            if (s.Transferred > 0f)
                TransferredRow(s.Transferred, explain: TextId.ExplTransferred);
            if (s.OrbsExtracted.Count > 0 || s.Transferred > 0f)
                TotalRow(s.Extracted, s.OrbsExtracted, s.Transferred, explain: TextId.ExplTotalExtracted);
            Row($"<color=#ff6b6b>{Tr.T(TextId.Destroyed)}</color>", s.Destroyed.Count, s.Destroyed.Value, explain: TextId.ExplDestroyed);
            Row($"<color=#ffd35c>{Tr.T(TextId.FoundNotExtracted)}</color>", s.FoundLeft.Count, s.FoundLeft.Value, explain: TextId.ExplFoundNotExtracted);
            if (s.InBox.Count > 0)
                Row($"<color=#808080>   {Tr.T(TextId.OfWhichInBox)}</color>", s.InBox.Count, s.InBox.Value, explain: TextId.ExplInBox);
            Row($"<color=#a0a0a0>{Tr.T(TextId.NotFound)}</color>", s.NotFound.Count, s.NotFound.Value, explain: TextId.ExplNotFound);
            if (s.NotFoundSeen > 0)
                Row($"<color=#808080>   {Tr.T(TextId.OfWhichSeen)}</color>", s.NotFoundSeen, null, explain: TextId.ExplSeen);

            GUILayout.Space(10f);
            Row($"<b>{Tr.T(TextId.Damaged)}</b>", s.Damaged.Count, -s.Damaged.Value, bold: true, explain: TextId.ExplDamaged);
            if (PluginConfig.ShowDamageCauses.Value)
                DrawDamageCauses(s);
            if (s.Healed > 0f)
                Row($"   {Tr.T(TextId.Restored)}", null, s.Healed, explain: TextId.ExplRestored);

            DrawCosmetics(s.Cosmetics);

            if (PluginConfig.ShowPlayers.Value && s.Players.Count > 0)
                DrawPlayers(s);

            if (s.Bonus.Count > 0)
            {
                GUILayout.Space(6f);
                Row($"<color=#808080>{Tr.T(TextId.BonusNotCounted)}</color>", s.Bonus.Count, s.Bonus.Value, explain: TextId.ExplBonus);
            }

            DrawHint(canExplain: true);
        }

        /// <summary>
        /// Damage by cause. Players are summed into one row; the damage of each player
        /// is in the player table.
        /// </summary>
        private void DrawDamageCauses(LevelStats s)
        {
            // OnGUI runs several times per frame, so the rows are built only when the statistics change.
            if (_causeRowsFor != s)
            {
                _causeRowsFor = null;
                _causeRows.Clear();
                float players = 0f;
                foreach (var c in s.DamageByCause)
                {
                    if (c.Kind == CauseKind.Player)
                        players += c.Value;
                    else
                        _causeRows.Add((c, c.Value));
                }
                if (players > 0f)
                    _causeRows.Add((null, players));
                _causeRows.Sort((a, b) => b.Value.CompareTo(a.Value));
                // Only after a successful build, otherwise an error would leave a half-built list.
                _causeRowsFor = s;
            }

            // Texts are resolved here so that changing the language works. Null = sum of all players.
            foreach (var row in _causeRows)
                Row($"   {(row.Cause != null ? Tr.Cause(row.Cause) : Tr.T(TextId.Players))}", null, -row.Value);
        }

        /// <summary>Cosmetic boxes: counts only, they have no $ value.</summary>
        private void DrawCosmetics(LevelStats.CosmeticStats c)
        {
            if (c.Total == 0)
                return;

            GUILayout.Space(10f);
            Row($"<b>{Tr.T(TextId.CosmeticBoxes)}</b>", c.Total, null, explain: TextId.ExplCosmetic);
            if (c.Extracted > 0)
                Row($"   <color=#7ee07e>{Tr.T(TextId.Extracted)}</color>", c.Extracted, null);
            if (c.Destroyed > 0)
                Row($"   <color=#ff6b6b>{Tr.T(TextId.Destroyed)}</color>", c.Destroyed, null);
            if (c.FoundLeft > 0)
                Row($"   <color=#ffd35c>{Tr.T(TextId.FoundNotExtracted)}</color>", c.FoundLeft, null);
            if (c.NotFound > 0)
                Row($"   <color=#a0a0a0>{Tr.T(TextId.NotFound)}</color>", c.NotFound, null);
        }

        private void DrawPlayers(LevelStats s)
        {
            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>{Tr.T(TextId.ColumnPlayer)}</b>", _label, GUILayout.Width(140f));
            GUILayout.Label($"<b>{Tr.T(TextId.ColumnFound)}</b>", _right, GUILayout.Width(60f));
            GUILayout.Label($"<b>{Tr.T(TextId.ColumnExtracted)}</b>", _right, GUILayout.Width(110f));
            GUILayout.Label($"<b>{Tr.T(TextId.ColumnDamaged)}</b>", _right, GUILayout.Width(110f));
            ExplainCell(TextId.ExplPlayers);
            GUILayout.EndHorizontal();

            foreach (var p in s.Players)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(p.Name, _label, GUILayout.Width(140f));
                GUILayout.Label(p.Found.ToString(), _right, GUILayout.Width(60f));
                GUILayout.Label(Money(p.Extracted), _right, GUILayout.Width(110f));
                GUILayout.Label(p.Damage > 0f ? Money(-p.Damage) : "–", _right, GUILayout.Width(110f));
                GUILayout.EndHorizontal();
            }

            if (s.ExtractedUnassigned > 0f)
                Row($"<color=#808080>   {Tr.T(TextId.ExtractedNoCarrier)}</color>", null, s.ExtractedUnassigned, explain: TextId.ExplNoCarrier);
        }

        /// <summary>Monster orbs: tracked separately, not counted in the total or the categories.</summary>
        private void OrbRow(LevelStats.Bucket orbs, TextId? explain = null) =>
            Row($"<color=#c9a0ff>+ {Tr.T(TextId.MonsterOrbs)}</color>", orbs.Count, orbs.Value, explain: explain);

        /// <summary>Contents carried over from the previous level (OrbTransmit); the item count is unknown.</summary>
        private void TransferredRow(float value, TextId? explain = null) =>
            Row($"<color=#c9a0ff>+ {Tr.T(TextId.Transferred)}</color>", null, value, explain: explain);

        /// <summary>
        /// Row under a category with monster orbs: the category + the orbs (+ the transferred contents for extracted;
        /// their item count is unknown, so the count has only the known items).
        /// </summary>
        private void TotalRow(LevelStats.Bucket items, LevelStats.Bucket orbs, float transferred = 0f, TextId? explain = null) =>
            Row($"<b>= {Tr.T(TextId.TotalWithOrbs)}</b>", items.Count + orbs.Count,
                items.Value + orbs.Value + transferred, bold: true, explain: explain);

        /// <summary>Explanation in a column to the right of the row, only when switched on with the ExplainKey.</summary>
        private void ExplainCell(TextId? id)
        {
            if (!_explain || !id.HasValue)
                return;
            GUILayout.Label(Tr.T(id.Value), _explainStyle, GUILayout.Width(ExplainWidth));
        }

        /// <param name="canExplain">The panel has explanations, so the ExplainKey is listed too.</param>
        private void DrawHint(bool canExplain = false)
        {
            GUILayout.Space(10f);
            string hint = $"{PluginConfig.ToggleKey.Value} – {Tr.T(TextId.HideShow)}";
            if (canExplain)
                hint += $"   ·   {PluginConfig.ExplainKey.Value} – {Tr.T(TextId.Explanations)}";
            GUILayout.Label(hint, _hint);
        }

        /// <param name="explain">Explanation shown next to the row (ExplainKey).</param>
        private void Row(string name, int? count, float? value, bool bold = false, TextId? explain = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, _label, GUILayout.Width(ColName));
            GUILayout.Label(count.HasValue ? Tr.Pieces(count.Value) : "", _right, GUILayout.Width(ColCount));
            string money = value.HasValue ? Money(value.Value) : "";
            GUILayout.Label(bold ? $"<b>{money}</b>" : money, _right, GUILayout.Width(ColValue));
            ExplainCell(explain);
            GUILayout.EndHorizontal();
        }

        /// <summary>Negative amounts (losses) in red with a minus sign.</summary>
        private static string Money(float value)
        {
            string text = Tr.Money(value);
            return value < 0f ? $"<color=#ff8a8a>−{text}</color>" : text;
        }

        // ───────────────────────── styles ─────────────────────────

        private void EnsureStyles()
        {
            // Flag set only at the end: if the setup fails halfway, it is retried in full next time.
            if (_stylesReady)
                return;

            if (_background == null)
            {
                _background = new Texture2D(1, 1);
                _background.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.07f, 0.85f));
                _background.Apply();
            }

            _box = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(18, 18, 14, 14),
                normal = { background = _background },
            };
            _label = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                richText = true,
                wordWrap = false,
                normal = { textColor = new Color(0.92f, 0.92f, 0.92f) },
            };
            _right = new GUIStyle(_label) { alignment = TextAnchor.UpperRight };
            _title = new GUIStyle(_label) { fontSize = 26, fontStyle = FontStyle.Bold };
            _subtitle = new GUIStyle(_label)
            {
                fontSize = 16,
                alignment = TextAnchor.UpperLeft,
                normal = { textColor = new Color(0.65f, 0.65f, 0.65f) },
            };
            _hint = new GUIStyle(_label) { fontSize = 14, normal = { textColor = new Color(0.5f, 0.5f, 0.5f) } };
            _big = new GUIStyle(_label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _explainStyle = new GUIStyle(_label)
            {
                fontSize = 14,
                wordWrap = true,
                padding = new RectOffset(20, 0, 3, 4),
                normal = { textColor = new Color(0.6f, 0.68f, 0.78f) },
            };
            _stylesReady = true;
        }

        private void OnDestroy()
        {
            if (_background != null)
                Destroy(_background);
        }
    }
}
