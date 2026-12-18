#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
using Steamworks;
#endif

namespace BMC.Steam
{
    public readonly struct SteamOwnership
    {
        public readonly uint RunningAppId;
        public readonly ulong RunningAppOwnerId;
        public readonly bool OwnsQueriedApp;
        public readonly uint EarliestPurchaseUnixTime;
        public readonly bool IsFamilyShared;
        public readonly bool IsFreeWeekend;

        internal SteamOwnership(uint runningAppId, ulong runningAppOwnerId, bool ownsQueriedApp,
            uint earliestPurchaseUnixTime, bool isFamilyShared, bool isFreeWeekend)
        {
            RunningAppId = runningAppId;
            RunningAppOwnerId = runningAppOwnerId;
            OwnsQueriedApp = ownsQueriedApp;
            EarliestPurchaseUnixTime = earliestPurchaseUnixTime;
            IsFamilyShared = isFamilyShared;
            IsFreeWeekend = isFreeWeekend;
        }
    }

    public static class SteamEntitlements
    {
        public static bool IsDlcInstalled(uint appId)
        {
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            return appId != 0 && SteamManager.Initialized && SteamApps.BIsDlcInstalled(new AppId_t(appId));
#else
            return false;
#endif
        }

        /// <summary>Owner and sharing refer to the running app. Subscription and purchase time refer to appId.</summary>
        public static bool TryGetOwnership(uint appId, out SteamOwnership ownership)
        {
            ownership = default;
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            if (appId != 0 && SteamManager.Initialized)
            {
                var queriedApp = new AppId_t(appId);
                ownership = new SteamOwnership(SteamUtils.GetAppID().m_AppId, SteamApps.GetAppOwner().m_SteamID,
                    SteamApps.BIsSubscribedApp(queriedApp), SteamApps.GetEarliestPurchaseUnixTime(queriedApp),
                    SteamApps.BIsSubscribedFromFamilySharing(), SteamApps.BIsSubscribedFromFreeWeekend());
                return true;
            }
#endif
            return false;
        }
    }
}
