using System.Collections;
using UnityEngine;
using BMC.Update.Machine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmDownloadPackageFiles : IStateNode
    {
        private StateMachine _machine;

        void IStateNode.OnCreate(StateMachine machine)
        {
            _machine = machine;
        }
        void IStateNode.OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_DOWNLOADING");
            PatchCoroutineHost.Run(BeginDownload());
        }
        void IStateNode.OnUpdate()
        {
        }
        void IStateNode.OnExit()
        {
        }

        private IEnumerator BeginDownload()
        {
            var downloader = (ResourceDownloaderOperation)_machine.GetBlackboardValue("Downloader");
            // 下載失敗不跳重試視窗，整批失敗後直接退回安裝包內建資源，下次啟動再更新
            downloader.DownloadError += data => Debug.LogWarning($"Download failed : {data.FileName} {data.ErrorInfo}");
            downloader.DownloadProgressChanged += PatchEventDefine.DownloadUpdate.SendEventMessage;
            downloader.StartDownload();
            yield return downloader;

            // 检测下载结果
            if (downloader.Status != EOperationStatus.Succeeded)
            {
                if (PatchOfflineFallback.IsHostPlayMode(_machine))
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(_machine);
                yield break;
            }

            _machine.ChangeState<FsmDownloadPackageOver>();
        }
    }
}
