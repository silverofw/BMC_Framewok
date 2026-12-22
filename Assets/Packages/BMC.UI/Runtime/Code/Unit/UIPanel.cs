using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace BMC.UI
{
    public interface IUIPanelAnimator
    {
        // 播放開啟動畫
        void PlayOpen();

        // 播放關閉動畫，並等待完成
        UniTask PlayCloseAsync(CancellationToken token);
    }

    public class UIPanel : MonoBehaviour
    {
        public virtual bool maskControl => false;

        [SerializeField] private GameObject rootPanel;
        [SerializeField] private Button mask;
        [SerializeField] private UIButton closeBtn;

        // 解耦核心：改用介面
        private IUIPanelAnimator _animator;

        protected UICanvasType crtCanvasType = UICanvasType.SCENE_UI_1;
        private List<UIPanel> subPanels = new List<UIPanel>();

        public Action hideCallback = null;
        private CancellationTokenSource cts = new CancellationTokenSource();
        private bool isCloseing = false;

        public bool IsHide => !rootPanel?.activeSelf ?? false;

        /// <summary>
        /// 這個面板是在哪一幀開啟的。用來跟其他 UI 系統的面板比較先後 ——
        /// 專案同時跑 uGUI 與 UI Toolkit 兩套時，「輸入該給誰」的答案是
        /// 「誰比較晚開就給誰」，而兩邊的畫布沒有共同的 z 序可以比。
        /// UI Toolkit 版 BMC.UIToolkit.UIPanel 有同名的欄位，語意一致。
        /// </summary>
        public int OpenFrame { get; private set; }

        public void Init(UICanvasType uICanvasType = UICanvasType.SCENE_UI_1)
        {
            OpenFrame = Time.frameCount;
            crtCanvasType = uICanvasType;
            // 初始化時取得動畫組件
            _animator = GetComponent<IUIPanelAnimator>();
            Show();
        }

        protected virtual void Show()
        {
            _animator?.PlayOpen(); // 執行開啟動畫

            mask?.onClick.AddListener(onMaskClick);
            if (closeBtn)
                closeBtn.OnClick = () => { ClosePanel(); };
        }

        public virtual void UnHidePanel() => rootPanel?.SetActive(true);
        public virtual void HidePanel() => rootPanel?.SetActive(false);

        public virtual void close()
        {
            hideCallback?.Invoke();
            foreach (var panel in subPanels)
            {
                if (panel != null)
                    UIMgr.Instance.closePanel(panel);
            }
            subPanels.Clear();
        }

        /// <summary>
        /// 關閉介面：等關閉動畫播完再移除。非同步流程交給 UniTask，例外會照常回報。
        /// </summary>
        public virtual void ClosePanel(Action callBack = null) => CloseFlow(callBack).Forget();

        private async UniTaskVoid CloseFlow(Action callBack)
        {
            if (isCloseing) return;
            isCloseing = true;

            try
            {
                if (_animator != null)
                {
                    // 等待動畫播放完畢
                    await _animator.PlayCloseAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { /* 忽略取消 */ }
            finally
            {
                UIMgr.Instance.closePanel(this, false, callBack);
            }
        }

        protected virtual void OnDestroy()
        {
            cts.Cancel();
            cts.Dispose();
            StopAllCoroutines();
            UIMgr.Instance.RemovePanel(this);
        }

        protected async UniTask<T> OpenSubPanel<T>(UICanvasType canvasType) where T : UIPanel
        {
            var panel = await UIMgr.Instance.ShowPanel<T>(canvasType);
            subPanels.Add(panel);
            return panel;
        }

        protected async UniTask<T> OpenSubPanel<T>() where T : UIPanel
        {
            var panel = await UIMgr.Instance.ShowPanel<T>(crtCanvasType);
            subPanels.Add(panel);
            return panel;
        }

        protected virtual void onMaskClick() => ClosePanel();
    }
}