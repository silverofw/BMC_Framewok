using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace InfiniteMap.Unity
{
    /// <summary>
    /// 一格 chunk 怎麼讀寫硬碟（BMC.InfiniteMap 1.1.6；1.2.0 加逐檔壓縮）。
    /// 1. 先寫旁邊的暫存檔再換過去：寫到一半被關掉，原本那份還在。
    /// 2. 每次抄好內容先拿一個序號；輪到寫的時候，那個檔已經寫過更新的就不寫。連存兩次時，後抄的可能先寫完，舊的不能再蓋上去。
    /// 3. 玩家存檔壓縮格式：4 bytes 檔頭「MCZ1」＋原長度 int32（little endian）＋ DeflateStream（Fastest）；
    ///    未壓縮的舊檔開頭不是 MCZ1（ChunkProto 只會是 08/10/1A/20 或空檔），Unpack 原樣回傳。
    /// </summary>
    [global::Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class ChunkFile
    {
        /// <summary>寫不進去（防毒、雲端同步剛好開著那個檔）時再試幾次。</summary>
        const int Retries = 5;
        const string TempSuffix = ".tmp";
        const int HeaderSize = 8;

        /// <summary>
        /// 壓縮一格原始 protobuf 資料：檔頭「MCZ1」＋原長度 int32（little endian）＋ DeflateStream（Fastest）。
        /// 空資料原樣回傳；壓完沒有變小（含檔頭 >= 原長）也原樣回傳。
        /// </summary>
        public static byte[] Pack(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
                return raw;

            using var ms = new MemoryStream(Math.Min(raw.Length, 4096));
            ms.WriteByte((byte)'M');
            ms.WriteByte((byte)'C');
            ms.WriteByte((byte)'Z');
            ms.WriteByte((byte)'1');
            int len = raw.Length;
            ms.WriteByte((byte)(len & 0xFF));
            ms.WriteByte((byte)((len >> 8) & 0xFF));
            ms.WriteByte((byte)((len >> 16) & 0xFF));
            ms.WriteByte((byte)((len >> 24) & 0xFF));

            using (var deflate = new DeflateStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                deflate.Write(raw, 0, raw.Length);

            if (ms.Length >= raw.Length)
                return raw;

            return ms.ToArray();
        }

        /// <summary>
        /// 解壓一格資料：開頭是「MCZ1」才解，否則視為舊版未壓縮檔原樣回傳。
        /// 檔頭不完整、解壓失敗、或解出長度與檔頭不符時一律丟 <see cref="InvalidDataException"/>，不回半截資料。
        /// </summary>
        public static byte[] Unpack(byte[] data)
        {
            if (data == null || data.Length < 4
                || data[0] != (byte)'M' || data[1] != (byte)'C' || data[2] != (byte)'Z' || data[3] != (byte)'1')
                return data;

            if (data.Length < HeaderSize)
                throw new InvalidDataException($"Chunk 壓縮檔頭不完整（僅 {data.Length} bytes）。");

            int expectedLen = data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24);
            if (expectedLen < 0)
                throw new InvalidDataException($"Chunk 壓縮檔頭原長度無效：{expectedLen}。");

            try
            {
                using var input = new MemoryStream(data, HeaderSize, data.Length - HeaderSize, writable: false);
                using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream(Math.Min(expectedLen, 65536));
                byte[] buf = new byte[8192];
                int read;
                while ((read = deflate.Read(buf, 0, buf.Length)) > 0)
                {
                    if (output.Length + read > expectedLen)
                        throw new InvalidDataException($"Chunk 解壓長度超過檔頭宣告（預期 {expectedLen}）。");
                    output.Write(buf, 0, read);
                }

                if (output.Length != expectedLen)
                    throw new InvalidDataException($"Chunk 解壓長度不符：預期 {expectedLen}，實際 {output.Length}。");

                return output.ToArray();
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"Chunk 解壓失敗：{ex.Message}", ex);
            }
        }

        /// <summary>同步讀一格並自動解壓（未壓縮舊檔原樣回傳；壓縮檔損毀丟 <see cref="InvalidDataException"/>）。</summary>
        public static byte[] Read(string path) => Unpack(File.ReadAllBytes(path));

        /// <summary>非同步讀一格並自動解壓（未壓縮舊檔原樣回傳；壓縮檔損毀丟 <see cref="InvalidDataException"/>）。</summary>
        public static async Task<byte[]> ReadAsync(string path) => Unpack(await File.ReadAllBytesAsync(path));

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
