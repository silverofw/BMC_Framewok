using System;
using Unity.Collections.LowLevel.Unsafe;

namespace BMC.Core
{
    /// <summary>
    /// 不裝箱地把 enum 轉成 int，結果與 Convert.ToInt32 相同（含 sbyte／short 負值）。
    /// 底層型別在每個 enum 型別第一次使用時查一次並快取。
    /// EventHandler 與 ValueBag 的 enum 多載共用。
    /// </summary>
    internal static class EnumId<TEnum> where TEnum : unmanaged, Enum
    {
        private static readonly TypeCode Code = Type.GetTypeCode(typeof(TEnum));

        public static int Of(TEnum value)
        {
            switch (Code)
            {
                case TypeCode.Byte: return UnsafeUtility.As<TEnum, byte>(ref value);
                case TypeCode.SByte: return UnsafeUtility.As<TEnum, sbyte>(ref value);
                case TypeCode.Int16: return UnsafeUtility.As<TEnum, short>(ref value);
                case TypeCode.UInt16: return UnsafeUtility.As<TEnum, ushort>(ref value);
                case TypeCode.UInt32: return checked((int)UnsafeUtility.As<TEnum, uint>(ref value));
                case TypeCode.Int64: return checked((int)UnsafeUtility.As<TEnum, long>(ref value));
                case TypeCode.UInt64: return checked((int)UnsafeUtility.As<TEnum, ulong>(ref value));
                default: return UnsafeUtility.As<TEnum, int>(ref value);
            }
        }
    }
}
