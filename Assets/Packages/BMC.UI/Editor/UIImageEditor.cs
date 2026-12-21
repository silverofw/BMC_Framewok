using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BMC.UI.Editor
{
    [CustomEditor(typeof(UIImage))]
    [CanEditMultipleObjects]
    public sealed class UIImageEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            if (targets.Cast<UIImage>().Any(t => t.HasLegacyData))
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox("這個元件還有舊格式的語系圖（清單），執行期仍讀得到，"
                                        + "但 Inspector 只顯示新格式。轉換後就能在上方的字典編輯。",
                    MessageType.Warning);
                if (GUILayout.Button("轉換成新格式"))
                {
                    foreach (UIImage item in targets)
                    {
                        Undo.RecordObject(item, "Migrate UIImage sprites");
                        if (item.MigrateLegacyData())
                        {
                            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                            EditorUtility.SetDirty(item);
                        }
                    }
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Localization Preview", EditorStyles.boldLabel);
            LocalizationPreview.DrawLanguageButtons(Preview);
        }

        private void Preview(SystemLanguage language)
        {
            foreach (UIImage item in targets)
            {
                var image = item.GetComponent<Image>();
                if (image == null) continue;

                Undo.RecordObject(image, "Preview localized image");
                item.Local(language);
                PrefabUtility.RecordPrefabInstancePropertyModifications(image);
            }
        }

        /// <summary>
        /// 把專案裡所有 prefab 與目前開著的場景中的 UIImage 舊資料轉成新格式。
        /// 先轉 prefab 再轉場景，場景裡的 prefab 實例才不會留下多餘的覆寫。
        /// </summary>
        [MenuItem("BMC/UI/轉換 UIImage 語系圖")]
        public static void MigrateProject()
        {
            int prefabs = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || !asset.GetComponentsInChildren<UIImage>(true).Any(i => i.HasLegacyData))
                    continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool changed = false;
                    foreach (var item in root.GetComponentsInChildren<UIImage>(true))
                    {
                        changed |= item.MigrateLegacyData();
                    }
                    if (changed)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        prefabs++;
                        Debug.Log($"[UIImage] 已轉換 {path}");
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            int sceneObjects = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var go in scene.GetRootGameObjects())
                {
                    foreach (var item in go.GetComponentsInChildren<UIImage>(true))
                    {
                        Undo.RecordObject(item, "Migrate UIImage sprites");
                        if (!item.MigrateLegacyData()) continue;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                        EditorSceneManager.MarkSceneDirty(scene);
                        sceneObjects++;
                    }
                }
            }

            Debug.Log($"[UIImage] 轉換完成：prefab {prefabs} 個，開著的場景裡 {sceneObjects} 個元件（場景要自行存檔）。");
        }
    }
}
