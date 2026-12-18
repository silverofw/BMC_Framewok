using UnityEngine;

namespace BMC.Core
{
    public static class TransformExtension
    {
        public static void KillAllChild(this Transform t)
        {
            foreach (Transform child in t)
                Object.Destroy(child.gameObject);
        }
    }
}
