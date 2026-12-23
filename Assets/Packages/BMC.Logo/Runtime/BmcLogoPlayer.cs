using System;
using BMC.SpriteStack;
using UnityEngine;
using UnityEngine.UI;

namespace BMC.Logo
{

    [RequireComponent(typeof(Image))]
    public class BmcLogoPlayer : MonoBehaviour
    {
        public enum ThemeStyle
        {
            Indigo = 0,
            Mono = 1,
            Amber = 2,
            Dmg = 3,
        }

        public enum OutroStyle
        {
            CrtSnap = 0,
            StarRing = 1,
            StampDrop = 2,
            ArcadeFirework = 3,
            CrtDegauss = 4,
        }

        [Header("Preset & VFX (Finalized Spec)")]
        [SerializeField] private ThemeStyle theme = ThemeStyle.Indigo;
        [SerializeField] private OutroStyle outroStyle = OutroStyle.CrtDegauss;
        [SerializeField] private bool enableIntroFx = true;
        [SerializeField] private float duration = 6.2f;
        [SerializeField] private float leadInDelaySeconds = 0.25f;
        [SerializeField] private int settleFrames = 4;
        [SerializeField] private bool playOnAwake = true;

        [Header("Audio")]
        [SerializeField] private AudioClip introSfx;
        [SerializeField] private bool playAudio = true;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.85f;

        public bool IsFinished { get; private set; }
        public float NormalizedTime => _normalizedTime;

        public const int VoxelW = 31;
        public const int VoxelD = 21;
        public const int VoxelH = 11;
        public const int FrameW = 47;
        public const int FrameH = 33;
        public const int SubScale = 4;
        public const int TexW = FrameW * SubScale;
        public const int TexH = FrameH * SubScale;

        static readonly string[] LogoRows =
        {
            ".oooooooo..........ooooooooooo.",
            ".o######oo.........o#########o.",
            ".oo#oooo#o..ooo..ooo#ooooooo#o.",
            "..o#o..o#o..o#oooo#o#o.....o#o.",
            "..o#oooo#oooo##oo##o#o.....ooo.",
            "..o#oo#####oo#o##o#o#o.........",
            "..o#ooooooo#o#oooo#o#o.....ooo.",
            "..o#o.....o#ooo..ooo#o.....o#o.",
            ".oo#ooooooo#o......o#ooooooo#o.",
            ".o##########o......o#########o.",
            ".oooooooooooo......ooooooooooo.",
        };

        struct Palette
        {
            public Color32 Rim, Core, BevelRim;
            public Color32 Body, BodyHi, BodySh, Bumper, Bezel, Lcd, LcdHi, Dpad, BtnA, BtnB, Led;
            public Color32 CartShell, CartHi, CartSh, CartLbl, CartLbl2, CartPin;
            public Color32 LcdOff, LcdOff2, LcdMid, LcdDark;
            public Color32 VfxW, VfxPale, VfxEdge, VfxDeep, VfxGold, VfxCrtR;
        }

        Image _image;
        AudioSource _audioSource;
        PixelCanvas _canvas;
        VoxelGrid _grid;

        Palette _pal;
        bool[] _hasFront;
        Color32[] _top;
        Color32[] _front;
        Color32[] _side;
        bool[] _revealed;
        VoxelGrid.IntPoint[] _topPts;

        bool _playing;
        bool _audioStarted;
        float _elapsed;
        float _leadInRemaining;
        int _settleRemaining;
        float _normalizedTime;
        bool _initialized;

        static Color32 Hex(string h) => PixelCanvas.Hex(h);
        static bool EqColor(Color32 a, Color32 b) => PixelCanvas.EqColor(a, b);

        void Awake()
        {
            EnsureInitialized();
            if (playOnAwake)
                PlayFromStart();
            else
                RenderNormalized(0f);
        }

        void OnDestroy()
        {
            _canvas?.Dispose();
            _canvas = null;
        }

        void Update()
        {
            if (!_playing || IsFinished)
                return;

            // 進入 Play / 冷啟動前幾幀 Unity 常有 1~3 秒卡頓，先跳過暖機幀並鎖定最大單幀步進，避免開頭直接被跳過
            if (_settleRemaining > 0)
            {
                _settleRemaining--;
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.033f);
            if (_leadInRemaining > 0f)
            {
                _leadInRemaining -= dt;
                if (_leadInRemaining > 0f)
                    return;
            }

            if (!_audioStarted)
            {
                _audioStarted = true;
                StartIntroAudio();
            }

            _elapsed += dt;
            float t = duration > 0.01f ? Mathf.Clamp01(_elapsed / duration) : 1f;
            RenderNormalized(t);
            if (t >= 1f)
            {
                _playing = false;
                IsFinished = true;
            }
        }

        public void PlayFromStart()
        {
            EnsureInitialized();
            _elapsed = 0f;
            _leadInRemaining = Mathf.Max(0f, leadInDelaySeconds);
            _settleRemaining = Mathf.Max(0, settleFrames);
            _normalizedTime = 0f;
            _audioStarted = false;
            if (_audioSource != null)
                _audioSource.Stop();
            IsFinished = false;
            _playing = true;
            RenderNormalized(0f);
        }

        public void SkipToEnd()
        {
            EnsureInitialized();
            _playing = false;
            _audioStarted = true;
            if (_audioSource != null)
                _audioSource.Stop();
            _elapsed = duration;
            IsFinished = true;
            RenderNormalized(1f);
        }

        void StartIntroAudio()
        {
            if (!playAudio || introSfx == null || !Application.isPlaying)
                return;

            if (_audioSource == null)
                _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
                _audioSource = gameObject.AddComponent<AudioSource>();

            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.clip = introSfx;
            _audioSource.volume = sfxVolume;
            _audioSource.pitch = duration > 0.25f ? Mathf.Clamp(6.2f / duration, 0.5f, 2f) : 1f;
            _audioSource.Play();
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _image = GetComponent<Image>();
            _canvas = new PixelCanvas(FrameW, FrameH, SubScale, 16f, "BMC_Logo_Runtime");
            if (_image != null)
            {
                _image.sprite = _canvas.Sprite;
                _image.preserveAspect = true;
                _image.color = Color.white;
            }

            BuildModelData();
            _initialized = true;
        }

