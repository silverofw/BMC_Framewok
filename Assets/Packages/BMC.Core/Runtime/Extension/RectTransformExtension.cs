using UnityEngine;

namespace BMC.Core
{
    public static class RectTransformExtension
    {
        public static T GAComponent<T>(this RectTransform t) where T : UnityEngine.Component
        {
            var c = t.GetComponent<T>();
            if (c == null)
                c = t.gameObject.AddComponent<T>();
            return c;
        }
        public static void KillAllChild(this RectTransform t)
        {
            foreach (Transform child in t)
                Object.Destroy(child.gameObject);
        }
    }
}
