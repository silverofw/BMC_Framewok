using UnityEngine;

namespace BMC.Core
{
    public class PoolGobj : MonoBehaviour
    {
        public string path;

        /// <summary>目前是否躺在池裡（由 PoolMgr 維護，用來擋重複回收）。</summary>
        [System.NonSerialized] public bool InPool;

        /// <summary>剛建立時的本地縮放。每次借出都還原成它，借還幾次大小都一樣。</summary>
        [System.NonSerialized] public Vector3 OriginScale = Vector3.one;

        /// <summary>
        /// 從池裡借出時掛到 <paramref name="root"/> 下，位置、旋轉歸零，縮放還原成剛建立時的值。
        /// 不能用 SetParent(root)：它會保持世界大小，掛到有縮放的節點下，每借一次本地縮放就除一次。
        /// </summary>
        public void AttachTo(Transform root)
        {
            transform.SetParent(root, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = OriginScale;
        }
    }
}