        void BuildModelData()
        {
            _pal = BuildPalette(theme);
            _grid = new VoxelGrid(VoxelW, VoxelD, VoxelH);
            _hasFront = _grid.FrontMask;
            _top = _grid.Top;
            _front = _grid.Front;
            _side = _grid.Side;
            _revealed = new bool[VoxelD * VoxelW];

            for (int r = 0; r < VoxelH; r++)
            {
                string row = LogoRows[r];
                for (int x = 0; x < VoxelW; x++)
                {
                    char ch = row[x];
                    if (ch == '.')
                        continue;
                    _grid.SetFront(x, r, true, ch == 'o' ? _pal.Rim : _pal.Core);
                }
            }

            const int cx = 15;
            for (int y = 3; y <= 16; y++)
            {
                for (int x = 1; x <= 29; x++)
                {
                    int dx = Math.Abs(x - cx);
                    bool solid = y == 3 ? (dx >= 6 && dx <= 13) : (y <= 15 ? dx <= 14 : dx <= 13);
                    if (solid)
                        _grid.TopMask[y * VoxelW + x] = true;
                }
            }

            for (int y = 0; y < VoxelD; y++)
            {
                for (int x = 0; x < VoxelW; x++)
                {
                    if (!_grid.IsTopSolid(x, y))
                        continue;
                    bool edge = !(_grid.IsTopSolid(x - 1, y) && _grid.IsTopSolid(x + 1, y) && _grid.IsTopSolid(x, y - 1) && _grid.IsTopSolid(x, y + 1));
                    Color32 c;
                    if (edge) c = _pal.Rim;
                    else if (y == 4 && (x <= 8 || x >= 22)) c = _pal.Bumper;
                    else if (x >= 8 && x <= 22 && y >= 5 && y <= 15)
                    {
                        if (x >= 10 && x <= 20 && y >= 7 && y <= 13)
                            c = (x + y <= 19 && y <= 9) ? _pal.LcdHi : _pal.Lcd;
                        else if (x == 21 && y == 7)
                            c = _pal.Led;
                        else
                            c = _pal.Bezel;
                    }
                    else if ((x == 5 && y >= 8 && y <= 10) || (y == 9 && x >= 4 && x <= 6)) c = _pal.Dpad;
                    else if (x == 6 && (y == 12 || y == 14)) c = _pal.BodySh;
                    else if (x == 24 && y == 10) c = _pal.BtnB;
                    else if (x == 26 && y == 9) c = _pal.BtnA;
                    else if (y == 13 && (x == 24 || x == 26)) c = _pal.BodySh;
                    else if (y >= 15) c = _pal.BodySh;
                    else if (y == 5 && (x < 8 || x > 22)) c = _pal.BodyHi;
                    else c = _pal.Body;

                    _top[y * VoxelW + x] = c;
                }
            }

            _topPts = _grid.BuildTopRevealOrder(21f, 7f);

            for (int r = 0; r < VoxelH; r++)
            {
                for (int y = 3; y <= 16; y++)
                {
                    if (r <= 1 || (r <= 8 && y >= 4) || (r > 8 && y >= 7))
                        _grid.SideMask[r * VoxelD + y] = true;
                }
            }

            for (int r = 0; r < VoxelH; r++)
            {
                for (int y = 0; y < VoxelD; y++)
                {
                    if (!_grid.IsSideSolid(y, r))
                        continue;
                    bool edge = !(_grid.IsSideSolid(y - 1, r) && _grid.IsSideSolid(y + 1, r) && _grid.IsSideSolid(y, r - 1) && _grid.IsSideSolid(y, r + 1));
                    Color32 c = _pal.CartShell;
                    if (r >= 9)
                    {
                        if (r == 10 && (y == 7 || y == 16)) c = _pal.Rim;
                        else c = (y % 2 == 1) ? _pal.CartPin : _pal.Bezel;
                    }
                    else if (edge) c = _pal.Rim;
                    else if (r == 8 && y >= 7 && y <= 15) c = _pal.Bezel;
                    else if (r <= 2 && (y == 4 || y == 15)) c = _pal.CartHi;
                    else if (r == 2 && y == 10) c = _pal.CartSh;
                    else if (r >= 3 && r <= 7 && y >= 6 && y <= 14)
                        c = (r == 3 || r == 7 || (r + y) % 5 == 0) ? _pal.CartLbl2 : _pal.CartLbl;
                    else if ((r == 4 || r == 6) && (y == 5 || y == 15)) c = _pal.CartSh;
                    else if (r == 1) c = _pal.CartHi;

                    _side[r * VoxelD + y] = c;
                }
            }

            _grid.CarveVisualHull();
        }

