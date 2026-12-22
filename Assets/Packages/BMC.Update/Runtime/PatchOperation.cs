using Cysharp.Threading.Tasks;
using UnityEngine;
using YooAsset;

namespace BMC.Update
{
    /// <summary>
    /// 單一資源包的補丁更新流程。
    /// YooAsset v3 移除了 GameAsyncOperation（且沒有公開 API 可以啟動自訂 operation），
    /// 因此改為官方 v3 範例的作法：自行持有狀態機並每幀驅動 Update。
    /// </summary>
    public class PatchOperation
    {
        private enum ESteps
        {
            None,
            Update,
            Done,
        }

        private readonly PatchFsm _machine;
        private readonly string _packageName;
        private ESteps _steps = ESteps.None;

        public PatchOperation(string packageName, EPlayMode playMode)
        {
            _packageName = packageName;

            // 注册监听事件
            PatchEvents.Listen(PatchEvents.Channel.User, OnHandleEventMessage);

            // 创建状态机（节点在第一次切换时建立）
            _machine = new PatchFsm(this, packageName, playMode);
        }

        /// <summary>
        /// 執行補丁流程，直到 FsmStartGame 呼叫 SetFinish 為止。
        /// 更新失敗時流程會停在對應狀態等待使用者重試，因此這裡不會結束。
        /// </summary>
        public async UniTask ExecuteAsync()
        {
            if (_steps != ESteps.None)
                return;

            _steps = ESteps.Update;
            _machine.ChangeState<FsmInitializePackage>();

            while (_steps == ESteps.Update)
            {
                _machine.Tick(1);
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
        }

        public void SetFinish()
        {
            _steps = ESteps.Done;
            PatchEvents.Unlisten(PatchEvents.Channel.User, OnHandleEventMessage);
            Debug.Log($"Package {_packageName} patch done !");
        }

        /// <summary>
        /// 接收事件
        /// </summary>
        private void OnHandleEventMessage(IEventMessage message)
        {
            // 所有包的 PatchOperation 一開始就建好並註冊監聽，但是一個一個依序執行。
            // 使用者事件是廣播，還沒輪到的包狀態機沒有目前節點，ChangeState 會 NullReference，
            // 例外也會讓排在後面的包收不到（按 YES 沒反應）。
            if (_steps != ESteps.Update)
                return;

            if (message is UserEventDefine.UserTryInitialize)
            {
                _machine.ChangeState<FsmInitializePackage>();
            }
            else if (message is UserEventDefine.UserBeginDownloadWebFiles)
            {
                _machine.ChangeState<FsmDownloadPackageFiles>();
            }
            else if (message is UserEventDefine.UserTryRequestPackageVersion)
            {
                _machine.ChangeState<FsmRequestPackageVersion>();
            }
            else if (message is UserEventDefine.UserTryUpdatePackageManifest)
            {
                _machine.ChangeState<FsmUpdatePackageManifest>();
            }
            else if (message is UserEventDefine.UserTryDownloadWebFiles)
            {
                _machine.ChangeState<FsmCreateDownloader>();
            }
            else
            {
                throw new System.NotImplementedException($"{message.GetType()}");
            }
        }
    }
}
