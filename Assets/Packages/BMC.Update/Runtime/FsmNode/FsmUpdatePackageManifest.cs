using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmUpdatePackageManifest : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_UPDATE_MANIFEST");
            PatchCoroutineHost.Run(UpdateManifest());
        }

        private IEnumerator UpdateManifest()
        {
            var packageName = Fsm.PackageName;
            var packageVersion = Fsm.PackageVersion;
            var package = YooAssets.GetPackage(packageName);
            var operation = package.LoadPackageManifestAsync(new LoadPackageManifestOptions(packageVersion, 60));
            yield return operation;

            if (operation.Status != EOperationStatus.Succeeded)
            {
                Debug.LogWarning(operation.Error);
                if (PatchOfflineFallback.IsHostPlayMode(Fsm))
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(Fsm);
                else
                    PatchEventDefine.PackageManifestUpdateFailed.SendEventMessage();
                yield break;
            }
            else
            {
                Fsm.ChangeState<FsmCreateDownloader>();
            }
        }
    }
}