        static Palette BuildPalette(ThemeStyle ts)
        {
            switch (ts)
            {
                case ThemeStyle.Mono:
                    return new Palette
                    {
                        Rim = Hex("#FFFFFF"), Core = Hex("#101218"), BevelRim = Hex("#B8C2D4"),
                        Body = Hex("#363C4D"), BodyHi = Hex("#586178"), BodySh = Hex("#222633"), Bumper = Hex("#9AA4B8"),
                        Bezel = Hex("#14171F"), Lcd = Hex("#D8DEE9"), LcdHi = Hex("#FFFFFF"), Dpad = Hex("#9AA4B8"),
                        BtnA = Hex("#E8EBF2"), BtnB = Hex("#B8C0D0"), Led = Hex("#FFFFFF"),
                        CartShell = Hex("#586178"), CartHi = Hex("#8D97AD"), CartSh = Hex("#2D3240"),
                        CartLbl = Hex("#B8C0D0"), CartLbl2 = Hex("#FFFFFF"), CartPin = Hex("#D8DEE9"),
                        LcdOff = Hex("#262B38"), LcdOff2 = Hex("#1A1E28"), LcdMid = Hex("#788296"), LcdDark = Hex("#363C4D"),
                        VfxW = Hex("#FFFFFF"), VfxPale = Hex("#E2F4FF"), VfxEdge = Hex("#96CEFF"),
                        VfxDeep = Hex("#5C8CE6"), VfxGold = Hex("#FFE88C"), VfxCrtR = Hex("#FF5C6C")
                    };
                case ThemeStyle.Amber:
                    return new Palette
                    {
                        Rim = Hex("#FFD15C"), Core = Hex("#14100A"), BevelRim = Hex("#C88D2A"),
                        Body = Hex("#8F4D12"), BodyHi = Hex("#B86A1E"), BodySh = Hex("#4F2908"), Bumper = Hex("#D98E38"),
                        Bezel = Hex("#1F160A"), Lcd = Hex("#FFD15C"), LcdHi = Hex("#FFF0A8"), Dpad = Hex("#E09B3E"),
                        BtnA = Hex("#FFF0A8"), BtnB = Hex("#D97B18"), Led = Hex("#FF5522"),
                        CartShell = Hex("#7D4714"), CartHi = Hex("#C87B24"), CartSh = Hex("#472508"),
                        CartLbl = Hex("#D97B18"), CartLbl2 = Hex("#FFF0A8"), CartPin = Hex("#FFD15C"),
                        LcdOff = Hex("#291D0F"), LcdOff2 = Hex("#1B1308"), LcdMid = Hex("#B86A1E"), LcdDark = Hex("#4F2908"),
                        VfxW = Hex("#FFFDF5"), VfxPale = Hex("#FFF0A8"), VfxEdge = Hex("#FFD15C"),
                        VfxDeep = Hex("#D97B18"), VfxGold = Hex("#FFFFFF"), VfxCrtR = Hex("#FF6B4A")
                    };
                case ThemeStyle.Dmg:
                    return new Palette
                    {
                        Rim = Hex("#9BBC0F"), Core = Hex("#0F380F"), BevelRim = Hex("#6D9318"),
                        Body = Hex("#306230"), BodyHi = Hex("#5A8430"), BodySh = Hex("#1B3D1B"), Bumper = Hex("#8BAC0F"),
                        Bezel = Hex("#0F380F"), Lcd = Hex("#9BBC0F"), LcdHi = Hex("#CADC9F"), Dpad = Hex("#8BAC0F"),
                        BtnA = Hex("#CADC9F"), BtnB = Hex("#8BAC0F"), Led = Hex("#CADC9F"),
                        CartShell = Hex("#306230"), CartHi = Hex("#8BAC0F"), CartSh = Hex("#1B3D1B"),
                        CartLbl = Hex("#8BAC0F"), CartLbl2 = Hex("#CADC9F"), CartPin = Hex("#CADC9F"),
                        LcdOff = Hex("#233223"), LcdOff2 = Hex("#142214"), LcdMid = Hex("#5A8430"), LcdDark = Hex("#306230"),
                        VfxW = Hex("#EFFFD0"), VfxPale = Hex("#CADC9F"), VfxEdge = Hex("#9BBC0F"),
                        VfxDeep = Hex("#5A8430"), VfxGold = Hex("#EFFFD0"), VfxCrtR = Hex("#CADC9F")
                    };
                default: // Indigo (GBA Classic)
                    return new Palette
                    {
                        Rim = Hex("#FFFFFF"), Core = Hex("#101218"), BevelRim = Hex("#B8C2D4"),
                        Body = Hex("#5B4EA3"), BodyHi = Hex("#786BC4"), BodySh = Hex("#3D3375"), Bumper = Hex("#9AA2B5"),
                        Bezel = Hex("#232733"), Lcd = Hex("#9BBC0F"), LcdHi = Hex("#CADC9F"), Dpad = Hex("#9CA3B5"),
                        BtnA = Hex("#D94E6A"), BtnB = Hex("#B53B56"), Led = Hex("#FF4438"),
                        CartShell = Hex("#6B7285"), CartHi = Hex("#9BA3B8"), CartSh = Hex("#3E4352"),
                        CartLbl = Hex("#D94E6A"), CartLbl2 = Hex("#FFCB4A"), CartPin = Hex("#E8B848"),
                        LcdOff = Hex("#343D38"), LcdOff2 = Hex("#232A26"), LcdMid = Hex("#5A8430"), LcdDark = Hex("#306230"),
                        VfxW = Hex("#FFFFFF"), VfxPale = Hex("#E2F4FF"), VfxEdge = Hex("#96CEFF"),
                        VfxDeep = Hex("#5C8CE6"), VfxGold = Hex("#FFE88C"), VfxCrtR = Hex("#FF5C6C")
                    };
            }
        }

        static float EaseInOutCubic(float u)
        {
            return u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) * 0.5f;
        }

        public void RenderNormalized(float t)
        {
            EnsureInitialized();
            t = Mathf.Clamp01(t);
            _normalizedTime = t;

            _canvas.Clear();

            float pitchDeg, yawDeg, frac = 1f, topFx = -1f, cartFx = -1f, shine = -1f, ledU = 0f;
            int ledIdx = -1;

            if (t < 0.28f)
            {
                float q = (t / 0.28f) * 4f;
                ledIdx = Mathf.Min(3, Mathf.FloorToInt(q));
                ledU = q % 1f;
                pitchDeg = 90f; yawDeg = 0f; frac = 0.001f;
            }
            else if (t < 0.46f)
            {
                float u = (t - 0.28f) / 0.18f;
                frac = Mathf.Max(0.005f, 0.45f * u + 0.55f * EaseInOutCubic(u));
                pitchDeg = 90f; yawDeg = 0f;
            }
            else if (t < 0.58f)
            {
                topFx = (t - 0.46f) / 0.12f;
                pitchDeg = 90f; yawDeg = 0f;
            }
            else if (t < 0.68f)
            {
                float s = EaseInOutCubic((t - 0.58f) / 0.10f);
                pitchDeg = 90f * (1f - s);
                yawDeg = -90f * s;
            }
            else if (t < 0.78f)
            {
                cartFx = (t - 0.68f) / 0.10f;
                pitchDeg = 0f; yawDeg = -90f;
            }
            else if (t < 0.89f)
            {
                float s = EaseInOutCubic((t - 0.78f) / 0.11f);
                pitchDeg = 0f;
                yawDeg = -90f * (1f - s);
            }
            else
            {
                shine = Mathf.Clamp01((t - 0.89f) / 0.11f);
                pitchDeg = 0f; yawDeg = 0f;
            }

            if (Mathf.Abs(pitchDeg - 90f) < 0.05f && Mathf.Abs(yawDeg) < 0.05f)
            {
                RenderTopView(t, frac, ledIdx, ledU, topFx);
            }
            else if (Mathf.Abs(pitchDeg) < 0.05f && Mathf.Abs(yawDeg + 90f) < 0.05f)
            {
                RenderCartridgeView(cartFx);
            }
            else if (Mathf.Abs(pitchDeg) < 0.05f && Mathf.Abs(yawDeg) < 0.05f)
            {
                RenderFrontBmcView(shine);
            }
            else
            {
                RenderVoxelDda(pitchDeg, yawDeg);
            }

            _canvas.Apply();
        }

