using UnityEngine;
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
using Steamworks;
#endif

namespace BMC.Steam
{
    public static class SteamStore
    {
        public static void OpenStorePage(uint appId, string fallbackUrl)
        {
#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
            if (appId != 0 && SteamManager.Initialized && SteamUtils.IsOverlayEnabled())
            {
                SteamFriends.ActivateGameOverlayToStore(new AppId_t(appId), EOverlayToStoreFlag.k_EOverlayToStoreFlag_None);
                return;
            }
#endif
            if (!string.IsNullOrWhiteSpace(fallbackUrl)) Application.OpenURL(fallbackUrl);
        }
    }
}
