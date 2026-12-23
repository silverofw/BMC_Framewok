using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace BMC.Build.Editor
{
    /// <summary>
    /// BMC/Build/字型 選單：匯出字集、檢查缺字、重新產生子集。
    /// 收字與檢查都在 C# 做；只有「重新產生子集」要用 Python + fontTools（Tools~/font_subset.py）。
    /// </summary>
    public static class FontSubsetMenu
    {
        private const string Tag = "[FontSubset]";
        private const string Title = "字型子集";
        private const string InstallHint = "py -m pip install fonttools";

        [MenuItem("BMC/Build/字型/匯出字集", false, 420)]
        private static void MenuExport()
        {
            FontSubsetSettings settings = LoadSettings();
            if (settings == null) return;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "收字中…", 0.5f);
                FontCharsetResult result = FontSubsetChecker.ExportCharsets(settings.ToJob());
                foreach (string w in result.Warnings) Debug.LogWarning($"{Tag} {w}");
                string perLang = string.Join("、", result.Languages.Select(l => $"{l} {result.Sets[l].Count}"));
                Debug.Log($"{Tag} 字集已匯出到 {FontSubsetSettings.OutputFolder}/（{perLang}）。");
                EditorUtility.DisplayDialog(Title, $"字集已匯出到\n{FontSubsetSettings.OutputFolder}/\n\n各語言字數：{perLang}", "好");
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} 匯出字集失敗：{e}");
                EditorUtility.DisplayDialog(Title, "匯出字集失敗：\n" + e.Message, "好");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem("BMC/Build/字型/檢查缺字", false, 421)]
        private static void MenuCheck()
        {
            if (LoadSettings() == null) return;
            int code;
            FontCheckReport report;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "收字並比對字型中…", 0.5f);
                code = FontSubsetGate.Run(withoutPlayer: false, out report);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            ShowCheckDialog(code, report);
        }

        [MenuItem("BMC/Build/字型/重新產生子集", false, 422)]
        private static void MenuRegenerate()
        {
            FontSubsetSettings settings = LoadSettings();
            if (settings == null) return;
            FontSubsetJob job = settings.ToJob();

            var missingSources = job.Fonts.Where(f => !File.Exists(Path.Combine(job.Root, f.sourceFont))).ToList();
            if (missingSources.Count > 0)
            {
                EditorUtility.DisplayDialog(Title, "找不到完整字型，無法產生子集：\n"
                                                   + string.Join("\n", missingSources.Select(f => $"[{f.name}] {f.sourceFont}")), "好");
                return;
            }

            string script = FindScript();
            if (script == null)
            {
                EditorUtility.DisplayDialog(Title, "找不到 BMC.Build 套件裡的 Tools~/font_subset.py。", "好");
                return;
            }

            string[] python = FindPython();
            if (python == null)
            {
                EditorUtility.DisplayDialog(Title,
                    "找不到裝有 fontTools 的 Python 3。\n\n先安裝 Python 3（https://www.python.org/），再在命令列執行：\n\n"
                    + InstallHint + "\n\n裝好後再按一次「重新產生子集」。", "好");
                return;
            }

            if (!EditorUtility.DisplayDialog(Title,
                    "會依目前的字集重新產生並覆蓋這些字型：\n"
                    + string.Join("\n", job.Fonts.Select(f => $"[{f.name}] {f.outputFont}")), "產生", "取消"))
                return;

            var log = new StringBuilder();
            bool ok = true;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "收字中…", 0f);
                FontCharsetResult result = FontSubsetChecker.ExportCharsets(job);
                foreach (string w in result.Warnings) Debug.LogWarning($"{Tag} {w}");

                for (int i = 0; i < job.Fonts.Count; i++)
                {
                    FontSubsetTarget f = job.Fonts[i];
                    var args = new List<string>(python.Skip(1))
                    {
                        script,
                        "--source", Path.Combine(job.Root, f.sourceFont),
                        "--charset", Path.Combine(job.OutputDir, FontSubsetChecker.CharsetFileName(f.name)),
                        "--out", Path.Combine(job.Root, f.outputFont),
                        "--family", f.familyName.Trim(),
                        "--postscript", f.PostScriptName,
                        "--unique-suffix=" + (f.uniqueIdSuffix ?? ""), // 用 = 連起來，後綴以 - 開頭也不會被當成參數
                    };
                    string progressText = $"產生 {f.name}（{i + 1}/{job.Fonts.Count}）…";
                    int exit = RunProcess(python[0], args, out string output, progressText, (float)i / job.Fonts.Count, cancelable: true);
                    log.AppendLine($"[{f.name}] {output.Trim()}");
                    if (exit != 0)
                    {
                        ok = false;
                        Debug.LogError($"{Tag} 產生 {f.name} 失敗（結束碼 {exit}）：\n{output}");
                        break;
                    }
                    Debug.Log($"{Tag} 已產生 {f.outputFont}：{output.Trim()}");
                }
            }
            catch (Exception e)
            {
                ok = false;
                Debug.LogError($"{Tag} 重新產生子集失敗：{e}");
                log.AppendLine(e.Message);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            foreach (FontSubsetTarget f in job.Fonts)
            {
                string assetPath = f.outputFont.Replace('\\', '/');
                if (assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.StartsWith("Packages/", StringComparison.Ordinal))
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }

            if (!ok)
            {
                EditorUtility.DisplayDialog(Title, "重新產生子集失敗，詳情看 Console：\n\n" + Truncate(log.ToString(), 1200), "好");
                return;
            }

            int code;
            FontCheckReport report;
            try
            {
                EditorUtility.DisplayProgressBar(Title, "重新檢查缺字…", 1f);
                code = FontSubsetGate.Run(withoutPlayer: false, out report);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            ShowCheckDialog(code, report);
        }

        [MenuItem("BMC/Build/字型/匯出字集", true)]
        [MenuItem("BMC/Build/字型/檢查缺字", true)]
        [MenuItem("BMC/Build/字型/重新產生子集", true)]
        private static bool MenuValidate()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
        }

        // =========================================================

        private static FontSubsetSettings LoadSettings()
        {
            FontSubsetSettings settings = FontSubsetSettings.Find(out bool ambiguous);
            if (settings == null)
            {
                EditorUtility.DisplayDialog(Title, ambiguous
                    ? "專案裡有不只一份 Font Subset Settings，請只留一份（清單在 Console）。"
                    : "專案裡還沒有字型子集設定。\n\n請用 Assets > Create > BMC > Font Subset Settings 建立一份。", "好");
                return null;
            }

            var errors = new List<string>();
            if (!settings.Validate(errors))
            {
                Debug.LogError($"{Tag} 字型子集設定有問題：\n  " + string.Join("\n  ", errors));
                EditorUtility.DisplayDialog(Title, "設定有問題：\n" + Truncate(string.Join("\n", errors), 1200), "好");
                Selection.activeObject = settings;
                return null;
            }
            return settings;
        }

        private static void ShowCheckDialog(int code, FontCheckReport report)
        {
            string path = $"{FontSubsetSettings.OutputFolder}/{FontSubsetChecker.CheckFile}";
            switch (code)
            {
                case FontSubsetGate.ExitOk when report != null:
                {
                    var sb = new StringBuilder("子集沒有缺字。\n");
                    foreach (FontCheckEntry f in report.Fonts)
                    {
                        int notFull = FontCheckReport.CountCodePoints(f.NotInFullFont);
                        sb.Append($"\n[{f.Name}] 需要 {f.Needed} 字");
                        if (notFull > 0) sb.Append($"；完整字型本來就沒有 {notFull} 字（交給系統字型）");
                    }
                    sb.Append($"\n\n完整報告：{path}");
                    EditorUtility.DisplayDialog(Title, sb.ToString(), "好");
                    break;
                }
                case FontSubsetGate.ExitMissing when report != null:
                {
                    var sb = new StringBuilder($"子集缺 {report.MissingCount} 個字，打包會被擋下。\n");
                    foreach (FontCheckEntry f in report.Fonts)
                    {
                        int n = FontCheckReport.CountCodePoints(f.MissingInBuild);
                        if (n > 0) sb.Append($"\n[{f.Name}] 缺 {n} 字：{Truncate(f.MissingInBuild, 80)}");
                    }
                    sb.Append($"\n\n請按 BMC/Build/字型/重新產生子集。\n完整報告：{path}");
                    EditorUtility.DisplayDialog(Title, sb.ToString(), "好");
                    break;
                }
                default:
                    EditorUtility.DisplayDialog(Title, "檢查沒有跑完，原因看 Console。", "好");
                    break;
            }
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "…";

        // ---------------- Python ----------------

        private static string[] _python;

        /// <summary>找裝有 fontTools 的 Python 3：依序試 py -3、python、python3。回傳 [執行檔, 前置參數…]，找不到回傳 null。</summary>
        private static string[] FindPython()
        {
            if (_python != null) return _python;
            string[][] candidates =
            {
                new[] { "py", "-3" },
                new[] { "python" },
                new[] { "python3" },
            };
            foreach (string[] c in candidates)
            {
                var args = new List<string>(c.Skip(1)) { "-c", "import sys, fontTools; assert sys.version_info >= (3, 6)" };
                try
                {
                    if (RunProcess(c[0], args, out _, null, 0f, cancelable: false, timeoutMs: 30000) == 0)
                        return _python = c;
                }
                catch (Exception)
                {
                    // 這台機器沒有這個執行檔，換下一個
                }
            }
            return null;
        }

        private static string FindScript([CallerFilePath] string thisFile = "")
        {
            var candidates = new List<string>();
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(FontSubsetMenu).Assembly);
            if (package != null && !string.IsNullOrEmpty(package.resolvedPath))
                candidates.Add(Path.Combine(package.resolvedPath, "Tools~", "font_subset.py"));
            if (!string.IsNullOrEmpty(thisFile))
            {
                // Editor/FontSubset/FontSubsetMenu.cs → 套件根目錄
                string root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(thisFile)));
                if (root != null) candidates.Add(Path.Combine(root, "Tools~", "font_subset.py"));
            }
            return candidates.FirstOrDefault(File.Exists);
        }

        /// <summary>照 Windows（CommandLineToArgvW）的規則把參數包起來。</summary>
        private static string QuoteArg(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in a)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1).Append('"');
                }
                else
                {
                    sb.Append('\\', backslashes).Append(c);
                }
                backslashes = 0;
            }
            sb.Append('\\', backslashes * 2).Append('"');
            return sb.ToString();
        }

        private static int RunProcess(string exe, IEnumerable<string> args, out string output, string progressText,
                                      float progress, bool cancelable, int timeoutMs = 30 * 60 * 1000)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = string.Join(" ", args.Select(QuoteArg)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = FontSubsetSettings.ProjectRoot,
            };
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";

            var buffer = new StringBuilder();
            object gate = new object();
            using (var p = new Process { StartInfo = psi })
            {
                p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (gate) buffer.AppendLine(e.Data); };
                p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (gate) buffer.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                var watch = Stopwatch.StartNew();
                while (!p.WaitForExit(200))
                {
                    bool cancel = false;
                    if (progressText != null)
                    {
                        string text = $"{progressText}（{watch.Elapsed.TotalSeconds:0} 秒）";
                        cancel = cancelable
                            ? EditorUtility.DisplayCancelableProgressBar(Title, text, progress)
                            : DisplayProgress(text, progress);
                    }
                    if (cancel || watch.ElapsedMilliseconds > timeoutMs)
                    {
                        try { p.Kill(); } catch (InvalidOperationException) { }
                        p.WaitForExit();
                        lock (gate) output = buffer + (cancel ? "\n已取消。" : "\n逾時，已中止。");
                        return -1;
                    }
                }
                p.WaitForExit(); // 等非同步讀取收尾
                lock (gate) output = buffer.ToString();
                return p.ExitCode;
            }
        }

        private static bool DisplayProgress(string text, float progress)
        {
            EditorUtility.DisplayProgressBar(Title, text, progress);
            return false;
        }
    }
}