        void PutBlock(int gx, int gy, Color32 c) => _canvas.PutBlock(gx, gy, c);

        void DrawStar(int cx, int cy, int arm, Color32 cCore, Color32 cArm) => _canvas.DrawStar(cx, cy, arm, cCore, cArm);

        void RenderTopView(float t, float frac, int ledIdx, float ledU, float fu)
        {
            const int ox = (FrameW - VoxelW) / 2;
            const int oy = (FrameH - VoxelD) / 2;

            if (t < 0.28f && _topPts.Length > 0)
            {
                VoxelGrid.IntPoint p0 = _topPts[0];
                Color32 mainC, hiC;
                switch (ledIdx)
                {
                    case 0: mainC = Hex("#38E54D"); hiC = Hex("#B8FFC2"); break;
                    case 1: mainC = Hex("#FFE64D"); hiC = Hex("#FFF7BA"); break;
                    case 2: mainC = Hex("#FF8C24"); hiC = Hex("#FFD19E"); break;
                    default: mainC = Hex("#FF3B30"); hiC = Hex("#FFA69E"); break;
                }
                int gx = ox + p0.X, gy = oy + p0.Y;
                if (enableIntroFx)
                {
                    if (ledU > 0.88f && ledIdx < 3)
                        return;
                    int arm = ledIdx == 3
                        ? (ledU < 0.25f ? 1 : (ledU < 0.68f ? 2 : 1))
                        : (ledU < 0.20f ? 0 : (ledU < 0.65f ? 1 : 0));
                    PutBlock(gx, gy, arm > 0 ? _pal.VfxW : mainC);
                    if (arm >= 1)
                    {
                        Color32 cArm = arm >= 2 ? hiC : mainC;
                        PutBlock(gx + 1, gy, cArm); PutBlock(gx - 1, gy, cArm);
                        PutBlock(gx, gy + 1, cArm); PutBlock(gx, gy - 1, cArm);
                    }
                    if (arm >= 2)
                    {
                        PutBlock(gx + 2, gy, mainC); PutBlock(gx - 2, gy, mainC);
                        PutBlock(gx, gy + 2, mainC); PutBlock(gx, gy - 2, mainC);
                        PutBlock(gx + 1, gy + 1, mainC); PutBlock(gx - 1, gy + 1, mainC);
                        PutBlock(gx + 1, gy - 1, mainC); PutBlock(gx - 1, gy - 1, mainC);
                    }
                }
                else
                {
                    PutBlock(gx, gy, mainC);
                }
                return;
            }

            int count = frac <= 0.002f ? 1 : Mathf.Clamp(Mathf.RoundToInt(_topPts.Length * frac), 1, _topPts.Length);
            Array.Clear(_revealed, 0, _revealed.Length);
            int frontierStart = Mathf.Max(1, count - 6);
            int dxNudge = (fu >= 0.16f && fu < 0.24f) ? 1 : 0;

            Color32 standByRed = Hex("#4A1E24");
            Color32 brightRed = Hex("#FF3B30");
            Color32 frontierGold = Hex("#FFF1A6");
            Color32 starGold = Hex("#FFE88C");

            for (int i = 0; i < count; i++)
            {
                VoxelGrid.IntPoint pt = _topPts[i];
                int px = pt.X, py = pt.Y;
                _revealed[py * VoxelW + px] = true;
                Color32 col = _top[py * VoxelW + px];

                if (px == 21 && py == 7)
                {
                    if (fu < 0f) col = frac < 1f ? brightRed : standByRed;
                    else if (fu < 0.24f) col = standByRed;
                    else if (fu < 0.36f) col = _pal.VfxW;
                    else col = brightRed;
                }
                else if (px >= 10 && px <= 20 && py >= 7 && py <= 13)
                {
                    int lx = px - 10, ly = py - 7;
                    if (fu < 0.28f)
                    {
                        col = ((lx + ly) % 3 == 0) ? _pal.LcdOff2 : _pal.LcdOff;
                    }
                    else if (fu < 0.44f)
                    {
                        float suW = (fu - 0.28f) / 0.16f;
                        int span = Mathf.RoundToInt(suW * 3f);
                        int distY = Mathf.Abs(ly - 3);
                        if (distY <= Mathf.Max(0, span - 1)) col = _pal.VfxW;
                        else if (distY <= span) col = _pal.LcdHi;
                        else col = _pal.LcdOff2;
                    }
                    else if (fu < 0.56f)
                    {
                        col = ((lx + ly) % 2 == 0 || fu < 0.50f) ? _pal.LcdHi : _pal.Lcd;
                    }
                    else
                    {
                        float su = (fu - 0.56f) / 0.44f;
                        if (ly == 6) col = _pal.LcdDark;
                        else if (ly == 5 && (lx <= 3 || lx >= 6)) col = lx < 6 ? _pal.LcdMid : _pal.LcdDark;
                        else if (ly == 4 && (lx == 7 || lx == 9)) col = _pal.LcdDark;
                        else col = _pal.Lcd;

                        int hx = 2 + Mathf.RoundToInt(su * 3f);
                        int hy = su < 0.7f ? 4 - (su > 0.25f && su < 0.55f ? 2 : (su > 0.1f && su < 0.65f ? 1 : 0)) : 4;
                        if (lx == hx && ly == hy) col = _pal.VfxW;
                        if (su >= 0.30f && su <= 0.68f && ((lx == 5 && ly == 1) || (su < 0.52f && ly == 1 && (lx == 4 || lx == 6))))
                            col = su < 0.48f ? starGold : _pal.VfxW;
                    }
                }

                if (i == 0 && frac < 1f) col = brightRed;
                else if (frac < 1f && i == count - 1) col = _pal.VfxW;
                else if (frac < 1f && i >= frontierStart) col = frontierGold;

                PutBlock(ox + px + dxNudge, oy + py, col);
            }

            if (fu >= 0f || _revealed[16 * VoxelW + 20])
            {
                for (int tx = 18; tx <= 21; tx++)
                    PutBlock(ox + tx + dxNudge, oy + 16, _pal.Bezel);
                int sx = (fu < 0f || fu < 0.10f) ? 18 : (fu < 0.16f ? 19 : 20);
                bool isOn = fu >= 0.16f;
                Color32 nubTop = (fu >= 0.14f && fu < 0.24f) ? _pal.VfxW : (isOn ? starGold : _pal.Bumper);
                Color32 nubBot = isOn ? Hex("#FF8C24") : _pal.CartShell;
                PutBlock(ox + sx + dxNudge, oy + 16, nubTop);
                PutBlock(ox + sx + 1 + dxNudge, oy + 16, nubTop);
                PutBlock(ox + sx + dxNudge, oy + 17, nubBot);
                PutBlock(ox + sx + 1 + dxNudge, oy + 17, nubBot);

                if (enableIntroFx && fu >= 0f)
                {
                    if (fu < 0.14f)
                    {
                        PutBlock(ox + 16, oy + 17, starGold);
                        PutBlock(ox + 17, oy + 17, _pal.VfxW);
                    }
                    if (fu >= 0.16f && fu <= 0.34f)
                    {
                        float cuS = (fu - 0.16f) / 0.18f;
                        if (cuS < 0.5f)
                        {
                            PutBlock(ox + 22 + dxNudge, oy + 17, _pal.VfxW);
                            PutBlock(ox + 21 + dxNudge, oy + 18, starGold);
                            PutBlock(ox + 23 + dxNudge, oy + 17, _pal.VfxEdge);
                        }
                        else
                        {
                            PutBlock(ox + 23, oy + 18, _pal.VfxEdge);
                            PutBlock(ox + 22, oy + 19, _pal.VfxDeep);
                        }
                    }
                    if (fu >= 0.18f && fu <= 0.34f)
                    {
                        int zy = Mathf.RoundToInt(15f - ((fu - 0.18f) / 0.16f) * 8f);
                        PutBlock(ox + 21, oy + zy, _pal.VfxW);
                        if (zy + 1 <= 15) PutBlock(ox + 21, oy + zy + 1, starGold);
                        if (zy + 2 <= 15) PutBlock(ox + 21, oy + zy + 2, _pal.VfxEdge);
                    }
                    if (fu >= 0.26f && fu <= 0.44f)
                    {
                        float lu = (fu - 0.26f) / 0.18f;
                        int lx = ox + 21, ly = oy + 7;
                        PutBlock(lx, ly, _pal.VfxW);
                        Color32 cArm = lu < 0.5f ? starGold : brightRed;
                        PutBlock(lx + 1, ly, cArm); PutBlock(lx - 1, ly, cArm);
                        PutBlock(lx, ly + 1, cArm); PutBlock(lx, ly - 1, cArm);
                        if (lu > 0.2f && lu < 0.7f)
                        {
                            PutBlock(lx + 2, ly, brightRed); PutBlock(lx - 2, ly, brightRed);
                            PutBlock(lx, ly + 2, brightRed); PutBlock(lx, ly - 2, brightRed);
                        }
                    }
                }
            }
        }

