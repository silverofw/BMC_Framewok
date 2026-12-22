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
    internal static class PatchOfflineFallback
    {
        public const string UsingCachedVersionKey = "UsingCachedVersion";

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
