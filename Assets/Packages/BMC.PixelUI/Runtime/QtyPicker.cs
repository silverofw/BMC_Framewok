using System;
using BMC;
using BMC.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 數量選擇的補充資料，全部可不給：沒給的那一格不顯示。
    /// 函式的參數是目前選的數量。
    /// </summary>
    public sealed class QtyExtra
    {
        /// <summary>左格的標題與數字，例如「留下」「買完有」。</summary>
        public string RemainCaption;
        public Func<int, long> Remain;
        /// <summary>右格的標題與數字，例如「得到」「要付」；前面放 <see cref="QtyPicker.BindMoneyIcon"/> 給的圖。</summary>
        public string MoneyCaption;
        public Func<int, long> Money;
        /// <summary>這個數量不能確定的原因，直接寫在確定鍵上；可以確定就回 null。</summary>
        public Func<int, string> Blocked;
        /// <summary>按「全部」時選幾個；0＝上限。</summary>
        public int All;
    }

    /// <summary>
    /// 數量選擇元件：左邊道具圖，右邊加減、進度條與「剩多少、多少錢」兩格，底下是 1 個、全部、確定。
    /// 道具圖與錢的圖由消費端注入；兩格的內容由 <see cref="QtyExtra"/> 給。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class QtyPicker : VisualElement
    {
        const int BigStep = 10;

        public static Func<string, string> Localize;
        public static Func<string, object, string> LocalFormat;
        /// <summary>建立道具格 VisualElement（可為 null＝不顯示格）。</summary>
        public static Func<VisualElement> CreateItemCell;
        /// <summary>綁定道具格（cell, atomId）。</summary>
        public static Action<VisualElement, long> BindItemCell;

        /// <summary>綁定錢的圖（可不設定＝不放圖）。</summary>
        public static Action<Image> BindMoneyIcon;

        readonly VisualElement cell;
        readonly Label titleLabel = new();
        readonly Label valueLabel = new();
        readonly Label rangeLabel = new();
        readonly Label footerLabel = new();
        readonly VisualElement gaugeFill = new();
        readonly VisualElement extraRow = new(), remainCell, moneyCell;
        readonly Label remainCaption = new(), remainValue = new(), moneyCaption = new(), moneyValue = new();

        Action<int> onConfirm;
        Action onCancel;
        Func<int, string> footer;
        QtyExtra extra;

        readonly UIButton decreaseButton, increaseButton, oneButton, allButton, okButton;

        /// <summary>不能確定時按了確定：給確定鍵本身，消費端可以接動效。</summary>
        public event Action<VisualElement> Denied;

        int qty;
        int max;

        int All => extra != null && extra.All > 0 ? Mathf.Min(extra.All, max) : max;
        string BlockedText => qty > 0 ? extra?.Blocked?.Invoke(qty) : null;

        public bool IsOpen { get; private set; }

        static string L(string key) => Localize?.Invoke(key) ?? key;

        public QtyPicker()
        {
            AddToClassList("bmc-qty");
            style.display = DisplayStyle.None;
            AddToClassList("bmc-ui-spec-mask");

            var box = new VisualElement();
            box.AddToClassList("bmc-qty__box");
            box.AddToClassList("bmc-frame");
            box.AddToClassList("bmc-handheld");
            box.AddToClassList("bmc-ui-spec");
            box.AddToClassList("bmc-ui-spec--popup");
            Add(box);

            titleLabel.AddToClassList("bmc-qty__title");
            box.Add(titleLabel);

            var body = Part(box, "bmc-qty__body");
            cell = CreateItemCell?.Invoke();
            if (cell != null)
            {
                cell.AddToClassList("bmc-qty__item");
                cell.pickingMode = PickingMode.Ignore;
                body.Add(cell);
            }
            var side = Part(body, "bmc-qty__side");

            var row = Part(side, "bmc-qty__row");
            decreaseButton = MakeButton("-", "bmc-qty__step", () => Add(-1));
            row.Add(decreaseButton);
            valueLabel.AddToClassList("bmc-qty__value");
            row.Add(valueLabel);
            increaseButton = MakeButton("+", "bmc-qty__step", () => Add(1));
            row.Add(increaseButton);

            var gauge = Part(side, "bmc-qty__gauge");
            gaugeFill.AddToClassList("bmc-qty__gauge-fill");
            gauge.Add(gaugeFill);
            rangeLabel.AddToClassList("bmc-qty__range");
            side.Add(rangeLabel);
            footerLabel.AddToClassList("bmc-qty__footer");
            side.Add(footerLabel);

            extraRow.AddToClassList("bmc-qty__extra");
            side.Add(extraRow);
            remainCell = ExtraCell("bmc-qty__cell--remain", remainCaption, remainValue, null);
            Image moneyIcon = null;
            if (BindMoneyIcon != null)
            {
                moneyIcon = new Image { pickingMode = PickingMode.Ignore };
                BindMoneyIcon(moneyIcon);
            }
            moneyCell = ExtraCell("bmc-qty__cell--money", moneyCaption, moneyValue, moneyIcon);

            var actions = Part(box, "bmc-qty__actions");
            oneButton = MakeButton(L("QTY_ONE"), "bmc-qty__action", () => SetQty(1));
            allButton = MakeButton(L("QTY_ALL"), "bmc-qty__action", () => SetQty(All));
            okButton = MakeButton(L("QTY_OK"), "bmc-qty__action", Confirm);
            okButton.AddToClassList("bmc-qty__action--ok");
            actions.Add(oneButton);
            actions.Add(allButton);
            actions.Add(okButton);

            var keys = Part(box, "bmc-atom-keys");
            keys.Add(new KeyHint().BindGlyph(KeyGlyph.DPad, "↑↓←→", "±1 ±" + BigStep).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.ShoulderL, L("QTY_ONE")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.ShoulderR, L("QTY_ALL")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.A, L("QTY_OK")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.B, L("COMMON_CANCEL")).SetPulse(false));

            RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == this)
                    Cancel();
            });
        }

        static VisualElement Part(VisualElement parent, string className)
        {
            var part = new VisualElement();
            part.AddToClassList(className);
            parent.Add(part);
            return part;
        }

        VisualElement ExtraCell(string modifier, Label caption, Label value, Image icon)
        {
            var part = Part(extraRow, "bmc-qty__cell");
            part.AddToClassList(modifier);
            caption.AddToClassList("bmc-qty__cell-caption");
            part.Add(caption);
            var line = Part(part, "bmc-qty__cell-line");
            if (icon != null)
            {
                icon.AddToClassList("bmc-qty__cell-icon");
                line.Add(icon);
            }
            value.AddToClassList("bmc-qty__cell-value");
            line.Add(value);
            return part;
        }

        static UIButton MakeButton(string text, string modifier, Action onClick)
        {
            var btn = new UIButton { text = text };
            btn.AddToClassList("bmc-btn");
            btn.AddToClassList(modifier);
            btn.OnClick += onClick;
            return btn;
        }

        public void Open(string title, long iconAtomId, int max, int start,
                         Action<int> onConfirm, Func<int, string> footer = null, Action onCancel = null, QtyExtra extra = null)
        {
            this.max = Mathf.Max(1, max);
            this.onConfirm = onConfirm;
            this.onCancel = onCancel;
            this.footer = footer;
            this.extra = extra;
            titleLabel.text = title;

            if (cell != null)
            {
                BindItemCell?.Invoke(cell, iconAtomId);
                cell.style.display = iconAtomId == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }
            footerLabel.style.display = footer == null ? DisplayStyle.None : DisplayStyle.Flex;
            bool hasRemain = extra?.Remain != null, hasMoney = extra?.Money != null;
            remainCell.style.display = hasRemain ? DisplayStyle.Flex : DisplayStyle.None;
            moneyCell.style.display = hasMoney ? DisplayStyle.Flex : DisplayStyle.None;
            extraRow.style.display = hasRemain || hasMoney ? DisplayStyle.Flex : DisplayStyle.None;
            remainCaption.text = extra?.RemainCaption ?? "";
            moneyCaption.text = extra?.MoneyCaption ?? "";

            IsOpen = true;
            style.display = DisplayStyle.Flex;
            SetQty(start);
        }

        public void Close()
        {
            IsOpen = false;
            onConfirm = null;
            onCancel = null;
            footer = null;
            extra = null;
            style.display = DisplayStyle.None;
        }

        public void Add(int delta) => SetQty(qty + delta);
        public void AddBig(int sign) => SetQty(qty + sign * BigStep);

        public void SetQty(int value)
        {
            if (!IsOpen) return;
            qty = Mathf.Clamp(value, 0, max);
            valueLabel.text = qty.ToString();
            rangeLabel.text = LocalFormat?.Invoke("QTY_MAX", max) ?? $"{qty}/{max}";
            gaugeFill.style.width = Length.Percent(100f * qty / max);

            string note = qty > 0 ? footer?.Invoke(qty) : null;
            footerLabel.text = note ?? "";
            footerLabel.style.visibility = string.IsNullOrEmpty(note) ? Visibility.Hidden : Visibility.Visible;
            decreaseButton.SetEnabled(qty > 0);
            increaseButton.SetEnabled(qty < max);
            oneButton.SetEnabled(qty != 1);
            allButton.SetEnabled(qty != All);

            if (extra?.Remain != null)
                remainValue.text = extra.Remain(qty).ToString();
            if (extra?.Money != null)
                moneyValue.text = extra.Money(qty).ToString();
            string blocked = BlockedText;
            moneyCell.EnableInClassList("bmc-qty__cell--short", blocked != null);
            // 不用 SetEnabled(false)：按了要有反應（Denied），只換樣子
            okButton.EnableInClassList("bmc-qty__action--blocked", blocked != null);
            okButton.text = blocked ?? (qty <= 0 ? L("QTY_ZERO") : L("QTY_OK"));
        }

        public void Confirm()
        {
            if (!IsOpen) return;
            if (BlockedText != null)
            {
                Denied?.Invoke(okButton);
                return;
            }
            var callback = onConfirm;
            int value = qty;
            Close();
            callback?.Invoke(value);
        }

        public void Cancel()
        {
            if (!IsOpen) return;
            var callback = onCancel;
            Close();
            callback?.Invoke();
        }

        public bool TryLeft() => Eat(() => Add(-1));
        public bool TryRight() => Eat(() => Add(1));
        public bool TryUp() => Eat(() => AddBig(1));
        public bool TryDown() => Eat(() => AddBig(-1));
        public bool TryConfirm() => Eat(Confirm);
        public bool TryCancel() => Eat(Cancel);
        public bool TryOne() => Eat(() => SetQty(1));
        public bool TryAll() => Eat(() => SetQty(All));

        public bool TryStickR(Vector2 v)
        {
            if (v.x < 0f) return TryOne();
            if (v.x > 0f) return TryAll();
            return IsOpen;
        }

        bool Eat(Action action)
        {
            if (!IsOpen) return false;
            action();
            return true;
        }
    }
}
