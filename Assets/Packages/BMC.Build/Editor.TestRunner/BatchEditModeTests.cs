using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace BMC.Build.Editor
{
    public static class BatchEditModeTests
    {
        public static void RunFromCommandLine()
        {
            int code = 1;
            try
            {
                var args = Environment.GetCommandLineArgs();
                string assembly = ReadArg(args, "-bmcTestAssembly");
                string output = ReadArg(args, "-bmcTestReport") ?? "Logs/editmode-tests.txt";
                code = Run(assembly, output) ? 0 : 1;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        public static bool Run(string assembly, string report)
        {
            if (string.IsNullOrWhiteSpace(assembly))
                throw new ArgumentException("Supply an Edit Mode test assembly.", nameof(assembly));

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            var collector = new Collector();
            api.RegisterCallbacks(collector);
            try
            {
                var filter = new Filter { testMode = TestMode.EditMode, assemblyNames = new[] { assembly } };
                api.Execute(new ExecutionSettings(filter) { runSynchronously = true });
            }
            finally
            {
                api.UnregisterCallbacks(collector);
                UnityEngine.Object.DestroyImmediate(api);
            }

            string path = Path.GetFullPath(report);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, collector.Report(), new UTF8Encoding(false));
            Debug.Log($"[BatchEditModeTests] {collector.Summary} → {path}");
            return collector.Passed;
        }

        private static string ReadArg(string[] args, string key)
        {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private sealed class Collector : ICallbacks
        {
            int pass, fail, skip;
            readonly StringBuilder failures = new();

            public bool Passed => Completed && pass + fail + skip > 0 && fail == 0;
            private bool Completed { get; set; }

            public string Summary => $"pass {pass} fail {fail} skip {skip}";

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void RunFinished(ITestResultAdaptor result) => Completed = true;
            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.HasChildren)
                    return;
                switch (result.TestStatus)
                {
                    case TestStatus.Passed: pass++; break;
                    case TestStatus.Failed:
                        fail++;
                        failures.AppendLine($"FAIL {result.FullName}");
                        failures.AppendLine($"  {result.Message?.Trim()}");
                        break;
                    default: skip++; break;
                }
            }

            public string Report() => Summary + "\n" + failures;
        }
    }
}
