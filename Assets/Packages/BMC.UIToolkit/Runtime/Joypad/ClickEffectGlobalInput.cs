using UnityEngine;
using UnityEngine.InputSystem;

namespace BMC.UIToolkit
{
    /// <summary>
    /// 讓 <see cref="ClickEffectPanel"/> 全畫面都出點擊效果：每幀讀 Input System 的滑鼠左鍵與每一根觸控，
    /// 不管點到的是 UI Toolkit 元素、3D 場景還是空白處。
    ///
    /// 用法：面板開好後呼叫一次 <c>ClickEffectGlobalInput.Attach(panel)</c>。
    /// 會把 <see cref="ClickEffectPanel.PanelPointerInput"/> 設成 false，避免同一下點擊出兩個效果。
    /// 面板關掉後效果自動停止（PlayEffect 在面板不在畫面上時不做事）；要恢復預設行為呼叫 <see cref="Detach"/>。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class ClickEffectGlobalInput : MonoBehaviour
    {
        private static ClickEffectGlobalInput instance;
        private ClickEffectPanel panel;

        public static void Attach(ClickEffectPanel target)
        {
            if (target == null) return;
            ClickEffectPanel.PanelPointerInput = false;
            if (instance == null)
            {
                var go = new GameObject("[ClickEffectGlobalInput]");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<ClickEffectGlobalInput>();
            }
            instance.panel = target;
        }

        public static void Detach()
        {
            ClickEffectPanel.PanelPointerInput = true;
            if (instance != null)
            {
                Destroy(instance.gameObject);
                instance = null;
            }
        }

        private void Update()
        {
            if (panel == null) return;

            var touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    if (touches[i].press.wasPressedThisFrame)
                        panel.PlayEffect(touches[i].position.ReadValue());
                }
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                panel.PlayEffect(mouse.position.ReadValue());
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
