using UnityEngine;
using UnityEditor;

namespace BMC.EditorTools
{

    public class PixelArtTextureSetup
    {
        [MenuItem("CONTEXT/TextureImporter/套用格式 1 (16 PPU, FullRect, Extrude 0)")]
        public static void ApplySettingsFormat1(MenuCommand command)
        {
            ApplyTextureSettings(command, 16, SpriteMeshType.FullRect, 0u);
        }

        [MenuItem("CONTEXT/TextureImporter/套用格式 2 (32 PPU, FullRect, Extrude 0)")]
        public static void ApplySettingsFormat2(MenuCommand command)
        {
            ApplyTextureSettings(command, 32, SpriteMeshType.FullRect, 0u);
        }

        [MenuItem("CONTEXT/TextureImporter/套用格式 3 (128 PPU, FullRect, Extrude 0)")]
        public static void ApplySettingsFormat3(MenuCommand command)
        {
            ApplyTextureSettings(command, 128, SpriteMeshType.FullRect, 0u);
        }

        // ==========================================
        // 共用的核心設定邏輯
        // ==========================================
        private static void ApplyTextureSettings(MenuCommand command, float ppu, SpriteMeshType meshType, uint extrude)
        {
            TextureImporter importer = command.context as TextureImporter;

            if (importer == null)
            {
                Debug.LogWarning("無法取得 TextureImporter，請確保你是在貼圖的設定面板中執行此功能。");
                return;
            }

            string path = importer.assetPath;

            // 紀錄操作，方便 Undo (復原)
            Undo.RecordObject(importer, "Apply Pixel Art Texture Settings");

            // --- Texture Type & Shape ---
            importer.textureType = TextureImporterType.Sprite;
            importer.textureShape = TextureImporterShape.Texture2D;

            // --- Sprite Mode ---
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;

            // 讀取進階 Sprite 設定
            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = meshType;
            settings.spriteExtrude = extrude;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
#if UNITY_6000_7_OR_NEWER
            settings.spriteGenerateFallbackPhysicsOutline = false;
#else
            settings.spriteGenerateFallbackPhysicsShape = false;
#endif
            importer.SetTextureSettings(settings);

            // --- Advanced ---
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;
            importer.mipmapEnabled = false;

            // --- Wrap Mode & Filter Mode ---
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Point;

            // --- Default Platform Settings ---
            TextureImporterPlatformSettings platformSettings = importer.GetDefaultPlatformTextureSettings();
            platformSettings.maxTextureSize = 2048;
            platformSettings.resizeAlgorithm = TextureResizeAlgorithm.Mitchell;
            platformSettings.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(platformSettings);

            // 標記為已修改並存檔重新匯入
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            Debug.Log($"<color=green>成功套用設定到貼圖：{path} (PPU: {ppu}, Mesh: {meshType}, Extrude: {extrude})</color>");
        }
    }
}
