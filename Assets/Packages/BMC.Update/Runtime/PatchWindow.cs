using System;
using BMC.Update.Event;
using BMC.UIToolkit;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BMC.Update
{
    /// <summary>
    /// 熱更新畫面：把更新流程的事件轉成畫面更新。
    /// 支援兩種顯示方式：
    /// 1. 專案自訂載入畫面：實作 <see cref="IPatchView"/> 的 MonoBehaviour（指派到 <see cref="customView"/> 或掛在同一物件上），
    ///    可完整保留專案自己的 UXML、像素圖示、亮暗主題與淡出動畫。
    /// 2. 預設框架畫面：同物件上的 <see cref="PatchView"/>（BMC.UIToolkit）。
    /// </summary>
    public class PatchWindow : MonoBehaviour
    {
        [Tooltip("可選：實作 IPatchView 的專案自訂載入畫面元件；留空時自動找同物件上的 IPatchView，否則退回同物件的 PatchView。")]
        [SerializeField] private MonoBehaviour customView;

        private readonly EventGroup eventGroup = new EventGroup();
        private IPatchView custom;
        private PatchView defaultView;

        private void Awake()
        {
            PatchCoroutineHost.Use(this);
            ResolveView();

            eventGroup.AddListener<PatchEventDefine.InitializeFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.InstallIncomplete>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PatchStepsChange>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.FoundUpdateFiles>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.DownloadUpdate>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PackageVersionRequestFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PackageManifestUpdateFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.WebFileDownloadFailed>(OnHandleEventMessage);
        }

        private void ResolveView()
        {
            if (customView != null)
            {
                custom = customView as IPatchView;
                if (custom == null)
                    Debug.LogWarning($"[PatchWindow] customView ({customView.GetType().Name}) 未實作 BMC.Update.IPatchView，將退回預設 PatchView。");
            }
            if (custom == null)
                custom = GetComponent<IPatchView>();
            if (custom == null)
                defaultView = GetComponent<PatchView>();
        }

        private void Start()
        {
            SetTips(PatchLocal.Get("PATCH_STEP_INIT"));
        }

        private void OnDestroy()
        {
            eventGroup.RemoveAllListener();
        }

        private void OnHandleEventMessage(IEventMessage message)
        {
            switch (message)
            {
                case PatchEventDefine.InitializeFailed _:
                    ShowMessageBox(PatchLocal.Get("PATCH_INIT_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryInitialize.SendEventMessage());
                    break;
                case PatchEventDefine.InstallIncomplete _:
                    ShowMessageBox(PatchLocal.Get("PATCH_INSTALL_INCOMPLETE"), PatchLocal.Get("PATCH_BTN_QUIT"),
                        () => Application.Quit());
                    break;
                case PatchEventDefine.PatchStepsChange msg:
                    SetTips(PatchLocal.Get(msg.Tips));
                    Debug.Log(msg.Tips);
                    break;
                case PatchEventDefine.FoundUpdateFiles msg:
                {
                    float sizeMB = Mathf.Clamp(msg.TotalSizeBytes / 1048576f, 0.1f, float.MaxValue);
                    ShowMessageBox(PatchLocal.Format("PATCH_FOUND_UPDATE", msg.TotalCount, sizeMB.ToString("f1")),
                        PatchLocal.Get("PATCH_BTN_DOWNLOAD"),
                        () => UserEventDefine.UserBeginDownloadWebFiles.SendEventMessage());
                    break;
                }
                case PatchEventDefine.DownloadUpdate msg:
                {
                    float ratio = msg.TotalDownloadCount > 0 ? (float)msg.CurrentDownloadCount / msg.TotalDownloadCount : 0f;
                    string currentSizeMB = (msg.CurrentDownloadSizeBytes / 1048576f).ToString("f1");
                    string totalSizeMB = (msg.TotalDownloadSizeBytes / 1048576f).ToString("f1");
                    string tip = PatchLocal.Format("PATCH_DOWNLOAD_PROGRESS", msg.CurrentDownloadCount, msg.TotalDownloadCount,
                        currentSizeMB, totalSizeMB);
                    float overall = Mathf.Lerp(PatchLauncher.ProgressVersionChecked, PatchLauncher.ProgressAssetsReady, ratio);
                    SetProgress(overall, tip);
                    break;
                }
                case PatchEventDefine.PackageVersionRequestFailed _:
                    ShowMessageBox(PatchLocal.Get("PATCH_VERSION_REQUEST_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryRequestPackageVersion.SendEventMessage());
                    break;
                case PatchEventDefine.PackageManifestUpdateFailed _:
                    ShowMessageBox(PatchLocal.Get("PATCH_MANIFEST_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryUpdatePackageManifest.SendEventMessage());
                    break;
                case PatchEventDefine.WebFileDownloadFailed msg:
                    ShowMessageBox(PatchLocal.Format("PATCH_DOWNLOAD_FAILED", msg.FileName), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryDownloadWebFiles.SendEventMessage());
                    break;
                default:
                    throw new NotImplementedException($"{message.GetType()}");
            }
        }

        /// <summary>不走 CDN 時通知畫面隱藏載入條（由自訂 IPatchView 決定行為）。</summary>
        public void SetSilentMode(bool silent)
        {
            custom?.SetSilentMode(silent);
        }

        /// <summary>設定提示文字（已翻好的文字）。</summary>
        public void SetTips(string text)
        {
            if (custom != null) custom.SetTips(text);
            else if (defaultView != null) defaultView.SetTips(text);
        }

        /// <summary>設定整體進度（0～1）與可選提示文字。</summary>
        public void SetProgress(float value, string tip = null)
        {
            float clamped = Mathf.Clamp01(value);
            if (custom != null)
            {
                custom.SetProgress(clamped);
                if (tip != null) custom.SetTips(tip);
            }
            else if (defaultView != null)
            {
                defaultView.SetProgress(clamped);
                if (tip != null) defaultView.SetTips(tip);
            }
        }

        /// <summary>顯示對話框（按鈕顯示「確認」）。content 是已經翻好的文字。</summary>
        public void ShowMessageBox(string content, Action ok)
            => ShowMessageBox(content, PatchLocal.Get("PATCH_BTN_OK"), ok);

        /// <summary>顯示對話框（自訂按鈕文字）。</summary>
        public void ShowMessageBox(string content, string okText, Action ok)
        {
            if (custom != null) custom.ShowMessageBox(content, okText, ok);
            else if (defaultView != null) defaultView.ShowMessageBox(content, okText, ok);
        }

        /// <summary>更新完成：顯示 App 與資源版本。</summary>
        public void UpdatePatchInfo(string versionPackage = "DefaultPackage")
        {
            string resourceVersion = YooAsset.YooAssets.TryGetPackage(versionPackage, out var package)
                ? package.GetPackageVersion() : string.Empty;
            string versionText = PatchLocal.Format("PATCH_VERSION_INFO", Application.version, resourceVersion);
            if (custom != null)
            {
                custom.SetVersion(versionText);
            }
            else if (defaultView != null)
            {
                defaultView.SetProgress(1f);
                defaultView.SetVersion(versionText);
            }
        }

        /// <summary>切場景前等待進度條跑滿與淡出動畫（自訂 IPatchView 可實作）。</summary>
        public UniTask CompleteLoadingAsync()
            => custom != null ? custom.CompleteLoadingAsync() : UniTask.CompletedTask;
    }
}
