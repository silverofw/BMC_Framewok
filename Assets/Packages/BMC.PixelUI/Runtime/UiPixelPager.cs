using BMC.UIToolkit;
using System;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    public sealed class UiPixelPager
    {
        private readonly Func<string, string> className;
        private readonly Func<VisualElement, bool> ownsNavigation;

        public UiPixelPager(Func<string, string> className = null, Func<VisualElement, bool> ownsNavigation = null)
        {
            this.className = className ?? (value => value);
            this.ownsNavigation = ownsNavigation;
        }

        public UIButton Arrow(bool right, Action action)
        {
            var button = new UIButton { text = string.Empty };
            button.AddToClassList(className("bmc-bag-page-button"));
            var crop = new VisualElement { pickingMode = PickingMode.Ignore };
            crop.AddToClassList(className("bmc-bag-arrow-crop"));
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList(className("bmc-bag-page-arrow"));
            icon.AddToClassList(className(right ? "bmc-bag-page-arrow--right" : "bmc-bag-page-arrow--left"));
            crop.Add(icon); button.Add(crop);
            button.OnClick += () => action?.Invoke();
            bool outward = false;
            var timer = crop.schedule.Execute(() => { outward = !outward && UiMotion.Mode != UiMotionMode.Reduced; crop.style.translate = new Translate(new Length(outward ? (right ? 2 : -2) : 0), new Length(0)); }).Every(240);
            timer.Pause();
            crop.RegisterCallback<AttachToPanelEvent>(_ => timer.Resume());
            crop.RegisterCallback<DetachFromPanelEvent>(_ => timer.Pause());
            return button;
        }

        /// <summary>分類在左下，換頁在右下，兩者都位於按鍵提示上方。</summary>
        public void DockNavigation(VisualElement scope)
        {
            if (scope == null) return;
            for (var walk = scope; walk != null; walk = walk.parent)
                if (ownsNavigation?.Invoke(walk) == true)
                    return;
            var box = scope;
            while (box != null && box.name != "box") box = box.parent;
            if (box == null) box = scope.Q<VisualElement>("box");
            if (box == null) return;
            var keys = box.Q<VisualElement>("keys") ?? box.Q<VisualElement>(className: className("bmc-equip-keys"));
            if (keys == null || keys.parent == null) return;
            var tabs = box.Q<VisualElement>("tab-list") ?? box.Q<VisualElement>(className: className("bmc-kb-tabs"));
            var pager = box.Q<VisualElement>(className: className("bmc-page-control"));
            var kbPage = tabs != null ? tabs.Q<Label>(className: className("bmc-kb-tab--page")) : null;
            if (kbPage != null)
            {
                int index = tabs.IndexOf(kbPage);
                if (index > 0 && index + 1 < tabs.childCount)
                {
                    var previous = tabs.ElementAt(index - 1);
                    var next = tabs.ElementAt(index + 1);
                    if (pager == null) { pager = new VisualElement(); pager.AddToClassList(className("bmc-page-control")); }
                    pager.Clear(); pager.Add(previous); pager.Add(kbPage); pager.Add(next);
                    kbPage.AddToClassList(className("bmc-page-count"));
                }
            }
            var range = box.Q<Label>(className: className("bmc-game-range"));
            if (tabs == null && pager == null && range == null) return;
            var nav = box.Q<VisualElement>(className: className("bmc-bottom-navigation"));
            if (nav == null) { nav = new VisualElement(); nav.AddToClassList(className("bmc-bottom-navigation")); keys.parent.Insert(keys.parent.IndexOf(keys), nav); }
            if (tabs != null && tabs.parent != nav) nav.Insert(0, tabs);
            if (pager != null && pager.parent != nav) nav.Add(pager);
            if (range != null && range.parent != nav) nav.Add(range);
        }

        public void Wrap(Label label, Action previous, Action next)
        {
            if (label == null || label.parent == null || label.parent.ClassListContains(className("bmc-page-control"))) return;
            var parent = label.parent;
            int index = parent.IndexOf(label);
            var pager = new VisualElement(); pager.AddToClassList(className("bmc-page-control"));
            parent.Insert(index, pager);
            pager.Add(Arrow(false, previous));
            label.RemoveFromHierarchy(); label.AddToClassList(className("bmc-page-count")); pager.Add(label);
            pager.Add(Arrow(true, next));
            string previousText = null;
            var visibility = pager.schedule.Execute(() =>
            {
                if (previousText == label.text) return;
                previousText = label.text;
                pager.style.display = string.IsNullOrEmpty(label.text) ? DisplayStyle.None : DisplayStyle.Flex;
            }).Every(200);
            visibility.Pause();
            pager.RegisterCallback<AttachToPanelEvent>(_ => { visibility.Resume(); pager.schedule.Execute(() => DockNavigation(pager)); });
            pager.RegisterCallback<DetachFromPanelEvent>(_ => visibility.Pause());
        }
    }
}
