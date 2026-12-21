﻿using System;
using System.Collections.Generic;
using Unity.Collections.LowLevel.Unsafe;

namespace BMC.Core
{
    public class EventHandler
    {
        public readonly Dictionary<int, Delegate> callbackDic = new Dictionary<int, Delegate>();

        // =======================================================
        // Enum 擴充支援 (恢復成 System.Enum，確保語法簡潔)
        // =======================================================
        public void Register(Enum id, Action callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister(Enum id, Action callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send(Enum id) => Send(Convert.ToInt32(id));

        public void Register<T>(Enum id, Action<T> callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister<T>(Enum id, Action<T> callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send<T>(Enum id, T arg) => Send(Convert.ToInt32(id), arg);

        public void Register<T, T1>(Enum id, Action<T, T1> callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister<T, T1>(Enum id, Action<T, T1> callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send<T, T1>(Enum id, T arg, T1 arg1) => Send(Convert.ToInt32(id), arg, arg1);

        public void Register<T, T1, T2>(Enum id, Action<T, T1, T2> callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister<T, T1, T2>(Enum id, Action<T, T1, T2> callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send<T, T1, T2>(Enum id, T arg, T1 arg1, T2 arg2) => Send(Convert.ToInt32(id), arg, arg1, arg2);

        public void Register<T, T1, T2, T3>(Enum id, Action<T, T1, T2, T3> callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister<T, T1, T2, T3>(Enum id, Action<T, T1, T2, T3> callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send<T, T1, T2, T3>(Enum id, T arg, T1 arg1, T2 arg2, T3 arg3) => Send(Convert.ToInt32(id), arg, arg1, arg2, arg3);

        public void Register<T, T1, T2, T3, T4>(Enum id, Action<T, T1, T2, T3, T4> callback) => Register(Convert.ToInt32(id), callback);
        public void UnRegister<T, T1, T2, T3, T4>(Enum id, Action<T, T1, T2, T3, T4> callback) => UnRegister(Convert.ToInt32(id), callback);
        public void Send<T, T1, T2, T3, T4>(Enum id, T arg, T1 arg1, T2 arg2, T3 arg3, T4 arg4) => Send(Convert.ToInt32(id), arg, arg1, arg2, arg3, arg4);

        // =======================================================
        // 具體 enum 型別的泛型多載（不裝箱）
        // 上面的 System.Enum 版本每次呼叫都會把 enum 裝箱，發事件就產生 GC 配置。
        // 傳入具體 enum 時編譯器會優先選這組（型別完全相符勝過裝箱轉換），呼叫端寫法不變；
        // 只有變數型別本身是 System.Enum，或明確寫了 Send<T>(...) 這種型別參數時，才會落回上面的版本。
        // =======================================================
        public void Register<TEnum>(TEnum id, Action callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum>(TEnum id, Action callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum>(TEnum id) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id));

        public void Register<TEnum, T>(TEnum id, Action<T> callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum, T>(TEnum id, Action<T> callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum, T>(TEnum id, T arg) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id), arg);

        public void Register<TEnum, T, T1>(TEnum id, Action<T, T1> callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum, T, T1>(TEnum id, Action<T, T1> callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum, T, T1>(TEnum id, T arg, T1 arg1) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id), arg, arg1);

        public void Register<TEnum, T, T1, T2>(TEnum id, Action<T, T1, T2> callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum, T, T1, T2>(TEnum id, Action<T, T1, T2> callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum, T, T1, T2>(TEnum id, T arg, T1 arg1, T2 arg2) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id), arg, arg1, arg2);

        public void Register<TEnum, T, T1, T2, T3>(TEnum id, Action<T, T1, T2, T3> callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum, T, T1, T2, T3>(TEnum id, Action<T, T1, T2, T3> callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum, T, T1, T2, T3>(TEnum id, T arg, T1 arg1, T2 arg2, T3 arg3) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id), arg, arg1, arg2, arg3);

        public void Register<TEnum, T, T1, T2, T3, T4>(TEnum id, Action<T, T1, T2, T3, T4> callback) where TEnum : unmanaged, Enum => Register(EnumId<TEnum>.Of(id), callback);
        public void UnRegister<TEnum, T, T1, T2, T3, T4>(TEnum id, Action<T, T1, T2, T3, T4> callback) where TEnum : unmanaged, Enum => UnRegister(EnumId<TEnum>.Of(id), callback);
        public void Send<TEnum, T, T1, T2, T3, T4>(TEnum id, T arg, T1 arg1, T2 arg2, T3 arg3, T4 arg4) where TEnum : unmanaged, Enum => Send(EnumId<TEnum>.Of(id), arg, arg1, arg2, arg3, arg4);

        /// <summary>
        /// 不裝箱地把 enum 轉成 int，結果與 Convert.ToInt32 相同（含 sbyte／short 負值）。
        /// 底層型別在每個 enum 型別第一次使用時查一次並快取。
        /// </summary>
        private static class EnumId<TEnum> where TEnum : unmanaged, Enum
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


        // =======================================================
        // 核心實作 (保留 Delegate.Combine / Remove 的簡化與安全防護)
        // =======================================================

        private void AddDelegate(int id, Delegate callback)
        {
            callbackDic.TryGetValue(id, out Delegate del);
            try
            {
                callbackDic[id] = Delegate.Combine(del, callback);
            }
            catch (ArgumentException)
            {
                // 同一個 id 已經用別的參數簽名註冊過，這次註冊會被丟掉。
                // 以前完全靜默，事件「沒反應」很難查，所以至少在編輯器與開發版印出來。
                WarnMismatch(id, del, callback.GetType());
            }
        }

        private void RemoveDelegate(int id, Delegate callback)
        {
            if (callbackDic.TryGetValue(id, out Delegate del))
            {
                Delegate currentDel = Delegate.Remove(del, callback);
                if (currentDel == null)
                    callbackDic.Remove(id);
                else
                    callbackDic[id] = currentDel;
            }
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void WarnMismatch(int id, Delegate registered, Type wanted)
        {
            UnityEngine.Debug.LogWarning($"[EventHandler] 事件 {id} 的參數型別不符：已註冊 {registered?.GetType()}，這次是 {wanted}。這次註冊或發送被略過。");
        }

        // 0 Args
        public void Register(int id, Action callback) => AddDelegate(id, callback);
        public void UnRegister(int id, Action callback) => RemoveDelegate(id, callback);
        public void Send(int id)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action cb) cb();
                else WarnMismatch(id, del, typeof(Action));
            }
        }

        // 1 Arg
        public void Register<T>(int id, Action<T> callback) => AddDelegate(id, callback);
        public void UnRegister<T>(int id, Action<T> callback) => RemoveDelegate(id, callback);
        public void Send<T>(int id, T arg)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action<T> cb) cb(arg);
                else WarnMismatch(id, del, typeof(Action<T>));
            }
        }

        // 2 Args
        public void Register<T, T1>(int id, Action<T, T1> callback) => AddDelegate(id, callback);
        public void UnRegister<T, T1>(int id, Action<T, T1> callback) => RemoveDelegate(id, callback);
        public void Send<T, T1>(int id, T arg, T1 arg1)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action<T, T1> cb) cb(arg, arg1);
                else WarnMismatch(id, del, typeof(Action<T, T1>));
            }
        }

        // 3 Args
        public void Register<T, T1, T2>(int id, Action<T, T1, T2> callback) => AddDelegate(id, callback);
        public void UnRegister<T, T1, T2>(int id, Action<T, T1, T2> callback) => RemoveDelegate(id, callback);
        public void Send<T, T1, T2>(int id, T arg, T1 arg1, T2 arg2)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action<T, T1, T2> cb) cb(arg, arg1, arg2);
                else WarnMismatch(id, del, typeof(Action<T, T1, T2>));
            }
        }

