using System;
using System.Collections.Generic;
using System.Threading;
using BMC.Build;
using BMC.Core;
using BMC.UI;
using BMC.UIToolkit;
using Cysharp.Threading.Tasks;
using HybridCLR;
using UnityEngine;
using UnityEngine.Networking;
using YooAsset;

namespace BMC.Update
{
    /// <summary>
    /// 啟動場景的進入點：檢查 App 版本 → 逐包跑更新流程 → 補 AOT 元資料 → 載入熱更 DLL → 進入第一個場景。
    ///
    /// AppVersion.json 放在 {cdnUrl}/CDN/{平台}/{通道}/，範本：
    /// { "appVersion": "0.1.0", "minAppVersion": "0.1.0", "latestAppVersion": "0.1.1", "downloadUrl": "" }
    /// - appVersion：沒有 minAppVersion 時，安裝包版本要完全相等才放行(舊母包只認這個欄位)。
    /// - minAppVersion：有填就改成「安裝包版本不低於它」才放行，照數字比。
    /// - latestAppVersion、downloadUrl：給遊戲內顯示「有新版本」提示用，這裡不看。
    /// 連不上或讀不到版本就放行：凍結的基底不能因為 CDN 掛掉就讓玩家進不了遊戲，只有伺服器明確回了不允許的版本才擋。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class PatchLauncher : MonoBehaviour
    {
        /// <summary>目前使用的 CDN 根網址。在 Start 時由 cdnUrl 欄位寫入。</summary>
        public static string CdnUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 打包後（非編輯器）強制改用 OfflinePlayMode（例如試玩版離線母包）。
        /// 在 PatchLauncher.Start 之前設定（例如 RuntimeInitializeOnLoadMethod(BeforeSceneLoad)）。
        /// </summary>
        public static Func<bool> ForceOffline;

        /// <summary>
        /// 自訂執行期 PlayMode 覆寫（優先於 ForceOffline；編輯器與打包皆可覆寫，回傳值將作為最終模式）。
        /// </summary>
        public static Func<EPlayMode, EPlayMode> PlayModeOverride;

        /// <summary>各階段進度（0～1）；下載資源包佔 ProgressVersionChecked～ProgressAssetsReady。</summary>
        public const float ProgressVersionChecked = 0.10f;
        public const float ProgressAssetsReady = 0.50f;
        public const float ProgressMetadataLoaded = 0.65f;
        public const float ProgressDllLoaded = 0.85f;
        public const float ProgressCanvasReady = 0.95f;

        /// <summary>
        /// 要補充 AOT 元資料的 DLL 清單。預設用反射讀 HybridCLR 產生的 AOTGenericReferences.PatchedAOTAssemblyList，
        /// 專案有特殊需求時可在這個元件 Start 之前換掉。
        /// </summary>
        public static Func<IReadOnlyList<string>> AotMetadataAssemblies = FindPatchedAotAssemblyList;

        [SerializeField] private EPlayMode playMode = EPlayMode.EditorSimulateMode;
        /// <summary>編輯器下用 playMode，打包後用 buildPlayMode。</summary>
        [SerializeField] private EPlayMode buildPlayMode = EPlayMode.HostPlayMode;
        [SerializeField] private PatchWindow patchWindow;
        [SerializeField] private string cdnUrl = "https://cdn.example.com/";
        [SerializeField] private string[] packages = { "DefaultPackage", "RawPackage" };
        /// <summary>順序不可對調：被依賴的 DLL 要先載入。要跟 HybridCLR 設定的熱更組件一致。</summary>
        [SerializeField] private string[] patchDlls = { "BMC.Patch.Core.dll", "CodePatch.dll" };
        [SerializeField] private bool loadGlobalCanvas = true;
        [SerializeField] private string entryScene = "Entry";

        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        private void Start()
        {
            CdnUrl = cdnUrl;
            PatchOfflineFallback.CdnUnreachable = false;
            Run().Forget();
        }

        private void OnDestroy()
        {
            cts.Cancel();
            cts.Dispose();
        }

        /// <summary>離線包的檔案都在安裝包裡，啟動途中讀不到就是缺檔：告訴玩家，不要停在沒有說明的畫面。</summary>
        private async UniTask Run()
        {
            try
            {
                await Init();
            }
            catch (Exception ex) when (HotMethodCheck.Asked)
            {
                Debug.LogException(ex);
                HotMethodCheck.Fail(ex);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && playMode == EPlayMode.OfflinePlayMode && patchWindow != null)
            {
                Debug.LogException(ex);
                PatchEventDefine.InstallIncomplete.SendEventMessage();
            }
        }

        private async UniTask Init()
        {
#if !UNITY_EDITOR
            playMode = buildPlayMode;
            if (ForceOffline != null && ForceOffline())
                playMode = EPlayMode.OfflinePlayMode;
#endif
            if (PlayModeOverride != null)
                playMode = PlayModeOverride(playMode);
#if !UNITY_EDITOR
            // 自檢查的是這份包內建的熱更檔，連 CDN 會換成線上那份。
            if (HotMethodCheck.Asked)
                playMode = EPlayMode.OfflinePlayMode;
#endif

            bool skipLoadingUi = playMode == EPlayMode.OfflinePlayMode || playMode == EPlayMode.EditorSimulateMode;
            if (patchWindow != null)
            {
                patchWindow.SetSilentMode(skipLoadingUi);
                patchWindow.SetProgress(0f, PatchLocal.Get("PATCH_STEP_REQUEST_VERSION"));
            }

            if (!await CheckAppVersion())
                return;

            if (patchWindow != null)
                patchWindow.SetProgress(ProgressVersionChecked, PatchLocal.Get("PATCH_STEP_INIT"));

            var ops = new List<(string, Func<UniTask>)>();
            foreach (var p in packages)
            {
                var operation = new PatchOperation(p, playMode);
                ops.Add((p, operation.ExecuteAsync));
            }

            await ResMgr.Instance.InitAssets(playMode, ops.ToArray());
            if (patchWindow != null)
            {
                patchWindow.SetProgress(ProgressAssetsReady, PatchLocal.Get("PATCH_STEP_DONE"));
                patchWindow.UpdatePatchInfo(packages.Length > 0 ? packages[0] : "DefaultPackage");
            }

            await LoadMetadataForAOTAssemblies();
            if (patchWindow != null)
                patchWindow.SetProgress(ProgressMetadataLoaded);

            await LoadDLL(patchDlls);
            // 出包自檢：帶 -bmcCheckHotMethods 才會跑，跑完就關程式。
            if (HotMethodCheck.RunIfAsked(patchDlls))
                return;
            if (patchWindow != null)
                patchWindow.SetProgress(ProgressDllLoaded);

            if (loadGlobalCanvas)
                await UIMgr.Instance.LoadGlobalCanvas();
            if (patchWindow != null)
            {
                patchWindow.SetProgress(ProgressCanvasReady);
                await patchWindow.CompleteLoadingAsync();
            }

            if (!string.IsNullOrEmpty(entryScene))
                await ResMgr.Instance.LoadSceneAsync(entryScene);
        }

        private async UniTask<bool> CheckAppVersion()
        {
            if (playMode == EPlayMode.EditorSimulateMode || playMode == EPlayMode.OfflinePlayMode)
                return true;

            UpdateVersionPolicy policy = null;
            // 每個版本(通道)各自一份 AppVersion.json，組法跟資源包網址一致
            var url = $"{PatchCdn.Root(cdnUrl)}/AppVersion.json";
            Debug.Log($"[Network] 請求 URL: {url}");
            using (var webRequest = new UnityWebRequest(url))
            {
                webRequest.timeout = PatchOfflineFallback.VersionRequestTimeout;
                webRequest.downloadHandler = new DownloadHandlerBuffer();
                webRequest.SetRequestHeader("Content-Type", "application/json");
                webRequest.SetRequestHeader("charset", "utf-8");

                try
                {
                    await webRequest.SendWebRequest().ToUniTask(cancellationToken: cts.Token);

                    if (webRequest.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogError(webRequest.error == "Request timed out"
                            ? "[Network] 請求超時" : $"[Network] 請求失敗: {webRequest.error}");
                    }
                    else
                    {
                        string jsonResponse = webRequest.downloadHandler.text;
                        Debug.Log($"[Network] 收到 JSON 回應：{jsonResponse}");
                        policy = UpdateVersionPolicy.Parse(jsonResponse);
                    }
                }
                catch (OperationCanceledException)
                {
                    Debug.Log("[Network] 請求已被取消。");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Network] 錯誤或發生例外: {ex.Message}");
                }

                // UniTask 遇到連線錯誤會丟例外，所以放在 try 外面判斷。
                // 逾時、DNS、連線失敗才算連不上；404 等伺服器有回應的不算。
                if (webRequest.result == UnityWebRequest.Result.ConnectionError)
                    PatchOfflineFallback.CdnUnreachable = true;
            }

            var appVersion = Application.version;
            if (policy == null || (string.IsNullOrEmpty(policy.minAppVersion) && string.IsNullOrEmpty(policy.appVersion)))
            {
                Debug.LogWarning($"[版本檢查] 取不到伺服器版本，略過檢查。當前版本: {appVersion}");
                return true;
            }
            if (policy.Allows(appVersion))
            {
                Debug.Log($"[版本檢查] 版本允許，繼續遊戲。當前版本: {appVersion}, 最低版本: {policy.minAppVersion}, 伺服器版本: {policy.appVersion}");
                return true;
            }

            Debug.LogWarning($"[版本檢查] 版本不允許，請更新應用程式。當前版本: {appVersion}, 最低版本: {policy.minAppVersion}, 伺服器版本: {policy.appVersion}");
            if (patchWindow != null)
                patchWindow.ShowMessageBox(PatchLocal.Get("PLEASE_UPDATE_APPLICATION"), () => { });
            return false;
        }

