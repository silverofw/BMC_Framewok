using System;
using BMC.Core;
using UnityEngine;

namespace BMC.UIToolkit
{
    /// <summary>Loading can run before localization data and game saves are loaded.</summary>
    public static class LoadingLanguage
    {
        public const string PreferenceKey = "BMC_LOADING_LANGUAGE";

        public static SystemLanguage Current
        {
            get
            {
                if (LocalMgr.Instance.IsReady)
                    return Supported(LocalMgr.Instance.CrtLang);
                if (Enum.TryParse(PlayerPrefs.GetString(PreferenceKey, string.Empty), out SystemLanguage cached)
                    && IsSupported(cached))
                    return cached;
                return Supported(Application.systemLanguage);
            }
        }

        public static bool IsSupported(SystemLanguage language)
            => language == SystemLanguage.ChineseTraditional || language == SystemLanguage.English
            || language == SystemLanguage.Japanese || language == SystemLanguage.ChineseSimplified;

        public static SystemLanguage Supported(SystemLanguage language)
            => IsSupported(language) ? language : SystemLanguage.English;

        /// <summary>Call after loading the chosen language or confirming a change, never while previewing.</summary>
        public static void Remember(SystemLanguage language)
        {
            string value = Supported(language).ToString();
            if (PlayerPrefs.GetString(PreferenceKey, string.Empty) == value) return;
            PlayerPrefs.SetString(PreferenceKey, value);
            PlayerPrefs.Save();
        }

        public static string StartTip => Current switch
        {
            SystemLanguage.ChineseTraditional => "讀取中…",
            SystemLanguage.Japanese => "読み込み中…",
            SystemLanguage.ChineseSimplified => "读取中…",
            _ => "Loading…"
        };
    }
}
