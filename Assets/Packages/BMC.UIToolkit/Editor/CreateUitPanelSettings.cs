using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.UIToolkit.Editor
{
    /// <summary>
    /// 建立 UI Toolkit 的 PanelSettings 資產（ICU 資料要靠資產 import）。
    /// 路徑可由專案覆寫 <see cref="ThemePath"/>／<see cref="OutPath"/>。
    /// </summary>
    public static class CreateUitPanelSettings
    {
        public static string ThemePath = "Assets/Samples/UIT/UI/UIT_Theme.tss";
        public static string OutPath = "Assets/Resources/UITPanelSettings.asset";
        const float SortingOrder = 100f;

        [MenuItem("BMC/UI/建立 UIT PanelSettings 資產")]
        public static void Create()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null)
            {
                Debug.LogError($"[UIT] 找不到主題：{ThemePath}");
                return;
            }

            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(OutPath);
            bool isNew = settings == null;
            if (isNew)
                settings = ScriptableObject.CreateInstance<PanelSettings>();

            settings.themeStyleSheet = theme;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.sortingOrder = SortingOrder;

            if (isNew)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(OutPath)!.Replace('\\', '/'));
                AssetDatabase.CreateAsset(settings, OutPath);
            }
            else
            {
                EditorUtility.SetDirty(settings);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[UIT] {(isNew ? "已建立" : "已更新")} {OutPath}。ICU 資料由 Editor 在 import 時指派。");
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }
    }
}
