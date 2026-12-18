using System;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace BMC.EditorTools
{
    public sealed class OpenApiGenerator : EditorWindow
    {
        private string jsonFilePath = "";
        private string outputFolderPath = "Assets/CodePatch/Patch/Network/Generated";

        // 用於儲存 Editor 偏好設定的 Key
        private static string PreferencesKey => "BMC_OpenAPI_" + Application.dataPath + "_";
        private static string PREF_JSON_PATH => PreferencesKey + "JsonPath";
        private static string PREF_OUT_PATH => PreferencesKey + "OutPath";

        [MenuItem("BMC/OpenAPI 產生器")]
        public static void ShowWindow()
        {
            GetWindow<OpenApiGenerator>("OpenAPI 產生器");
        }

        private void OnEnable()
        {
            // 開啟視窗時，自動讀取上次儲存的路徑
            jsonFilePath = EditorPrefs.GetString(PREF_JSON_PATH, "");
            outputFolderPath = EditorPrefs.GetString(PREF_OUT_PATH, "Assets/CodePatch/Patch/Network/Generated");
        }

        private void OnDisable()
        {
            // 關閉視窗時，自動儲存當前的路徑
            EditorPrefs.SetString(PREF_JSON_PATH, jsonFilePath);
            EditorPrefs.SetString(PREF_OUT_PATH, outputFolderPath);
        }

        private void OnGUI()
        {
            GUILayout.Label("OpenAPI 3.1 to C# 產生器 (基於 ApiBase)", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            // 選擇 JSON 檔案
            GUILayout.BeginHorizontal();
            jsonFilePath = EditorGUILayout.TextField("OpenAPI JSON 路徑", jsonFilePath);
            if (GUILayout.Button("瀏覽", GUILayout.Width(60)))
            {
                string path = EditorUtility.OpenFilePanel("選擇 OpenAPI JSON", Application.dataPath, "json");
                if (!string.IsNullOrEmpty(path)) jsonFilePath = path;
            }
            GUILayout.EndHorizontal();

            // 選擇輸出資料夾
            GUILayout.BeginHorizontal();
            outputFolderPath = EditorGUILayout.TextField("輸出資料夾", outputFolderPath);
            if (GUILayout.Button("瀏覽", GUILayout.Width(60)))
            {
                string path = EditorUtility.OpenFolderPanel("選擇輸出資料夾", Application.dataPath, "");
                if (!string.IsNullOrEmpty(path))
                {
                    // 轉為相對路徑
                    if (path.StartsWith(Application.dataPath))
                        outputFolderPath = "Assets" + path.Substring(Application.dataPath.Length);
                    else
                        outputFolderPath = path;
                }
            }
            GUILayout.EndHorizontal();

            EditorGUILayout.Space();

            if (GUILayout.Button("產生 API 代碼", GUILayout.Height(40)))
            {
                if (string.IsNullOrEmpty(jsonFilePath) || !File.Exists(jsonFilePath))
                {
                    EditorUtility.DisplayDialog("錯誤", "請選擇有效的 JSON 檔案！", "確定");
                    return;
                }

                // 產檔前先儲存一下路徑狀態
                EditorPrefs.SetString(PREF_JSON_PATH, jsonFilePath);
                EditorPrefs.SetString(PREF_OUT_PATH, outputFolderPath);

                GenerateCode();
            }
        }

        private void GenerateCode()
        {
            try
            {
                var files = new OpenApiClientGenerator().Generate(File.ReadAllText(jsonFilePath));
                OpenApiClientGenerator.Write(outputFolderPath, files);
                AssetDatabase.Refresh();
                EditorUtility.DisplayDialog("成功", "API 程式碼已更新。", "確定");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OpenApiGenerator] 發生錯誤: {ex}");
                EditorUtility.DisplayDialog("錯誤", $"產生失敗，請查看 Console。\n{ex.Message}", "確定");
            }
        }
    }
}