        public async UniTask LoadDLL(string[] dlls)
        {
            foreach (var dll in dlls)
            {
#if !UNITY_EDITOR
                // 編輯器下 xxx.dll 已經自動載入，重複載入反而會出問題。
                var asset = await ResMgr.Instance.LoadAssetAsync<TextAsset>(dll);
                // HybridCLR 規定用 Assembly.Load(byte[]) 載入熱更 DLL（IL2CPP 下由 HybridCLR 接手）。
                // UAC0020 是針對未來 CoreCLR 的提醒，換執行環境時要一起改，現在關掉。
#pragma warning disable UAC0020
                System.Reflection.Assembly.Load(asset.bytes);
#pragma warning restore UAC0020
#else
                await UniTask.CompletedTask;
#endif
                Debug.Log($"Load DLL: {dll}");
            }
        }

        private async UniTask LoadMetadataForAOTAssemblies()
        {
            const HomologousImageMode mode = HomologousImageMode.SuperSet;
            var list = AotMetadataAssemblies?.Invoke();
            if (list == null)
            {
                Debug.LogWarning("[PatchLauncher] 找不到 AOTGenericReferences.PatchedAOTAssemblyList，略過補充元資料。");
                return;
            }

            foreach (var dll in list)
            {
                var aotMetadataDll = await ResMgr.Instance.LoadAssetAsync<TextAsset>(dll);
                LoadImageErrorCode err = LoadImageErrorCode.OK;
#if !UNITY_EDITOR
                err = RuntimeApi.LoadMetadataForAOTAssembly(aotMetadataDll.bytes, mode);
#endif
                Debug.Log($"LoadMetadataForAOTAssembly:{aotMetadataDll.name}. mode:{mode} ret:{err}");
            }
        }

        /// <summary>HybridCLR 產生的 AOTGenericReferences 在專案的 AOT 組件裡，套件無法直接參考，用反射找。</summary>
        private static IReadOnlyList<string> FindPatchedAotAssemblyList()
        {
            // 啟動時只找一次；這時還沒有卸載過任何組件，所以關掉 UAC0005。
#pragma warning disable UAC0005
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
#pragma warning restore UAC0005
            foreach (var assembly in assemblies)
            {
                var type = assembly.GetType("AOTGenericReferences", false);
                var field = type?.GetField("PatchedAOTAssemblyList",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (field?.GetValue(null) is IReadOnlyList<string> list)
                    return list;
            }
            return null;
        }
    }
}
