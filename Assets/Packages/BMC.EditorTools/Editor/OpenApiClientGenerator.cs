using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BMC.EditorTools
{
    internal sealed class OpenApiClientGenerator
    {
        private const string Models = "Models";
        private const string Clients = "Clients";
        private readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyDictionary<string, string> Generate(string json)
        {
            files.Clear();
            var root = JsonValue.Parse(json);
            if (root["openapi"] == null || root["paths"] == null)
                throw new ArgumentException("Expected an OpenAPI document with a paths object.", nameof(json));

            GenerateEmptyModel("EmptyRequest", Models);
            GenerateEmptyModel("EmptyResponse", Models);

            var schemas = root["components"]?["schemas"];
            if (schemas != null)
            {
                foreach (var schema in schemas.Properties())
                    GenerateModelClass(schema.Key, schema.Value, Models);
            }

            var apiBuilders = new Dictionary<string, StringBuilder>();
            foreach (var pathInfo in root["paths"].Properties())
            {
                foreach (var methodInfo in pathInfo.Value.Properties())
                {
                    var method = methodInfo.Key;
                    if (method != "get" && method != "post" && method != "patch" && method != "put")
                        continue;

                    var operation = methodInfo.Value;
                    var tag = operation["tags"]?[0]?.ToString() ?? "Default";
                    string apiClassName = tag + "Api";
                    if (!apiBuilders.TryGetValue(apiClassName, out var api))
                    {
                        api = new StringBuilder();
                        apiBuilders.Add(apiClassName, api);
                        api.AppendLine($"    public class {apiClassName} : ApiBase");
                        api.AppendLine("    {");
                        api.AppendLine("        protected override string Endpoint => \"api\";");
                        api.AppendLine();
                    }
                    GenerateApiMethod(pathInfo.Key, method, operation, api, Models);
                }
            }
            foreach (var kvp in apiBuilders)
            {
                StringBuilder clientSb = new StringBuilder();
                clientSb.AppendLine("// ====================================================");
                clientSb.AppendLine("// 自動產生的 API 程式碼，請勿手動修改！");
                clientSb.AppendLine("// ====================================================");
                clientSb.AppendLine("using System;");
                clientSb.AppendLine("using System.Collections.Generic;");
                clientSb.AppendLine("using Cysharp.Threading.Tasks;");
                clientSb.AppendLine("using UnityEngine;");
                clientSb.AppendLine();
                clientSb.AppendLine("namespace BMC.Core.Generated");
                clientSb.AppendLine("{");
                clientSb.Append(kvp.Value.ToString());
                clientSb.AppendLine("    }");
                clientSb.AppendLine("}");

                Add(Clients, kvp.Key, clientSb.ToString());
            }


            return new Dictionary<string, string>(files, files.Comparer);
        }

        private void Add(string directory, string typeName, string text)
        {
            if (string.IsNullOrEmpty(typeName) || !(char.IsLetter(typeName[0]) || typeName[0] == '_')
                || !typeName.All(c => char.IsLetterOrDigit(c) || c == '_'))
                throw new InvalidDataException($"Invalid generated type name: {typeName}");
            // Two operations can map to the same inline type name (path parameters are not part
            // of the generated name). Keep the last one, as the generator always has.
            string path = Path.Combine(directory, typeName + ".cs");
            if (files.ContainsKey(path))
                UnityEngine.Debug.LogWarning($"[OpenApi] {path} is generated more than once; the last definition is kept.");
            files[path] = text;
        }

        public static void Write(string outputFolder, IReadOnlyDictionary<string, string> generatedFiles)
        {
            if (string.IsNullOrWhiteSpace(outputFolder))
                throw new ArgumentException("Select an output folder.", nameof(outputFolder));

            bool IsGenerated(string path)
            {
                using var reader = File.OpenText(path);
                if (reader.ReadLine() != "// ====================================================") return false;
                string marker = reader.ReadLine();
                return marker == "// 自動產生的 API 程式碼，請勿手動修改！"
                    || marker == "// 自動產生的 Models 程式碼，請勿手動修改！";
            }

            var destinations = generatedFiles.Keys.Select(key => Path.Combine(outputFolder, key)).ToArray();
            foreach (string path in destinations)
            {
                if (File.Exists(path) && !IsGenerated(path))
                    throw new IOException($"Generated file would overwrite existing source: {path}");
            }

            var destinationSet = new HashSet<string>(destinations, StringComparer.OrdinalIgnoreCase);
            var staleFiles = new List<string>();
            foreach (string directory in new[] { Models, Clients })
            {
                string path = Path.Combine(outputFolder, directory);
                if (Directory.Exists(path))
                {
                    staleFiles.AddRange(Directory.EnumerateFiles(path, "*.cs")
                        .Where(file => !destinationSet.Contains(file) && IsGenerated(file)));
                }
                Directory.CreateDirectory(path);
            }

            foreach (var pair in generatedFiles)
                File.WriteAllText(Path.Combine(outputFolder, pair.Key), pair.Value, Encoding.UTF8);
            foreach (string path in staleFiles)
                File.Delete(path);
        }

        private void GenerateEmptyModel(string className, string outFolder)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("// ====================================================");
            sb.AppendLine("// 自動產生的 Models 程式碼，請勿手動修改！");
            sb.AppendLine("// ====================================================");
            sb.AppendLine("using System;");
            sb.AppendLine();
            sb.AppendLine("namespace BMC.Core.Generated");
            sb.AppendLine("{");
            sb.AppendLine("    [Serializable]");
            sb.AppendLine($"    public class {className} {{ }}");
            sb.AppendLine("}");

            Add(outFolder, className, sb.ToString());
        }

        private void GenerateModelClass(string className, JsonValue schema, string outFolder)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("// ====================================================");
            sb.AppendLine("// 自動產生的 Models 程式碼，請勿手動修改！");
            sb.AppendLine("// ====================================================");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine();
            sb.AppendLine("namespace BMC.Core.Generated");
            sb.AppendLine("{");
            sb.AppendLine("    [Serializable]");
            sb.AppendLine($"    public class {className}");
            sb.AppendLine("    {");

            var properties = schema?["properties"];
            if (properties != null)
            {
                foreach (var prop in properties.Properties())
                {
                    string propName = prop.Key;
                    string csType = ResolveType(prop.Value);
                    sb.AppendLine($"        public {csType} {propName};");
                }
            }
            sb.AppendLine("    }");
            sb.AppendLine("}");

            Add(outFolder, className, sb.ToString());
        }

        private string ResolveType(JsonValue prop)
        {
            if (prop == null) return "string";

            // 處理 Reference ($ref)
            if (prop["$ref"] != null) return prop["$ref"].ToString().Split('/').Last();

            string type = prop["type"]?.ToString();
            if (type == "string") return "string";
            if (type == "integer") return "int";
            if (type == "number") return "float";
            if (type == "boolean") return "bool";
            if (type == "array")
            {
                string itemType = ResolveType(prop["items"]);
                return $"List<{itemType}>";
            }
            if (type == "object")
            {
                return "string /* TODO: 複雜或動態字典 JsonUtility 暫不支援，建議以字串接收後手動解析 */";
            }

            // 處理 anyOf (抓取第一個有效的類型)
            if (prop["anyOf"] != null)
            {
                var first = prop["anyOf"][0];
                return ResolveType(first);
            }

            return "string";
        }

        private void GenerateApiMethod(string path, string method, JsonValue operation, StringBuilder apiSb, string modelsFolder)
        {
            // 將 "/api/auth/sign-in/email" 轉為 subPath: "auth/sign-in/email" (因為 ApiBase Endpoint 已設為 api)
            string subPathFormat = path.StartsWith("/api/") ? path.Substring(5) : path.TrimStart('/');
            List<string> pathVars = new List<string>();

            // 根據路徑與 HttpMethod 產生方法名稱 (例如: PostAuthSignInEmail)
            string[] pathParts = path.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            string operationName = char.ToUpper(method[0]) + method.Substring(1).ToLower();

            foreach (var p in pathParts)
            {
                if (p == "api") continue; // 略過 api 前綴

                if (p.StartsWith("{") && p.EndsWith("}"))
                {
                    string varName = p.Trim('{', '}');
                    pathVars.Add(varName);
                    // 替換路徑參數，如 {ticketId}
                    subPathFormat = subPathFormat.Replace(p, $"{{{varName}}}");
                }
                else
                {
                    // 轉為 PascalCase (如 sign-in -> SignIn, openapi.json -> OpenapiJson)
                    string[] subParts = p.Split(new char[] { '-', '.', '_' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var sp in subParts)
                    {
                        if (string.IsNullOrEmpty(sp)) continue;
                        operationName += char.ToUpper(sp[0]) + sp.Substring(1).ToLower();
                    }
                }
            }

            // 取得 Request & Response 型別
            string reqType = GetRequestType(operation, operationName, modelsFolder);
            string resType = GetResponseType(operation, operationName, modelsFolder);

            // 處理參數 (Path 與 Query)
            var parameters = operation["parameters"];
            List<string> queryParams = new List<string>();
            List<string> methodArgs = new List<string>();

            // 1. Path 參數優先
            foreach (var pv in pathVars) methodArgs.Add($"string {pv}");

            // 2. Query 參數
            if (parameters != null)
            {
                foreach (var param in parameters.Items())
                {
                    if (param["in"]?.ToString() == "query")
                    {
                        string pName = param["name"].ToString();
                        string pType = ResolveType(param["schema"]);

                        // 字串預設 null，數值預設 0
                        string defValue = pType == "string" ? "null" : "default";
                        methodArgs.Add($"{pType} {pName} = {defValue}");
                        queryParams.Add(pName);
                    }
                }
            }

            // 3. Body 參數
            if (reqType != null) methodArgs.Add($"{reqType} request");

            string argsString = string.Join(", ", methodArgs);
            string returnType = resType != null ? $"UniTask<{resType}>" : "UniTask<EmptyResponse>";

            if (resType == null) resType = "EmptyResponse";
            if (reqType == null) reqType = "EmptyRequest";

            apiSb.AppendLine("        /// <summary>");
            apiSb.AppendLine($"        /// {operation["summary"]?.ToString()}");
            apiSb.AppendLine("        /// </summary>");
            apiSb.AppendLine($"        public async {returnType} {operationName}Async({argsString})");
            apiSb.AppendLine("        {");

            // 組合 Query 參數到網址
            if (queryParams.Count > 0)
            {
                apiSb.AppendLine("            List<string> queryList = new List<string>();");
                foreach (var q in queryParams)
                {
                    apiSb.AppendLine($"            if ({q} != default) queryList.Add($\"{q}={{System.Uri.EscapeDataString({q}.ToString())}}\");");
                }
                apiSb.AppendLine("            string queryString = queryList.Count > 0 ? \"?\" + string.Join(\"&\", queryList) : \"\";");
                apiSb.AppendLine($"            string subPath = $\"{subPathFormat}\" + queryString;");
            }
            else
            {
                apiSb.AppendLine($"            string subPath = $\"{subPathFormat}\";");
            }

            // 呼叫底層 API
            if (method.ToLower() == "get")
            {
                apiSb.AppendLine($"            return await SendGetRequest<{resType}>(subPath);");
            }
            else if (method.ToLower() == "post" || method.ToLower() == "patch" || method.ToLower() == "put")
            {
                if (methodArgs.All(a => !a.Contains("request")))
                {
                    // 如果沒有傳入 request 參數，我們產生一個空的 Request 以符合 ApiBase
                    apiSb.AppendLine($"            var request = new {reqType}();");
                }
                apiSb.AppendLine($"            return await SendPostRequest<{reqType}, {resType}>(request, subPath);");
            }
            else
            {
                apiSb.AppendLine($"            // TODO: 尚未實作 HttpMethod: {method}");
            }

            apiSb.AppendLine("        }");
            apiSb.AppendLine();
        }

        private string GetRequestType(JsonValue operation, string opName, string modelsFolder)
        {
            var schema = operation["requestBody"]?["content"]?["application/json"]?["schema"];
            if (schema == null) return null;

            if (schema["$ref"] != null) return schema["$ref"].ToString().Split('/').Last();

            // 若 OpenAPI 使用了 Inline Schema（沒有命名），則自動為它建立一個 Model 檔案
            string inlineName = opName + "Request";
            GenerateModelClass(inlineName, schema, modelsFolder);
            return inlineName;
        }

        private string GetResponseType(JsonValue operation, string opName, string modelsFolder)
        {
            var schema = operation["responses"]?["200"]?["content"]?["application/json"]?["schema"];
            if (schema == null) return null;

            if (schema["$ref"] != null) return schema["$ref"].ToString().Split('/').Last();

            // 若 OpenAPI 使用了 Inline Schema（沒有命名），則自動為它建立一個 Model 檔案
            string inlineName = opName + "Response";
            GenerateModelClass(inlineName, schema, modelsFolder);
            return inlineName;
        }
        private sealed class JsonValue
        {
            private readonly XElement node;

            private JsonValue(XElement node) => this.node = node;

            public JsonValue this[string key] => Wrap(node.Elements().FirstOrDefault(child => Name(child) == key));
            public JsonValue this[int index] => Wrap(node.Elements().ElementAtOrDefault(index));

            public static JsonValue Parse(string json)
            {
                var quotas = new XmlDictionaryReaderQuotas { MaxDepth = 128, MaxStringContentLength = 1 << 20 };
                using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), quotas);
                return new JsonValue(XElement.Load(reader));
            }

            private static string Name(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;
            private static JsonValue Wrap(XElement element) =>
                element == null || (string)element.Attribute("type") == "null" ? null : new JsonValue(element);

            public IEnumerable<KeyValuePair<string, JsonValue>> Properties() =>
                node.Elements().Select(element => new KeyValuePair<string, JsonValue>(Name(element), Wrap(element)));

            public IEnumerable<JsonValue> Items() => node.Elements().Select(Wrap).Where(value => value != null);
            public override string ToString() => node.Value;
        }
    }
}
