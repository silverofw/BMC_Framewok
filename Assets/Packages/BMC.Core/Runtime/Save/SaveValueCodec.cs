using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Collections.LowLevel.Unsafe;

namespace BMC.Core
{
    /// <summary>
    /// SaveMgr.Get／Set 的字串轉換。常用型別（int、long、float、double、bool、string、DateTime、enum）
    /// 直接用 typeof 比對＋UnsafeUtility.As 轉，不經過 object，所以不裝箱；其他型別才走 Convert.ChangeType。
    /// 存檔字串格式與舊版完全相同（enum 存名稱、bool 存 0／1、DateTime 存 Ticks、數字用 InvariantCulture）。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class SaveValueCodec
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const NumberStyles FloatStyle = NumberStyles.Float | NumberStyles.AllowThousands;

        /// <summary>能用快速路徑讀就回 true；回 false 代表型別不在清單內，呼叫端改走一般轉換。</summary>
        public static bool TryRead<T>(string text, T fallback, out T result)
        {
            if (typeof(T) == typeof(int))
            {
                int v = int.TryParse(text, NumberStyles.Integer, Inv, out var p) ? p : UnsafeUtility.As<T, int>(ref fallback);
                result = UnsafeUtility.As<int, T>(ref v); return true;
            }
            if (typeof(T) == typeof(long))
            {
                long v = long.TryParse(text, NumberStyles.Integer, Inv, out var p) ? p : UnsafeUtility.As<T, long>(ref fallback);
                result = UnsafeUtility.As<long, T>(ref v); return true;
            }
            if (typeof(T) == typeof(float))
            {
                float v = float.TryParse(text, FloatStyle, Inv, out var p) ? p : UnsafeUtility.As<T, float>(ref fallback);
                result = UnsafeUtility.As<float, T>(ref v); return true;
            }
            if (typeof(T) == typeof(double))
            {
                double v = double.TryParse(text, FloatStyle, Inv, out var p) ? p : UnsafeUtility.As<T, double>(ref fallback);
                result = UnsafeUtility.As<double, T>(ref v); return true;
            }
            if (typeof(T) == typeof(bool))
            {
                bool v = text == "1";
                result = UnsafeUtility.As<bool, T>(ref v); return true;
            }
            if (typeof(T) == typeof(string))
            {
                string v = text;
                result = UnsafeUtility.As<string, T>(ref v); return true;
            }
            if (typeof(T) == typeof(DateTime))
            {
                // 跟舊版一樣：Ticks 解析失敗回 DateTime.MinValue
                DateTime v = long.TryParse(text, NumberStyles.Integer, Inv, out var ticks) ? new DateTime(ticks) : DateTime.MinValue;
                result = UnsafeUtility.As<DateTime, T>(ref v); return true;
            }
            if (EnumNames<T>.IsEnum && EnumNames<T>.ByName.TryGetValue(text, out long raw))
            {
                result = EnumNames<T>.FromRaw(raw); return true;
            }
            result = default;
            return false;
        }

        /// <summary>能用快速路徑寫就回 true 並給出字串。</summary>
        public static bool TryWrite<T>(T value, out string text)
        {
            if (typeof(T) == typeof(int)) { text = UnsafeUtility.As<T, int>(ref value).ToString(Inv); return true; }
            if (typeof(T) == typeof(long)) { text = UnsafeUtility.As<T, long>(ref value).ToString(Inv); return true; }
            if (typeof(T) == typeof(float)) { text = UnsafeUtility.As<T, float>(ref value).ToString(null, Inv); return true; }
            if (typeof(T) == typeof(double)) { text = UnsafeUtility.As<T, double>(ref value).ToString(null, Inv); return true; }
            if (typeof(T) == typeof(bool)) { text = UnsafeUtility.As<T, bool>(ref value) ? "1" : "0"; return true; }
            if (typeof(T) == typeof(DateTime)) { text = UnsafeUtility.As<T, DateTime>(ref value).Ticks.ToString(Inv); return true; }
            if (EnumNames<T>.IsEnum && EnumNames<T>.ByValue.TryGetValue(EnumNames<T>.ToRaw(value), out text)) return true;
            text = null;
            return false;
        }

        /// <summary>
        /// 每個 enum 型別第一次用到時建一次「名稱 ↔ 數值」表。組合旗標（"A, B"）或表裡沒有的值不在表內，
        /// 交給呼叫端的 Enum.Parse／ToString 處理，結果與舊版相同。
        /// </summary>
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static class EnumNames<T>
        {
            public static readonly bool IsEnum = typeof(T).IsEnum;
            public static readonly Dictionary<string, long> ByName;
            public static readonly Dictionary<long, string> ByValue;
            static readonly TypeCode Code;

            static EnumNames()
            {
                if (!IsEnum) return;
                Code = Type.GetTypeCode(typeof(T));
                string[] names = Enum.GetNames(typeof(T));
                Array values = Enum.GetValues(typeof(T));
                ByName = new Dictionary<string, long>(names.Length, StringComparer.Ordinal);
                ByValue = new Dictionary<long, string>(names.Length);
                for (int i = 0; i < names.Length; i++)
                {
                    T v = (T)values.GetValue(i);
                    long raw = ToRaw(v);
                    ByName[names[i]] = raw;
                    // 同值多名時，名稱以 Enum.ToString 的結果為準，確保寫出的字串跟舊版一樣
                    if (!ByValue.ContainsKey(raw)) ByValue[raw] = v.ToString();
                }
            }

            public static long ToRaw(T value)
            {
                switch (Code)
                {
                    case TypeCode.Byte: return UnsafeUtility.As<T, byte>(ref value);
                    case TypeCode.SByte: return UnsafeUtility.As<T, sbyte>(ref value);
                    case TypeCode.Int16: return UnsafeUtility.As<T, short>(ref value);
                    case TypeCode.UInt16: return UnsafeUtility.As<T, ushort>(ref value);
                    case TypeCode.UInt32: return UnsafeUtility.As<T, uint>(ref value);
                    case TypeCode.Int64: return UnsafeUtility.As<T, long>(ref value);
                    case TypeCode.UInt64: return unchecked((long)UnsafeUtility.As<T, ulong>(ref value));
                    default: return UnsafeUtility.As<T, int>(ref value);
                }
            }

            public static T FromRaw(long raw)
            {
                T result = default;
                switch (Code)
                {
                    case TypeCode.Byte: UnsafeUtility.As<T, byte>(ref result) = unchecked((byte)raw); break;
                    case TypeCode.SByte: UnsafeUtility.As<T, sbyte>(ref result) = unchecked((sbyte)raw); break;
                    case TypeCode.Int16: UnsafeUtility.As<T, short>(ref result) = unchecked((short)raw); break;
                    case TypeCode.UInt16: UnsafeUtility.As<T, ushort>(ref result) = unchecked((ushort)raw); break;
                    case TypeCode.UInt32: UnsafeUtility.As<T, uint>(ref result) = unchecked((uint)raw); break;
                    case TypeCode.Int64: UnsafeUtility.As<T, long>(ref result) = raw; break;
                    case TypeCode.UInt64: UnsafeUtility.As<T, ulong>(ref result) = unchecked((ulong)raw); break;
                    default: UnsafeUtility.As<T, int>(ref result) = unchecked((int)raw); break;
                }
                return result;
            }
        }
    }
}
