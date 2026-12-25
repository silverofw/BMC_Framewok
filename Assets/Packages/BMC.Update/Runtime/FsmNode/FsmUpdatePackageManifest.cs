using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BMC.Update.Machine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmUpdatePackageManifest : IStateNode
    {
        private StateMachine _machine;

        void IStateNode.OnCreate(StateMachine machine)
        {
            _machine = machine;
        }
        void IStateNode.OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_UPDATE_MANIFEST");
            PatchCoroutineHost.Run(UpdateManifest());
        }
        void IStateNode.OnUpdate()
        {
        }
        void IStateNode.OnExit()
        {
        }

        private IEnumerator UpdateManifest()
        {
            var packageName = (string)_machine.GetBlackboardValue("PackageName");
            var packageVersion = (string)_machine.GetBlackboardValue("PackageVersion");
            var package = YooAssets.GetPackage(packageName);
            // 連不上 CDN 時用的是上次成功的版本，清單通常在快取裡不必連網；萬一不在，也不要等滿 60 秒
            int timeout = PatchOfflineFallback.CdnUnreachable ? PatchOfflineFallback.OfflineManifestTimeout : 60;
            var operation = package.LoadPackageManifestAsync(new LoadPackageManifestOptions(packageVersion, timeout));
            yield return operation;

            if (operation.Status != EOperationStatus.Succeeded)
            {
                Debug.LogWarning(operation.Error);
                if (PatchOfflineFallback.IsHostPlayMode(_machine))
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(_machine);
                else
                    PatchEventDefine.PackageManifestUpdateFailed.SendEventMessage();
                yield break;
            }
            else
            {
                _machine.ChangeState<FsmCreateDownloader>();
            }
        }
    }
}
