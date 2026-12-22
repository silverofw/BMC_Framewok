using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace BMC.Update
{
    internal sealed class FsmDownloadPackageOver : PatchState
    {
        protected override void OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_DOWNLOAD_OVER");
            Fsm.ChangeState<FsmClearCacheBundle>();
        }
    }
}
