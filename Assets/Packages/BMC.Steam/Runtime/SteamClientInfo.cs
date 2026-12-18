using UnityEngine;
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
using Steamworks;
#endif

namespace BMC.Steam
{
    public static class SteamClientInfo
    {
        public static bool TryGetLanguage(out SystemLanguage language)
        {
            language = SystemLanguage.English;
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            if (!SteamManager.Initialized) return false;
            switch (SteamApps.GetCurrentGameLanguage())
            {
                case "tchinese": language = SystemLanguage.ChineseTraditional; return true;
                case "schinese": language = SystemLanguage.ChineseSimplified; return true;
                case "japanese": language = SystemLanguage.Japanese; return true;
                case "english": return true;
            }
#endif
            return false;
        }

        public static bool TryGetPlayer(out ulong steamId, out string displayName)
        {
            steamId = 0;
            displayName = string.Empty;
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            if (SteamManager.Initialized)
            {
                steamId = SteamUser.GetSteamID().m_SteamID;
                displayName = SteamFriends.GetPersonaName();
                return true;
            }
#endif
            return false;
        }
    }
}
