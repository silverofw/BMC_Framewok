using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HybridCLR;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace BMC.Update
{
    /// <summary>
    /// 出包後的自檢：在真正的 IL2CPP 包裡，把熱更組件的每個方法先轉換一遍（不執行），
    /// 抓出「母包沒有這個泛型、也沒辦法解譯」這類編輯器裡看不到、玩家走到才會壞的地方。
    ///
    /// 只有啟動參數帶 -bmcCheckHotMethods 才會跑，跑完寫報告就關程式；一般啟動完全不經過這裡。
    ///   遊戲.exe -batchmode -nographics -bmcCheckHotMethods D:/report.txt
    /// 結束代碼：0 全過、1 有方法轉換失敗、2 檢查本身跑不起來。
    /// </summary>
    public static class HotMethodCheck
    {
        public const string Arg = "-bmcCheckHotMethods";

        /// <summary>泛型往下找的上限，避免互相套疊的型別找不完。</summary>
        private const int MaxGenerics = 20000;

        private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static;

        /// <summary>命令列要求自檢時，回傳報告路徑；沒有就回傳 null。</summary>
        public static string ReportPath(string[] args)
        {
            int at = Array.FindIndex(args, a => string.Equals(a, Arg, StringComparison.OrdinalIgnoreCase));
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        /// <summary>這次啟動是不是只為了自檢。是的話啟動流程只用安裝包內建的檔案，不連 CDN。</summary>
        public static bool Asked => ReportPath(Environment.GetCommandLineArgs()) != null;

        /// <summary>還沒輪到自檢，啟動就先失敗：寫報告並以代碼 2 結束，不要停在畫面上等逾時。</summary>
        public static void Fail(Exception e)
        {
            Finish(ReportPath(Environment.GetCommandLineArgs()), 2, "啟動途中失敗，還沒檢查到熱更方法：" + e);
        }

        /// <summary>有要求才跑。回傳 true 表示程式即將關閉，啟動流程不要再往下走。</summary>
        public static bool RunIfAsked(IReadOnlyList<string> dlls)
        {
            string path = ReportPath(Environment.GetCommandLineArgs());
            if (path == null) return false;

            int code;
            string report;
            try
            {
                code = Run(dlls, out report);
            }
            catch (Exception e)
            {
                code = 2;
                report = "檢查本身失敗：" + e;
            }
            Finish(path, code, report);
            return true;
        }

        private static void Finish(string path, int code, string report)
        {
            File.WriteAllText(path, report, new UTF8Encoding(false));
            Debug.Log($"[HotMethodCheck] 結束代碼 {code}，報告：{path}");
            Application.Quit(code);
        }

        private static int Run(IReadOnlyList<string> dlls, out string report)
        {
            var bad = new List<string>();
            var badGeneric = new List<string>();
            var generics = new HashSet<Type>();
            int types = 0, done = 0, skipped = 0;

            foreach (string dll in dlls)
            {
                string name = Path.GetFileNameWithoutExtension(dll);
                // 啟動時跑一次就關程式，不會卸載組件。
#pragma warning disable UAC0005
                Assembly assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);
#pragma warning restore UAC0005
                if (assembly == null) throw new InvalidOperationException("沒有載入熱更組件 " + name);

                foreach (Type type in assembly.GetTypes())
                {
                    types++;
                    // 開放泛型要有實際型別才能轉換，這裡測不到，只計數。
                    if (type.ContainsGenericParameters) { skipped++; continue; }

                    foreach (FieldInfo field in type.GetFields(Declared)) Collect(generics, field.FieldType);
                    Collect(generics, type.BaseType);

                    foreach (MethodInfo method in type.GetMethods(Declared))
                    {
                        if (method.ContainsGenericParameters) continue;
                        Collect(generics, method.ReturnType);
                        foreach (ParameterInfo p in method.GetParameters()) Collect(generics, p.ParameterType);
                    }
                    done += Convert(type, bad, ref skipped);
                }
            }

            // 用到的泛型再往下看：母包沒有的那些會改走解譯，它們自己的方法、欄位裡的泛型也要轉得過。
            int doneGeneric = 0, skippedGeneric = 0;
            var queue = new Queue<Type>(generics);
            while (queue.Count > 0 && generics.Count < MaxGenerics)
            {
                Type type = queue.Dequeue();
                doneGeneric += Convert(type, badGeneric, ref skippedGeneric);
                var inner = new HashSet<Type>();
                foreach (FieldInfo field in type.GetFields(Declared)) Collect(inner, field.FieldType);
                foreach (Type t in inner)
                    if (generics.Add(t)) queue.Enqueue(t);
            }

            // 一個方法都沒轉換，代表組件不是解譯執行（例如在編輯器），不能算過。
            if (done == 0) throw new InvalidOperationException("沒有任何方法被轉換，這份程式不是用 HybridCLR 載入熱更組件。");

            var sb = new StringBuilder();
            sb.AppendLine($"版本 {Application.version}　類別 {types}　轉換 {done}　略過開放泛型 {skipped}");
            sb.AppendLine($"泛型型別 {generics.Count}　走解譯的方法 {doneGeneric}　略過開放泛型 {skippedGeneric}　沒查完 {queue.Count}");
            sb.AppendLine($"熱更方法失敗 {bad.Count}");
            foreach (string s in bad) sb.AppendLine("  " + s);
            sb.AppendLine($"泛型方法失敗 {badGeneric.Count}（只列出，不影響結束代碼：可能是遊戲不會呼叫的方法）");
            foreach (string s in badGeneric) sb.AppendLine("  " + s);
            report = sb.ToString();
            return bad.Count == 0 ? 0 : 1;
        }

        /// <summary>逐一轉換這個型別的方法與建構子，回傳走解譯且轉換成功的數量。沒有內容的抽象、介面方法不算。</summary>
        private static int Convert(Type type, List<string> bad, ref int skipped)
        {
            int done = 0;
            foreach (MethodInfo method in type.GetMethods(Declared))
            {
                if (method.IsAbstract) continue;
                if (method.ContainsGenericParameters) { skipped++; continue; }
                done += Convert(type, method.Name, method, bad);
            }
            foreach (ConstructorInfo found in type.GetConstructors(Declared))
            {
                // PreJitMethod 的簽章只收 MethodInfo，但 IL2CPP 兩者是同一種物件，引擎只讀裡面的方法指標。
                ConstructorInfo constructor = found;
                done += Convert(type, constructor.Name, UnsafeUtility.As<ConstructorInfo, MethodInfo>(ref constructor), bad);
            }
            return done;
        }

        private static int Convert(Type type, string name, MethodInfo method, List<string> bad)
        {
            try
            {
                return RuntimeApi.PreJitMethod(method) ? 1 : 0;
            }
            catch (Exception e)
            {
                bad.Add($"{type}.{name}\t{Line(e)}");
                return 0;
            }
        }

        private static void Collect(HashSet<Type> into, Type type)
        {
            while (type != null && type.HasElementType) type = type.GetElementType();
            if (type == null || !type.IsGenericType || type.ContainsGenericParameters || !into.Add(type)) return;
            foreach (Type arg in type.GetGenericArguments()) Collect(into, arg);
        }

        private static string Line(Exception e)
        {
            return e.GetType().Name + ": " + (e.Message ?? "").Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
