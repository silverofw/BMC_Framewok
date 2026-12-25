using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 介面演出用的小時間軸：排好「第幾秒做什麼」，走真實時間，遊戲暫停照演。
    /// <see cref="Skip"/> 直接跳到演完：排好的每一件都會做到最後的樣子，不會少做。
    /// 裝飾（<see cref="Extra"/>、<see cref="Loop(float, float, Action{int})"/>）不算在「演完」裡，跳過之後照樣播。
    /// 宿主離開畫面就停，不在背景跑。
    /// </summary>
    public sealed class UiTimeline
    {
        sealed class Track
        {
            public float Start, Length;
            public Action<float> Step;
            public bool Done;
        }

        sealed class Cycle
        {
            public float Start;
            public Func<float> Every;
            public Action<int> Step;
            public int Shown = -1;
        }

        readonly List<Track> tracks = new();
        readonly List<Cycle> cycles = new();
        readonly IVisualElementScheduledItem ticker;
        float last = -1f;

        /// <summary>現在演到第幾秒。</summary>
        public float Now { get; private set; }

        /// <summary>主要內容什麼時候演完。</summary>
        public float End { get; private set; }

        public bool Finished => Now >= End;

        /// <param name="host">掛在哪個元素上跑；null 就不自己走，由呼叫端給 <see cref="Advance"/>。</param>
        public UiTimeline(VisualElement host)
        {
            ticker = host?.schedule.Execute(Tick).Every(16);
        }

        /// <summary>第 <paramref name="time"/> 秒做一次。</summary>
        public void At(float time, Action action) => Run(time, 0f, _ => action());

        /// <summary>從第 <paramref name="time"/> 秒起演 <paramref name="length"/> 秒，每次給 0～1 的進度；最後一定給到 1。</summary>
        public void Run(float time, float length, Action<float> step)
        {
            tracks.Add(new Track { Start = time, Length = length, Step = step });
            End = Mathf.Max(End, time + length);
        }

        /// <summary>裝飾：從現在起過 <paramref name="delay"/> 秒開始演，不影響 <see cref="End"/>。</summary>
        public void Extra(float delay, float length, Action<float> step)
            => tracks.Add(new Track { Start = Now + delay, Length = length, Step = step });

        /// <summary>一直輪流：從第 <paramref name="time"/> 秒起，每 <paramref name="every"/> 秒換下一格（0、1、2…）。</summary>
        /// <returns>叫一次就停掉這一個。</returns>
        public Action Loop(float time, float every, Action<int> step) => Loop(time, () => every, step);

        /// <summary>同上，間隔每次重問；回正無限大＝停在第 0 格。</summary>
        public Action Loop(float time, Func<float> every, Action<int> step)
        {
            var one = new Cycle { Start = time, Every = every, Step = step };
            cycles.Add(one);
            return () => cycles.Remove(one);
        }

        /// <summary>跳到主要內容演完。已經演完就回 false。</summary>
        public bool Skip()
        {
            if (Finished)
                return false;
            Now = End;
            Play();
            return true;
        }

        public void Stop()
        {
            ticker?.Pause();
            tracks.Clear();
            cycles.Clear();
        }

        /// <summary>往前走幾秒。</summary>
        public void Advance(float seconds)
        {
            Now += seconds;
            Play();
        }

        void Tick()
        {
            float real = Time.realtimeSinceStartup;
            float step = last < 0f ? 0f : real - last;
            last = real;
            Advance(step);
        }

        void Play()
        {
            // 演的途中可能再加新的（碎片），所以用索引走、最後才清
            for (int i = 0; i < tracks.Count; i++)
            {
                var one = tracks[i];
                if (one.Done || Now < one.Start)
                    continue;
                float t = one.Length <= 0f ? 1f : Mathf.Clamp01((Now - one.Start) / one.Length);
                one.Done = t >= 1f;
                one.Step(t);
            }
            tracks.RemoveAll(one => one.Done);
            for (int i = 0; i < cycles.Count; i++)
            {
                var one = cycles[i];
                if (Now < one.Start)
                    continue;
                float every = one.Every();
                int frame = float.IsInfinity(every) || every <= 0f ? 0 : Mathf.FloorToInt((Now - one.Start) / every);
                if (frame == one.Shown)
                    continue;
                one.Shown = frame;
                one.Step(frame);
            }
        }
    }
}
