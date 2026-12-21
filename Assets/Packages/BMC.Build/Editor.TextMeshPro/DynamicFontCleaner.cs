using TMPro;
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>Clears temporary glyphs in dynamic TMP fonts that opt into build cleanup.</summary>
    internal static class DynamicFontCleaner
    {
        [InitializeOnLoadMethod]
        private static void Register()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            BuildRunner.BeforeBuildPackages += ClearBeforeBuild;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                ClearAll();
        }

        private static void ClearBeforeBuild() => ClearAll();

        [MenuItem("BMC/Build/清掉動態字型補進的字", false, 404)]
        private static void MenuClearAll()
        {
            int count = ClearAll();
            Debug.Log($"[DynamicFontCleaner] 已清 {count} 個動態字型");
        }

        private static int ClearAll()
        {
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                // 只看 glyphTable 會漏掉「字元表還在、glyph 已被清」的半清狀態，兩張表都空才算乾淨。
                if (font == null || font.atlasPopulationMode != AtlasPopulationMode.Dynamic
                    || (font.glyphTable.Count == 0 && font.characterTable.Count == 0))
                    continue;

                using var serialized = new SerializedObject(font);
                if (serialized.FindProperty("m_ClearDynamicDataOnBuild")?.boolValue != true)
                    continue;

                font.ClearFontAssetData(true);
                TMPro_EventManager.ON_FONT_PROPERTY_CHANGED(true, font);
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssetIfDirty(font);
                count++;
            }

            return count;
        }
    }
}
