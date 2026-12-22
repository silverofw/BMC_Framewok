using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>Displays pointer effects on a non-interactive UI Toolkit overlay.</summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class ClickEffectPanel : UIPanel
    {
        /// <summary>
        /// 預設 true：只聽面板自己的 PointerDownEvent，點在沒有 UI Toolkit 元素的地方（3D 場景、空白處）不會出效果。
        /// 要全畫面都出效果，改用 BMC.UIToolkit.Joypad 組件的 <c>ClickEffectGlobalInput.Attach</c>：它會把這裡關掉、改讀 Input System。
        /// </summary>
        public static bool PanelPointerInput = true;

        private const float EffectSize = 60f;
        private const float StartScale = 0.2f;
        private const float EndScale = 1.5f;
        private const float DurationMs = 400f;
        private const float EffectAlpha = 0.5f;

        private readonly Queue<VisualElement> pool = new Queue<VisualElement>();
        private readonly List<ActiveEffect> active = new List<ActiveEffect>();
        private IVisualElementScheduledItem tickHandle;
        private VisualElement inputRoot;

        private class ActiveEffect
        {
            public VisualElement element;
            public float startTime;
        }

        protected override void OnInit()
        {
            Root.pickingMode = PickingMode.Ignore;
            Root.RegisterCallback<AttachToPanelEvent>(_ => BindInput());
            Root.RegisterCallback<DetachFromPanelEvent>(_ => UnbindInput());
            BindInput();
            tickHandle = Root.schedule.Execute(() => AdvanceEffects(Time.unscaledTime)).Every(16);
        }

        protected override void OnClose()
        {
            UnbindInput();
            tickHandle?.Pause();
            tickHandle = null;
        }

        private void BindInput()
        {
            if (!PanelPointerInput || inputRoot != null || Root.panel == null) return;
            inputRoot = Root.panel.visualTree;
            inputRoot.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
        }

        private void UnbindInput()
        {
            if (inputRoot == null) return;
            inputRoot.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            inputRoot = null;
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button == 0 && Root.visible && Root.resolvedStyle.display != DisplayStyle.None)
                ShowAt(Root.WorldToLocal(evt.position));
        }

        /// <summary>Plays an effect at a screen position with a bottom-left origin.</summary>
        public void PlayEffect(Vector2 screenPosition)
        {
            if (Root?.panel == null) return;
            screenPosition.y = Screen.height - screenPosition.y;
            ShowAt(Root.WorldToLocal(RuntimePanelUtils.ScreenToPanel(Root.panel, screenPosition)));
        }

        private void ShowAt(Vector2 panelPos)
        {
            var element = GetFromPool();
            element.style.left = panelPos.x - EffectSize / 2f;
            element.style.top = panelPos.y - EffectSize / 2f;
            element.style.scale = new StyleScale(new Scale(Vector3.one * StartScale));
            element.style.opacity = EffectAlpha;
            element.style.display = DisplayStyle.Flex;

            active.Add(new ActiveEffect { element = element, startTime = Time.unscaledTime });
        }

        private void AdvanceEffects(float now)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var eff = active[i];
                float t = Mathf.Clamp01((now - eff.startTime) * 1000f / DurationMs);
                float eased = 1f - (1f - t) * (1f - t); // Ease.OutQuad

                float scale = Mathf.LerpUnclamped(StartScale, EndScale, eased);
                eff.element.style.scale = new StyleScale(new Scale(Vector3.one * scale));
                eff.element.style.opacity = EffectAlpha * (1f - eased);

                if (t >= 1f)
                {
                    ReturnToPool(eff.element);
                    active.RemoveAt(i);
                }
            }
        }

        private VisualElement GetFromPool()
        {
            if (pool.Count > 0)
                return pool.Dequeue();
            return CreateEffectElement();
        }

        private void ReturnToPool(VisualElement element)
        {
            element.style.display = DisplayStyle.None;
            pool.Enqueue(element);
        }

        private VisualElement CreateEffectElement()
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList("click-effect");
            Root.Add(element);
            return element;
        }
    }
}
