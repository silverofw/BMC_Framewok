using UnityEditor;
using UnityEngine;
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
    }
}
