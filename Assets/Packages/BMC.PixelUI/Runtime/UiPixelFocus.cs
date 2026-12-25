using BMC.UIToolkit;
using System;
using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>Discrete selected-corner animation; independent of gameplay time and input routing.</summary>
    public sealed class UiPixelFocus
    {
        private readonly ConditionalWeakTable<JoypadItem, object> bindings = new();
        private readonly Func<string, string> className;

        public UiPixelFocus(Func<string, string> className = null)
        {
            this.className = className ?? (value => value);
        }

        /// <summary>選取角一格的點數＝UI 圖顆粒 2（art_ui_metrics〈兩種顆粒〉）；USS .bmc-selected-corner 6×6、__pixel 2×2 要一起改</summary>
        const int CornerGrain = 2;

        public void Bind(JoypadItem owner, VisualElement target = null)
        {
            if (owner == null || bindings.TryGetValue(owner, out _)) return;
            bindings.Add(owner, new object());
            if (target == null) target = owner;
            owner.AddToClassList(className("bmc-diagonal-focus"));
            var corners = new VisualElement[2];
            string[] rows = { "###", "#..", "#.." };
            bool selected = owner.ClassListContains(JoypadItem.SelectedClass), outward = false;
            for (int side = 0; side < 2; side++)
            {
                var corner = new VisualElement { pickingMode = PickingMode.Ignore };
                corner.AddToClassList(className("bmc-selected-corner"));
                corners[side] = corner;
                for (int y = 0; y < rows.Length; y++)
                    for (int x = 0; x < rows[y].Length; x++)
                    {
                        if (rows[y][x] != '#') continue;
                        var pixel = new VisualElement { pickingMode = PickingMode.Ignore };
                        pixel.AddToClassList(className("bmc-selected-corner__pixel"));
                        pixel.style.left = (side == 0 ? 2 - x : x) * CornerGrain;
                        pixel.style.top = (side == 0 ? y : 2 - y) * CornerGrain;
                        corner.Add(pixel);
                    }
                target.Add(corner);
            }
            void Draw()
            {
                int gap = outward ? 2 * CornerGrain : CornerGrain;
                foreach (var corner in corners) corner.style.display = selected ? DisplayStyle.Flex : DisplayStyle.None;
                corners[0].style.right = -gap; corners[0].style.top = -gap;
                corners[1].style.left = -gap; corners[1].style.bottom = -gap;
            }
            var animation = owner.schedule.Execute(() => { outward = !outward; Draw(); }).Every(UiMotion.CursorMs);
            animation.Pause();
            // 快慢是玩家的設定，每次開始閃都重問
            void Blink() { animation.Every(UiMotion.CursorMs); animation.Resume(); }
            owner.OnSelectEvent += on =>
            {
                selected = on; outward = false; Draw();
                if (on && owner.panel != null) Blink(); else animation.Pause();
            };
            owner.RegisterCallback<AttachToPanelEvent>(_ => { selected = owner.ClassListContains(JoypadItem.SelectedClass); Draw(); if (selected) Blink(); });
            owner.RegisterCallback<DetachFromPanelEvent>(_ => animation.Pause());
            Draw();
        }
    }
}
