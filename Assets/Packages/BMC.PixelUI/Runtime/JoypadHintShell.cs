using System;
using System.Collections.Generic;
using BMC;
using BMC.UIToolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 手把說明頁外殼：鍵位座標、游標移動、交換流程。動作說明由 <see cref="DescribeFunction"/> 注入。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public abstract partial class JoypadHintShell : JoypadPanel
    {
        public override bool maskControl => true;
        public override bool canBackClose => false;

        protected const int PadWidth = 160, PadHeight = 96;
        protected const int PadScale = 2;
        protected const string CursorAtlas = "CURSOR";
        protected static readonly string[] CursorFrames = { "ARROW_0", "ARROW_1" };
        protected const int CursorSize = 16 * PadScale;
        protected const int ArrowTipRow = 16;
        protected const long CursorFrameMs = 160;

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        public static readonly Dictionary<string, Rect> PadRects = new()
        {
            { "LT", new Rect(30, 4, 22, 9) },
            { "RT", new Rect(108, 4, 22, 9) },
            { "LB", new Rect(22, 14, 38, 8) },
            { "RB", new Rect(100, 14, 38, 8) },
            { "STICK_L", new Rect(34, 32, 21, 21) },
            { "DPAD", new Rect(50, 54, 24, 24) },
            { "STICK_R", new Rect(88, 56, 21, 21) },
            { "Y", new Rect(111, 25, 11, 11) },
            { "X", new Rect(100, 36, 11, 11) },
            { "B", new Rect(122, 36, 11, 11) },
            { "A", new Rect(111, 47, 11, 11) },
            { "SELECT", new Rect(66, 38, 9, 9) },
            { "START", new Rect(86, 38, 9, 9) },
        };

        public static Func<string, string> Localize;
        public static Action<VisualElement> BindFrame;
        public static Action<Image, string, string> ApplyIcon;
        public static Action<string, string, Action<Sprite>> RequestIcon;

        /// <summary>邏輯鍵目前做什麼（遊戲提供；含 HoldAtom／面板覆寫）。</summary>
        public static Func<InputButton, string> DescribeFunction;

        /// <summary>右搖桿側向說明（快選條解鎖與否）。</summary>
        public static Func<string, bool, string> DescribeStickRSide;

        /// <summary>快選條是否已解鎖。</summary>
        public static Func<bool> QuickBarUnlocked;

        protected class Line
        {
            public string Glyph;
            public InputButton Button;
            public string FixedText;
        }

        protected class Spot
        {
            public string PadKey;
            public string Name;
            public InputButton NameButton;
            public string DisplayName =>
                NameButton != InputButton.None && KeyGlyph.PlayStation
                    ? KeyGlyph.PlayStationName(NameButton) ?? Name : Name;
            public readonly List<Line> Lines = new();
            public InputButton SwapButton
            {
                get
                {
                    foreach (var l in Lines)
                        if (l.Button != InputButton.None && InputRemap.IsSwappable(l.Button))
                            return l.Button;
                    return InputButton.None;
                }
            }
            public Vector2 Center => PadRects[PadKey].center;
        }

        protected readonly List<Spot> spots = new();
        protected Spot current;
        protected Spot swapSource;

        protected VisualElement padHost, detail, keys;
        protected Image padImage, cursor, sourceCursor;
        protected readonly Sprite[] cursorSprites = new Sprite[2];
        protected int cursorFrame;
        protected IVisualElementScheduledItem cursorAnim;

        protected static string L(string key) => Localize?.Invoke(key) ?? key;

        protected override void OnInit()
        {
            var box = Root.Q<VisualElement>("box");
            BindFrame?.Invoke(box);

            var title = new Label(L("JOYPAD_HINT"));
            title.AddToClassList("bmc-setting-title");
            box.Add(title);

            var hint = new Label(L("JOYPAD_SWAP_HINT"));
            hint.AddToClassList("bmc-joyhint-hint");
            box.Add(hint);

            var body = new VisualElement();
            body.AddToClassList("bmc-pick-body");
            box.Add(body);

            float topKey = float.MaxValue;
            foreach (var r in PadRects.Values)
                topKey = Mathf.Min(topKey, r.y);
            padHost = new VisualElement();
            padHost.AddToClassList("bmc-joyhint-pad");
            padHost.style.width = PadWidth * PadScale;
            padHost.style.height = PadHeight * PadScale;
            padHost.style.marginTop = Mathf.Max(0, (ArrowTipRow - topKey) * PadScale);
            padHost.RegisterCallback<ClickEvent>(OnPadClick);
            padHost.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                KeyGlyph.Changed += OnDeviceChanged;
                InputService.ActiveSchemeChanged += OnSchemeChanged;
            });
            padHost.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                KeyGlyph.Changed -= OnDeviceChanged;
                InputService.ActiveSchemeChanged -= OnSchemeChanged;
            });
            body.Add(padHost);

            padImage = new Image { pickingMode = PickingMode.Ignore };
            padImage.AddToClassList("bmc-joyhint-pad__img");
            padHost.Add(padImage);
            ApplyPadImage();

            sourceCursor = new Image { pickingMode = PickingMode.Ignore };
            sourceCursor.AddToClassList("bmc-joyhint-pad__cursor");
            sourceCursor.AddToClassList("bmc-joyhint-pad__cursor--source");
            sourceCursor.style.display = DisplayStyle.None;
            padHost.Add(sourceCursor);

            cursor = new Image { pickingMode = PickingMode.Ignore };
            cursor.AddToClassList("bmc-joyhint-pad__cursor");
            padHost.Add(cursor);

            for (int i = 0; i < CursorFrames.Length; i++)
            {
                int frame = i;
                RequestIcon?.Invoke(CursorAtlas, CursorFrames[frame], sprite =>
                {
                    cursorSprites[frame] = sprite;
                    if (frame == 0)
                    {
                        cursor.sprite = sprite;
                        sourceCursor.sprite = sprite;
                    }
                });
            }
            cursorAnim = cursor.schedule.Execute(() =>
            {
                cursorFrame = (cursorFrame + 1) % CursorFrames.Length;
                if (cursorSprites[cursorFrame] != null)
                    cursor.sprite = cursorSprites[cursorFrame];
            }).Every(CursorFrameMs);

            detail = new VisualElement();
            detail.AddToClassList("bmc-pick-detail");
            body.Add(detail);

            BuildSpots();

            keys = new VisualElement();
            keys.AddToClassList("bmc-equip-keys");
            box.Add(keys);

            RefreshKeys();
            if (spots.Count > 0)
                Select(spots[0]);
        }

        /// <summary>子類可覆寫以調整鍵位列；預設建完整手把圖鍵位。</summary>
        protected virtual void BuildSpots()
        {
            Button("LT", InputButton.TriggerL);
            Button("LB", InputButton.ShoulderL);
            var stickL = AddSpot("STICK_L", L("JOYPAD_STICK_L_NAME"));
            stickL.Lines.Add(new Line { Glyph = KeyGlyph.StickL, FixedText = L("JOYPAD_MOVE") });
            stickL.Lines.Add(new Line { Glyph = KeyGlyph.Of(InputButton.StickPressL), Button = InputButton.StickPressL });
            AddSpot("DPAD", L("JOYPAD_DPAD_NAME"))
                .Lines.Add(new Line { Glyph = KeyGlyph.DPad, FixedText = L("JOYPAD_MOVE") });
            Button("SELECT", InputButton.Select);
            Button("START", InputButton.Start);
            Button("RT", InputButton.TriggerR);
            Button("RB", InputButton.ShoulderR);
            Button("Y", InputButton.Y);
            Button("X", InputButton.X);
            Button("B", InputButton.B);
            Button("A", InputButton.A);
            var stickR = AddSpot("STICK_R", L("JOYPAD_STICK_R_NAME"));
            bool quickBar = QuickBarUnlocked?.Invoke() ?? false;
            stickR.Lines.Add(new Line { Glyph = KeyGlyph.StickRUp, FixedText = L(quickBar ? "JOYPAD_STICK_R_UP" : "JOYPAD_NONE") });
            stickR.Lines.Add(new Line { Glyph = KeyGlyph.StickRDown, FixedText = L("JOYPAD_STICK_R_DOWN") });
            stickR.Lines.Add(new Line { Glyph = KeyGlyph.StickRLeft, FixedText = StickRSide("JOYPAD_STICK_R_LEFT", quickBar) });
            stickR.Lines.Add(new Line { Glyph = KeyGlyph.StickRRight, FixedText = StickRSide("JOYPAD_STICK_R_RIGHT", quickBar) });
            stickR.Lines.Add(new Line { Glyph = KeyGlyph.Of(InputButton.StickPressR), Button = InputButton.StickPressR });
        }

        protected string StickRSide(string pageKey, bool quickBar) =>
            DescribeStickRSide?.Invoke(pageKey, quickBar)
            ?? (quickBar ? L("BAG_KEY_SWITCH") + "／" + L(pageKey) : L(pageKey));

        protected void ApplyPadImage()
        {
            var atlas = KeyGlyph.PadImage;
            ApplyIcon?.Invoke(padImage, atlas, atlas);
        }

        void OnSchemeChanged(string _) => OnDeviceChanged();

        void OnDeviceChanged()
        {
            ApplyPadImage();
            if (current != null)
                RefreshDetail();
        }

        protected Spot AddSpot(string padKey, string name)
        {
            var s = new Spot { PadKey = padKey, Name = name };
            spots.Add(s);
            return s;
        }

        protected void Button(string padKey, InputButton button)
        {
            var spot = AddSpot(padKey, padKey.Length > 2 ? padKey[0] + padKey.Substring(1).ToLowerInvariant() : padKey);
            spot.NameButton = button;
            spot.Lines.Add(new Line { Glyph = KeyGlyph.Of(button), Button = button });
        }

        protected virtual string FunctionOf(InputButton logical) =>
            DescribeFunction?.Invoke(logical) ?? L("JOYPAD_NONE");

        protected void RefreshDetail()
        {
            detail.Clear();
            var spotName = current.DisplayName;
            var name = new Label(spotName);
            name.AddToClassList("bmc-pick-detail__name");
            detail.Add(name);

            if (current.Lines.Count == 1)
            {
                var only = current.Lines[0];
                var device = only.Button != InputButton.None ? KeyGlyph.PhysicalText(only.Button)
                    : !KeyGlyph.UseIcons ? KeyGlyph.KeyboardText(only.Glyph) : null;
                if (!string.IsNullOrEmpty(device) && device != spotName)
                {
                    var meta = new Label(device);
                    meta.AddToClassList("bmc-pick-detail__meta");
                    detail.Add(meta);
                }
            }

            foreach (var line in current.Lines)
            {
                var row = new VisualElement();
                row.AddToClassList("bmc-pick-detail__use");
                var glyph = line.Button != InputButton.None ? KeyGlyph.Of(line.Button) : line.Glyph;
                row.Add(new KeyHint().BindGlyph(glyph, string.Empty).SetAlwaysIcon(true).SetPulse(false));
                var function = line.Button == InputButton.None
                    ? line.FixedText
                    : FunctionOf(InputRemap.ToLogical(line.Button));
                if (current.Lines.Count > 1 && !KeyGlyph.UseIcons)
                {
                    var kb = line.Button != InputButton.None
                        ? KeyGlyph.PhysicalText(line.Button)
                        : KeyGlyph.KeyboardText(line.Glyph);
                    if (!string.IsNullOrEmpty(kb))
                        function = $"{kb}　{function}";
                }
                var text = new Label(function);
                text.AddToClassList("bmc-pick-detail__use-text");
                row.Add(text);
                detail.Add(row);
            }

            if (current.SwapButton == InputButton.None)
            {
                var note = new Label(L("JOYPAD_NOT_SWAPPABLE"));
                note.AddToClassList("bmc-pick-detail__meta");
                detail.Add(note);
            }
        }

        protected void RefreshKeys()
        {
            keys.Clear();
            bool picking = swapSource != null;
            keys.Add(new KeyHint().Bind(InputButton.A, L(picking ? "JOYPAD_KEY_SWAP_PICK" : "JOYPAD_KEY_SWAP")).SetPulse(false));
            if (!picking)
                keys.Add(new KeyHint().Bind(InputButton.X, L("JOYPAD_KEY_RESET")).SetPulse(false));
            keys.Add(new KeyHint().Bind(InputButton.B, L(picking ? "JOYPAD_KEY_CANCEL" : "EQUIP_KEY_CLOSE")).SetPulse(false));
        }

        protected void Select(Spot s)
        {
            current = s;
            Place(cursor, s.PadKey);
            RefreshDetail();
        }

        protected static void Place(VisualElement arrow, string padKey)
        {
            var r = PadRects[padKey];
            arrow.style.display = DisplayStyle.Flex;
            arrow.style.left = (r.x + r.width * 0.5f) * PadScale - CursorSize * 0.5f;
            arrow.style.top = (r.y - ArrowTipRow) * PadScale;
            arrow.style.width = CursorSize;
            arrow.style.height = CursorSize;
        }

        protected Spot Nearest(int dx, int dy)
        {
            Spot bestCone = null, bestAny = null;
            float bestConeScore = float.MaxValue, bestAnyScore = float.MaxValue;
            var from = current.Center;
            foreach (var s in spots)
            {
                if (s == current) continue;
                var v = s.Center - from;
                float along = v.x * dx + v.y * dy;
                if (along <= 0) continue;
                float off = dx != 0 ? Mathf.Abs(v.y) : Mathf.Abs(v.x);
                float score = along + off * 2f;
                if (off <= along && score < bestConeScore)
                {
                    bestConeScore = score;
                    bestCone = s;
                }
                if (score < bestAnyScore)
                {
                    bestAnyScore = score;
                    bestAny = s;
                }
            }
            return bestCone ?? bestAny ?? current;
        }

        public override void OnInputUp() => Select(Nearest(0, -1));
        public override void OnInputDown() => Select(Nearest(0, 1));
        public override void OnInputLeft() => Select(Nearest(-1, 0));
        public override void OnInputRight() => Select(Nearest(1, 0));

        void OnPadClick(ClickEvent evt)
        {
            var p = (Vector2)evt.localPosition / PadScale;
            foreach (var s in spots)
            {
                var r = PadRects[s.PadKey];
                if (new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4).Contains(p))
                {
                    Select(s);
                    OnInputA();
                    return;
                }
            }
        }

        public override void OnInputA()
        {
            var button = current.SwapButton;
            if (button == InputButton.None)
            {
                Toast.Show(L("JOYPAD_NOT_SWAPPABLE"));
                return;
            }

            if (swapSource == null)
            {
                swapSource = current;
                Place(sourceCursor, current.PadKey);
                RefreshKeys();
                return;
            }

            InputRemap.Swap(swapSource.SwapButton, button);
            ClearSource();
            RefreshDetail();
        }

        public override void OnInputB()
        {
            if (swapSource != null)
            {
                ClearSource();
                return;
            }
            ClosePanel();
        }

        public override void OnInputX()
        {
            if (swapSource != null) return;
            InputRemap.Reset();
            RefreshDetail();
        }

        public override void OnInputStart() => ClosePanel();

        void ClearSource()
        {
            swapSource = null;
            sourceCursor.style.display = DisplayStyle.None;
            RefreshKeys();
        }

        protected override void onMaskClick() => OnInputB();

        protected override void OnClose()
        {
            base.OnClose();
            cursorAnim?.Pause();
            cursorAnim = null;
        }
    }
}
