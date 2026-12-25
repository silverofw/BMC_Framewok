using System.Collections;
using BMC.Build;
using BMC.Update.Machine;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    /// <summary>
    /// HostPlayMode 斷網退路。
    /// 這段在 AOT 基底裡，凍結後無法熱修，所以任何連不上 CDN 的情況都要能進遊戲：
    /// 1. 版本請求失敗 → 用上次成功的版本，沙盒裡的快取清單可以離線載入。
    /// 2. 沒有上次版本、快取載入失敗、或需要下載卻連不上 → 銷毀包裹，改用 OfflinePlayMode 跑安裝包內建的版本。
    /// 「上次成功的版本」記在 PlayerPrefs，key 由 BMC.Build.PatchPackageFallback 決定(帶 App 版本號)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal static partial class PatchOfflineFallback
    {
        public const string UsingCachedVersionKey = "UsingCachedVersion";

        /// <summary>
        /// 這次啟動已經確定 CDN 連不上（逾時或連線失敗，不含 404 這類伺服器有回應的錯誤）。
        /// 成立後後面的包裹不再發版本請求，直接走退路，網路被擋住時不用每個包裹各等一次逾時。
        /// </summary>
        public static bool CdnUnreachable;

        /// <summary>CDN 版本請求逾時秒數，跟原本資源包版本請求一樣，慢速網路不會比以前更容易失敗。</summary>
        public const int VersionRequestTimeout = 10;

        /// <summary>CDN 連不上時，讀快取清單的逾時（快取在就不連網；不在才會下載）。</summary>
        public const int OfflineManifestTimeout = 8;

        public static void SaveLastGoodVersion(string packageName, string packageVersion)
            => PatchPackageFallback.SaveLastGoodVersion(packageName, Application.version, packageVersion);

        public static string GetLastGoodVersion(string packageName)
            => PatchPackageFallback.GetLastGoodVersion(packageName, Application.version);

        public static bool IsHostPlayMode(StateMachine machine)
            => (EPlayMode)machine.GetBlackboardValue("PlayMode") == EPlayMode.HostPlayMode;

        /// <summary>銷毀目前的包裹，改用 OfflinePlayMode 重新初始化（只用安裝包內建資源）。</summary>
        public static IEnumerator SwitchToOfflinePlayMode(StateMachine machine)
        {
            var packageName = (string)machine.GetBlackboardValue("PackageName");
            Debug.LogWarning($"[{packageName}] 連不上資源伺服器，改用安裝包內建資源啟動");

            yield return PatchPackageFallback.RemovePackage(packageName);

            machine.SetBlackboardValue(UsingCachedVersionKey, false);
            machine.SetBlackboardValue("PlayMode", EPlayMode.OfflinePlayMode);
            machine.ChangeState<FsmInitializePackage>();
        }
    }
}
