using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit
{
    /// <summary>
    /// 面板的開關動畫：像卷軸，從中間往上下展開，展開完內容才出現；關的時候往中間收起。
    /// 走真實時間，Time.timeScale 是 0 也照樣動。
    ///
    /// 用法：面板實作 <see cref="IUIPanelAnimator"/>，PlayOpen 呼叫 <see cref="Open"/>、
    /// PlayCloseAsync 呼叫 <see cref="CloseAsync"/>。按確認與取消時先問 <see cref="Finish"/>：
    /// 回 true 代表剛剛還在開，這一下只把它開完，不算選擇。
    ///
    /// 【自己每幀算，不用 USS transition】transition 跑到一半改時間，正在跑的那一次不受影響，
    /// 「直接開完」就停不下來；自己算也才能讓邊緣落在整數點上。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class ScrollFold
    {
        /// <summary>展開、收起各多久（毫秒）。開是給人看的，關不能擋路，所以關比較快。</summary>
        public const int OpenMs = 250, CloseMs = 150;
        /// <summary>
        /// 開關動畫的長度乘幾倍，專案接玩家的設定進來；沒接就是 1。給 0 就不演，當場開完、關掉。
        /// </summary>
        public static System.Func<float> Scale;

        /// <summary>遮罩分幾階變暗、變亮，不做連續漸層。</summary>
        const int FadeSteps = 3;

        readonly VisualElement mask, box;
        IVisualElementScheduledItem ticking;

        /// <summary>正在展開。</summary>
        public bool Opening { get; private set; }

        /// <param name="mask">壓暗背景的那一層，<paramref name="box"/> 在它裡面；可以是 null。</param>
        /// <param name="box">要展開的本體。</param>
        public ScrollFold(VisualElement mask, VisualElement box)
        {
            this.mask = mask;
            this.box = box;
        }

        /// <param name="dimMs">先花多久把畫面轉暗再展開；0 是邊展開邊轉暗。</param>
        public void Open(int dimMs = 0)
        {
            if (box == null)
                return;
            float scale = Speed;
            Opening = true;
            if (scale <= 0f)
            {
                Finish();
                return;
            }
            Fold(0f);
            Dim(0f);
            ShowContent(false);
            Run(real =>
            {
                float ms = real / scale;
                // 開啟之後才加進來的內容（例如專案補的按鍵提示）也要一起藏
                ShowContent(false);
                Dim(ms / (dimMs > 0 ? dimMs : OpenMs));
                float t = Mathf.Clamp01((ms - dimMs) / OpenMs);
                Fold(1f - (1f - t) * (1f - t));
                if (t >= 1f)
                    Finish();
            });
        }

        /// <summary>直接到開完的樣子。回傳 true＝剛剛還在開，這一下按鍵用掉了。</summary>
        public bool Finish()
        {
            if (!Opening)
                return false;
            Opening = false;
            ticking?.Pause();
            Fold(1f);
            Dim(1f);
            ShowContent(true);
            return true;
        }

        public async UniTask CloseAsync(CancellationToken token)
        {
            if (box == null)
                return;
            Finish();
            float ms = CloseMs * Speed;
            if (ms <= 0f)
                return;
            ShowContent(false);
            Run(passed =>
            {
                float left = 1f - Mathf.Clamp01(passed / ms);
                Fold(left);
                Dim(left);
            });
            await UniTask.Delay(Mathf.CeilToInt(ms), ignoreTimeScale: true, cancellationToken: token);
        }

        static float Speed => Scale?.Invoke() ?? 1f;

        /// <summary>每幀叫一次，給從第一次叫到現在過了幾毫秒。</summary>
        void Run(System.Action<float> step)
        {
            ticking?.Pause();
            long start = -1;
            ticking = box.schedule.Execute(time =>
            {
                if (start < 0)
                    start = time.now;
                step(time.now - start);
            }).Every(0);
        }

        /// <summary>展開幾成；高度進位到整數點。</summary>
        void Fold(float open)
        {
            float height = box.layout.height;
            if (open > 0f && open < 1f && height > 0f)
                open = Mathf.Ceil(height * open) / height;
            box.style.scale = new Scale(new Vector2(1f, open));
        }

        void Dim(float dark)
        {
            if (mask != null)
                mask.style.opacity = Mathf.Ceil(Mathf.Clamp01(dark) * FadeSteps) / FadeSteps;
        }

        void ShowContent(bool show)
        {
            foreach (var child in box.Children())
            {
                if (show)
                    child.style.visibility = StyleKeyword.Null;
                else
                    child.style.visibility = Visibility.Hidden;
            }
        }
    }
}
