using System;
using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
using Steamworks;
#endif

namespace BMC.Steam
{
    [DisallowMultipleComponent]
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class SteamManager : MonoBehaviour
    {
#if UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX
        private static SteamManager instance;
        private static bool attempted;
        private static bool initialized;
        private static SteamAPIWarningMessageHook_t warningHook;

        public static bool Initialized => initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            instance = null;
            attempted = false;
            initialized = false;
            warningHook = null;
        }

        public static bool TryInitialize(SteamSettings settings)
        {
            if (attempted) return initialized;
#if UNITY_EDITOR
            // 編輯器預設不連 Steam；要在編輯器測 Steam 功能，把設定資產的 Initialize In Editor 打勾（Steam 用戶端要開著）。
            if (settings == null || !settings.InitializeInEditor) return false;
#endif
            if (settings == null || settings.AppId == 0)
            {
                Debug.LogError("[BMC.Steam] Configure a valid Steam App ID before startup.");
                return false;
            }

            attempted = true;
#if !UNITY_EDITOR
            // 出包自檢（BMC.Build 的 HotMethodGate）直接執行母包，不能被轉去 Steam 重開。
            if (Array.Exists(Environment.GetCommandLineArgs(),
                    a => string.Equals(a, "-bmcCheckHotMethods", StringComparison.OrdinalIgnoreCase)))
                return false;
#endif
            try
            {
#if !UNITY_EDITOR
                if (settings.RestartThroughSteam && SteamAPI.RestartAppIfNecessary(new AppId_t(settings.AppId)))
                {
                    Application.Quit();
                    return false;
                }
#endif

                if (!Packsize.Test() || !DllCheck.Test())
                {
                    Debug.LogError("[BMC.Steam] Steamworks.NET ABI check failed.");
                    return false;
                }

                if (!SteamAPI.Init())
                {
                    Debug.LogError("[BMC.Steam] SteamAPI.Init failed. Check the Steam client and launch App ID.");
                    return false;
                }
            }
            catch (DllNotFoundException error)
            {
                Debug.LogError($"[BMC.Steam] Steam native library unavailable: {error.Message}");
#if !UNITY_EDITOR
                if (settings.QuitIfLibraryMissing) Application.Quit();
#endif
                return false;
            }

            initialized = true;
            var host = new GameObject("BMC Steam");
            instance = host.AddComponent<SteamManager>();
            DontDestroyOnLoad(host);
            warningHook = LogWarning;
            SteamClient.SetWarningMessageHook(warningHook);
            return true;
        }

        [AOT.MonoPInvokeCallback(typeof(SteamAPIWarningMessageHook_t))]
        private static void LogWarning(int severity, System.Text.StringBuilder message)
            => Debug.LogWarning(message);

        private void Update()
        {
            if (instance == this && initialized) SteamAPI.RunCallbacks();
        }

        private void OnDestroy()
        {
            if (instance != this || !initialized) return;
            initialized = false;
            instance = null;
            SteamAPI.Shutdown();
            warningHook = null;
        }
#else
        public static bool Initialized => false;
        public static bool TryInitialize(SteamSettings settings) => false;
#endif
    }
}
