using Cysharp.Threading.Tasks;
using System;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace BMC.UI
{
    /// <summary>
    /// 驅動同一個 GameObject 上的 DOTweenAnimation 開關動畫。
    /// 透過反射存取 DOTweenPro.Scripts 的 DOTweenAnimation，使 BMC.UI 不強制相依 DOTweenPro asmdef。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class UIPanelAnima : MonoBehaviour, IUIPanelAnimator
    {
        private static Type _animType;
        private static FieldInfo _durationField;
        private static FieldInfo _delayField;
        private static MethodInfo _playBackwardsMethod;
        private static MethodInfo _restartMethod;
        private static bool _resolved;

        private UnityEngine.Component[] animations = Array.Empty<UnityEngine.Component>();

        private static void EnsureResolved()
        {
            if (_resolved) return;
            _resolved = true;
            _animType = Type.GetType("DG.Tweening.DOTweenAnimation, DOTweenPro.Scripts")
                        ?? Type.GetType("DG.Tweening.DOTweenAnimation, Assembly-CSharp");
            if (_animType == null) return;
            _durationField = _animType.GetField("duration", BindingFlags.Instance | BindingFlags.Public);
            _delayField = _animType.GetField("delay", BindingFlags.Instance | BindingFlags.Public);
            _playBackwardsMethod = _animType.GetMethod("DOPlayBackwards", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
            _restartMethod = _animType.GetMethod("DORestart", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
        }

        void Awake()
        {
            EnsureResolved();
            if (_animType != null)
                animations = GetComponents(_animType);
        }

        public async UniTask PlayCloseAsync(CancellationToken token)
        {
            if (animations == null || animations.Length == 0) return;

            float maxDuration = 0f;
            foreach (var anim in animations)
            {
                if (anim == null) continue;
                float duration = _durationField != null ? (float)_durationField.GetValue(anim) : 0f;
                float delay = _delayField != null ? (float)_delayField.GetValue(anim) : 0f;
                float thisDuration = duration + delay;
                if (thisDuration > maxDuration)
                    maxDuration = thisDuration;

                _playBackwardsMethod?.Invoke(anim, null);
            }

            if (maxDuration > 0f)
                await UniTask.Delay(TimeSpan.FromSeconds(maxDuration), cancellationToken: token);
        }

        public void PlayOpen()
        {
            if (animations == null || animations.Length == 0) return;
            foreach (var anim in animations)
            {
                if (anim != null)
                    _restartMethod?.Invoke(anim, null);
            }
        }
    }
}
