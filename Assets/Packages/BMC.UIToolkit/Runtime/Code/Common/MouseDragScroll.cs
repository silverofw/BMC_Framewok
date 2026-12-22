using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// ScrollView 內建的拖曳捲動只吃觸控，這裡補上滑鼠左鍵按住拖曳捲動（垂直）。
    /// 拖超過門檻才算拖曳，並吃掉放開後的 Click，避免拖完誤點到裡面的格子。
    /// 位移換算成 ScrollView 自己的座標，面板有整體縮放(stage scale)時手感也跟游標一致。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class MouseDragScroll
    {
        private const float Threshold = 10f;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScrollView, object> Enabled = new();

        public static void Enable(ScrollView sv)
        {
            if (sv == null || Enabled.TryGetValue(sv, out _))
                return;
            Enabled.Add(sv, new object());

            int pointerId = -1;
            Vector2 startPos = Vector2.zero;
            Vector2 startOffset = Vector2.zero;
            bool dragging = false;
            bool swallowClick = false;

            sv.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.pointerType != UnityEngine.UIElements.PointerType.mouse || evt.button != 0)
                    return;
                pointerId = evt.pointerId;
                startPos = sv.WorldToLocal(evt.position);
                startOffset = sv.scrollOffset;
                dragging = false;
                swallowClick = false;
            }, TrickleDown.TrickleDown);

            sv.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointerId)
                    return;
                float dy = sv.WorldToLocal(evt.position).y - startPos.y;
                if (!dragging)
                {
                    if (Mathf.Abs(dy) < Threshold)
                        return;
                    dragging = true;
                    sv.CapturePointer(pointerId);
                }
                sv.scrollOffset = new Vector2(startOffset.x, startOffset.y - dy);
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);

            sv.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != pointerId)
                    return;
                swallowClick = dragging;
                dragging = false;
                pointerId = -1;
                if (sv.HasPointerCapture(evt.pointerId))
                    sv.ReleasePointer(evt.pointerId);
            }, TrickleDown.TrickleDown);

            sv.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                dragging = false;
                pointerId = -1;
            });

            sv.RegisterCallback<ClickEvent>(evt =>
            {
                if (!swallowClick)
                    return;
                swallowClick = false;
                evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
        }
    }
}
