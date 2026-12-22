using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmClearCacheBundle : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_CLEAR_CACHE");
            var packageName = Fsm.PackageName;
            var package = YooAssets.GetPackage(packageName);
            var operation = package.ClearCacheAsync(new ClearCacheOptions(ClearCacheMethods.ClearUnusedBundleFiles));
            operation.Completed += Operation_Completed;
        }

        private void Operation_Completed(YooAsset.AsyncOperationBase obj)
        {
            Fsm.ChangeState<FsmStartGame>();
        }
    }
}
