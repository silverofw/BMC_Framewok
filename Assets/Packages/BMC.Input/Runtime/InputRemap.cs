using System;
using System.Collections.Generic;

namespace BMC
{
    /// <summary>
    /// 玩家自訂的按鍵交換：實體鍵 → 邏輯鍵。
    /// 存檔字串由消費端注入（<see cref="LoadRaw"/>／<see cref="PersistRaw"/>），框架不認遊戲存檔鍵。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class InputRemap
    {
        public static readonly InputButton[] Swappable =
        {
            InputButton.A, InputButton.B, InputButton.X, InputButton.Y,
            InputButton.ShoulderL, InputButton.ShoulderR, InputButton.TriggerL, InputButton.TriggerR,
            InputButton.StickPressL, InputButton.StickPressR,
        };

        /// <summary>讀取存檔字串（例 "A=B,B=A"）。未注入時視為空。</summary>
        public static Func<string> LoadRaw;

        /// <summary>寫回存檔字串並落地。未注入時只改記憶體表。</summary>
        public static Action<string> PersistRaw;

        static readonly Dictionary<InputButton, InputButton> map = new();
        static bool loaded;

        public static event Action Changed;

        public static bool IsSwappable(InputButton button) => Array.IndexOf(Swappable, button) >= 0;

        public static InputButton ToLogical(InputButton physical)
        {
            Ensure();
            return map.TryGetValue(physical, out var logical) ? logical : physical;
        }

        public static InputButton ToPhysical(InputButton logical)
        {
            Ensure();
            foreach (var kv in map)
                if (kv.Value == logical)
                    return kv.Key;
            return logical;
        }

        public static bool IsDefault
        {
            get { Ensure(); return map.Count == 0; }
        }

        public static bool Swap(InputButton a, InputButton b)
        {
            if (!IsSwappable(a) || !IsSwappable(b))
                return false;
            if (a == b)
                return true;

            Ensure();
            var la = ToLogical(a);
            var lb = ToLogical(b);
            Set(a, lb);
            Set(b, la);
            Persist();
            Changed?.Invoke();
            return true;
        }

        public static void Reload()
        {
            loaded = false;
            Ensure();
            Changed?.Invoke();
        }

        public static void Reset()
        {
            Ensure();
            if (map.Count == 0)
                return;
            map.Clear();
            Persist();
            Changed?.Invoke();
        }

        static void Set(InputButton physical, InputButton logical)
        {
            if (physical == logical)
                map.Remove(physical);
            else
                map[physical] = logical;
        }

        static void Ensure()
        {
            if (loaded)
                return;
            loaded = true;
            map.Clear();

            var raw = LoadRaw?.Invoke();
            if (string.IsNullOrEmpty(raw))
                return;

            foreach (var pair in raw.Split(','))
            {
                var kv = pair.Split('=');
                if (kv.Length != 2)
                    continue;
                if (Enum.TryParse(kv[0], out InputButton p) && Enum.TryParse(kv[1], out InputButton l)
                    && IsSwappable(p) && IsSwappable(l))
                    Set(p, l);
            }
        }

        static void Persist()
        {
            var parts = new List<string>(map.Count);
            foreach (var kv in map)
                parts.Add($"{kv.Key}={kv.Value}");
            parts.Sort(StringComparer.Ordinal);
            PersistRaw?.Invoke(string.Join(",", parts));
        }
    }
}
