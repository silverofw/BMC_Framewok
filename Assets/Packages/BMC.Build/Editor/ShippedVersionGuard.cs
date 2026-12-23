using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 擋下「用已經發出的版本號重打」。由 <see cref="BuildProfile.protectShippedVersions"/> 開啟，預設關閉。
    ///
    /// 【為什麼要擋】重打會覆寫 CDN 資料夾裡同版本號的資源與 BuildBaseline 的母包基準。
    /// CDN 是整個資料夾一起部署的，下次不管部署哪個通路，玩家手上的舊母包都會拿到新母包的資源；
    /// 基準也不再對應玩家那份母包，之後出的熱更可能不相容。過程中不會有任何錯誤訊息。
    ///
    /// 【怎麼判斷已經發出】BuildBaseline/&lt;Build Profile&gt;/&lt;版本&gt;/ 有檔案在 git 版控裡就算。
    /// 基準資料夾本來就要在出貨時進版控(見 <see cref="BaseFreeze"/>)，所以打失敗、還沒 commit 的版本可以直接重打。
    /// 查的是 git 而不是資料夾在不在，本機刪掉基準也照樣擋得住。
    /// git 不能用時改看資料夾：有基準就擋，寧可多擋。
    ///
    /// 只出熱更(BuildCodePatch)本來就要沿用同一個版本號，不受影響。
    /// </summary>
    public static class ShippedVersionGuard
    {
        /// <summary>確定要取代已發出的母包時才帶的命令列參數。</summary>
        public const string OverrideFlag = "-bmcReplaceShipped";

        const int GitTimeoutMs = 30000;

        /// <summary>可以打就回 true；不行會印出原因並回 false。</summary>
        internal static bool Check(BuildProfile profile)
        {
            if (!profile.protectShippedVersions)
                return true;

            string dir = BaseFreeze.BaselineDirectory();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            if (!IsShipped(projectRoot, dir, out string evidence))
                return true;

            string version = $"{BuildScript.GetActiveProfileName()} {Application.version}";
            if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, OverrideFlag, StringComparison.OrdinalIgnoreCase)))
            {
                Debug.LogWarning($"[ShippedVersionGuard] {version} 已經發出（{evidence}），"
                                 + $"因為帶了 {OverrideFlag} 所以繼續，CDN 資料夾與母包基準會被覆寫。");
                return true;
            }

            Debug.LogError($"[ShippedVersionGuard] {version} 已經發出（{evidence}），已中止，沒有改動任何檔案。\n"
                           + "要出新母包請先調高版本號；只更新內容請改用「只出熱更」(CI.BuildCodePatch)。\n"
                           + $"確定要取代已發出的母包才加 {OverrideFlag}。");
            return false;
        }

        /// <summary>這個版本的母包基準是不是已經進版控。evidence 說明依據。</summary>
        public static bool IsShipped(string projectRoot, string baselineDirectory, out string evidence)
        {
            if (TryListTracked(projectRoot, baselineDirectory, out bool tracked, out string gitError))
            {
                evidence = tracked ? "母包基準已進版控" : null;
                return tracked;
            }

            bool exists = Directory.Exists(baselineDirectory)
                          && Directory.EnumerateFileSystemEntries(baselineDirectory).Any();
            evidence = exists ? $"有母包基準，而且無法用 git 確認是否發出過：{gitError}" : null;
            return exists;
        }

        static bool TryListTracked(string projectRoot, string directory, out bool tracked, out string error)
        {
            tracked = false;
            error = null;
            var info = new ProcessStartInfo
            {
                FileName = "git",
                // --literal-pathspecs：Build Profile 名稱可能帶 [] 或 *，不能被當成萬用字元
                Arguments = $"--literal-pathspecs ls-files -- \"{directory.Replace('\\', '/')}\"",
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            try
            {
                using (var process = Process.Start(info))
                {
                    if (process == null)
                    {
                        error = "無法啟動 git";
                        return false;
                    }

                    // 兩條輸出都要非同步讀，否則逾時不會生效，輸出太多也會互相卡住
                    var stdout = new StringBuilder();
                    var stderr = new StringBuilder();
                    process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
                    process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    if (!process.WaitForExit(GitTimeoutMs))
                    {
                        try { process.Kill(); } catch { }
                        error = "git 逾時";
                        return false;
                    }
                    process.WaitForExit(); // 等非同步輸出讀完

                    if (process.ExitCode != 0)
                    {
                        error = stderr.ToString().Trim();
                        return false;
                    }
                    tracked = stdout.ToString().Trim().Length > 0;
                    return true;
                }
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }
    }
}
