using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace InfiniteMap.Unity
{
    /// <summary>
    /// 一格 chunk 怎麼寫進硬碟（BMC.InfiniteMap 1.1.6）。
    /// 1. 先寫旁邊的暫存檔再換過去：寫到一半被關掉，原本那份還在。
    /// 2. 每次抄好內容先拿一個序號；輪到寫的時候，那個檔已經寫過更新的就不寫。連存兩次時，後抄的可能先寫完，舊的不能再蓋上去。
    /// </summary>
    [global::Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class ChunkFile
    {
        /// <summary>寫不進去（防毒、雲端同步剛好開著那個檔）時再試幾次。</summary>
        const int Retries = 5;
        const string TempSuffix = ".tmp";

        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly object gate = new object();
        /// <summary>只會變大；離開 Play 也不歸零，還沒寫完的舊序號才不會跟新的撞在一起。</summary>
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static long last;
        /// <summary>每個檔寫過最新的是第幾號。</summary>
        static readonly Dictionary<string, long> written = new Dictionary<string, long>();

        /// <summary>抄內容的當下（主執行緒）拿一個序號；數字大的比較新。</summary>
        public static long NextTicket() => Interlocked.Increment(ref last);

        /// <summary>
        /// 寫一格。這個檔已經寫過序號更大的就不寫、回 false。寫不進去會丟例外，原本的檔不動。
        /// 哪個執行緒呼叫都可以，一次只寫一個檔。
        /// </summary>
        public static bool Write(string path, byte[] data, long ticket)
        {
            lock (gate)
            {
                if (written.TryGetValue(path, out long newest) && newest > ticket)
                    return false;
                Replace(path, data);
                written[path] = ticket;
                return true;
            }
        }

        /// <summary>內容是剛從檔案讀出來再改的（搬一個實體過去）：不比序號，照寫。</summary>
        public static void Write(string path, byte[] data)
        {
            lock (gate)
                Replace(path, data);
        }

        static void Replace(string path, byte[] data)
        {
            string temp = path + TempSuffix;
            for (int left = Retries - 1; ; left--)
            {
                try
                {
                    using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        file.Write(data, 0, data.Length);
                        // 真的寫到硬碟才換過去，不然斷電時換過去的可能是空的
                        file.Flush(true);
                    }
                    // File.Replace 要求目的檔已經在，兩個檔在同一個磁碟
                    if (File.Exists(path))
                        File.Replace(temp, path, null);
                    else
                        File.Move(temp, path);
                    return;
                }
                catch (Exception e) when (left > 0 && (e is IOException || e is UnauthorizedAccessException))
                {
                    Thread.Sleep(10);
                }
            }
        }
    }
}