        void RenderCartridgeView(float cu)
        {
            const int ox = (FrameW - VoxelD) / 2;
            const int oy = (FrameH - VoxelH) / 2;

            int dyCart = 0;
            if (cu >= 0f)
            {
                if (cu < 0.12f) dyCart = -1;
                else if (cu < 0.28f) dyCart = 1;
                else if (cu < 0.36f) dyCart = -1;
            }

            if (cu >= 0.18f && cu <= 0.86f)
            {
                float iu = (cu - 0.18f) / 0.68f;
                int dist = Mathf.RoundToInt(iu * 7f);
                int slen = Mathf.Max(1, Mathf.RoundToInt((1f - iu) * 3f));
                Color32 cShock = iu < 0.35f ? _pal.VfxW : (iu < 0.70f ? _pal.VfxEdge : _pal.VfxDeep);
                for (int k = 0; k < slen; k++)
                {
                    PutBlock(ox + 6 - dist - k, oy + 10, cShock);
                    PutBlock(ox + 17 + dist + k, oy + 10, cShock);
                }
                if (iu < 0.48f)
                {
                    int up = dist / 2;
                    PutBlock(ox + 5 - dist, oy + 9 - up, _pal.VfxGold);
                    PutBlock(ox + 18 + dist, oy + 9 - up, _pal.VfxGold);
                }
                System.Span<int> sx = stackalloc int[] { ox + 4, ox + 19, ox + 2, ox + 21 };
                System.Span<int> sy = stackalloc int[] { oy + 8, oy + 8, oy + 6, oy + 6 };
                System.Span<int> sp = stackalloc int[] { 6, 6, 5, 5 };
                for (int idx = 0; idx < 4; idx++)
                {
                    float eu = iu - idx * 0.08f;
                    if (eu > 0f && eu < 0.78f)
                    {
                        int yy = sy[idx] - Mathf.RoundToInt(eu * sp[idx]);
                        PutBlock(sx[idx], yy, eu < 0.42f ? _pal.VfxGold : _pal.VfxEdge);
                    }
                }
            }

            float band = cu >= 0f ? cu * 22f - 4f : -99f;
            bool impactFlash = cu >= 0.16f && cu <= 0.24f;
            for (int r = 0; r < VoxelH; r++)
            {
                for (int y = 0; y < VoxelD; y++)
                {
                    if (!_grid.SideMask[r * VoxelD + y])
                        continue;
                    Color32 col = _side[r * VoxelD + y];
                    if (impactFlash && EqColor(col, _pal.Rim))
                    {
                        col = _pal.VfxPale;
                    }
                    else if (cu >= 0f)
                    {
                        if (r >= 2 && r <= 7 && y >= 5 && y <= 15)
                        {
                            float d = (y - 4) + (7 - r) * 0.8f;
                            float diff = Mathf.Abs(d - band);
                            if (diff <= 1.1f) col = _pal.VfxW;
                            else if (diff <= 2.1f) col = Hex("#FFF0A8");
                        }
                        if (r >= 9 && (y == 7 || y == 9 || y == 11 || y == 13))
                        {
                            int pi = (y - 7) >> 1;
                            float pu = (cu - pi * 0.14f) / 0.24f;
                            if (pu >= 0f && pu <= 1f)
                                col = pu < 0.5f ? _pal.VfxW : _pal.VfxGold;
                        }
                    }
                    PutBlock(ox + y, oy + r + dyCart, col);
                }
            }

            if (cu >= 0.52f && cu <= 0.96f)
            {
                float suC = (cu - 0.52f) / 0.44f;
                int armC = (suC > 0.25f && suC < 0.72f) ? 2 : 1;
                DrawStar(ox + 16, oy + dyCart, armC, _pal.VfxW, armC == 2 ? _pal.VfxGold : _pal.VfxEdge);
            }
        }

