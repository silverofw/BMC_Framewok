using System;
using System.Collections.Generic;

namespace BMC.UIToolkit
{
    /// <summary>
    /// UI Toolkit 面板擋住角色操作的唯一入口。開的時候 Acquire、關的時候 Release。
    /// 遊戲端用 <see cref="SetMaskControl"/>／<see cref="ExtraMaskActive"/> 接自己的遮罩旗標（不得引用遊戲型別）。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class UITInputLock
    {
        static readonly HashSet<UIPanel> holders = new();

        /// <summary>寫入遊戲的遮罩旗標（例：Game.IsUIMaskControl）。</summary>
        public static Action<bool> SetMaskControl;

        /// <summary>額外遮罩是否成立（例：uGUI UIMgr.uiMaskControlCount &gt; 0）。</summary>
        public static Func<bool> ExtraMaskActive;

        public static void Acquire(UIPanel owner)
        {
            if (owner != null)
                holders.Add(owner);
            Refresh();
        }

        public static void Release(UIPanel owner)
        {
            holders.Remove(owner);
            Refresh();
        }

        public static void Refresh()
        {
            holders.RemoveWhere(p => p == null || p.IsClosed);
            bool locked = holders.Count > 0 || (ExtraMaskActive?.Invoke() ?? false);
            SetMaskControl?.Invoke(locked);
        }
    }
}
