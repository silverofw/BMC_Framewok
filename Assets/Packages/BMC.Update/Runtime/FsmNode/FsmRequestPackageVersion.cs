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
            // 斷網時不要卡 60 秒才進遊戲
            var operation = package.RequestPackageVersionAsync(new RequestPackageVersionOptions(true, 10));
            yield return operation;

            if (operation.Status != EOperationStatus.Succeeded)
            {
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
