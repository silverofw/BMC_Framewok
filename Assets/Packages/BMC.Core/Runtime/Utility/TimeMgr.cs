using System;
using UnityEngine;

namespace BMC.Core
{
    /// <summary>
    /// 計時與時間字串工具。遊戲幀／縮放由 <see cref="ScaleProvider"/> 注入（預設 1）。
    /// </summary>
    public class TimeMgr : MonoBehaviour
    {
        public static TimeMgr Instance;
        // TimerHandler 不是可序列化型別，Unity 本來就不會存它；標明 NonSerialized 免得編譯器每次警告。
        [NonSerialized] public TimerHandler timeHandler = new();

        /// <summary>回傳目前時間倍率（遊戲可設成 () =&gt; Game.Scale）。</summary>
        public static Func<int> ScaleProvider = () => 1;

        /// <summary>回傳已跑幀數；未設時 GetGameTimeStr 用 realtime。</summary>
        public static Func<int> FrameProvider;

        public string GetGameTimeStr
        {
            get
            {
                float total = FrameProvider != null
                    ? FrameProvider() * Time.fixedDeltaTime
                    : Time.realtimeSinceStartup;
                return $"{(int)(total / 60 / 60 % 60):00}:{(int)(total / 60 % 60):00}:{(int)(total % 60):00}:{((total - (int)total) * 100):00}";
            }
        }

        public static void Init()
        {
            if (Instance != null)
                return;
            GameObject go = new GameObject("[TimeMgr]");
            Instance = go.AddComponent<TimeMgr>();
            DontDestroyOnLoad(go);
        }

        void FixedUpdate()
        {
            timeHandler.Tick(ScaleProvider != null ? ScaleProvider() : 1);
        }

        public static long UtcNowTicks() => DateTime.UtcNow.Ticks;

        public static string getTime(long ticks, string format = "yyyy-MM-dd HH:mm:ss.ff")
            => new DateTime(ticks).ToString(format);

        public static string GetTimeDifference(long startTicks, long endTicks)
            => FormatTimeDifference(Math.Abs(endTicks - startTicks));

        public static float GetDeltaTimeRatio(long startTicks, long deltaSeconds)
            => Math.Min(1, (float)(UtcNowTicks() - startTicks) / TimeSpan.FromSeconds(deltaSeconds).Ticks);

        public static string FormatTimeDifference(long timeSpanTicks)
        {
            TimeSpan timeSpan = TimeSpan.FromTicks(timeSpanTicks);
            string formattedTime = "";
            formattedTime += (timeSpan.Days > 0) ? $"{timeSpan.Days} " : "";
            formattedTime += $"{timeSpan.Hours:00}:{timeSpan.Minutes:00}:{timeSpan.Seconds:00}:{timeSpan.Milliseconds:00}";
            return formattedTime;
        }

        public static bool IsTimeElapsed(long startTicks, int intervalSeconds, out long timeSpanTicks)
        {
            long currentTicks = UtcNowTicks();
            long targetTicks = startTicks + TimeSpan.FromSeconds(intervalSeconds).Ticks;
            timeSpanTicks = currentTicks - targetTicks;
            return currentTicks >= targetTicks;
        }

        public static long TargetTicks(long startTicks, int intervalSeconds)
            => startTicks + TimeSpan.FromSeconds(intervalSeconds).Ticks;
    }
}
