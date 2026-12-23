using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BMC.Core
{

    /// <summary>
    /// 一個靜態的日誌服務，使用 UniTask 進行非同步處理。
    /// 可將舊日誌壓縮、上傳，重新命名已上傳的 LOG 檔並刪除 ZIP 檔。
    /// </summary>
    // 寫檔器與 HttpClient 要跨 Play 共用（開著的檔案不能被清掉重建），整個型別不自動清理
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class LogService
    {
        // --- 可配置的設定 ---
        private static string LogServerUrl = "https://your-log-server.com/api/upload";
        public static void SetUploadUrl(string url) { if (!string.IsNullOrWhiteSpace(url)) LogServerUrl = url.Trim(); }
        private const string UploadedFileSuffix = ".uploaded"; // 重新命名使用的後綴

        // --- 內部狀態變數 ---
        private static StreamWriter logWriter;
        private static string logFilePath;
        private static LogService instance;
        private static readonly HttpClient httpClient = new HttpClient();

        // 每一則 log 都會經過這裡：整行在共用緩衝組好再一次寫出，不為每則 log 另外配置字串。
        private static readonly object lineLock = new object();
        private static readonly System.Text.StringBuilder lineBuilder = new System.Text.StringBuilder(512);
        private static char[] lineChars = new char[1024];
        private const int MaxKeptLineChars = 16 * 1024;

        private LogService() { }

        /// <summary>
        /// 初始化日誌服務。必須從主包 (AOT) 的程式碼中呼叫。
        /// </summary>
        /// <param name="enableUpload">是否啟用日誌上傳功能。</param>
        public static void Init(bool enableUpload)
        {
            if (instance != null) return;
            instance = new LogService();

            try
            {
                string logDirectory = Path.Combine(Application.persistentDataPath, "Logs");
                if (!Directory.Exists(logDirectory))
                {
                    Directory.CreateDirectory(logDirectory);
                }

                string fileName = $"GameLog_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log";
                logFilePath = Path.Combine(logDirectory, fileName);

                logWriter = new StreamWriter(logFilePath, true, System.Text.Encoding.UTF8)
                {
                    AutoFlush = true
                };

                // 根據傳入的參數決定是否啟用上傳功能
                if (enableUpload)
                {
                    Debug.Log("[LogService] 日誌上傳功能已啟用。");
                    // 使用 UniTask.RunOnThreadPool 將耗時操作放到背景執行緒，避免阻塞主執行緒
                    ProcessPreviousLogsAsync(logDirectory, logFilePath).Forget(e => Debug.Log($"[LogService] 處理舊日誌時發生未捕獲的 UniTask 錯誤: {e}"));
                }
                else
                {
                    Debug.Log("[LogService] 日誌上傳功能已禁用。");
                }

                Application.logMessageReceived += HandleLog;
                Application.quitting += Close;

                Debug.Log($"日誌系統已啟動。日誌檔案路徑: {logFilePath}");
            }
            catch (Exception e)
            {
                Debug.Log($"無法初始化日誌系統: {e.Message}");
                logWriter = null;
            }
        }

        /// <summary>
        /// 在背景執行緒中處理舊的日誌檔案。
        /// </summary>
        private static async UniTask ProcessPreviousLogsAsync(string logDirectory, string currentLogPath)
        {
            // 將檔案操作放在背景執行緒
            var (zipFilePath, logFilesToRename) = await UniTask.RunOnThreadPool(() =>
            {
                try
                {
                    var oldLogFiles = Directory.GetFiles(logDirectory, "*.log")
                                               .Where(file => file != currentLogPath)
                                               .ToList();

                    if (oldLogFiles.Count == 0)
                    {
                        Debug.Log("[LogService] 沒有找到舊的日誌檔案需要處理。");
                        return (null, null);
                    }

                    Debug.Log($"[LogService] 找到 {oldLogFiles.Count} 個舊日誌檔案，準備壓縮...");

                    string zipFileName = $"Logs_Archive_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip";
                    string zipPath = Path.Combine(logDirectory, zipFileName);

                    using (var zipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                    {
                        foreach (var logFile in oldLogFiles)
                        {
                            zipArchive.CreateEntryFromFile(logFile, Path.GetFileName(logFile));
                        }
                    }
                    Debug.Log($"[LogService] 舊日誌已壓縮至: {zipPath}");
                    return (zipPath, oldLogFiles);
                }
                catch (Exception e)
                {
                    Debug.Log($"[LogService] 壓縮舊日誌時發生錯誤: {e.Message}\n{e.StackTrace}");
                    return (null, null);
                }
            });

            // 如果沒有產生 zip 檔，則提前退出
            if (string.IsNullOrEmpty(zipFilePath)) return;

            try
            {
                // 上傳與檔案操作
                Debug.Log($"[LogService] 開始上傳日誌壓縮檔: {Path.GetFileName(zipFilePath)}");
                bool uploadSuccess = await UploadLogArchiveAsync(zipFilePath);

                if (uploadSuccess)
                {
                    Debug.Log("[LogService] 日誌上傳成功！正在清理與封存檔案...");

                    // 1. 重新命名已壓縮的舊 .log 檔案作為備份
                    foreach (var logFile in logFilesToRename)
                    {
                        File.Move(logFile, logFile + UploadedFileSuffix);
                    }

                    // 2. 刪除已上傳的 .zip 壓縮檔
                    File.Delete(zipFilePath);

                    Debug.Log("[LogService] 檔案清理與封存完畢。");
                }
                else
                {
                    Debug.Log("[LogService] 日誌上傳失敗。舊的日誌檔案將被保留，待下次啟動時重試。");
                }
            }
            catch (Exception e)
            {
                Debug.Log($"[LogService] 上傳或清理檔案時發生錯誤: {e.Message}\n{e.StackTrace}");
            }
        }

        /// <summary>
        /// 使用 HttpClient 上傳指定的檔案。
        /// </summary>
        private static async UniTask<bool> UploadLogArchiveAsync(string filePath)
        {
            if (LogServerUrl.Contains("your-log-server.com"))
            {
                Debug.LogWarning("[LogService] 未設定有效的日誌伺服器 URL，跳過上傳。");
                return false;
            }

            try
            {
                using (var content = new MultipartFormDataContent())
                using (var fileStream = File.OpenRead(filePath))
                {
                    var streamContent = new StreamContent(fileStream);
                    content.Add(streamContent, "file", Path.GetFileName(filePath));

                    await UniTask.SwitchToThreadPool();
                    var response = await httpClient.PostAsync(LogServerUrl, content);
                    await UniTask.SwitchToMainThread();

                    if (response.IsSuccessStatusCode)
                    {
                        string responseContent = await response.Content.ReadAsStringAsync();
                        Debug.Log($"[LogService] 上傳成功。伺服器回應: {responseContent}");
                        return true;
                    }
                    else
                    {
                        string errorContent = await response.Content.ReadAsStringAsync();
                        Debug.LogError($"[LogService] 上傳失敗。伺服器狀態碼: {response.StatusCode}, 回應: {errorContent}");
                        return false;
                    }
                }
            }
            catch (Exception e)
            {
                await UniTask.SwitchToMainThread();
                Debug.LogError($"[LogService] 上傳檔案時發生網路或 IO 錯誤: {e.Message}");
                return false;
            }
        }

        private static void Close()
        {
            Debug.Log($"[LogService] App關閉。總運行時間: {Time.realtimeSinceStartup:F2} 秒。");
            Application.logMessageReceived -= HandleLog;
            Application.quitting -= Close;
            if (logWriter != null)
            {
                logWriter.Close();
                logWriter = null;
            }
            instance = null;
        }

        #region Unchanged Methods
        private static void HandleLog(string logString, string stackTrace, LogType type)
        {
            if (logWriter == null) return;
            bool withStack = type == LogType.Error || type == LogType.Exception;
            try
            {
                WriteLine(TypeName(type), logString, withStack ? stackTrace : null, withStack);
            }
            catch (Exception e)
            {
                Debug.Log($"寫入日誌檔案失敗: {e.Message}");
            }
        }

        public static void WriteCustomLog(string message)
        {
            if (logWriter != null)
            {
                WriteLine("CUSTOM", message, null, false);
            }
        }

        private static string TypeName(LogType type)
        {
            switch (type)
            {
                case LogType.Error: return "Error";
                case LogType.Assert: return "Assert";
                case LogType.Warning: return "Warning";
                case LogType.Log: return "Log";
                case LogType.Exception: return "Exception";
                default: return type.ToString();
            }
        }

        /// <summary>寫一行「[時:分:秒][標籤] 內容」，withStack 時換行接堆疊。整行只呼叫一次 Write，AutoFlush 也只沖一次。</summary>
        private static void WriteLine(string tag, string message, string stackTrace, bool withStack)
        {
            lock (lineLock)
            {
                DateTime now = DateTime.Now;
                var sb = lineBuilder;
                sb.Clear();
                sb.Append('[');
                AppendTwoDigits(sb, now.Hour).Append(':');
                AppendTwoDigits(sb, now.Minute).Append(':');
                AppendTwoDigits(sb, now.Second).Append("][").Append(tag).Append("] ").Append(message);
                if (withStack)
                    sb.Append('\n').Append(stackTrace);
                sb.Append(Environment.NewLine);

                int length = sb.Length;
                if (lineChars.Length < length)
                    lineChars = new char[Mathf.NextPowerOfTwo(length)];
                sb.CopyTo(0, lineChars, 0, length);
                logWriter.Write(lineChars, 0, length);

                // 偶爾一則特別長的訊息不要讓緩衝一直佔著
                if (length > MaxKeptLineChars)
                {
                    lineChars = new char[1024];
                    sb.Clear();
                    sb.Capacity = 512;
                }
            }
        }

        private static System.Text.StringBuilder AppendTwoDigits(System.Text.StringBuilder sb, int value)
            => sb.Append((char)('0' + value / 10)).Append((char)('0' + value % 10));
        #endregion
    }
}
