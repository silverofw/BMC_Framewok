using BMC.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// 在任何場景載入之前，用專案自己的 PanelSettings 資產建立 UI Toolkit 的全域根節點。
    /// RuntimeInitializeOnLoadMethod 只有 AOT 組件會被掃描；本類在套件 Runtime（AOT）內。
    /// </summary>
    public static class UitRootBootstrap
    {
        /// <summary>PanelSettings 在 Resources 底下的名稱；專案可改。</summary>
        public static string SettingsResource = "UITPanelSettings";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var settings = Resources.Load<PanelSettings>(SettingsResource);
            if (settings == null)
            {
                Debug.LogError($"[UIT] Resources/{SettingsResource} 不存在，"
                             + "請執行選單 BMC/UI/建立 UIT PanelSettings 資產。");
                return;
            }

            var go = new GameObject("Global_UIRoot");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);

            var document = go.AddComponent<UIDocument>();
            document.panelSettings = settings;
            go.SetActive(true);

            go.AddComponent<UitPixelScale>().Init(settings);

            UITMgr.Instance.UseRootDocument(document);
        }
    }
}
