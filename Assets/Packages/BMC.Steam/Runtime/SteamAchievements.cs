#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
using Steamworks;
#endif

namespace BMC.Steam
{
    public static class SteamAchievements
    {
        public static bool TrySet(string achievementId)
        {
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            return SteamManager.Initialized && !string.IsNullOrWhiteSpace(achievementId)
                && SteamUserStats.SetAchievement(achievementId);
#else
            return false;
#endif
        }

        public static bool TryStore()
        {
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            return SteamManager.Initialized && SteamUserStats.StoreStats();
#else
            return false;
#endif
        }
    }
}
