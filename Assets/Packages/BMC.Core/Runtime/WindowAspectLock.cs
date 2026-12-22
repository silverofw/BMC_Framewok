using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
#endif

namespace BMC.Core
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WindowAspectLock
    {
        /// <summary>Opt-in window sizing. Call from an AOT player entry point after startup.</summary>
        public static bool TryInstall(int width = 16, int height = 9)
        {
            if (width <= 0 || height <= 0) throw new System.ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height));
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (IntPtr.Size != 8) return false;
            int a = width;
            int b = height;
            while (b != 0)
            {
                int remainder = a % b;
                a = b;
                b = remainder;
            }
            aspectWidth = width / a;
            aspectHeight = height / a;
            Install();
            return installed;
#else
            return false;
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const int GWLP_WNDPROC = -4;

        private const uint WM_SIZING = 0x0214;
        private const uint WM_GETMINMAXINFO = 0x0024;

        private const int WMSZ_LEFT = 1;
        private const int WMSZ_RIGHT = 2;
        private const int WMSZ_TOP = 3;
        private const int WMSZ_TOPLEFT = 4;
        private const int WMSZ_TOPRIGHT = 5;
        private const int WMSZ_BOTTOM = 6;
        private const int WMSZ_BOTTOMLEFT = 7;
        private const int WMSZ_BOTTOMRIGHT = 8;

        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const uint GW_OWNER = 4;

        private static float aspectWidth = 16f;
        private static float aspectHeight = 9f;

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        private delegate bool EnumThreadWindowsProc(IntPtr hWnd, IntPtr lParam);

        // delegate 一定要掛在 static 欄位上。只留區域變數的話 GC 會把它回收掉，
        // 系統手上的函式指標就變成野指標，視窗下次收到訊息就直接崩潰。
        private static WndProcDelegate hookProc;
        private static IntPtr oldProc = IntPtr.Zero;
        private static IntPtr targetHwnd = IntPtr.Zero;
        private static bool installed;

        // EnumThreadWindows 的回呼結果。IL2CPP 的 reverse P/Invoke 只保證 static 方法能產出
        // 原生函式指標，所以不能用會捕獲區域變數的 lambda，結果只好放 static 欄位帶回來。
        private static IntPtr foundHwnd = IntPtr.Zero;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint dwThreadId, EnumThreadWindowsProc lpfn, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        // 只有 64 位元的 user32 有匯出 SetWindowLongPtrW；本專案只打 IL2CPP x64 standalone。
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtrW(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr CallWindowProcW(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        private static void Install()
        {
            if (installed)
                return;

            targetHwnd = FindMainWindow();
            if (targetHwnd == IntPtr.Zero)
                return;

            hookProc = WndProc;
            oldProc = SetWindowLongPtrW(targetHwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(hookProc));
            if (oldProc == IntPtr.Zero)
            {
                hookProc = null;
                targetHwnd = IntPtr.Zero;
                return;
            }

            installed = true;
            // 不還原的話，程序收尾階段系統還可能把訊息丟給一個已經失效的 delegate。
            Application.quitting += Uninstall;
        }

        private static void Uninstall()
        {
            if (!installed)
                return;

            installed = false;
            Application.quitting -= Uninstall;

            SetWindowLongPtrW(targetHwnd, GWLP_WNDPROC, oldProc);
            oldProc = IntPtr.Zero;
            hookProc = null;
            targetHwnd = IntPtr.Zero;
        }

        private static IntPtr FindMainWindow()
        {
            IntPtr hwnd = GetActiveWindow();
            if (hwnd != IntPtr.Zero)
                return hwnd;

            // 遊戲啟動時視窗還沒拿到焦點，GetActiveWindow 就會回 0，所以不能只靠它。
            // 退而掃本執行緒的頂層視窗，取第一個「可見且沒有 owner」的才是主視窗。
            foundHwnd = IntPtr.Zero;
            EnumThreadWindowsProc callback = EnumThreadWindowsCallback;
            EnumThreadWindows(GetCurrentThreadId(), callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            return foundHwnd;
        }

        [AOT.MonoPInvokeCallback(typeof(EnumThreadWindowsProc))]
        private static bool EnumThreadWindowsCallback(IntPtr hWnd, IntPtr lParam)
        {
            // 有 owner 的是對話框之類的附屬視窗，不是主視窗。
            if (IsWindowVisible(hWnd) && GetWindow(hWnd, GW_OWNER) == IntPtr.Zero)
            {
                foundHwnd = hWnd;
                return false; // 找到就停止列舉
            }
            return true;
        }

        [AOT.MonoPInvokeCallback(typeof(WndProcDelegate))]
        private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            // 全螢幕的尺寸由系統決定，整個略過。
            if (!Screen.fullScreen)
            {
                if (msg == WM_SIZING)
                {
                    if (HandleSizing(hWnd, wParam, lParam))
                        return (IntPtr)1; // TRUE：lParam 的矩形已經被我們改過
                }
                else if (msg == WM_GETMINMAXINFO)
                {
                    // 先讓 Unity 原本的 proc 填它自己的最小尺寸限制，我們只覆寫最大化相關欄位。
                    IntPtr result = CallWindowProcW(oldProc, hWnd, msg, wParam, lParam);
                    HandleMinMaxInfo(hWnd, lParam);
                    return result;
                }
            }

            return CallWindowProcW(oldProc, hWnd, msg, wParam, lParam);
        }

        /// <summary>
        /// 取非工作區（標題列＋邊框）佔掉的寬高。DPI 會變，所以每次重算，不快取。
        /// </summary>
        private static bool GetFramePadding(IntPtr hWnd, out int frameW, out int frameH)
        {
            frameW = 0;
            frameH = 0;

            RECT windowRect;
            RECT clientRect;
            if (!GetWindowRect(hWnd, out windowRect) || !GetClientRect(hWnd, out clientRect))
                return false;

            int clientW = clientRect.right - clientRect.left;
            int clientH = clientRect.bottom - clientRect.top;
            // 視窗剛建立時客戶區可能是 0，這時算出來的留白是假的，寧可不處理這則訊息。
            if (clientW <= 0 || clientH <= 0)
                return false;

            frameW = (windowRect.right - windowRect.left) - clientW;
            frameH = (windowRect.bottom - windowRect.top) - clientH;
            if (frameW < 0)
                frameW = 0;
            if (frameH < 0)
                frameH = 0;
            return true;
        }

        private static bool HandleSizing(IntPtr hWnd, IntPtr wParam, IntPtr lParam)
        {
            if (lParam == IntPtr.Zero)
                return false;

            int frameW;
            int frameH;
            if (!GetFramePadding(hWnd, out frameW, out frameH))
                return false;

            // lParam 指的是「視窗」矩形（含標題列與邊框），要扣掉留白、對客戶區套 16:9。
            RECT rect = Marshal.PtrToStructure<RECT>(lParam);

            int clientW = (rect.right - rect.left) - frameW;
            int clientH = (rect.bottom - rect.top) - frameH;
            clientW = Mathf.Max(clientW, Mathf.CeilToInt(aspectWidth));
            clientH = Mathf.Max(clientH, Mathf.CeilToInt(aspectHeight));

            int edge = wParam.ToInt32();
            switch (edge)
            {
                case WMSZ_LEFT:
                case WMSZ_RIGHT:
                case WMSZ_TOPLEFT:
                case WMSZ_TOPRIGHT:
                case WMSZ_BOTTOMLEFT:
                case WMSZ_BOTTOMRIGHT:
                    clientH = Mathf.RoundToInt(clientW * aspectHeight / aspectWidth);
                    break;
                case WMSZ_TOP:
                case WMSZ_BOTTOM:
                    clientW = Mathf.RoundToInt(clientH * aspectWidth / aspectHeight);
                    break;
                default:
                    return false;
            }

            int newW = clientW + frameW;
            int newH = clientH + frameH;

            // 使用者按住的那一側是固定邊，只能動對面那一側，否則視窗會在游標底下亂飄。
            if (edge == WMSZ_LEFT || edge == WMSZ_TOPLEFT || edge == WMSZ_BOTTOMLEFT)
                rect.left = rect.right - newW;
            else
                rect.right = rect.left + newW;

            if (edge == WMSZ_TOP || edge == WMSZ_TOPLEFT || edge == WMSZ_TOPRIGHT)
                rect.top = rect.bottom - newH;
            else
                rect.bottom = rect.top + newH;

            Marshal.StructureToPtr(rect, lParam, false);
            return true;
        }

        private static void HandleMinMaxInfo(IntPtr hWnd, IntPtr lParam)
        {
            if (lParam == IntPtr.Zero)
                return;

            IntPtr monitor = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return;

            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf<MONITORINFO>();
            if (!GetMonitorInfo(monitor, ref mi))
                return;

            int frameW;
            int frameH;
            if (!GetFramePadding(hWnd, out frameW, out frameH))
                return;

            // rcWork 是扣掉工作列之後的可用區域，最大化只能用到這裡。
            int workW = mi.rcWork.right - mi.rcWork.left;
            int workH = mi.rcWork.bottom - mi.rcWork.top;

            int availW = workW - frameW;
            int availH = workH - frameH;
            if (availW < aspectWidth || availH < aspectHeight)
                return;

            // 在扣掉留白的可用空間裡取最大的 16:9 客戶區，再把留白加回去換成視窗尺寸。
            int clientW = availW;
            int clientH = Mathf.RoundToInt(clientW * aspectHeight / aspectWidth);
            if (clientH > availH)
            {
                clientH = availH;
                clientW = Mathf.RoundToInt(clientH * aspectWidth / aspectHeight);
            }

            int maxW = clientW + frameW;
            int maxH = clientH + frameH;

            MINMAXINFO info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            info.ptMaxSize.x = maxW;
            info.ptMaxSize.y = maxH;

            // ptMaxPosition 的原點是「這個螢幕 rcMonitor 的左上角」，不是工作區、也不是虛擬桌面座標。
            // 所以要先把工作區換算成螢幕內的相對位移，再加上置中偏移；寫成絕對座標在副螢幕會整個跑掉。
            info.ptMaxPosition.x = (mi.rcWork.left - mi.rcMonitor.left) + (workW - maxW) / 2;
            info.ptMaxPosition.y = (mi.rcWork.top - mi.rcMonitor.top) + (workH - maxH) / 2;

            // ptMaxTrackSize 比 ptMaxSize 小的話，最大化後的視窗會被系統再截一次。
            if (info.ptMaxTrackSize.x < maxW)
                info.ptMaxTrackSize.x = maxW;
            if (info.ptMaxTrackSize.y < maxH)
                info.ptMaxTrackSize.y = maxH;

            Marshal.StructureToPtr(info, lParam, false);
        }

#endif
    }
}
