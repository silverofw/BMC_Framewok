using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmRequestPackageVersion : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_REQUEST_VERSION");
            PatchCoroutineHost.Run(UpdatePackageVersion());
        }

        private IEnumerator UpdatePackageVersion()
        {
            var packageName = Fsm.PackageName;
            var package = YooAssets.GetPackage(packageName);
            // 斷網時不要卡 60 秒才進遊戲
            var operation = package.RequestPackageVersionAsync(new RequestPackageVersionOptions(true, 10));
            yield return operation;

            if (operation.Status != EOperationStatus.Succeeded)
            {
                Debug.LogWarning(operation.Error);
                if (PatchOfflineFallback.IsHostPlayMode(Fsm) == false)
                {
                    PatchEventDefine.PackageVersionRequestFailed.SendEventMessage();
                    yield break;
                }

                // 連不上 CDN：有上次成功的版本就用沙盒快取離線載入，沒有就改用安裝包內建資源
                string lastGoodVersion = PatchOfflineFallback.GetLastGoodVersion(packageName);
                if (string.IsNullOrEmpty(lastGoodVersion))
                {
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(Fsm);
                    yield break;
                }

                Debug.Log($"Use last good package version : {lastGoodVersion}");
                Fsm.PackageVersion = lastGoodVersion;
                Fsm.UsingCachedVersion = true;
                Fsm.ChangeState<FsmUpdatePackageManifest>();
            }
            else
            {
                Debug.Log($"Request package version : {operation.PackageVersion}");
                Fsm.PackageVersion = operation.PackageVersion;
                Fsm.ChangeState<FsmUpdatePackageManifest>();
            }
        }
    }
}
