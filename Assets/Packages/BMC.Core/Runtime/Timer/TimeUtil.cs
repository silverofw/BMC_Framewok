using System;

namespace BMC.Core
{
    /// <summary>時間相關的純函式工具（ticks 換算、時間差字串、是否到期）。</summary>
    public static class TimeUtil
    {
        public const long TICK_TO_SEC = TimeSpan.TicksPerSecond;

        public static DateTime Now => DateTime.Now;
        public static long Ticks => DateTime.Now.Ticks;
        public static long UtcNowTicks => DateTime.UtcNow.Ticks;

        public static DateTime TickToDateTime(long ticks) => new DateTime(ticks);
        public static long AddSec(long ticks, long seconds) => ticks + (seconds * TICK_TO_SEC);
        public static long DeltaSec(long ticks, long ticks2) => (ticks - ticks2) / TICK_TO_SEC;

        public static string Format(long ticks, string format = "yyyy-MM-dd HH:mm:ss.ff")
            => new DateTime(ticks).ToString(format);

        /// <summary>兩個時間點的差，格式「[天 ]時:分:秒:毫秒」。</summary>
        public static string FormatDifference(long startTicks, long endTicks)
            => FormatSpan(Math.Abs(endTicks - startTicks));

        /// <summary>時間長度字串，格式「[天 ]時:分:秒:毫秒」。</summary>
        public static string FormatSpan(long spanTicks)
        {
            TimeSpan t = TimeSpan.FromTicks(spanTicks);
            string days = t.Days > 0 ? $"{t.Days.ToString()} " : "";
            return $"{days}{t.Hours.ToString("00")}:{t.Minutes.ToString("00")}:{t.Seconds.ToString("00")}:{t.Milliseconds.ToString("00")}";
        }

        /// <summary>從 startTicks（UTC）起算經過 seconds 秒的進度，0～1。</summary>
        public static float ElapsedRatio(long startTicks, long seconds)
            => Math.Min(1f, (float)(UtcNowTicks - startTicks) / (seconds * TICK_TO_SEC));

        /// <summary>從 startTicks（UTC）起算是否已過 seconds 秒；overTicks 為超過的量（未到為負）。</summary>
        public static bool IsElapsed(long startTicks, int seconds, out long overTicks)
        {
            overTicks = UtcNowTicks - AddSec(startTicks, seconds);
            return overTicks >= 0;
        }
    }
}
