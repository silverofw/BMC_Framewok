using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace BMC
{
    /// <summary>
    /// 按鍵圖示圖集切片名與 Xbox／PS 顯示。存檔與多語言由消費端注入。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class KeyGlyph
    {
        public const string Atlas = "KEYS";

        public const string StickL = "STICK_L";
        public const string StickR = "STICK_R";
        public const string StickRLR = "STICK_R_LR";
        public const string StickRUD = "STICK_R_UD";
        public const string StickRUp = "STICK_R_UP";
        public const string StickRDown = "STICK_R_DOWN";
        public const string StickRLeft = "STICK_R_LEFT";
        public const string StickRRight = "STICK_R_RIGHT";
        public const string DPad = "DPAD";

        public static bool UseIcons => InputService.ActiveScheme == InputService.SchemeGamepad;

        public enum PadStyle { Xbox, DualShock, DualSense }

        public enum IconMode { Auto, Xbox, PlayStation }

        public static readonly string[] ModeNameKeys = { "KEY_ICON_AUTO", "KEY_ICON_XBOX", "KEY_ICON_PLAYSTATION" };

        /// <summary>建議存檔鍵（消費端可改；注入 <see cref="LoadMode"/>／<see cref="PersistMode"/> 時使用）。</summary>
        public const string SaveKey = "SC_KEY_ICON";

        /// <summary>讀取 IconMode 存檔字串；未注入時視為 Auto。</summary>
        public static Func<string> LoadMode;

        /// <summary>寫入 IconMode 存檔字串（只寫記憶體；落地由消費端決定）。</summary>
        public static Action<string> PersistMode;

        /// <summary>多語言查詢（十字鍵鍵盤說明等）；未注入時回傳 key 本身。</summary>
        public static Func<string, string> Localize;

        /// <summary>鍵名拼接用的斜線；未注入時用 "/"。</summary>
        public static Func<string> Slash;

        public static PadStyle Style
        {
            get
            {
                var detected = StyleOf(Gamepad.current);
                switch (Mode)
                {
                    case IconMode.Xbox: return PadStyle.Xbox;
                    case IconMode.PlayStation: return detected == PadStyle.DualShock ? PadStyle.DualShock : PadStyle.DualSense;
                    default: return detected;
                }
            }
        }

        public static IconMode Mode =>
            Enum.TryParse(LoadMode?.Invoke() ?? nameof(IconMode.Auto), out IconMode m) ? m : IconMode.Auto;

        public static void SetMode(IconMode mode)
        {
            PersistMode?.Invoke(mode.ToString());
            if (watching)
                Notify();
        }

        public static bool PlayStation => Style != PadStyle.Xbox;

        public static event Action Changed
        {
            add { Watch(); changed += value; }
            remove { changed -= value; }
        }

        static Action changed;
        static bool watching;
        static Gamepad lastPad;
        static PadStyle notified;

        static PadStyle StyleOf(Gamepad pad)
        {
            if (pad is not DualShockGamepad)
                return PadStyle.Xbox;
            return pad.layout != null && pad.layout.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0
                ? PadStyle.DualSense : PadStyle.DualShock;
        }

        static void Watch()
        {
            if (watching)
                return;
            watching = true;
            lastPad = Gamepad.current;
            notified = Style;
            InputSystem.onAfterUpdate += Poll;
        }

        static void Poll()
        {
            var pad = Gamepad.current;
            if (pad == lastPad)
                return;
            lastPad = pad;
            Notify();
        }

        static void Notify()
        {
            var style = Style;
            if (style == notified)
                return;
            notified = style;
            changed?.Invoke();
        }

        public static string PadImage => PlayStation ? "JOYPAD_PAD_PS" : "JOYPAD_PAD";

        public static string PhysicalText(InputButton physical)
        {
            if (UseIcons && PlayStation)
            {
                var ps = PlayStationName(physical);
                if (ps != null)
                    return ps;
            }
            return InputService.GetDisplayString(physical);
        }

        public static string PlayStationName(InputButton physical)
        {
            switch (physical)
            {
                case InputButton.A: return "×";
                case InputButton.B: return "○";
                case InputButton.X: return "□";
                case InputButton.Y: return "△";
                case InputButton.ShoulderL: return "L1";
                case InputButton.ShoulderR: return "R1";
                case InputButton.TriggerL: return "L2";
                case InputButton.TriggerR: return "R2";
                case InputButton.StickPressL: return "L3";
                case InputButton.StickPressR: return "R3";
                case InputButton.Start: return "OPTIONS";
                case InputButton.Select: return Style == PadStyle.DualSense ? "CREATE" : "SHARE";
                default: return null;
            }
        }

        public static string Text(InputButton logical)
            => PhysicalText(InputRemap.ToPhysical(logical));

        public static string KeyboardText(string glyph)
        {
            switch (glyph)
            {
                case StickR: return Parts("StickMove_R", "up", "down", "left", "right");
                case StickRLR: return Parts("StickMove_R", "left", "right");
                case StickRUD: return Parts("StickMove_R", "up", "down");
                case StickRUp: return Parts("StickMove_R", "up");
                case StickRDown: return Parts("StickMove_R", "down");
                case StickRLeft: return Parts("StickMove_R", "left");
                case StickRRight: return Parts("StickMove_R", "right");
                case StickL: return Parts("StickMove_L", "up", "down", "left", "right");
                case DPad: return HasKeyboard("StickMove_L", "<Keyboard>/upArrow")
                    ? (Localize?.Invoke("JOYPAD_DPAD_KEYBOARD") ?? "JOYPAD_DPAD_KEYBOARD")
                    : null;
                default: return null;
            }
        }

        static bool HasKeyboard(string actionName, string path)
        {
            var action = InputSystem.actions?.FindAction($"Player/{actionName}");
            if (action == null)
                return false;
            foreach (var b in action.bindings)
                if (b.effectivePath == path)
                    return true;
            return false;
        }

        static string Parts(string actionName, params string[] parts)
        {
            var action = InputSystem.actions?.FindAction($"Player/{actionName}");
            if (action == null)
                return null;
            var keys = new List<string>();
            foreach (var part in parts)
            {
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var b = action.bindings[i];
                    if (b.isPartOfComposite && b.name == part && b.effectivePath.StartsWith("<Keyboard>"))
                    {
                        keys.Add(action.GetBindingDisplayString(i));
                        break;
                    }
                }
            }
            string slash = Slash?.Invoke() ?? "/";
            return keys.Count == parts.Length ? string.Join(slash, keys) : null;
        }

        public static object Arg(InputButton logical) => new LiveText(() => Text(logical));

        public static object StickArg(string glyph, string locKey) =>
            new LiveText(() => (UseIcons ? null : KeyboardText(glyph))
                ?? (Localize?.Invoke(locKey) ?? locKey));

        public sealed class LiveText
        {
            readonly Func<string> get;
            public LiveText(Func<string> get) { this.get = get; }
            public override string ToString() => get?.Invoke() ?? "";
        }

        public static string Of(InputButton button)
        {
            if (PlayStation)
            {
                switch (button)
                {
                    case InputButton.A: return "PS_CROSS";
                    case InputButton.B: return "PS_CIRCLE";
                    case InputButton.X: return "PS_SQUARE";
                    case InputButton.Y: return "PS_TRIANGLE";
                    case InputButton.ShoulderL: return "PS_L1";
                    case InputButton.ShoulderR: return "PS_R1";
                    case InputButton.TriggerL: return "PS_L2";
                    case InputButton.TriggerR: return "PS_R2";
                    case InputButton.StickPressL: return "PS_L3";
                    case InputButton.StickPressR: return "PS_R3";
                    case InputButton.Start: return "PS_OPTIONS";
                    case InputButton.Select: return Style == PadStyle.DualSense ? "PS_CREATE" : "PS_SHARE";
                    default: return null;
                }
            }
            switch (button)
            {
                case InputButton.A: return "A";
                case InputButton.B: return "B";
                case InputButton.X: return "X";
                case InputButton.Y: return "Y";
                case InputButton.ShoulderL: return "LB";
                case InputButton.ShoulderR: return "RB";
                case InputButton.TriggerL: return "LT";
                case InputButton.TriggerR: return "RT";
                case InputButton.StickPressL: return "LS";
                case InputButton.StickPressR: return "RS";
                case InputButton.Start: return "START";
                case InputButton.Select: return "SELECT";
                default: return null;
            }
        }
    }
}
