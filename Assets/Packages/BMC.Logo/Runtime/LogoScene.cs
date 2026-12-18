using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BMC.Logo
{
    ﻿using Cysharp.Threading.Tasks;

    public class LogoScene : MonoBehaviour
    {
        [SerializeField] private BmcLogoPlayer logoPlayer;
        [SerializeField] private float postHoldSeconds = 0.45f;
        [SerializeField] private float skipLockSeconds = 0.25f;
        [SerializeField] private bool allowSkip = true;

        private bool _loadingNext;
        private float _elapsed;

        void Start()
        {
            Debug.Log("[LogoScene] Start");
            if (logoPlayer == null)
                logoPlayer = FindAnyObjectByType<BmcLogoPlayer>();
            anima().Forget();
        }

        async UniTaskVoid anima()
        {
            Debug.Log("[LogoScene] anima");
            if (logoPlayer != null)
            {
                logoPlayer.PlayFromStart();
                while (!logoPlayer.IsFinished && !_loadingNext)
                    await UniTask.Yield();
            }
            else
            {
                await UniTask.WaitForSeconds(2f);
            }

            if (!_loadingNext && postHoldSeconds > 0f)
                await UniTask.WaitForSeconds(postHoldSeconds);

            LoadNextScene();
        }

        void Update()
        {
            _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.033f);

            // 舊的 UnityEngine.Input 在 Active Input Handling 設成 New 之後會丟
            // InvalidOperationException，所以一律改讀 InputSystem 的裝置。
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.dKey.wasPressedThisFrame)
            {
                PlayerPrefs.DeleteAll();
            }

            if (allowSkip && !_loadingNext && _elapsed >= skipLockSeconds && IsSkipPressed())
            {
                if (logoPlayer != null)
                    logoPlayer.SkipToEnd();
                LoadNextScene();
            }
        }

        static bool IsSkipPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame && !kb.dKey.wasPressedThisFrame)
                return true;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                return true;
            var pad = Gamepad.current;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame))
                return true;
            return false;
        }

        void LoadNextScene()
        {
            if (_loadingNext)
                return;
            _loadingNext = true;
            Debug.Log("[LogoScene] goto Patch");
            SceneManager.LoadScene("Patch");
        }
    }
}
