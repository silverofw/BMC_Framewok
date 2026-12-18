using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// UI Toolkit 逐格動畫：依序切換 USS class「{frame-class-prefix}1」…「{frame-class-prefix}{frame-count}」，
    /// 每格的圖片寫在 USS（background-image），程式不必持有貼圖。
    /// 放在 AOT 的 Code 組件，熱更新 DLL 還沒載入前的 Loading 面板也能用。
    /// </summary>
    [UxmlElement]
    public partial class FrameAnimElement : VisualElement
    {
        [UxmlAttribute] public string frameClassPrefix { get; set; } = "frame-";
        [UxmlAttribute] public int frameCount { get; set; } = 1;
        [UxmlAttribute] public int frameMs { get; set; } = 120;

        private IVisualElementScheduledItem _tick;
        private int _frame;

        public FrameAnimElement()
        {
            RegisterCallback<AttachToPanelEvent>(_ => Start());
            RegisterCallback<DetachFromPanelEvent>(_ => _tick?.Pause());
        }

        private void Start()
        {
            SetFrame(0);
            if (_tick == null)
                _tick = schedule.Execute(() => SetFrame((_frame + 1) % System.Math.Max(1, frameCount))).Every(System.Math.Max(1, frameMs));
            else
                _tick.Resume();
        }

        private void SetFrame(int frame)
        {
            RemoveFromClassList(frameClassPrefix + (_frame + 1));
            _frame = frame;
            AddToClassList(frameClassPrefix + (_frame + 1));
        }
    }
}
