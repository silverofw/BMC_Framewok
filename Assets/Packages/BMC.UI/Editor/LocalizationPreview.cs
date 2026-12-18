using System;
using UnityEditor;
using UnityEngine;

namespace BMC.UI.Editor
{
    public static class LocalizationPreview
    {
        /// <summary>Register a project-specific table reader from an Editor initialization hook.</summary>
        public static Func<string, SystemLanguage, string> Translate { get; set; }

        internal static void DrawLanguageButtons(Action<SystemLanguage> preview)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("EN")) preview(SystemLanguage.English);
                if (GUILayout.Button("TC")) preview(SystemLanguage.ChineseTraditional);
                if (GUILayout.Button("SC")) preview(SystemLanguage.ChineseSimplified);
                if (GUILayout.Button("JP")) preview(SystemLanguage.Japanese);
            }
        }
    }
}
