using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace BMC.InfiniteMap.Editor
{
    /// <summary>
    /// Tile／Building／Bullet／Effect 資產複製與貼圖重指核心。
    /// 路徑與命名慣例（Tile/{id}、atom id）由呼叫端傳入；遊戲端 MenuItem 留在專案。
    /// </summary>
    public static class TileAssetCloneCore
    {
        public static Dictionary<string, Sprite> SpritesIn(string png)
        {
            var map = AssetDatabase.LoadAllAssetsAtPath(png).OfType<Sprite>().ToDictionary(s => s.name);
            if (map.Count == 0)
                throw new System.Exception($"{png} 沒有切片（png 或 .meta 還沒放好／還沒匯入）");
            return map;
        }

        /// <summary>物件裡每個 Sprite 參照：名字把 oldPrefix 換成 newPrefix，到新貼圖表裡找同名的換上去。</summary>
        public static int Remap(Object obj, Dictionary<string, Sprite> sprites, string oldPrefix, string newPrefix)
        {
            var so = new SerializedObject(obj);
            var it = so.GetIterator();
            int n = 0;
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || !(it.objectReferenceValue is Sprite s))
                    continue;
                string name = s.name.Replace(oldPrefix, newPrefix);
                if (!sprites.TryGetValue(name, out var to))
                    throw new System.Exception($"{obj.name} 的 {it.propertyPath} 參照 {s.name}，新貼圖表裡沒有 {name}");
                it.objectReferenceValue = to;
                n++;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return n;
        }

        public static void SetSpriteRects(TextureImporter importer, SpriteRect[] rects)
        {
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            provider.SetSpriteRects(rects);
            provider.Apply();
            importer.SaveAndReimport();
        }

        /// <summary>內部格變體圖：匯入設定照 mainSrcPng，切成 names 那幾片（命名 prefix+name）。</summary>
        public static void SetupVariantSheet(string mainSrcPng, string varDstPng, string namePrefix, string[] names)
        {
            var from = AssetImporter.GetAtPath(mainSrcPng) as TextureImporter;
            var to = AssetImporter.GetAtPath(varDstPng) as TextureImporter;
            if (from == null || to == null)
                throw new System.Exception($"找不到匯入器 {mainSrcPng} 或 {varDstPng}");
            var st = new TextureImporterSettings();
            from.ReadTextureSettings(st);
            to.SetTextureSettings(st);
            to.spriteImportMode = SpriteImportMode.Multiple;
            to.textureCompression = from.textureCompression;
            foreach (var plat in new[] { "Standalone", "Android", "iPhone", "WebGL", "Server" })
            {
                var ps = from.GetPlatformTextureSettings(plat);
                ps.name = plat;
                to.SetPlatformTextureSettings(ps);
            }
            names = names ?? new[] { "v0", "v2", "v3" };
            SetSpriteRects(to, names.Select((n, k) => new SpriteRect
            {
                name = $"{namePrefix}{n}",
                rect = new Rect(16 * k, 0, 16, 16),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = GUID.Generate(),
            }).ToArray());
        }

        /// <param name="pkg">資源包根，例如 Assets/yoo/DefaultPackage/</param>
        public static void CloneObjectTile(string pkg, int src, int dst)
        {
            var sprites = SpritesIn($"{pkg}Sprite/Atom/{dst}/{dst}_NONE.png");
            string dir = $"{pkg}Tile/{dst}";
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder($"{pkg}Tile", dst.ToString());
            string from = $"{pkg}Tile/{src}/Tile_{src}_0.asset", to = $"{dir}/Tile_{dst}_0.asset";
            if (AssetDatabase.LoadMainAssetAtPath(from) == null)
                throw new System.Exception($"找不到來源 {from}");
            if (AssetDatabase.LoadMainAssetAtPath(to) == null && !AssetDatabase.CopyAsset(from, to))
                throw new System.Exception($"複製失敗 {from} -> {to}");
            var asset = AssetDatabase.LoadMainAssetAtPath(to);
            int swapped = Remap(asset, sprites, $"{src}_NONE", $"{dst}_NONE");
            asset.name = $"Tile_{dst}_0";
            EditorUtility.SetDirty(asset);
            Debug.Log($"[TileAssetCloneCore] {to}：換了 {swapped} 張貼圖");
        }

        public static void CloneFloorTiles(string pkg, int src, int dst, bool overwrite = false, bool skipMissing = false)
        {
            var sprites = SpritesIn($"{pkg}Sprite/Tile/Tile_{dst}.png");
            string varPng = $"{pkg}Sprite/Tile/Tile_{dst}_var.png";
            if (AssetDatabase.LoadMainAssetAtPath(varPng) != null)
                foreach (var kv in SpritesIn(varPng))
                    sprites[kv.Key] = kv.Value;
            string animPng = $"{pkg}Sprite/Tile/Tile_{dst}_anim.png";
            if (AssetDatabase.LoadMainAssetAtPath(animPng) != null)
                foreach (var kv in SpritesIn(animPng))
                    sprites[kv.Key] = kv.Value;
            string fallPng = $"{pkg}Sprite/Tile/Tile_{dst}_fall.png";
            if (AssetDatabase.LoadMainAssetAtPath(fallPng) != null)
                foreach (var kv in SpritesIn(fallPng))
                    sprites[kv.Key] = kv.Value;
            string dir = $"{pkg}Tile/{dst}";
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder($"{pkg}Tile", dst.ToString());
            for (int n = 0; n < 14; n++)
            {
                string from = $"{pkg}Tile/{src}/Tile_{src}_{n}.asset", to = $"{dir}/Tile_{dst}_{n}.asset";
                if (AssetDatabase.LoadMainAssetAtPath(from) == null)
                {
                    if (skipMissing) continue;
                    throw new System.Exception($"找不到來源 {from}");
                }
                if (AssetDatabase.LoadMainAssetAtPath(to) == null && !AssetDatabase.CopyAsset(from, to))
                    throw new System.Exception($"複製失敗 {from} -> {to}");
                var asset = AssetDatabase.LoadMainAssetAtPath(to);
                if (overwrite)
                    EditorUtility.CopySerialized(AssetDatabase.LoadMainAssetAtPath(from), asset);
                int swapped = Remap(asset, sprites, $"Tile_{src}_", $"Tile_{dst}_");
                asset.name = $"Tile_{dst}_{n}";
                EditorUtility.SetDirty(asset);
                Debug.Log($"[TileAssetCloneCore] {to}：換了 {swapped} 張貼圖");
            }
        }

        public static void CloneBuildingPrefab(string pkg, int src, int dst)
        {
            var sprites = SpritesIn($"{pkg}Sprite/Atom/{dst}/{dst}_NONE.png");
            string from = $"{pkg}Model/Building/Building_{src}.prefab", to = $"{pkg}Model/Building/Building_{dst}.prefab";
            if (AssetDatabase.LoadMainAssetAtPath(from) == null)
                throw new System.Exception($"找不到來源 {from}");
            if (AssetDatabase.LoadMainAssetAtPath(to) == null && !AssetDatabase.CopyAsset(from, to))
                throw new System.Exception($"複製失敗 {from} -> {to}");
            var root = PrefabUtility.LoadPrefabContents(to);
            try
            {
                int swapped = 0;
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                    if (c != null) swapped += Remap(c, sprites, $"{src}_NONE", $"{dst}_NONE");
                root.name = $"Building_{dst}";
                PrefabUtility.SaveAsPrefabAsset(root, to);
                Debug.Log($"[TileAssetCloneCore] {to}：換了 {swapped} 張貼圖");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static void CloneBulletPrefab(string pkg, int src, int dst)
        {
            var sprites = SpritesIn($"{pkg}Sprite/Atom/{dst}/IDLE/{dst}-IDLE.png");
            string from = $"{pkg}Model/Bullet/Bullet_{src}.prefab", to = $"{pkg}Model/Bullet/Bullet_{dst}.prefab";
            if (AssetDatabase.LoadMainAssetAtPath(from) == null)
                throw new System.Exception($"找不到來源 {from}");
            if (AssetDatabase.LoadMainAssetAtPath(to) == null && !AssetDatabase.CopyAsset(from, to))
                throw new System.Exception($"複製失敗 {from} -> {to}");
            var root = PrefabUtility.LoadPrefabContents(to);
            try
            {
                int swapped = 0;
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                    if (c != null) swapped += Remap(c, sprites, $"{src}-IDLE", $"{dst}-IDLE");
                root.name = $"Bullet_{dst}";
                PrefabUtility.SaveAsPrefabAsset(root, to);
                Debug.Log($"[TileAssetCloneCore] {to}：換了 {swapped} 張貼圖");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public static void CloneEffectPrefab(string pkg, int src, int dst, int cd, bool loop)
        {
            var map = SpritesIn($"{pkg}Sprite/Atom/{dst}/{dst}-Sheet.png");
            var frames = new List<Sprite>();
            for (int i = 0; map.TryGetValue($"{dst}_NONE_{i}", out var s); i++)
                frames.Add(s);
            if (frames.Count == 0)
                throw new System.Exception($"{dst}-Sheet.png 沒有 {dst}_NONE_0 起的切片");
            string from = $"{pkg}Model/Effect/Effect_{src}.prefab", to = $"{pkg}Model/Effect/Effect_{dst}.prefab";
            if (AssetDatabase.LoadMainAssetAtPath(from) == null)
                throw new System.Exception($"找不到來源 {from}");
            if (AssetDatabase.LoadMainAssetAtPath(to) == null && !AssetDatabase.CopyAsset(from, to))
                throw new System.Exception($"複製失敗 {from} -> {to}");
            var root = PrefabUtility.LoadPrefabContents(to);
            try
            {
                int players = 0;
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    var so = new SerializedObject(mb);
                    var list = so.FindProperty("sprites");
                    if (list == null || !list.isArray) continue;
                    list.arraySize = frames.Count;
                    for (int i = 0; i < frames.Count; i++)
                        list.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
                    var lp = so.FindProperty("Loop");
                    var cp = so.FindProperty("cd");
                    if (lp == null || cp == null)
                        throw new System.Exception($"{to} 的 {mb.GetType().Name} 沒有 Loop／cd 欄位");
                    lp.boolValue = loop;
                    cp.intValue = cd;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    players++;
                }
                if (players != 1)
                    throw new System.Exception($"{to} 找到 {players} 個有 sprites 的播放器（應該剛好 1 個）");
                foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
                    sr.sprite = frames[0];
                root.name = $"Effect_{dst}";
                PrefabUtility.SaveAsPrefabAsset(root, to);
                Debug.Log($"[TileAssetCloneCore] {to}：{frames.Count} 幀、cd {cd}、Loop {loop}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
