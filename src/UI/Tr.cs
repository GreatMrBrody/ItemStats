using System.Collections.Generic;
using System.Globalization;
using ItemStats.Tracking;
using UnityEngine;

namespace ItemStats.UI
{
    /// <summary>Texts and number formatting in the language chosen in the config.</summary>
    internal static class Tr
    {
        private static int _resolvedFrame = -1;
        private static UiLanguage _resolved = UiLanguage.English;

        /// <summary>
        /// The language in use. <see cref="UiLanguage.Auto"/> follows the game's language
        /// (checked at most once per frame; anything unknown falls back to English).
        /// </summary>
        public static UiLanguage Current
        {
            get
            {
                var configured = PluginConfig.Language.Value;
                if (configured != UiLanguage.Auto)
                    return configured;
                if (Time.frameCount != _resolvedFrame)
                {
                    _resolvedFrame = Time.frameCount;
                    _resolved = FromGame();
                }
                return _resolved;
            }
        }

        private static UiLanguage FromGame()
        {
            try
            {
                return FromCode(SemiFunc.LocaleGetCode());
            }
            catch
            {
                // Localization not ready yet.
                return UiLanguage.English;
            }
        }

        /// <summary>"de-DE" → German. Matches the full code first, then just the language part ("es-MX" → Spanish).</summary>
        private static UiLanguage FromCode(string code)
        {
            if (string.IsNullOrEmpty(code))
                return UiLanguage.English;
            foreach (var kv in Translations.Codes)
                if (string.Equals(kv.Value, code, System.StringComparison.OrdinalIgnoreCase))
                    return kv.Key;
            string language = code.Split('-')[0];
            foreach (var kv in Translations.Codes)
                if (string.Equals(kv.Value.Split('-')[0], language, System.StringComparison.OrdinalIgnoreCase))
                    return kv.Key;
            return UiLanguage.English;
        }

        /// <summary>Text in the current language, English when the translation is missing.</summary>
        public static string T(TextId id)
        {
            if (Translations.Table.TryGetValue(Current, out var texts) && texts.TryGetValue(id, out var text))
                return text;
            return Translations.English.TryGetValue(id, out var english) ? english : id.ToString();
        }

        /// <summary>Text with one placeholder ({0}).</summary>
        public static string T(TextId id, object arg)
        {
            try
            {
                return string.Format(T(id), arg);
            }
            catch (System.FormatException)
            {
                return string.Format(Translations.English[id], arg);
            }
        }

        private static readonly Dictionary<UiLanguage, NumberFormatInfo> NumberFormats =
            new Dictionary<UiLanguage, NumberFormatInfo>();

        /// <summary>Thousands separator of the language's culture ("31,800", "31.800", "31 800").</summary>
        private static NumberFormatInfo Numbers(UiLanguage language)
        {
            if (NumberFormats.TryGetValue(language, out var format))
                return format;

            string separator = ",";
            try
            {
                if (Translations.Codes.TryGetValue(language, out var code))
                    separator = new CultureInfo(code).NumberFormat.NumberGroupSeparator;
            }
            catch
            {
                // Culture missing in this runtime, keep the comma.
            }
            // Non-breaking and narrow spaces may be missing in the font; a plain space looks the same here.
            if (string.IsNullOrEmpty(separator) || char.IsWhiteSpace(separator[0]))
                separator = " ";

            format = new NumberFormatInfo { NumberGroupSeparator = separator };
            NumberFormats[language] = format;
            return format;
        }

        /// <summary>"$31,800" / "$31 800" (no sign).</summary>
        public static string Money(float value) =>
            "$" + Mathf.Abs(Mathf.Round(value)).ToString("N0", Numbers(Current));

        /// <summary>"15 pcs" / "15 ks".</summary>
        public static string Pieces(int count) => T(TextId.Pieces, count);

        public static string Reason(EndReason reason)
        {
            switch (reason)
            {
                case EndReason.Completed: return T(TextId.LevelCompleted);
                case EndReason.Failed: return T(TextId.LevelFailed);
                case EndReason.Left: return T(TextId.LeftLevel);
                default: return T(TextId.CurrentState);
            }
        }

        public static string Cause(LevelStats.CauseRow cause)
        {
            switch (cause.Kind)
            {
                case CauseKind.Player: return cause.PlayerName;
                case CauseKind.Monster: return T(TextId.Monsters);
                case CauseKind.Trap: return T(TextId.Traps);
                default: return T(TextId.Environment);
            }
        }
    }
}
