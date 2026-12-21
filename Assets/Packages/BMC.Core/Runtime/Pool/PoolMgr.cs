using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using System.Threading;
using Unity.Profiling;
using UnityEngine;

namespace BMC.Core
{
    // 避免被 HybridCLR 裁掉
    [UnityEngine.Scripting.Preserve]
    public class PoolMgr : Singleton<PoolMgr>
    {
        // 名稱與 wx-t732 PoolProfiler 一致；t732 合入後可改呼叫 PoolProfiler.Get／Recycle
        static readonly ProfilerMarker s_get = new("BMC.Core.Pool.Get");
        static readonly ProfilerMarker s_recycle = new("BMC.Core.Pool.Recycle");

        private Dictionary<string, (Transform, List<PoolGobj>)> dic = new();
        private GameObject mgrObj;

        protected override void Init()
        {
            base.Init();
            mgrObj = new GameObject("[PoolMgr]");
            GameObject.DontDestroyOnLoad(mgrObj);
        }

        public async UniTask<GameObject> Get(string path, Transform root = null, CancellationTokenSource token = null)
        {
            using var _scope = s_get.Auto();

            if (!dic.TryGetValue(path, out var pools))
            {
                var newPool = new GameObject(path);
                newPool.transform.SetParent(mgrObj.transform, false);
                pools = (newPool.transform, new());
                dic[path] = pools;
            }

            GameObject go = null;
            var idle = pools.Item2;
            if (idle.Count == 0)
            {
                var ct = token?.Token ?? CancellationToken.None;
                go = await ResMgr.Instance.LoadUIAssetAsync<GameObject>(path, instantiate: true, root, cts: ct);
                var co = go.AddComponent<PoolGobj>();
                co.path = path;
            }
            else
            {
                // 從尾端取：RemoveAt(0) 會把整個清單往前搬一格
                int last = idle.Count - 1;
                var co = idle[last];
                idle.RemoveAt(last);
                co.InPool = false;
                go = co.gameObject;
                go.transform.SetParent(root);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.SetActive(true);
            }
            return go;
        }

        public void Recycle(GameObject go)
        {
            using var _scope = s_recycle.Auto();

            if (go == null)
                return;

            var co = go.GetComponent<PoolGobj>();
            if (co == null)
            {
                Debug.LogWarning($"[PoolMgr][{go.name}] is not pool obj");
                return;
            }
            if (co.InPool)
            {
                // 重複回收會讓同一個物件在池裡出現兩次，之後被借給兩個呼叫端
                Debug.LogWarning($"[PoolMgr][{co.path}] already recycled");
                return;
            }
            if (dic.TryGetValue(co.path, out var pools))
            {
                co.InPool = true;
                pools.Item2.Add(co);
                go.SetActive(false);
                go.transform.SetParent(pools.Item1, false);
            }
            else
            {
                Debug.LogError($"[PoolMgr][{co.path}] dic key error");
            }
        }
    }
}
