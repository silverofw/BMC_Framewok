using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BMC.Update
{
    internal sealed class FsmStartGame : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_DONE");
            // 清單與檔案都齊了才記成「上次成功的版本」，斷網時才能放心拿來用
            if (PatchOfflineFallback.IsHostPlayMode(Fsm))
            {
                var packageName = Fsm.PackageName;
                var package = YooAsset.YooAssets.GetPackage(packageName);
                PatchOfflineFallback.SaveLastGoodVersion(packageName, package.GetPackageVersion());
            }
            Fsm.Owner.SetFinish();
        }
    }
}
