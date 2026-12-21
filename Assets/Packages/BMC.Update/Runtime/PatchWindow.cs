using BMC.Update.Event;
using BMC.UIToolkit;
using UnityEngine;

namespace BMC.Update
{
    /// <summary>
    /// 熱更新畫面：把更新流程的事件轉成 PatchView（BMC.UIToolkit）的畫面更新。
    /// 版面與內建多語表都在 BMC.UIToolkit，專案只提供換膚 USS（PatchView 的 skin 欄位），
    /// 自己的標題字用 PatchLocal.Set("PATCH_TITLE", …) 在 PatchView.Start 之前設好。
    /// </summary>
    [RequireComponent(typeof(PatchView))]
    public class PatchWindow : MonoBehaviour
    {
        private readonly EventGroup eventGroup = new EventGroup();
        private PatchView view;

        private void Awake()
        {
            PatchCoroutineHost.Use(this);
            view = GetComponent<PatchView>();

            eventGroup.AddListener<PatchEventDefine.InitializeFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.InstallIncomplete>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PatchStepsChange>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.FoundUpdateFiles>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.DownloadUpdate>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PackageVersionRequestFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.PackageManifestUpdateFailed>(OnHandleEventMessage);
            eventGroup.AddListener<PatchEventDefine.WebFileDownloadFailed>(OnHandleEventMessage);
        }

        private void Start()
        {
            view.SetTips(PatchLocal.Get("PATCH_STEP_INIT"));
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
                    view.ShowMessageBox(PatchLocal.Get("PATCH_INIT_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryInitialize.SendEventMessage());
                    break;
                case PatchEventDefine.InstallIncomplete _:
                    view.ShowMessageBox(PatchLocal.Get("PATCH_INSTALL_INCOMPLETE"), PatchLocal.Get("PATCH_BTN_QUIT"),
                        () => Application.Quit());
                    break;
                case PatchEventDefine.PatchStepsChange msg:
                    view.SetTips(PatchLocal.Get(msg.Tips));
                    Debug.Log(msg.Tips);
                    break;
                case PatchEventDefine.FoundUpdateFiles msg:
                {
                    float sizeMB = Mathf.Clamp(msg.TotalSizeBytes / 1048576f, 0.1f, float.MaxValue);
                    view.ShowMessageBox(PatchLocal.Format("PATCH_FOUND_UPDATE", msg.TotalCount, sizeMB.ToString("f1")),
                        PatchLocal.Get("PATCH_BTN_DOWNLOAD"),
                        () => UserEventDefine.UserBeginDownloadWebFiles.SendEventMessage());
                    break;
                }
                case PatchEventDefine.DownloadUpdate msg:
                {
                    view.SetProgress(msg.TotalDownloadCount > 0 ? (float)msg.CurrentDownloadCount / msg.TotalDownloadCount : 0f);
                    string currentSizeMB = (msg.CurrentDownloadSizeBytes / 1048576f).ToString("f1");
                    string totalSizeMB = (msg.TotalDownloadSizeBytes / 1048576f).ToString("f1");
                    view.SetTips(PatchLocal.Format("PATCH_DOWNLOAD_PROGRESS", msg.CurrentDownloadCount, msg.TotalDownloadCount,
                        currentSizeMB, totalSizeMB));
                    break;
                }
                case PatchEventDefine.PackageVersionRequestFailed _:
                    view.ShowMessageBox(PatchLocal.Get("PATCH_VERSION_REQUEST_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryRequestPackageVersion.SendEventMessage());
                    break;
                case PatchEventDefine.PackageManifestUpdateFailed _:
                    view.ShowMessageBox(PatchLocal.Get("PATCH_MANIFEST_FAILED"), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryUpdatePackageManifest.SendEventMessage());
                    break;
                case PatchEventDefine.WebFileDownloadFailed msg:
                    view.ShowMessageBox(PatchLocal.Format("PATCH_DOWNLOAD_FAILED", msg.FileName), PatchLocal.Get("PATCH_BTN_RETRY"),
                        () => UserEventDefine.UserTryDownloadWebFiles.SendEventMessage());
                    break;
                default:
                    throw new System.NotImplementedException($"{message.GetType()}");
            }
        }

        /// <summary>顯示對話框（按鈕顯示「確認」）。content 是已經翻好的文字。</summary>
        public void ShowMessageBox(string content, System.Action ok) => view.ShowMessageBox(content, ok);

        /// <summary>更新完成：進度條拉滿，顯示 App 與資源版本。</summary>
        public void UpdatePatchInfo(string versionPackage = "DefaultPackage")
        {
            view.SetProgress(1f);
            string resourceVersion = YooAsset.YooAssets.TryGetPackage(versionPackage, out var package)
                ? package.GetPackageVersion() : string.Empty;
            view.SetVersion(PatchLocal.Format("PATCH_VERSION_INFO", Application.version, resourceVersion));
        }
    }
}
