using BMC.Core;
using YooAsset;

namespace BMC.Update
{
    /// <summary>
    /// 單一資源包更新流程的狀態機，沿用 Core 的 <see cref="GameFSM"/>。
    /// 流程資料用具名欄位存放，不再用字串黑板轉型。
    /// </summary>
    internal sealed class PatchFsm : GameFSM
    {
        public readonly PatchOperation Owner;
        public readonly string PackageName;
        public EPlayMode PlayMode;
        public string PackageVersion;
        public ResourceDownloaderOperation Downloader;
        /// <summary>斷網時改用上次成功的版本（沙盒快取）</summary>
        public bool UsingCachedVersion;

        public PatchFsm(PatchOperation owner, string packageName, EPlayMode playMode)
        {
            Owner = owner;
            PackageName = packageName;
            PlayMode = playMode;
        }

        /// <summary>
        /// 切換狀態。已經在該狀態時重新進入一次：使用者按「重試」要重跑目前步驟，
        /// 而 GameFSM.TransTo 遇到同狀態會略過，所以這裡自己處理。
        /// </summary>
        public void ChangeState<T>() where T : PatchState
        {
            if (CurFsmState is T)
            {
                CurFsmState.StateEnd();
                CurFsmState.StateBegin(null);
                return;
            }
            TransTo<T>();
        }
    }

    /// <summary>更新流程的狀態節點。</summary>
    internal abstract class PatchState : IFSMState
    {
        public GameFSM gameFSM { get; set; }
        protected PatchFsm Fsm => (PatchFsm)gameFSM;

        void IFSMState.StateBegin(StateTransParam param) => OnEnter();
        void IFSMState.StateEnd() => OnExit();
        void IFSMState.StateTick(int scale) => OnUpdate();
        string IFSMState.Info() => GetType().Name;

        protected abstract void OnEnter();
        protected virtual void OnUpdate() { }
        protected virtual void OnExit() { }
    }
}
