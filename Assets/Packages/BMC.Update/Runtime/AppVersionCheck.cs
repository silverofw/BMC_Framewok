using System;
using BMC.Build;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace BMC.Update
{
    /// <summary>
    /// 讀 CDN 上的 AppVersion.json（跟 <see cref="PatchLauncher"/> 同一個網址與通道組法）。
    /// PatchLauncher 只在啟動時擋「太舊不能玩」；遊戲內要顯示「有新版本可下載」時用這裡。
    /// 讀不到、解析失敗都回 null，不丟例外。
    /// </summary>
    public static class AppVersionCheck
    {
        /// <summary>AppVersion.json 的網址。cdnUrl 留空就用 PatchLauncher.CdnUrl，再空就用 fallbackCdnUrl。</summary>
        public static string GetUrl(string cdnUrl = null, string fallbackCdnUrl = null)
        {
            if (string.IsNullOrEmpty(cdnUrl)) cdnUrl = PatchLauncher.CdnUrl;
            if (string.IsNullOrEmpty(cdnUrl)) cdnUrl = fallbackCdnUrl;
            return string.IsNullOrEmpty(cdnUrl) ? null : $"{PatchCdn.Root(cdnUrl)}/AppVersion.json";
        }

        /// <summary>
        /// 讀 AppVersion.json。從編輯器直接開遊戲場景、沒經過啟動場景時 PatchLauncher.CdnUrl 是空的，
        /// 這時用 fallbackCdnUrl。
        /// </summary>
        public static async UniTask<UpdateVersionPolicy> FetchAsync(string fallbackCdnUrl = null, int timeoutSeconds = 10)
        {
            var url = GetUrl(null, fallbackCdnUrl);
            if (string.IsNullOrEmpty(url)) return null;

            try
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = timeoutSeconds;
                    await req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning($"[AppVersionCheck] 讀不到 {url}：{req.error}");
                        return null;
                    }
                    return UpdateVersionPolicy.Parse(req.downloadHandler.text);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AppVersionCheck] 檢查新版本失敗：{e.Message}");
                return null;
            }
        }

        /// <summary>有比目前安裝包（Application.version）新的 latestAppVersion 就回傳那份設定，否則回 null。</summary>
        public static async UniTask<UpdateVersionPolicy> FetchNewerReleaseAsync(string fallbackCdnUrl = null, int timeoutSeconds = 10)
        {
            var policy = await FetchAsync(fallbackCdnUrl, timeoutSeconds);
            return policy != null && policy.HasNewerRelease(Application.version) ? policy : null;
        }
    }
}
