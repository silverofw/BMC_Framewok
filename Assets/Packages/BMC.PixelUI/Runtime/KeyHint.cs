using System;
using BMC;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 按鍵提示（UI Toolkit）。手把用圖、鍵盤用字；裝置切換自動刷新。
    /// 圖集套用與脈動間隔由消費端注入（熱更組件不硬綁遊戲圖集載入）。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public partial class KeyHint : VisualElement
    {
        /// <summary>脈動間隔（毫秒）。遊戲可改成對齊 MS.STEP。</summary>
        public static long PulseIntervalMs = 160;

        /// <summary>套用圖集切片到 Image（atlas, spriteName）。</summary>
        public static Action<Image, string, string> ApplyIcon;

        readonly Label keyLabel = new();
        readonly Image keyIcon = new();
        readonly Label captionLabel = new();

        InputButton button = InputButton.None;
        string glyph;
        string fixedKeyText;
        bool alwaysIcon;
        IVisualElementScheduledItem pulse;
        bool pulseOn = true;

        public KeyHint()
        {
            AddToClassList("bmc-keyhint");
            pickingMode = PickingMode.Ignore;

            keyLabel.AddToClassList("bmc-keyhint__key");
            keyIcon.AddToClassList("bmc-keyhint__icon");
            keyIcon.pickingMode = PickingMode.Ignore;
            keyIcon.style.display = DisplayStyle.None;
            captionLabel.AddToClassList("bmc-keyhint__caption");
            captionLabel.style.display = DisplayStyle.None;

            Add(keyLabel);
            Add(keyIcon);
            Add(captionLabel);

            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                InputService.ActiveSchemeChanged += OnSchemeChanged;
                InputRemap.Changed += Refresh;
                KeyGlyph.Changed += Refresh;
                Refresh();
                StartPulse();
            });

            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                InputService.ActiveSchemeChanged -= OnSchemeChanged;
                InputRemap.Changed -= Refresh;
                KeyGlyph.Changed -= Refresh;
                StopPulse();
            });
        }

        InputButton Physical => InputRemap.ToPhysical(button);

        public KeyHint Bind(InputButton button, string caption = null)
        {
            this.button = button;
            glyph = null;
            fixedKeyText = null;
            SetCaption(caption);
            Refresh();
            return this;
        }

        public KeyHint BindText(string keyText, string caption = null)
        {
            button = InputButton.None;
            glyph = null;
            fixedKeyText = keyText;
            SetCaption(caption);
            Refresh();
            return this;
        }

        public KeyHint BindGlyph(string glyph, string fallbackText, string caption = null)
        {
            button = InputButton.None;
            this.glyph = glyph;
            fixedKeyText = fallbackText;
            SetCaption(caption);
            Refresh();
            return this;
        }

        public KeyHint SetAlwaysIcon(bool value)
        {
            alwaysIcon = value;
            Refresh();
            return this;
        }

        public KeyHint SetPulse(bool value)
        {
            pulseOn = value;
            if (value) StartPulse();
            else StopPulse();
            return this;
        }

        void SetCaption(string caption)
        {
            captionLabel.text = caption;
            captionLabel.style.display = string.IsNullOrEmpty(caption)
                ? DisplayStyle.None
                : DisplayStyle.Flex;
        }

        void OnSchemeChanged(string _) => Refresh();

        void Refresh()
        {
            string sprite = button != InputButton.None ? KeyGlyph.Of(Physical) : glyph;
            bool icon = sprite != null && (alwaysIcon || KeyGlyph.UseIcons);
            keyIcon.style.display = icon ? DisplayStyle.Flex : DisplayStyle.None;
            keyLabel.style.display = icon ? DisplayStyle.None : DisplayStyle.Flex;

            if (icon)
            {
                ApplyIcon?.Invoke(keyIcon, KeyGlyph.Atlas, sprite);
                return;
            }

            var keyboard = button == InputButton.None ? KeyGlyph.KeyboardText(glyph) : null;
            if (!string.IsNullOrEmpty(keyboard))
            {
                keyLabel.text = keyboard;
                return;
            }

            if (!string.IsNullOrEmpty(fixedKeyText))
            {
                keyLabel.text = fixedKeyText;
                return;
            }

            keyLabel.text = button == InputButton.None
                ? string.Empty
                : KeyGlyph.PhysicalText(Physical);
        }

        void StartPulse()
        {
            if (!pulseOn || panel == null || pulse != null)
                return;
            pulse = schedule.Execute(() => ToggleInClassList("bmc-keyhint--pulse")).Every(PulseIntervalMs);
        }

        void StopPulse()
        {
            pulse?.Pause();
            pulse = null;
            RemoveFromClassList("bmc-keyhint--pulse");
        }
    }
}
