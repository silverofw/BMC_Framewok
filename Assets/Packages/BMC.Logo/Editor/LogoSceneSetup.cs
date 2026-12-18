using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using BMC.Logo;

namespace BMC.Logo
{

    /// <summary>
    /// 套用完稿版 BMC 開場動畫到 Assets/Scenes/Logo.unity（GBA＋卡帶＋CRT 掃描＋開機 LED 星芒）。
    /// Editor API 修改並保存場景，不手改 .unity 文字檔。
    /// </summary>
    public static class LogoSceneSetup
    {
        const string ScenePath = "Assets/Scenes/Logo.unity";
        const string SfxPath = "Assets/Audio/SFX_BMC_Logo_8bit.wav";

        [MenuItem("BMC/Logo/Apply Final Intro Scene")]
        public static void ApplyBmcLogoScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError("[LogoSceneSetup] 找不到場景：" + ScenePath);
                return;
            }

            var logoGo = GameObject.Find("Logo");
            var imgGo = GameObject.Find("Canvas/Root/Image");
            if (logoGo == null || imgGo == null)
            {
                Debug.LogError($"[LogoSceneSetup] 場景節點不完整 logo={logoGo != null} image={imgGo != null}");
                return;
            }

            // 移除舊版靜態 UIEffect / UIEffectTweener，改由 BmcLogoPlayer 逐幀輸出 Point 像素貼圖
            var behaviours = imgGo.GetComponents<MonoBehaviour>();
            for (int i = behaviours.Length - 1; i >= 0; i--)
            {
                var b = behaviours[i];
                if (b == null) continue;
                string fullName = b.GetType().FullName ?? "";
                if (fullName.StartsWith("Coffee.UIEffects."))
                {
                    Object.DestroyImmediate(b);
                }
            }

            var rt = imgGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(940f, 660f); // 47x33 * 20x 整數倍（讓 31x11 BMC 占約 620x220px）
            }

            var img = imgGo.GetComponent<Image>();
            if (img != null)
            {
                img.color = new Color(1f, 1f, 1f, 0f); // Awake 初始化貼圖前先保持透明，避免第 0 幀閃過舊圖或白框
                img.preserveAspect = true;
                img.raycastTarget = false;
            }

            var player = imgGo.GetComponent<BmcLogoPlayer>();
            if (player == null)
                player = imgGo.AddComponent<BmcLogoPlayer>();

            var sfxClip = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxPath);
            if (sfxClip == null)
            {
                AssetDatabase.ImportAsset(SfxPath, ImportAssetOptions.ForceUpdate);
                sfxClip = AssetDatabase.LoadAssetAtPath<AudioClip>(SfxPath);
            }

            var audioSource = imgGo.GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = imgGo.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.clip = sfxClip;
            audioSource.volume = 0.85f;

            var soPlayer = new SerializedObject(player);
            soPlayer.FindProperty("theme").enumValueIndex = (int)BmcLogoPlayer.ThemeStyle.Indigo;
            soPlayer.FindProperty("outroStyle").enumValueIndex = (int)BmcLogoPlayer.OutroStyle.CrtDegauss;
            soPlayer.FindProperty("enableIntroFx").boolValue = true;
            soPlayer.FindProperty("duration").floatValue = 6.2f;
            soPlayer.FindProperty("leadInDelaySeconds").floatValue = 0.25f;
            soPlayer.FindProperty("settleFrames").intValue = 4;
            soPlayer.FindProperty("playOnAwake").boolValue = true;
            soPlayer.FindProperty("introSfx").objectReferenceValue = sfxClip;
            soPlayer.FindProperty("playAudio").boolValue = true;
            soPlayer.FindProperty("sfxVolume").floatValue = 0.85f;
            soPlayer.ApplyModifiedPropertiesWithoutUndo();

            var logoScene = logoGo.GetComponent<LogoScene>();
            if (logoScene == null)
                logoScene = logoGo.AddComponent<LogoScene>();

            var soLogo = new SerializedObject(logoScene);
            soLogo.FindProperty("logoPlayer").objectReferenceValue = player;
            soLogo.FindProperty("postHoldSeconds").floatValue = 0.45f;
            soLogo.FindProperty("skipLockSeconds").floatValue = 0.25f;
            soLogo.FindProperty("allowSkip").boolValue = true;
            soLogo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            VerifyLogoScene();
            Debug.Log("[LogoSceneSetup] Done! Logo.unity saved with GBA+Cartridge -> BMC CRT④ Degauss + 8bit B-M-C intro.");
        }

        [MenuItem("BMC/Logo/Verify Final Intro Scene")]
        public static void VerifyLogoScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var logoGo = GameObject.Find("Logo");
            var imgGo = GameObject.Find("Canvas/Root/Image");
            var logoScene = logoGo != null ? logoGo.GetComponent<LogoScene>() : null;
            var player = imgGo != null ? imgGo.GetComponent<BmcLogoPlayer>() : null;
            var rt = imgGo != null ? imgGo.GetComponent<RectTransform>() : null;

            if (logoScene == null || player == null || rt == null)
                throw new System.Exception("[LogoSceneSetup] Verify failed: missing LogoScene or BmcLogoPlayer or RectTransform.");

            if (rt.sizeDelta != new Vector2(940f, 660f))
                throw new System.Exception($"[LogoSceneSetup] Unexpected sizeDelta: {rt.sizeDelta}");

            var soCheck = new SerializedObject(player);
            if (soCheck.FindProperty("introSfx").objectReferenceValue == null)
                throw new System.Exception("[LogoSceneSetup] Missing introSfx AudioClip on BmcLogoPlayer.");

            foreach (var b in imgGo.GetComponents<MonoBehaviour>())
            {
                if (b != null && (b.GetType().FullName ?? "").StartsWith("Coffee.UIEffects."))
                    throw new System.Exception("[LogoSceneSetup] UIEffect still present: " + b.GetType().FullName);
            }

            // Verify Edit-Mode render sweep across key stages (including CRT④ degauss beats)
            player.EnsureInitialized();
            float[] checkpoints = { 0.05f, 0.36f, 0.50f, 0.63f, 0.72f, 0.83f, 0.91f, 0.945f, 0.975f, 1.0f };
            foreach (float t in checkpoints)
                player.RenderNormalized(t);
            if (player.GetComponent<Image>() != null && player.GetComponent<Image>().sprite != null)
            {
                var spr = player.GetComponent<Image>().sprite;
                var tex = spr.texture;
                player.GetComponent<Image>().sprite = null;
                Object.DestroyImmediate(spr);
                if (tex != null) Object.DestroyImmediate(tex);
            }

            Debug.Log("[LogoSceneSetup] Verify PASS: all 10 animation checkpoints rendered cleanly (0 errors).");
        }
    }
}
