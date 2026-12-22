using BMC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// 在任何場景載入之前，用專案自己的 PanelSettings 資產建立 UI Toolkit 的全域根節點。
    /// RuntimeInitializeOnLoadMethod 只有 AOT 組件會被掃描；本類在套件 Runtime（AOT）內。
    ///
    /// 預設關閉。要用的專案在 AOT 程式裡、RuntimeInitializeLoadType.SubsystemRegistration 或
    /// AfterAssembliesLoaded 階段把 <see cref="Enabled"/>（要整數倍縮放再加 <see cref="PixelScale"/>）設成 true，
    /// 並在 Resources 放 <see cref="SettingsResource"/>。沒開就什麼都不做，由專案自己建根節點。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class UitRootBootstrap
    {
        /// <summary>PanelSettings 在 Resources 底下的名稱；專案可改。</summary>
        public static string SettingsResource = "UITPanelSettings";

        /// <summary>是否在場景載入前建立全域根節點（預設關）。</summary>
        public static bool Enabled = false;

        /// <summary>是否掛 <see cref="UitPixelScale"/> 強制整數倍縮放（預設關）。</summary>
        public static bool PixelScale = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!Enabled) return;

            var settings = Resources.Load<PanelSettings>(SettingsResource);
            if (settings == null)
            {
                Log.Warning($"[UIT] 已開啟 UitRootBootstrap 但沒有 Resources/{SettingsResource}；請執行選單 BMC/UI/建立 UIT PanelSettings 資產。");
                return;
            }

            var go = new GameObject("Global_UIRoot");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);

            var document = go.AddComponent<UIDocument>();
            document.panelSettings = settings;
            go.SetActive(true);

            if (PixelScale)
                go.AddComponent<UitPixelScale>().Init(settings);

            UITMgr.Instance.UseRootDocument(document);
        }
    }
}
