using BMC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// 讓 UI 的縮放只能是整數倍，並跟著視窗大小重算。基準格見 <see cref="PixelGrid"/>。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class UitPixelScale : MonoBehaviour
    {
        /// <summary>存檔鍵。值是「比最大倍率小幾級」（0 = 最大）。專案可改。</summary>
        public static string SaveKey = "SC_UI_SIZE";

        public const int BaseWidth = PixelGrid.BaseWidth;
        public const int BaseHeight = PixelGrid.BaseHeight;
        public const int MinChoice = PixelGrid.MinChoice;

        public static UitPixelScale Instance { get; private set; }

        PanelSettings settings;
        Vector2Int lastScreen;
        int lastScale;

        /// <summary>玩家選的「比最大倍率小幾級」。</summary>
        public static int Shrink
        {
            get
            {
                var saved = SaveMgr.Instance.Get(SaveKey, "0");
                return int.TryParse(saved, out int v) && v > 0 ? v : 0;
            }
        }

        public static void Refresh()
        {
            if (Instance == null)
                return;
            Instance.lastScreen = Vector2Int.zero;
            Instance.Apply();
        }

        public void Init(PanelSettings value)
        {
            Instance = this;
            settings = value;
            Apply();
        }

        public static int MaxScaleFor(int width, int height) => PixelGrid.MaxScaleFor(width, height);
        public static int MinScaleFor(int width, int height) => PixelGrid.MinScaleFor(width, height);
        public static int ScaleFor(int shrink, int width, int height) => PixelGrid.ScaleFor(shrink, width, height);

        void LateUpdate() => Apply();

        void Apply()
        {
            if (settings == null)
                return;

            var screen = new Vector2Int(Screen.width, Screen.height);
            if (screen == lastScreen)
                return;
            lastScreen = screen;

            int scale = ScaleFor(Shrink, screen.x, screen.y);
            if (scale != lastScale || !Mathf.Approximately(settings.scale, scale))
            {
                lastScale = scale;
                settings.scale = scale;
                Log.Verbose($"[UIT] 視窗 {screen.x}x{screen.y}　UI 縮放 = {scale} 倍（最大 {MaxScaleFor(screen.x, screen.y)}，"
                        + $"面板 {screen.x / scale}x{screen.y / scale} 點）");
            }
        }
    }
}
