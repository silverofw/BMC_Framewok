using Cysharp.Threading.Tasks;
using DG.Tweening;
using System;
using System.Threading;
using UnityEngine;


namespace BMC.UI
{

    public class UIPanelAnima : MonoBehaviour, IUIPanelAnimator
    {
        private DOTweenAnimation[] animations = new DOTweenAnimation[0];

        void Awake()
        {
            // 取得同一個 GameObject 上的所有 DOTweenAnimation
            animations = GetComponents<DOTweenAnimation>();
        }

        public async UniTask PlayCloseAsync(CancellationToken token)
        {
            if (animations.Length == 0) return;

            float maxDuration = 0f;

            // 1. 找出所有動畫中時間最長的 (包含延遲)
            foreach (var anim in animations)
            {
                float thisDuration = anim.duration + anim.delay;
                if (thisDuration > maxDuration)
                {
                    maxDuration = thisDuration;
                }

                // 執行倒放
                anim.DOPlayBackwards();
            }

            // 2. 使用 UniTask.Delay 來取代原本的 DOVirtual.DelayedCall 與 Action callback
            // 這樣無論動畫是否有實際移動，時間到了都會準時完成 Task
            if (maxDuration > 0f)
            {
                // 將秒數轉換為 TimeSpan 並等待，若 token 被取消則會拋出 OperationCanceledException
                await UniTask.Delay(TimeSpan.FromSeconds(maxDuration), cancellationToken: token);
            }
        }

        public void PlayOpen()
        {
            foreach (var anim in animations)
            {
                // 根據舊有腳本邏輯，這裡使用 DORestart() 確保從頭開始播放
                anim.DORestart();
            }
        }
    }
}
