using System;
using Cysharp.Threading.Tasks;

namespace BMC.Update
{
    /// <summary>
    /// 熱更新畫面介面。預設由 <see cref="BMC.UIToolkit.PatchView"/> 提供；
    /// 專案要保留自己的開機載入畫面（自訂 UXML、像素圖示、亮暗主題、完成淡出動畫）時，
    /// 在 MonoBehaviour 上實作此介面並指派給 <see cref="PatchWindow"/>（或掛在同一物件上）。
    /// </summary>
    public interface IPatchView
    {
        /// <summary>步驟或下載進度提示文字（已翻好的文字）。</summary>
        void SetTips(string text);

        /// <summary>整體進度（0～1）。</summary>
        void SetProgress(float value);

        /// <summary>顯示版本資訊（App 版本／資源版本）。</summary>
        void SetVersion(string text);

        /// <summary>顯示對話框（錯誤重試、發現更新等）。</summary>
        void ShowMessageBox(string content, string okText, Action ok);

        /// <summary>不走 CDN（Offline / EditorSimulate）時隱藏載入進度畫面，仍保留 ShowMessageBox 異常提示。</summary>
        void SetSilentMode(bool silent);

        /// <summary>切入場景前等待進度條跑滿與淡出動畫；無需等待可回傳 UniTask.CompletedTask。</summary>
        UniTask CompleteLoadingAsync();
    }
}
