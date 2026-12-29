#if HYBRIDCLR_10_OR_NEWER && !TUANJIE_2022_3_OR_NEWER
using System;
using System.IO;
using HybridCLR;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 出母包前補好 HybridCLR 10.0.0 的一個錯，已補過就不動。
    ///
    /// 【錯在哪】Unity 6000.7 起，母包沒有的泛型方法會拿到「找不到入口」的替代指標。
    /// HybridClrApi::IsValidMethodPointer 有排除它，IsValidVirtualMethodPointer 卻漏了，
    /// 所以 GenericMethod.cpp 把壞的虛擬指標當成好的抄回去，沒有改走解譯。
    /// 結果補充元資料明明載入成功，執行到時仍丟 AOT generic method not instantiated
    /// （例如 Dictionary&lt;string, (int, int)&gt; 的 set_Item），編輯器裡完全看不到。
    ///
    /// libil2cpp 裝在 Library 底下、不進版控，重裝就會還原，所以每次出包都檢查。
    /// </summary>
    public sealed class LibIl2CppFix : IPreprocessBuildWithReport
    {
        private const string Signature = "bool HybridClrApi::IsValidVirtualMethodPointer(Il2CppMethodPointer virtualMethodPointer)\n{\n";
        private const string Marker = "GetEntryPointNotFoundMethodInfo";
        private const string Fix =
            "#if HYBRIDCLR_UNITY_6000_7_X_OR_NEWER\n" +
            "    // BMC.Build LibIl2CppFix: same exclusion as IsValidMethodPointer.\n" +
            "    if (virtualMethodPointer == il2cpp::vm::Method::GetEntryPointNotFoundMethodInfo()->methodPointer ||\n" +
            "        virtualMethodPointer == il2cpp::vm::Method::GetStaticEntryPointNotFoundMethodInfo()->methodPointer)\n" +
            "        return false;\n" +
            "#endif\n";

        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            Apply(Path.Combine(SettingsUtil.LocalIl2CppDir, "libil2cpp/hybridclr/interop/HybridClrApi.cpp"));
        }

        /// <summary>補一個檔。回傳 true 表示這次有改。認不得內容就中止出包，不要默默出一包壞的。</summary>
        public static bool Apply(string path)
        {
            if (!File.Exists(path))
                throw new BuildFailedException("[LibIl2CppFix] 找不到 " + path + "，請先安裝 HybridCLR。");
            string text = File.ReadAllText(path);
            string patched = Patch(text);
            if (patched == null)
                throw new BuildFailedException("[LibIl2CppFix] 認不得 " + path
                    + " 的 IsValidVirtualMethodPointer。HybridCLR 換版了，請確認官方是否已修好，再更新或移除這個修補。");
            if (patched == text) return false;
            File.WriteAllText(path, patched);
            Debug.Log("[LibIl2CppFix] 已補好泛型虛擬指標的判斷：" + path);
            return true;
        }

        /// <summary>回傳補好的內容；已經有這個判斷就原樣回傳，認不得就回傳 null。</summary>
        public static string Patch(string text)
        {
            string eol = text.Contains("\r\n") ? "\r\n" : "\n";
            string source = text.Replace("\r\n", "\n");
            int start = source.IndexOf(Signature, StringComparison.Ordinal);
            if (start < 0) return null;
            int body = start + Signature.Length;
            int end = source.IndexOf("\n}", body, StringComparison.Ordinal);
            if (end < 0) return null;
            if (source.IndexOf(Marker, body, end - body, StringComparison.Ordinal) >= 0) return text;
            return source.Insert(body, Fix).Replace("\n", eol);
        }
    }
}
#endif
