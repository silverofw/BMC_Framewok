using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HybridCLR;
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

        private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static;

        /// <summary>命令列要求自檢時，回傳報告路徑；沒有就回傳 null。</summary>
        public static string ReportPath(string[] args)
        {
            int at = Array.FindIndex(args, a => string.Equals(a, Arg, StringComparison.OrdinalIgnoreCase));
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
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
            File.WriteAllText(path, report, new UTF8Encoding(false));
            Debug.Log($"[HotMethodCheck] 結束代碼 {code}，報告：{path}");
            Application.Quit(code);
            return true;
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

                    int before = bad.Count;
                    foreach (MethodInfo method in type.GetMethods(Declared))
                    {
                        if (method.ContainsGenericParameters) { skipped++; continue; }
                        Collect(generics, method.ReturnType);
                        foreach (ParameterInfo p in method.GetParameters()) Collect(generics, p.ParameterType);
                        try
                        {
                            if (RuntimeApi.PreJitMethod(method)) done++;
                        }
                        catch (Exception e)
                        {
                            bad.Add($"{type.FullName}.{method.Name}\t{Line(e)}");
                        }
                    }

                    // PreJitMethod 只收 MethodInfo，建構子（含靜態欄位初始值）靠整個類別再跑一次。
                    if (bad.Count != before) continue;
                    try { RuntimeApi.PreJitClass(type); }
                    catch (Exception e) { bad.Add($"{type.FullName}..ctor\t{Line(e)}"); }
                }
            }

            // 欄位、參數、回傳用到的泛型再往下看一層：母包沒有的那些會改走解譯，它們自己的方法也要轉得過。
            foreach (Type type in generics)
            {
                try { RuntimeApi.PreJitClass(type); }
                catch (Exception e) { badGeneric.Add($"{type}\t{Line(e)}"); }
            }

            // 一個方法都沒轉換，代表組件不是解譯執行（例如在編輯器），不能算過。
            if (done == 0) throw new InvalidOperationException("沒有任何方法被轉換，這份程式不是用 HybridCLR 載入熱更組件。");

            var sb = new StringBuilder();
            sb.AppendLine($"版本 {Application.version}　類別 {types}　轉換 {done}　略過開放泛型 {skipped}　泛型型別 {generics.Count}");
            sb.AppendLine($"熱更方法失敗 {bad.Count}");
            foreach (string s in bad) sb.AppendLine("  " + s);
            sb.AppendLine($"泛型型別失敗 {badGeneric.Count}（只列出，不影響結束代碼：可能是遊戲不會呼叫的方法）");
            foreach (string s in badGeneric) sb.AppendLine("  " + s);
            report = sb.ToString();
            return bad.Count == 0 ? 0 : 1;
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