        void RenderFrontBmcView(float su)
        {
            const int ox = (FrameW - VoxelW) / 2;
            const int oy = (FrameH - VoxelH) / 2;
            bool isCrt = outroStyle == OutroStyle.CrtSnap || outroStyle == OutroStyle.CrtDegauss;

            if (outroStyle == OutroStyle.StarRing && su >= 0f && su < 0.42f)
            {
                float ru = su / 0.42f;
                float rx = 16f + ru * 7.5f, ry = 6f + ru * 5.0f;
                Color32 colR = ru < 0.55f ? _pal.VfxEdge : _pal.VfxDeep;
                for (int y = 0; y < FrameH; y++)
                {
                    for (int x = 0; x < FrameW; x++)
                    {
                        float nx = (x + 0.5f - FrameW * 0.5f) / rx;
                        float ny = (y + 0.5f - FrameH * 0.5f) / ry;
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        if (d >= 0.88f && d <= 1.02f)
                            PutBlock(x, y, colR);
                    }
                }
                if (ru > 0.08f)
                {
                    int sd = Mathf.RoundToInt(ru * 5.5f);
                    Color32 colS = ru < 0.6f ? _pal.VfxPale : _pal.VfxDeep;
                    PutBlock(ox + 1 - sd, oy + 1 - sd, colS);
                    PutBlock(ox + 29 + sd, oy + 1 - sd, colS);
                    PutBlock(ox + 1 - sd, oy + 9 + sd, colS);
                    PutBlock(ox + 29 + sd, oy + 9 + sd, colS);
                }
            }
            else if (outroStyle == OutroStyle.CrtSnap && su >= 0f)
            {
                if (su < 0.28f)
                {
                    int gap = Mathf.RoundToInt((1f - su / 0.28f) * 11f);
                    Color32 colLine = gap > 2 ? _pal.VfxEdge : _pal.VfxPale;
                    for (int x = 3; x < FrameW - 3; x++)
                    {
                        PutBlock(x, oy + 5 - gap, colLine);
                        PutBlock(x, oy + 5 + gap, colLine);
                    }
                }
                if (su < 0.26f)
                {
                    int sh = su < 0.12f ? 2 : 1;
                    for (int r = 0; r < VoxelH; r++)
                    {
                        for (int x = 0; x < VoxelW; x++)
                        {
                            int idx = r * VoxelW + x;
                            if (_hasFront[idx] && EqColor(_front[idx], _pal.Rim))
                            {
                                PutBlock(ox + x - sh, oy + r, _pal.VfxEdge);
                                PutBlock(ox + x + sh, oy + r, _pal.VfxCrtR);
                            }
                        }
                    }
                }
            }
            else if (outroStyle == OutroStyle.CrtDegauss && su >= 0f && su < 0.36f)
            {
                for (int r = 0; r < VoxelH; r++)
                {
                    int wave = Mathf.RoundToInt(Mathf.Sin(r * 0.75f - su * 32f) * (su < 0.22f ? 2f : 1f));
                    for (int x = 0; x < VoxelW; x++)
                    {
                        int idx = r * VoxelW + x;
                        if (_hasFront[idx] && EqColor(_front[idx], _pal.Rim))
                        {
                            PutBlock(ox + x + wave - 1, oy + r, _pal.VfxEdge);
                            PutBlock(ox + x + wave + 1, oy + r, _pal.VfxCrtR);
                        }
                    }
                }
            }

            int dyOff = 0;
            if (outroStyle == OutroStyle.StampDrop && su >= 0f)
            {
                if (su < 0.14f) dyOff = 1;
                else if (su < 0.22f) dyOff = -1;
            }

            int crtJitX = (isCrt && su >= 0f && su < 0.22f && (Mathf.FloorToInt(su * 52f) & 1) == 1) ? 1 : 0;
            float band1 = ((su - 0.05f) / 0.62f) * (VoxelW + VoxelH + 12) - 6f;
            float band2 = band1 - 6.5f;
            bool flashAll = (su >= 0f && su < 0.08f) || (isCrt && su >= 0.28f && su <= 0.34f);

            int crtBeat = -1;
            float crtBeatU = 0f;
            if (isCrt)
            {
                if (su >= 0.43f && su < 0.57f) { crtBeat = 0; crtBeatU = (su - 0.43f) / 0.14f; }
                else if (su >= 0.59f && su < 0.73f) { crtBeat = 1; crtBeatU = (su - 0.59f) / 0.14f; }
                else if (su >= 0.75f && su < 0.96f) { crtBeat = 2; crtBeatU = (su - 0.75f) / 0.21f; }
            }

            float barX = ((su - 0.40f) / 0.50f) * (VoxelW + 8f) - 4f;
            for (int r = 0; r < VoxelH; r++)
            {
                int rowDegX = (outroStyle == OutroStyle.CrtDegauss && su >= 0f && su < 0.36f)
                    ? Mathf.RoundToInt(Mathf.Sin(r * 0.75f - su * 32f) * (su < 0.22f ? 2f : 1f))
                    : 0;
                for (int x = 0; x < VoxelW; x++)
                {
                    int idx = r * VoxelW + x;
                    if (!_hasFront[idx])
                        continue;
                    Color32 col = _front[idx];
                    bool isRim = EqColor(col, _pal.Rim);
                    Color32 outCol = col;
                    if (flashAll)
                    {
                        outCol = isRim ? _pal.VfxW : _pal.VfxPale;
                    }
                    else if (crtBeat >= 0)
                    {
                        int letter = (x < 12 || (r >= 7 && x == 12)) ? 0 : ((x < 19 || (r >= 2 && r <= 7 && x == 19)) ? 1 : 2);
                        if (letter == crtBeat)
                        {
                            if (crtBeat < 2)
                                outCol = crtBeatU < 0.5f ? (isRim ? _pal.VfxW : _pal.VfxPale) : (isRim ? _pal.VfxPale : _pal.VfxEdge);
                            else
                                outCol = crtBeatU < 0.38f ? (isRim ? _pal.VfxW : _pal.VfxPale) : (isRim ? _pal.VfxGold : _pal.VfxEdge);
                        }
                        else if (crtBeat == 2 && crtBeatU >= 0.42f && crtBeatU < 0.78f && isRim)
                        {
                            outCol = _pal.VfxPale;
                        }
                        else if (outroStyle == OutroStyle.CrtDegauss && Mathf.Abs(x - barX) <= 1.8f)
                        {
                            outCol = isRim ? _pal.VfxW : _pal.VfxEdge;
                        }
                    }
                    else if (!isCrt && su >= 0.05f && su <= 0.78f)
                    {
                        float d = x + (VoxelH - 1 - r) * 0.75f;
                        float dist1 = Mathf.Abs(d - band1);
                        float dist2 = Mathf.Abs(d - band2);
                        if (dist1 <= 1.35f) outCol = isRim ? _pal.VfxGold : _pal.VfxW;
                        else if (dist1 <= 2.65f) outCol = isRim ? _pal.VfxPale : _pal.VfxEdge;
                        else if (dist2 <= 0.9f) outCol = isRim ? _pal.VfxGold : _pal.VfxDeep;
                    }
                    PutBlock(ox + x + crtJitX + rowDegX, oy + r + dyOff, outCol);
                }
            }

            if (outroStyle == OutroStyle.StarRing && su >= 0f)
            {
                if (su >= 0.16f && su <= 0.52f)
                {
                    float u1 = (su - 0.16f) / 0.36f;
                    System.Span<int> arms1 = stackalloc int[] { 1, 3, 4, 3, 2, 1 };
                    int arm1 = arms1[Mathf.Min(5, Mathf.FloorToInt(u1 * 6f))];
                    DrawStar(ox + 2, oy, arm1, _pal.VfxW, u1 < 0.5f ? _pal.VfxGold : _pal.VfxEdge);
                }
                if (su >= 0.50f && su <= 0.92f)
                {
                    float u2 = (su - 0.50f) / 0.42f;
                    System.Span<int> arms2 = stackalloc int[] { 1, 3, 5, 4, 2, 1 };
                    int arm2 = arms2[Mathf.Min(5, Mathf.FloorToInt(u2 * 6f))];
                    DrawStar(ox + 29, oy, arm2, _pal.VfxW, u2 < 0.5f ? _pal.VfxGold : _pal.VfxPale);
                }
            }
            else if (outroStyle == OutroStyle.CrtSnap && su >= 0f)
            {
                if (su >= 0.28f && su <= 0.43f)
                {
                    float bu = (su - 0.28f) / 0.15f;
                    int lx0 = Mathf.RoundToInt(bu * 16f);
                    int lx1 = FrameW - 1 - Mathf.RoundToInt(bu * 16f);
                    Color32 cb = bu < 0.5f ? _pal.VfxW : _pal.VfxEdge;
                    for (int k = 0; k < 4; k++)
                    {
                        PutBlock(lx0 + k, oy + 5, cb);
                        PutBlock(lx1 - k, oy + 5, cb);
                    }
                }
                // Sequential B -> M -> C CRT scan reticle sparks & progressive corner locks
                if (su >= 0.43f && su < 0.96f)
                {
                    Color32 cL = su < 0.52f ? _pal.VfxW : _pal.VfxEdge;
                    PutBlock(ox - 2, oy - 2, cL);
                    PutBlock(ox - 2, oy + VoxelH + 1, cL);
                    if (su < 0.54f)
                    {
                        PutBlock(ox + 5, oy - 2, _pal.VfxW);
                        PutBlock(ox + 5, oy + VoxelH + 1, _pal.VfxPale);
                    }
                }
                if (su >= 0.59f && su < 0.96f)
                {
                    Color32 cM = su < 0.68f ? _pal.VfxW : _pal.VfxPale;
                    if (su < 0.72f)
                    {
                        PutBlock(ox + 15, oy - 2, cM);
                        PutBlock(ox + 15, oy + VoxelH + 1, cM);
                    }
                }
                if (su >= 0.75f && su < 0.96f)
                {
                    Color32 cR = su < 0.84f ? _pal.VfxGold : (su > 0.90f ? _pal.VfxDeep : _pal.VfxEdge);
                    PutBlock(ox + VoxelW + 1, oy - 2, cR);
                    PutBlock(ox + VoxelW + 1, oy + VoxelH + 1, cR);
                    if (su < 0.88f)
                    {
                        PutBlock(ox + 24, oy - 2, _pal.VfxGold);
                        PutBlock(ox + 24, oy + VoxelH + 1, _pal.VfxPale);
                    }
                }
            }
            else if (outroStyle == OutroStyle.CrtDegauss && su >= 0f)
            {
                if (su >= 0.28f && su <= 0.45f)
                {
                    float uD = (su - 0.28f) / 0.17f;
                    Color32 cF = uD < 0.5f ? _pal.VfxW : _pal.VfxEdge;
                    for (int x = ox - 2; x <= ox + VoxelW + 1; x++)
                    {
                        if ((x & 1) == 0 || uD < 0.4f)
                        {
                            PutBlock(x, oy - 2, cF);
                            PutBlock(x, oy + VoxelH + 1, cF);
                        }
                    }
                    for (int y = oy - 1; y <= oy + VoxelH; y++)
                    {
                        PutBlock(ox - 3, y, cF);
                        PutBlock(ox + VoxelW + 2, y, cF);
                    }
                }
                if (su >= 0.43f && su < 0.95f)
                {
                    Color32 cg = su >= 0.75f ? _pal.VfxGold : _pal.VfxEdge;
                    PutBlock(ox - 3, oy - 2, cg);
                    PutBlock(ox + VoxelW + 2, oy - 2, cg);
                    PutBlock(ox - 3, oy + VoxelH + 1, cg);
                    PutBlock(ox + VoxelW + 2, oy + VoxelH + 1, cg);
                }
            }
            else if (outroStyle == OutroStyle.StampDrop && su >= 0f)
            {
                if (su >= 0.08f && su <= 0.68f)
                {
                    float u = (su - 0.08f) / 0.60f;
                    int dist = Mathf.RoundToInt(u * 8f);
                    int slen = Mathf.Max(1, Mathf.RoundToInt((1f - u) * 4f));
                    Color32 cs = u < 0.4f ? _pal.VfxPale : (u < 0.75f ? _pal.VfxEdge : _pal.VfxDeep);
                    for (int k = 0; k < slen; k++)
                    {
                        PutBlock(ox - dist - k, oy + 10, cs);
                        PutBlock(ox + VoxelW - 1 + dist + k, oy + 10, cs);
                    }
                    if (u < 0.45f)
                    {
                        PutBlock(ox - dist + 1, oy + 9 - dist / 3, _pal.VfxGold);
                        PutBlock(ox + VoxelW + dist - 2, oy + 9 - dist / 3, _pal.VfxGold);
                    }
                }
                if (su >= 0.14f && su <= 0.90f)
                {
                    float pu = (su - 0.14f) / 0.76f;
                    System.Span<int> ex = stackalloc int[] { ox + 4, ox + 14, ox + 22, ox + 27, ox + 9 };
                    System.Span<int> ey = stackalloc int[] { oy, oy + 2, oy, oy + 1, oy + 1 };
                    System.Span<int> sp = stackalloc int[] { 7, 9, 6, 8, 5 };
                    for (int idx = 0; idx < 5; idx++)
                    {
                        float eu = pu - idx * 0.06f;
                        if (eu > 0f && eu < 0.8f)
                        {
                            int yy = ey[idx] - Mathf.RoundToInt(eu * sp[idx]);
                            Color32 ec = eu < 0.4f ? _pal.VfxGold : (eu < 0.65f ? _pal.VfxEdge : _pal.VfxDeep);
                            PutBlock(ex[idx] + ((idx % 2) * 2 - 1) * (eu > 0.3f ? 1 : 0), yy, ec);
                        }
                    }
                }
            }
            else if (outroStyle == OutroStyle.ArcadeFirework && su >= 0f)
            {
                System.Span<float> t0 = stackalloc float[] { 0.16f, 0.36f, 0.52f };
                System.Span<float> t1 = stackalloc float[] { 0.56f, 0.74f, 0.92f };
                System.Span<int> bx = stackalloc int[] { ox + 5, ox + 26, ox + 15 };
                System.Span<int> by = stackalloc int[] { oy - 3, oy - 2, oy + 13 };
                System.Span<Color32> c1 = stackalloc Color32[] { _pal.VfxGold, _pal.VfxPale, _pal.VfxGold };
                System.Span<Color32> c2 = stackalloc Color32[] { _pal.VfxPale, _pal.VfxEdge, _pal.VfxDeep };
                for (int i = 0; i < 3; i++)
                {
                    if (su < t0[i] || su > t1[i])
                        continue;
                    float bu = (su - t0[i]) / (t1[i] - t0[i]);
                    if (bu < 0.24f)
                    {
                        PutBlock(bx[i], by[i], _pal.VfxW);
                    }
                    else if (bu < 0.65f)
                    {
                        int r = bu < 0.42f ? 1 : 2;
                        PutBlock(bx[i] + r, by[i], c1[i]); PutBlock(bx[i] - r, by[i], c1[i]);
                        PutBlock(bx[i], by[i] + r, c1[i]); PutBlock(bx[i], by[i] - r, c1[i]);
                        if (r == 2)
                        {
                            PutBlock(bx[i] + 1, by[i] + 1, c2[i]); PutBlock(bx[i] - 1, by[i] + 1, c2[i]);
                            PutBlock(bx[i] + 1, by[i] - 1, c2[i]); PutBlock(bx[i] - 1, by[i] - 1, c2[i]);
                        }
                    }
                    else
                    {
                        PutBlock(bx[i] + 3, by[i], _pal.VfxDeep); PutBlock(bx[i] - 3, by[i], _pal.VfxDeep);
                        PutBlock(bx[i], by[i] + 3, _pal.VfxDeep); PutBlock(bx[i], by[i] - 3, _pal.VfxDeep);
                        PutBlock(bx[i] + 2, by[i] + 2, _pal.VfxDeep); PutBlock(bx[i] - 2, by[i] + 2, _pal.VfxDeep);
                        PutBlock(bx[i] + 2, by[i] - 2, _pal.VfxDeep); PutBlock(bx[i] - 2, by[i] - 2, _pal.VfxDeep);
                    }
                }
            }
        }

        void RenderVoxelDda(float pitchDeg, float yawDeg)
        {
            VoxelDdaRenderer.Render(_grid, _canvas, pitchDeg, yawDeg, new VoxelDdaRenderer.RenderOptions
            {
                ReplaceBevelRim = true,
                RimMatch = _pal.Rim,
                BevelRim = _pal.BevelRim
            });
        }
    }
}
