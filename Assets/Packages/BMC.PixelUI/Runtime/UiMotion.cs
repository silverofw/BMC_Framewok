using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>玩家選的介面動效。</summary>
    public enum UiMotionMode
    {
        /// <summary>照 <see cref="UiMotion"/> 寫的長度。</summary>
        Standard,
        /// <summary>每個動作花兩倍時間。</summary>
        Slow,
        /// <summary>不晃不跳，數字直接到位；游標與角色的 IDLE 照播。</summary>
        Reduced,
    }

    /// <summary>
    /// 介面動效的長度與每一格的樣子，全部集中在這裡；面板用 <see cref="UiMotionPlayer"/> 播，不自己寫秒數。
    /// 位移只用 2 點的倍數，逐格跳，不做連續漸變。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class UiMotion
    {
        // ---- 長度（秒，標準速度） ----
        public const float Open = 0.12f;
        public const float Cell = 0.15f, CellGap = 0.06f;
        public const float Cursor = 0.3f;
        public const float Press = 0.08f;
        public const float Page = 0.1f;
        public const float Deny = 0.15f;
        /// <summary>停著的角色每格多久。照遊戲原速，不跟玩家選的快慢走。</summary>
        public const float Idle = 0.16f;
        /// <summary>停著的圖上下動，多久換一次。</summary>
        public const float Bob = 0.4f;
        public const float Count = 0.4f, CountFlash = 0.15f;
        public const float Got = 0.2f;
        public const float Stamp = 0.13f, Bits = 0.45f;

        /// <summary>一次最多演前幾件，其餘直接出現。</summary>
        public const int MaxCells = 8;
        /// <summary>兩次換頁隔不到這麼久＝按住連翻，不播換頁動作。</summary>
        public const float PageRepeat = 0.25f;

        /// <summary>專案接玩家的設定進來；沒接就是標準。每次都問，換存檔或改設定馬上生效。</summary>
        public static Func<UiMotionMode> Source;

        public static UiMotionMode Mode => Source?.Invoke() ?? UiMotionMode.Standard;

        /// <summary>長度乘幾倍；0＝不演，直接到最後的樣子。</summary>
        public static float ScaleOf(UiMotionMode mode) => mode switch
        {
            UiMotionMode.Slow => 2f,
            UiMotionMode.Reduced => 0f,
            _ => 1f,
        };

        /// <summary>停著時換圖的間隔；減少時是正無限大（停在第一格）。</summary>
        public static float PeriodOf(UiMotionMode mode, float seconds)
            => mode == UiMotionMode.Reduced ? float.PositiveInfinity : seconds * ScaleOf(mode);

        /// <summary>游標換一次幾毫秒。游標是在指出選到哪裡，減少時也照播。</summary>
        public static long CursorMs => (long)(Cursor * 1000f) * (Mode == UiMotionMode.Slow ? 2 : 1);

        /// <summary>
        /// 停著的圖輪流加上、拿掉一個 class（通常是往下 2 點）。跟著元素走：離開畫面就停，不用另外關。
        /// 玩家選「減少」時停在原位，「慢一點」時隔兩倍久；改了設定馬上生效。
        /// </summary>
        /// <param name="late">比別的慢幾秒換，好幾隻排在一起時才不會整齊劃一。</param>
        public static void Swing(VisualElement el, string downClass, float late = 0f)
        {
            int n = 0;
            el.schedule.Execute(() => el.EnableInClassList(downClass, SwingDown(Mode, ++n))).Every((long)((Bob + late) * 1000f));
        }

        /// <summary>第 <paramref name="n"/> 次輪到時要不要在下面。</summary>
        public static bool SwingDown(UiMotionMode mode, int n)
            => mode != UiMotionMode.Reduced && n / (int)ScaleOf(mode) % 2 == 1;

        // ---- 每一格的樣子；t 是 0～1 的進度 ----

        /// <summary>進位到 2 點格。</summary>
        public static int Even(float value) => Mathf.RoundToInt(value / 2f) * 2;

        static T Pick<T>(T[] frames, float t) => frames[Mathf.Clamp((int)(t * frames.Length), 0, frames.Length - 1)];

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly float[] openShare = { 0.2f, 0.5f, 0.8f, 1f };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly int[] denyX = { 2, -2, 2, 0 }, gotY = { -2, -4, -4, -2 }, shakeX = { 4, -4, 2 };

        /// <summary>打開到一半時，上下各還要收掉幾點。</summary>
        public static int OpenCut(float height, float t) => t >= 1f ? 0 : Even(height * (1f - Pick(openShare, t)) / 2f);

        public static int DenyX(float t) => t >= 1f ? 0 : Pick(denyX, t);

        public static int GotY(float t) => t >= 1f ? 0 : Pick(gotY, t);

        /// <summary>紅、原色、紅，最後回原色。</summary>
        public static bool FlashOn(float t) => t < 1f && (int)(t * 3f) != 1;

        /// <summary>印章放大幾倍。只用整數倍，像素不變形。</summary>
        public static int StampScale(float t) => t >= 1f ? 1 : t < 0.5f ? 3 : 2;

        public static int ShakeX(float t) => t < 0.25f ? Pick(shakeX, t * 4f) : 0;

        /// <summary>數字跑八格，最後一定等於 <paramref name="to"/>。</summary>
        public static long CountAt(long from, long to, float t)
            => t >= 1f ? to : from + (long)Math.Round((to - from) * (double)((int)(t * 8f) / 8f));
    }
}
