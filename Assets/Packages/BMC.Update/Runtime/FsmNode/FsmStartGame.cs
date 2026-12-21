using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BMC.Update.Machine;

namespace BMC.Update
{
    internal sealed class FsmStartGame : IStateNode
    {
        private PatchOperation _owner;
        private StateMachine _machine;

        void IStateNode.OnCreate(StateMachine machine)
        {
            _owner = machine.Owner as PatchOperation;
            _machine = machine;
        }
        void IStateNode.OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_DONE");
            // 清單與檔案都齊了才記成「上次成功的版本」，斷網時才能放心拿來用
            if (PatchOfflineFallback.IsHostPlayMode(_machine))
            {
                var packageName = (string)_machine.GetBlackboardValue("PackageName");
                var package = YooAsset.YooAssets.GetPackage(packageName);
                PatchOfflineFallback.SaveLastGoodVersion(packageName, package.GetPackageVersion());
            }
            _owner.SetFinish();
        }
        void IStateNode.OnUpdate()
        {
        }
        void IStateNode.OnExit()
        {
        }
    }
}
