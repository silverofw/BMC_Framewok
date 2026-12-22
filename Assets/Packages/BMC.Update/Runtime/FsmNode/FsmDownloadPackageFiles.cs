using System.Collections;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmDownloadPackageFiles : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_DOWNLOADING");
            PatchCoroutineHost.Run(BeginDownload());
        }

        private IEnumerator BeginDownload()
        {
            var downloader = Fsm.Downloader;
            // 下載失敗不跳重試視窗，整批失敗後直接退回安裝包內建資源，下次啟動再更新
            downloader.DownloadError += data => Debug.LogWarning($"Download failed : {data.FileName} {data.ErrorInfo}");
            downloader.DownloadProgressChanged += PatchEventDefine.DownloadUpdate.SendEventMessage;
            downloader.StartDownload();
            yield return downloader;

            // 检测下载结果
            if (downloader.Status != EOperationStatus.Succeeded)
            {
                if (PatchOfflineFallback.IsHostPlayMode(Fsm))
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(Fsm);
                yield break;
            }

            Fsm.ChangeState<FsmDownloadPackageOver>();
        }
    }
}