        // 4 Args
        public void Register<T, T1, T2, T3>(int id, Action<T, T1, T2, T3> callback) => AddDelegate(id, callback);
        public void UnRegister<T, T1, T2, T3>(int id, Action<T, T1, T2, T3> callback) => RemoveDelegate(id, callback);
        public void Send<T, T1, T2, T3>(int id, T arg, T1 arg1, T2 arg2, T3 arg3)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action<T, T1, T2, T3> cb) cb(arg, arg1, arg2, arg3);
                else WarnMismatch(id, del, typeof(Action<T, T1, T2, T3>));
            }
        }

        // 5 Args
        public void Register<T, T1, T2, T3, T4>(int id, Action<T, T1, T2, T3, T4> callback) => AddDelegate(id, callback);
        public void UnRegister<T, T1, T2, T3, T4>(int id, Action<T, T1, T2, T3, T4> callback) => RemoveDelegate(id, callback);
        public void Send<T, T1, T2, T3, T4>(int id, T arg, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
        {
            using (EventProfiler.Send(id).Auto())
            {
                if (!callbackDic.TryGetValue(id, out Delegate del)) return;
                if (del is Action<T, T1, T2, T3, T4> cb) cb(arg, arg1, arg2, arg3, arg4);
                else WarnMismatch(id, del, typeof(Action<T, T1, T2, T3, T4>));
            }
        }
    }
}