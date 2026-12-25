using System;
using System.Collections.Generic;
using BMC;
using BMC.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 設定用單選清單面板底座。外框綁定、多語言、分頁包裝由消費端注入。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public abstract partial class SettingListPanel : JoypadPanel
    {
        public override bool maskControl => true;
        protected override int gridWidth => 1;

        /// <summary>綁定外框主題到 box。</summary>
        public static Action<VisualElement> BindFrame;

        /// <summary>多語言。</summary>
        public static Func<string, string> Localize;

        /// <summary>「↑↓ 選擇」提示用的圖名。預設是整顆十字鍵；圖集有只畫上下的圖時由消費端換掉。</summary>
        public static string SelectGlyph = KeyGlyph.DPad;

        /// <summary>包裝分頁列（label, prev, next）。</summary>
        public static Action<Label, Action, Action> WrapPager;

        protected VisualElement Detail { get; private set; }

        /// <summary>這張面板的動效：開窗、按下、換頁、不能按都由底座播。</summary>
        protected UiMotionPlayer Motion { get; private set; }

        VisualElement list, keys;
        Label titleLabel, pageHint;
        int page, optionCount;
        bool serviceLayout;
        List<string> lastLabels;

        int SelectionIndex => OptionsPerPage == int.MaxValue ? selectedItemIndex : page * OptionsPerPage + selectedItemIndex;
        protected virtual int OptionsPerPage => int.MaxValue;
        protected int SelectedOptionIndex => SelectionIndex;
        protected virtual bool HidePagerOnSinglePage => false;
        protected virtual bool RebuildOptionsOnPage => true;

        protected abstract string TitleKey { get; }
        protected virtual string TitleText => Loc(TitleKey);
        protected abstract List<string> BuildOptions();
        protected abstract int CurrentIndex { get; }
        protected abstract void Preview(int index);
        protected abstract void Commit(int index);
        protected virtual void Revert() { }
        protected virtual string ApplyKey => "SETTING_APPLY";
        protected virtual string CancelKey => "SETTING_CANCEL";
        protected virtual bool CloseOnApply => true;
        /// <summary>停在的這一項現在能不能按「確認」。不能時照樣送出（面板自己說原因），那一列晃一下。</summary>
        protected virtual bool CanApply => true;
        protected virtual bool WideList => false;
        protected virtual void BuildDetail(VisualElement detail) { }
        protected virtual void BuildExtraKeys(VisualElement keys) { }

        protected virtual void BuildOptionContent(JoypadItem cell, int index, string label)
        {
            cell.text = label;
        }

        protected static string Loc(string key) => Localize?.Invoke(key) ?? key;

        protected override void OnInit()
        {
            var box = Root.Q<VisualElement>("box");
            BindFrame?.Invoke(box);
            serviceLayout = box.ClassListContains("bmc-service-box");
            box.AddToClassList("bmc-ui-spec");
            box.AddToClassList(serviceLayout ? "bmc-ui-spec--full" : "bmc-ui-spec--popup");
            Root.AddToClassList("bmc-ui-spec-mask");

            titleLabel = new Label();
            titleLabel.AddToClassList("bmc-setting-title");
            box.Add(titleLabel);

            var body = new VisualElement();
            body.AddToClassList("bmc-setting-body");
            box.Add(body);

            list = new VisualElement();
            list.AddToClassList("bmc-setting-list");
            if (WideList)
                list.AddToClassList("bmc-setting-list--wide");
            body.Add(list);

            Detail = new VisualElement();
            Detail.AddToClassList("bmc-setting-detail");
            body.Add(Detail);

            if (OptionsPerPage != int.MaxValue)
            {
                pageHint = new Label();
                box.Add(pageHint);
                WrapPager?.Invoke(pageHint, () => MoveOptionPage(-1), () => MoveOptionPage(1));
            }
            keys = new VisualElement();
            keys.AddToClassList("bmc-equip-keys");
            if (serviceLayout) keys.AddToClassList("bmc-item-actions__hints");
            box.Add(keys);

            Motion = new UiMotionPlayer(Root, this);
            BuildDetail(Detail);
            Rebuild();
            Motion.Open(box);
        }

        protected override void OnClose()
        {
            base.OnClose();
            Motion?.Stop();
        }

        protected void Rebuild()
        {
            var labels = BuildOptions();
            int keep = joypadItems.Count > 0 ? SelectionIndex : CurrentIndex;
            RenderOptions(labels, keep);
        }

        void RenderOptions(List<string> labels, int keep)
        {
            lastLabels = labels;
            optionCount = labels.Count;
            keep = Mathf.Clamp(keep, 0, Mathf.Max(0, optionCount - 1));
            page = OptionsPerPage == int.MaxValue ? 0 : keep / OptionsPerPage;
            int start = OptionsPerPage == int.MaxValue ? 0 : page * OptionsPerPage;
            int end = OptionsPerPage == int.MaxValue ? optionCount : Mathf.Min(optionCount, start + OptionsPerPage);
            list.Clear();
            var cells = new List<JoypadItem>(end - start);
            for (int i = start; i < end; i++)
            {
                int index = i;
                int local = i - start;
                var cell = new JoypadItem();
                cell.AddToClassList("bmc-setting-item");
                BuildOptionContent(cell, index, labels[index]);
                cell.Init(() =>
                {
                    selectedItemIndex = local;
                    updateJoyItems();
                    Apply();
                });
                cell.OnSelectEvent += on => { if (on) Preview(index); };
                list.Add(cell);
                cells.Add(cell);
            }
            InitJoyPad(cells, cells.Count == 0 ? 0 : Mathf.Clamp(keep - start, 0, cells.Count - 1));
            if (pageHint != null)
            {
                int pages = Mathf.Max(1, (optionCount + OptionsPerPage - 1) / OptionsPerPage);
                pageHint.text = HidePagerOnSinglePage && pages <= 1 ? string.Empty : $"{page + 1} / {pages}";
                if (pageHint.parent != null && pageHint.parent.ClassListContains("bmc-page-control"))
                    pageHint.parent.style.display = string.IsNullOrEmpty(pageHint.text) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            RefreshChrome();
        }

        protected void Repaginate(int keepIndex)
        {
            if (lastLabels == null) return;
            RenderOptions(lastLabels, keepIndex);
        }

        void MoveOptionPage(int delta)
        {
            if (OptionsPerPage == int.MaxValue) return;
            var labels = RebuildOptionsOnPage || lastLabels == null ? BuildOptions() : lastLabels;
            int pages = Mathf.Max(1, (labels.Count + OptionsPerPage - 1) / OptionsPerPage);
            int next = Mathf.Clamp(page + delta, 0, pages - 1);
            if (next == page) return;
            int index = Mathf.Min(next * OptionsPerPage + selectedItemIndex, labels.Count - 1);
            Motion.Page(list, null, delta, () => RenderOptions(labels, index));
        }

        /// <summary>遊戲可覆寫／另掛靜態，查傳授清單分頁提示。</summary>
        public static Func<InputButton, string> TryPageHint;

        public static bool TryPageInputHint(InputButton button, out string text)
        {
            text = TryPageHint?.Invoke(button);
            return text != null;
        }

        protected void RefreshChrome()
        {
            titleLabel.text = TitleText;
            keys.Clear();
            if (serviceLayout)
                keys.Add(new KeyHint().BindGlyph(SelectGlyph, "↑↓", Loc("COMMON_SELECT")).SetPulse(false));
            if (OptionsPerPage != int.MaxValue && optionCount > OptionsPerPage)
            {
                // 兩顆併一組：前一顆只放鍵帽
                var lead = new KeyHint().Bind(InputButton.TriggerL).SetPulse(false);
                lead.AddToClassList("bmc-keyhint--lead");
                keys.Add(lead);
                keys.Add(new KeyHint().Bind(InputButton.TriggerR, Loc("COMMON_PAGE")).SetPulse(false));
            }
            keys.Add(new KeyHint().Bind(InputButton.A, Loc(ApplyKey)).SetPulse(false));
            BuildExtraKeys(keys);
            keys.Add(new KeyHint().Bind(InputButton.B, Loc(CancelKey)).SetPulse(false));
        }

        void Apply()
        {
            if (SelectionIndex < 0 || SelectionIndex >= optionCount) return;
            var cell = joypadItems[selectedItemIndex];
            if (CanApply)
                Motion.Press(cell);
            else
                Motion.Deny(cell);
            Commit(SelectionIndex);
            if (CloseOnApply)
                ClosePanel();
        }

        public override void OnInputTriggerLeft()
        {
            if (OptionsPerPage == int.MaxValue) base.OnInputTriggerLeft(); else MoveOptionPage(-1);
        }
        public override void OnInputTriggerRight()
        {
            if (OptionsPerPage == int.MaxValue) base.OnInputTriggerRight(); else MoveOptionPage(1);
        }

        public override void OnInputA() => Apply();

        public override void OnInputB()
        {
            Revert();
            ClosePanel();
        }

        protected override void onMaskClick()
        {
            Revert();
            ClosePanel();
        }
    }
}
