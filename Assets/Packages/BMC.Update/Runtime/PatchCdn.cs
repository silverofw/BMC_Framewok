using BMC.Build;
using UnityEngine;

namespace BMC.Update
{
    /// <summary>
    /// CDN 網址的組法：{cdnUrl}/CDN/{平台}/{通道}/...，跟 BMC.Build 的 CdnSync 放檔案的位置一致。
    /// 通道是出母包時的 Build Profile 名稱，由 BMC.Build 的 CdnChannelStamp 寫進母包的 Resources；
    /// 讀不到(舊母包、沒開分通道)就不加這一層。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class PatchCdn
    {
        private static string channel;
        private static bool channelLoaded;

        public static string Channel
        {
            get
            {
                if (!channelLoaded)
                {
                    channelLoaded = true;
                    channel = UpdateCdnPath.ActiveChannel();
                }
                return channel;
            }
        }

        /// <summary>平台(與通道)那一層，AppVersion.json 放在這裡。cdnUrl 結尾有沒有 / 都可以。</summary>
        public static string Root(string cdnUrl) => UpdateCdnPath.Root(cdnUrl, UpdateCdnPath.ActivePlatform(), Channel);

        /// <summary>某個 App 版本的資源包目錄。</summary>
        public static string PackageRoot(string cdnUrl) => $"{Root(cdnUrl)}/{Application.version}";
    }
}
