using BepInEx.Configuration;
using UnityEngine;

namespace ItemStats
{
    /// <summary>Overlay language: every language the game ships with, plus Czech.</summary>
    internal enum UiLanguage
    {
        /// <summary>Same as the game's language.</summary>
        Auto,
        English,
        Czech,
        ChineseSimplified,
        ChineseTraditional,
        Danish,
        Finnish,
        French,
        German,
        Italian,
        Japanese,
        Korean,
        Polish,
        PortugueseBrazil,
        PortuguesePortugal,
        Russian,
        Spanish,
        Swedish,
        Thai,
        Turkish,
        Ukrainian,
    }

    /// <summary>All mod settings (file BepInEx\config\ItemStats.cfg).</summary>
    internal static class PluginConfig
    {
        // [General]
        public static ConfigEntry<UiLanguage> Language;

        // [Overlay] – summary after a level ends
        public static ConfigEntry<KeyboardShortcut> ToggleKey;
        public static ConfigEntry<KeyboardShortcut> ExplainKey;
        public static ConfigEntry<bool> AutoShow;
        public static ConfigEntry<bool> ShowDamageCauses;
        public static ConfigEntry<bool> ShowPlayers;
        public static ConfigEntry<float> Scale;
        public static ConfigEntry<bool> UpdateAfterExtraction;

        // [LevelStart] – info when a level starts
        public static ConfigEntry<bool> LevelStartInfo;
        public static ConfigEntry<float> LevelStartSeconds;

        // [Debug]
        public static ConfigEntry<KeyboardShortcut> DumpKey;
        public static ConfigEntry<bool> LogEvents;

        public static void Bind(ConfigFile config)
        {
            Language = config.Bind("General", "Language", UiLanguage.Auto,
                "Language of the overlay. Auto uses the language selected in the game (English if the mod has no translation for it). " +
                "All languages the game supports are available, plus Czech.");

            ToggleKey = config.Bind("Overlay", "ToggleKey", new KeyboardShortcut(KeyCode.F8),
                "Key that hides or shows the summary of the last level.");
            ExplainKey = config.Bind("Overlay", "ExplainKey", new KeyboardShortcut(KeyCode.F7),
                "Key that shows or hides explanations of the rows. Works only while the statistics panel (ToggleKey) is shown.");
            AutoShow = config.Bind("Overlay", "AutoShow", true,
                "Show the summary automatically after a level ends (in the truck or shop).");
            ShowDamageCauses = config.Bind("Overlay", "ShowDamageCauses", true,
                "Break the damage down by cause (players, monsters, traps, environment).");
            ShowPlayers = config.Bind("Overlay", "ShowPlayers", true,
                "Show the per-player section.");
            Scale = config.Bind("Overlay", "Scale", 1f,
                new ConfigDescription("Size of the panels (1 = default).",
                    new AcceptableValueRange<float>(0.5f, 2f)));
            UpdateAfterExtraction = config.Bind("Overlay", "UpdateAfterExtraction", true,
                "During a level, the panel (ToggleKey) shows the level's valuables. If true, it is updated after every extraction " +
                "with what was extracted and how many valuables are left and their current value; if false, it shows only the values at the start.");

            LevelStartInfo = config.Bind("LevelStart", "Enabled", true,
                "When a level starts, briefly show how many valuables it has and their total value.");
            LevelStartSeconds = config.Bind("LevelStart", "DurationSeconds", 8f,
                new ConfigDescription("How long the level start info stays on screen.",
                    new AcceptableValueRange<float>(2f, 60f)));

            DumpKey = config.Bind("Debug", "DumpKey", new KeyboardShortcut(KeyCode.F9),
                "Writes the current level statistics to the log.");
            LogEvents = config.Bind("Debug", "LogEvents", false,
                "Log every tracked event (grab, damage, extraction).");
        }
    }
}
