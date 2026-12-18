using TMPro;
using UnityEditor;
using UnityEngine;

namespace BMC.UI.Editor
{
    [CustomEditor(typeof(UIText))]
    [CanEditMultipleObjects]
    public sealed class UITextEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Localization Preview", EditorStyles.boldLabel);

            var translate = LocalizationPreview.Translate;
            if (translate == null)
                EditorGUILayout.HelpBox("Register a project localization reader to preview translated text.", MessageType.Info);
            using (new EditorGUI.DisabledScope(translate == null))
                LocalizationPreview.DrawLanguageButtons(lang => Preview(lang, translate));
        }

        private void Preview(SystemLanguage language, System.Func<string, SystemLanguage, string> translate)
        {
            foreach (UIText item in targets)
            {
                var properties = new SerializedObject(item);
                var key = properties.FindProperty("key").stringValue;
                var text = properties.FindProperty("text").objectReferenceValue as TMP_Text;
                if (string.IsNullOrEmpty(key) || text == null) continue;

                var result = translate(key, language);
                if (result == null) continue;
                Undo.RecordObject(text, "Preview localized text");
                text.text = result;
                PrefabUtility.RecordPrefabInstancePropertyModifications(text);
            }
        }
    }
}
