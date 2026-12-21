using System;
using System.Collections.Generic;

namespace BMC.Core
{
    /// <summary>
    /// 以 int 為 key 的數值包。值為 0 視同不存在（不佔空間、讀到 0）。
    /// 值直接存在 Dictionary&lt;int, long&gt; 裡，讀寫都不配置記憶體；
    /// enum 版本的多載不裝箱。
    /// </summary>
    public class ValueBag
    {
        private readonly Dictionary<int, long> values = new();

        /// <summary>單一數值改變：index、舊值、新值。</summary>
        public event Action<int, long, long> Changed;

        /// <summary>整包被 Load 或 Clear 換掉；這時不會逐筆發 Changed。</summary>
        public event Action Reloaded;

        /// <summary>每次內容改變就 +1。UI 或存檔可以比對版本號判斷要不要更新，不必訂閱事件。</summary>
        public int Version { get; private set; }

        public int Count => values.Count;

        /// <summary>唯讀檢視，用來列舉或查詢。</summary>
        public IReadOnlyDictionary<int, long> Values => values;

        /// <summary>讓 foreach (var kv in bag) 直接列舉，不配置記憶體。</summary>
        public Dictionary<int, long>.Enumerator GetEnumerator() => values.GetEnumerator();

        // =======================================================
        // 讀
        // =======================================================

        /// <summary>沒資料給 0。</summary>
        public long GetV(int index) => values.TryGetValue(index, out var v) ? v : 0;

        public bool GetB(int index) => GetV(index) == 1;

        public bool Has(int index) => values.ContainsKey(index);

        public long GetV<TEnum>(TEnum index) where TEnum : unmanaged, Enum => GetV(EnumId<TEnum>.Of(index));
        public bool GetB<TEnum>(TEnum index) where TEnum : unmanaged, Enum => GetB(EnumId<TEnum>.Of(index));
        public bool Has<TEnum>(TEnum index) where TEnum : unmanaged, Enum => Has(EnumId<TEnum>.Of(index));

        // =======================================================
        // 寫
        // =======================================================

        /// <summary>設定數值；設成 0 會移除這一筆。</summary>
        public void SetV(int index, long value)
        {
            values.TryGetValue(index, out var old);
            if (old != value) Apply(index, old, value);
        }

        public void SetB(int index, bool on) => SetV(index, on ? 1 : 0);

        /// <summary>累加；加完是 0 會移除這一筆。</summary>
        public void Add(int index, long delta)
        {
            if (delta == 0) return;
            values.TryGetValue(index, out var old);
            Apply(index, old, old + delta);
        }

        public void SetV<TEnum>(TEnum index, long value) where TEnum : unmanaged, Enum => SetV(EnumId<TEnum>.Of(index), value);
        public void SetB<TEnum>(TEnum index, bool on) where TEnum : unmanaged, Enum => SetB(EnumId<TEnum>.Of(index), on);
        public void Add<TEnum>(TEnum index, long delta) where TEnum : unmanaged, Enum => Add(EnumId<TEnum>.Of(index), delta);

        public void Clear()
        {
            values.Clear();
            Version++;
            Reloaded?.Invoke();
        }

        private void Apply(int index, long old, long value)
        {
            if (value == 0) values.Remove(index);
            else values[index] = value;
            Version++;
            Changed?.Invoke(index, old, value);
        }

        // =======================================================
        // 存讀檔
        // =======================================================

        /// <summary>
        /// 寫進存檔用的字典，例如 protobuf 的 map&lt;int32, int64&gt;（MapField 實作 IDictionary）。
        /// 會先清空 target。
        /// </summary>
        public void SaveTo(IDictionary<int, long> target)
        {
            target.Clear();
            foreach (var kv in values)
            {
                target[kv.Key] = kv.Value;
            }
        }

        /// <summary>從存檔整包換掉；null 視為空，值為 0 的略過，重複的 key 以後面為準。</summary>
        public void Load(IEnumerable<KeyValuePair<int, long>> source)
        {
            values.Clear();
            if (source != null)
            {
                foreach (var kv in source)
                {
                    if (kv.Value != 0) values[kv.Key] = kv.Value;
                }
            }
            Version++;
            Reloaded?.Invoke();
        }

        // =======================================================
        // 舊介面
        // =======================================================

        [Obsolete("改用 SaveTo(IDictionary<int, long>)，存檔直接用 map<int32, int64>。")]
        public List<ValueInst> getValues()
        {
            var list = new List<ValueInst>(values.Count);
            foreach (var kv in values)
            {
                list.Add(new ValueInst(kv.Key, kv.Value));
            }
            return list;
        }

        [Obsolete("改用 Load(IEnumerable<KeyValuePair<int, long>>)。舊存檔可先用這個讀進來，再用 SaveTo 存成新格式。")]
        public void loadValues(List<ValueInst> list)
        {
            values.Clear();
            if (list != null)
            {
                foreach (var inst in list)
                {
                    // 同一個 index 出現兩次時以後面那筆為準
                    if (inst == null) continue;
                    if (inst.value != 0) values[inst.index] = inst.value;
                    else values.Remove(inst.index);
                }
            }
            Version++;
            Reloaded?.Invoke();
        }

        [Obsolete("這個多載會把 enum 裝箱成 System.ValueType；直接傳 enum 會走不裝箱的泛型版本。")]
        public long GetV(ValueType valueType) => GetV(Convert.ToInt32(valueType));

        [Obsolete("這個多載會把 enum 裝箱成 System.ValueType；直接傳 enum 會走不裝箱的泛型版本。")]
        public void SetV(ValueType valueType, long value) => SetV(Convert.ToInt32(valueType), value);
    }
}
