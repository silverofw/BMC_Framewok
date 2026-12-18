using UnityEditor;
using UnityEngine;

namespace BMC.PixelUI.Editor
{
    public static class PixelTextureImport
    {
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone", "WebGL", "Server" };

        public static void ConfigureFrame(TextureImporter importer, float pixelsPerUnit, int slot)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            Configure(importer, pixelsPerUnit, new Vector4(slot, slot, slot, slot));
        }

        public static void ConfigureIcon(TextureImporter importer, float pixelsPerUnit, Vector4 border)
        {
            Configure(importer, pixelsPerUnit, border);
            foreach (var platform in Platforms)
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                settings.name = platform;
                settings.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SetPlatformTextureSettings(settings);
            }
        }

        private static void Configure(TextureImporter importer, float pixelsPerUnit, Vector4 border)
        {
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.spritePixelsToUnits = pixelsPerUnit;
            importer.spriteBorder = border;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
        }
    }
}
