using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmCreateDownloader : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_CREATE_DOWNLOADER");
            CreateDownloader();
        }

        void CreateDownloader()
        {
            var packageName = Fsm.PackageName;
            var package = YooAssets.GetPackage(packageName);
            int downloadingMaxNum = 10;
            int failedTryAgain = 3;
            var downloader = package.CreateResourceDownloader(new ResourceDownloaderOptions(downloadingMaxNum, failedTryAgain));
            Fsm.Downloader = downloader;

            if (downloader.TotalDownloadCount == 0)
            {
                Debug.Log("Not found any download files !");
                Fsm.ChangeState<FsmStartGame>();
            }
            else if (Fsm.UsingCachedVersion)
            {
                // 用的是斷網時的快取版本，缺檔也下載不到，直接改用安裝包內建資源
                PatchCoroutineHost.Run(PatchOfflineFallback.SwitchToOfflinePlayMode(Fsm));
            }
            else
            {
                // 发现新更新文件后，挂起流程系统
                // 注意：开发者需要在下载前检测磁盘空间不足
                int totalDownloadCount = downloader.TotalDownloadCount;
                long totalDownloadBytes = downloader.TotalDownloadBytes;
                PatchEventDefine.FoundUpdateFiles.SendEventMessage(totalDownloadCount, totalDownloadBytes);
            }
        }
    }
}
