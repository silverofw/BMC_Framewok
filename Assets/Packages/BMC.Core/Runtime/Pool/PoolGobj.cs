using UnityEngine;

namespace BMC.Core
{
    public class PoolGobj : MonoBehaviour
    {
        public string path;

        /// <summary>目前是否躺在池裡（由 PoolMgr 維護，用來擋重複回收）。</summary>
        [System.NonSerialized] public bool InPool;
    }
}
