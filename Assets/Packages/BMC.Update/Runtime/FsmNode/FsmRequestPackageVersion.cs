using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BMC.Update.Machine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmRequestPackageVersion : IStateNode
    {
        private StateMachine _machine;

        void IStateNode.OnCreate(StateMachine machine)
        {
            _machine = machine;
        }
        void IStateNode.OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_REQUEST_VERSION");
            PatchCoroutineHost.Run(UpdatePackageVersion());
        }
        void IStateNode.OnUpdate()
        {
        }
        void IStateNode.OnExit()
        {
        }

        private IEnumerator UpdatePackageVersion()
        {
            var packageName = (string)_machine.GetBlackboardValue("PackageName");
            var package = YooAssets.GetPackage(packageName);
            bool hostMode = PatchOfflineFallback.IsHostPlayMode(_machine);
            RequestPackageVersionOperation operation = null;
            if (hostMode && PatchOfflineFallback.CdnUnreachable)
            {
                Debug.LogWarning($"[{packageName}] 前面已確定連不上資源伺服器，不再請求版本");
            }
            else
            {
                // 斷網時不要卡 60 秒才進遊戲
                float started = Time.realtimeSinceStartup;
                operation = package.RequestPackageVersionAsync(
                    new RequestPackageVersionOptions(true, PatchOfflineFallback.VersionRequestTimeout));
                yield return operation;
                // 等滿逾時才失敗＝連線卡住；之後的包裹同一台伺服器，不必再等一輪
                if (operation.Status != EOperationStatus.Succeeded
                    && Time.realtimeSinceStartup - started >= PatchOfflineFallback.VersionRequestTimeout - 0.5f)
                    PatchOfflineFallback.CdnUnreachable = true;
            }

            if (operation == null || operation.Status != EOperationStatus.Succeeded)
            {
                if (operation != null)
                    Debug.LogWarning(operation.Error);
                if (PatchOfflineFallback.IsHostPlayMode(_machine) == false)
                {
                    PatchEventDefine.PackageVersionRequestFailed.SendEventMessage();
                    yield break;
                }

                // 連不上 CDN：有上次成功的版本就用沙盒快取離線載入，沒有就改用安裝包內建資源
                string lastGoodVersion = PatchOfflineFallback.GetLastGoodVersion(packageName);
                if (string.IsNullOrEmpty(lastGoodVersion))
                {
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(_machine);
                    yield break;
                }

                Debug.Log($"Use last good package version : {lastGoodVersion}");
                _machine.SetBlackboardValue("PackageVersion", lastGoodVersion);
                _machine.SetBlackboardValue(PatchOfflineFallback.UsingCachedVersionKey, true);
                _machine.ChangeState<FsmUpdatePackageManifest>();
            }
            else
            {
                Debug.Log($"Request package version : {operation.PackageVersion}");
                _machine.SetBlackboardValue("PackageVersion", operation.PackageVersion);
                _machine.ChangeState<FsmUpdatePackageManifest>();
            }
        }
    }
}
