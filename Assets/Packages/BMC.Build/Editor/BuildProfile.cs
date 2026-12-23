using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 一個專案的出版設定。整套建置流程只從這裡取值，程式碼裡不留任何專案常數 ——
    /// 別的專案裝了 BMC.Build 之後，只要建一份這個資產就能直接用。
    ///
    /// 【為什麼不繼續用 YooAsset 的 EditorPrefs】BundleBuilderSetting 把壓縮方式、檔名樣式、
    /// 首包拷貝選項這些存在 EditorPrefs，鍵值是 {productGUID}_{包名}_{管線名}_{欄位}。
    /// 這代表設定跟著「機器」跑而不是跟著「專案」跑，換一台電腦、換一條建置管線，或是
    /// YooAsset 改了管線名稱(v3 把 BuiltinBuildPipeline 改名成 LegacyBuildPipeline，
    /// productName 鍵改成 productGUID 鍵)，查不到舊值就靜默回退到預設值。
    /// 實際踩過：BundledCopyOption 因此變成 None，TaskCreateCatalog 整個被跳過，
    /// 打出來的包沒有 BuiltinCatalog.bytes，一直到執行期才以 404 爆出來。
    /// 所以流程每次都會把 profile 的值「寫回」EditorPrefs 再建置(見 BuildRunner.ApplyToYooAsset)，
    /// 讓這份進版控的資產成為唯一真相。
    /// </summary>
    [CreateAssetMenu(fileName = "BMCBuildProfile", menuName = "BMC/Build Profile", order = 0)]
    public class BuildProfile : ScriptableObject
    {
        // =========================================================
        // 資源包
        // =========================================================

        [Serializable]
        public class PackageEntry
        {
            public string packageName = "DefaultPackage";
            public EBuildPipeline pipeline = EBuildPipeline.LegacyBuildPipeline;

            [Tooltip("首包資源的拷貝選項。資源全走 CDN 的專案用 ClearAndCopyByTags，"
                     + "並把 tag 設成一個不對應任何資源的名字 —— 這樣一個 bundle 都不會進母包，"
                     + "但 catalog 仍會產生。設成 None 會讓 catalog 整個不產生，執行期會 404。")]
            public EBundledCopyOption bundledCopyOption = EBundledCopyOption.ClearAndCopyByTags;

            [Tooltip("ByTags 時的標籤，多個用分號分隔。ByTags 而這裡留空的話 YooAsset 會直接丟例外。")]
            public string bundledCopyParams = "BUILTIN";

            public ECompressOption compressOption = ECompressOption.LZ4;
            public EFileNameStyle fileNameStyle = EFileNameStyle.HashName;
            public bool clearBuildCache = true;
            public bool useAssetDependencyDB = false;

            [Tooltip("建置後複製到 CDN 資料夾。取消勾選 = 這個包照樣打、照樣進母包，但不上 CDN，"
                     + "只能靠出新母包更新（例如影片包：檔案大又常超過 Cloudflare 單檔上限）。"
                     + "執行期向 CDN 要版本會 404，HostPlayMode 會退回快取版本或母包內建資源。")]
            public bool syncToCdn = true;
        }

        [Header("資源包")]
        public List<PackageEntry> packages = new List<PackageEntry> { new PackageEntry() };

        // =========================================================
        // 母包
        // =========================================================

        [Header("母包")]
        [Tooltip("相對於專案根目錄。實際輸出是 <這裡>/<平台>/<BuildProfile 名>/v<版本號>/")]
        public string buildOutputRoot = "Builds";

        [Tooltip("離線母包：所有已設定的資源包會內建，並停用 CDN 整理與部署。")]
        public bool offlineBuild;

        [Tooltip("用已經發出的版本號重打時直接中止，避免覆寫玩家手上那版的 CDN 資源與母包基準。"
                 + "BuildBaseline 裡該版本的基準已進 git 版控就算已發出。只出熱更不受影響。"
                 + "確定要取代時在命令列加 " + ShippedVersionGuard.OverrideFlag + "。")]
        public bool protectShippedVersions = false;

        // =========================================================
        // CDN
        // =========================================================

        /// <summary>舊格式的一筆資料，只用來讀舊資產。</summary>
        [Serializable]
        public class PlatformFolder
        {
            public BuildTarget target = BuildTarget.StandaloneWindows64;
            public string folderName = "WindowsPlayer";
        }

        [Header("CDN")]
        [Tooltip("相對於專案根目錄的 CDN 部署資料夾，例如 MyGame-cdn/CDN。留空 = 這一步跳過。")]
        public string cdnRoot = "";

        [SerializeField]
        [Tooltip("每個平台在 CDN 上的資料夾名。必須跟執行期組出來的網址一致 —— "
                 + "FsmInitializePackage.GetHostServerURL 用的是 RuntimePlatform 的名字，"
                 + "所以 Windows 是 WindowsPlayer 而不是 StandaloneWindows64。")]
        public Dictionary<BuildTarget, string> platformFolderNames = new()
        {
            [BuildTarget.StandaloneWindows64] = "WindowsPlayer",
        };

        // 舊格式。直接改型別舊資產的設定會消失，所以保留欄位，
        // 資產一載入(OnValidate)就併進 platformFolderNames 並清空。
        [SerializeField, HideInInspector]
        private List<PlatformFolder> platformFolders = new List<PlatformFolder>();

        private void OnValidate()
        {
            if (platformFolders == null || platformFolders.Count == 0) return;
            platformFolderNames ??= new();
            // 舊清單是使用者實際設定過的值，蓋過欄位預設值；重複的平台取第一筆，跟舊的查詢一致。
            foreach (var p in platformFolders.AsEnumerable().Reverse())
            {
                platformFolderNames[p.target] = p.folderName;
            }
            platformFolders.Clear();
            EditorUtility.SetDirty(this);
        }

        [Tooltip("只有這些副檔名會被複製到 CDN。YooAsset 執行期只抓 .bundle 與 "
                 + "DefaultPackage_*.bytes / .hash / .version，其餘(.report / .json / OutputCache)"
                 + "都是建置副產物，整包複製時很容易夾帶上去。")]
        public List<string> cdnFileFilters = new List<string> { ".bundle", ".bytes", ".hash", ".version" };

        [Tooltip("同步前先清空該版本目錄。關掉的話舊版本的 bundle 會殘留，"
                 + "資源升級後那些檔案永遠不會再被下載，只是佔空間。")]
        public bool cdnClearBeforeCopy = true;

        [Tooltip("Cloudflare Pages 的專案名稱（就是 <名稱>.pages.dev 的那一段）。"
                 + "留空 = 不上傳，只整理本機資料夾。名稱打錯 wrangler 會建立一個新專案"
                 + "而不是更新既有的，所以要跟後台完全一致。")]
        public string cdnProjectName = "";

        [Tooltip("CDN 路徑多一層 Unity Build Profile 名稱(平台/<Build Profile>/版本)，"
                 + "讓 Steam、Demo、完全版各自一份資源，同版本號也不會互相覆蓋。"
                 + "出母包時會把名稱寫進 Resources/" + CdnChannelStamp.ResourceName
                 + "，執行期讀它組網址。")]
        public bool cdnSplitByBuildProfile = false;

        // =========================================================
        // 取得
        // =========================================================

        /// <summary>
        /// 找出專案裡唯一的 BMC 出版 profile。
        /// 【為什麼不用固定路徑】不同專案放的位置不一樣，寫死就違背了「換專案只改資產」的目標。
        /// 【為什麼還要再 Load 一次過濾】Unity 6 內建了 UnityEditor.Build.Profile.BuildProfile
        /// （Settings/Build Profiles 底下那些）。FindAssets("t:BuildProfile") 只比類別名，
        /// 會把兩邊都找出來。只接受真的載成我們這個型別的資產，才不會跟編輯器的 profile 撞名。
        /// </summary>
        public static BuildProfile Find()
        {
            var profiles = AssetDatabase.FindAssets($"t:{nameof(BuildProfile)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(path => AssetDatabase.LoadAssetAtPath<BuildProfile>(path))
                .Where(p => p != null)
                .ToArray();

            if (profiles.Length == 0)
            {
                Debug.LogError($"[BuildProfile] 專案裡找不到任何 {nameof(BuildProfile)}。"
                               + "請用 Assets > Create > BMC > Build Profile 建立一份。");
                return null;
            }

            if (profiles.Length > 1)
            {
                Debug.LogError($"[BuildProfile] 找到 {profiles.Length} 份 profile，無法判斷要用哪一份：\n  "
                               + string.Join("\n  ", profiles.Select(AssetDatabase.GetAssetPath)));
                return null;
            }

            return profiles[0];
        }

        /// <summary>
        /// 拿回還活著的 profile。
        /// 【為什麼需要】出資源包時建置管線會卸載沒用到的資產(Unloading N unused Assets)，
        /// 呼叫端手上的 profile 就算還有 C# 參考也會被銷毀，之後 `profile == null` 變成 true。
        /// 以前 CdnSync.Sync / Deploy 一進來就判 null 直接 return，整趟出版 CDN 資料夾一個檔都沒更新，
        /// 而且一行 log 都沒有。銷毀了就重新載入，真的是 null 才回 null。
        /// </summary>
        public static BuildProfile Revive(BuildProfile profile)
        {
            if (profile != null) return profile;
            return ReferenceEquals(profile, null) ? null : Find();
        }

        /// <summary>設定有沒有明顯的錯，回傳 false 時 reason 說明原因。建置前先擋，不要等到執行期。</summary>
        public bool Validate(out string reason)
        {
            if (packages == null || packages.Count == 0)
            {
                reason = "沒有設定任何資源包";
                return false;
            }

            foreach (var p in packages)
            {
                if (string.IsNullOrWhiteSpace(p.packageName))
                {
                    reason = "有資源包沒有填名稱";
                    return false;
                }

                bool byTags = p.bundledCopyOption == EBundledCopyOption.ClearAndCopyByTags
                              || p.bundledCopyOption == EBundledCopyOption.OnlyCopyByTags;
                if (byTags && string.IsNullOrWhiteSpace(p.bundledCopyParams))
                {
                    reason = $"資源包 {p.packageName} 用了 {p.bundledCopyOption} 卻沒填標籤，"
                             + "YooAsset 會直接丟 InvalidOperationException";
                    return false;
                }

                if (p.bundledCopyOption == EBundledCopyOption.None)
                {
                    reason = $"資源包 {p.packageName} 的拷貝選項是 None —— "
                             + "那會讓 BuiltinCatalog 整個不產生，執行期初始化會 404";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        /// <summary>這個平台在 CDN 上的資料夾名；沒設定就回 null。</summary>
        public string GetPlatformFolder(BuildTarget target)
        {
            // 還沒經過 OnValidate 轉換的舊資產：舊清單才是使用者設定過的值，先查它。
            var legacy = platformFolders?.FirstOrDefault(p => p.target == target);
            if (legacy != null) return legacy.folderName;

            return platformFolderNames != null && platformFolderNames.TryGetValue(target, out var name)
                ? name
                : null;
        }

        /// <summary>CDN 路徑裡平台與版本之間的那一層；沒開 cdnSplitByBuildProfile 就回 null。</summary>
        public string GetCdnChannel()
        {
            return cdnSplitByBuildProfile ? BuildScript.GetActiveProfileName() : null;
        }
    }
}
