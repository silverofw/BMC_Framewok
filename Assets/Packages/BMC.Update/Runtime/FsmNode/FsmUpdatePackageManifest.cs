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
            var operation = package.LoadPackageManifestAsync(new LoadPackageManifestOptions(packageVersion, 60));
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
