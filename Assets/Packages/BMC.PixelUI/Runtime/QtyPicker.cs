using System;
using BMC;
using BMC.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 數量選擇元件（通用部分）。道具格由消費端注入建立／綁定。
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

        readonly VisualElement cell;
        readonly Label titleLabel = new();
        readonly Label valueLabel = new();
        readonly Label rangeLabel = new();
        readonly Label footerLabel = new();
        readonly Label hintLabel = new();

        Action<int> onConfirm;
        Action onCancel;
        Func<int, string> footer;

        readonly UIButton decreaseButton, increaseButton, oneButton, allButton;

        int qty;
        int max;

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

            cell = CreateItemCell?.Invoke();
            if (cell != null)
            {
                cell.AddToClassList("bmc-qty__item");
                cell.pickingMode = PickingMode.Ignore;
                box.Add(cell);
            }

            var row = new VisualElement();
            row.AddToClassList("bmc-qty__row");
            box.Add(row);

            decreaseButton = MakeButton("-", "bmc-qty__step", () => Add(-1));
            row.Add(decreaseButton);
            valueLabel.AddToClassList("bmc-qty__value");
            row.Add(valueLabel);
            increaseButton = MakeButton("+", "bmc-qty__step", () => Add(1));
            row.Add(increaseButton);

            rangeLabel.AddToClassList("bmc-qty__range");
            box.Add(rangeLabel);
            footerLabel.AddToClassList("bmc-qty__footer");
            box.Add(footerLabel);

            var actions = new VisualElement();
            actions.AddToClassList("bmc-qty__actions");
            box.Add(actions);

            oneButton = MakeButton(L("QTY_ONE"), "bmc-qty__action", () => SetQty(1));
            allButton = MakeButton(L("QTY_ALL"), "bmc-qty__action", () => SetQty(max));
            actions.Add(oneButton);
            actions.Add(allButton);
            actions.Add(MakeButton(L("QTY_OK"), "bmc-qty__action", Confirm));
            actions.Add(MakeButton(L("COMMON_CANCEL"), "bmc-qty__action", Cancel));

            hintLabel.AddToClassList("bmc-qty__hint");
            hintLabel.text = L("QTY_HINT");
            box.Add(hintLabel);

            var keys = new VisualElement();
            keys.AddToClassList("bmc-atom-keys");
            keys.Add(new KeyHint().Bind(InputButton.ShoulderL, L("QTY_ONE")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.ShoulderR, L("QTY_ALL")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.A, L("QTY_OK")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.B, L("COMMON_CANCEL")).SetPulse(false));
            box.Add(keys);

            RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == this)
                    Cancel();
            });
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
                         Action<int> onConfirm, Func<int, string> footer = null, Action onCancel = null)
        {
            this.max = Mathf.Max(1, max);
            this.onConfirm = onConfirm;
            this.onCancel = onCancel;
            this.footer = footer;
            titleLabel.text = title;

            if (cell != null)
            {
                BindItemCell?.Invoke(cell, iconAtomId);
                cell.style.display = iconAtomId == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }
            footerLabel.style.display = footer == null ? DisplayStyle.None : DisplayStyle.Flex;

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
            style.display = DisplayStyle.None;
        }

        public void Add(int delta) => SetQty(qty + delta);
        public void AddBig(int sign) => SetQty(qty + sign * BigStep);

        public void SetQty(int value)
        {
            if (!IsOpen) return;
            qty = Mathf.Clamp(value, 0, max);
            valueLabel.text = qty.ToString();
            rangeLabel.text = qty <= 0
                ? L("QTY_ZERO")
                : (LocalFormat?.Invoke("QTY_MAX", max) ?? $"{qty}/{max}");

            string note = qty > 0 ? footer?.Invoke(qty) : null;
            footerLabel.text = note ?? "";
            footerLabel.style.visibility = string.IsNullOrEmpty(note) ? Visibility.Hidden : Visibility.Visible;
            decreaseButton.SetEnabled(qty > 0);
            increaseButton.SetEnabled(qty < max);
            oneButton.SetEnabled(qty != 1);
            allButton.SetEnabled(qty != max);
        }

        public void Confirm()
        {
            if (!IsOpen) return;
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
        public bool TryAll() => Eat(() => SetQty(int.MaxValue));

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
