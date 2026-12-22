using System.Collections;
using UnityEngine;

namespace BMC.Update
{
    /// <summary>更新流程的協程宿主。場景上有 PatchWindow 就用它，沒有就自己建一個常駐物件。</summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal sealed partial class PatchCoroutineHost : MonoBehaviour
    {
        private static MonoBehaviour host;

        internal static void Use(MonoBehaviour behaviour) => host = behaviour;

        internal static Coroutine Run(IEnumerator routine)
        {
            if (host == null)
            {
                var go = new GameObject("[BMC.Update]");
                DontDestroyOnLoad(go);
                host = go.AddComponent<PatchCoroutineHost>();
            }
            return host.StartCoroutine(routine);
        }
    }
}
