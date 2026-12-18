using UnityEngine;

namespace BMC.Core
{
    public class MaterialModifier : MonoBehaviour
    {
        private SpriteRenderer myRenderer;
        private MaterialPropertyBlock propertyBlock;

        public void SetGray(float value = 0)
        {
            myRenderer = GetComponent<SpriteRenderer>();
            if (myRenderer != null && myRenderer.sprite != null)
            {
                propertyBlock = new MaterialPropertyBlock();
                propertyBlock.SetTexture("_MainTex", myRenderer.sprite.texture);
                propertyBlock.SetFloat("_GrayscaleAmount", value);
                myRenderer.SetPropertyBlock(propertyBlock);
            }
        }

#if UNITY_EDITOR
        [ContextMenu("TestToGray")]
        void TestToGray() { SetGray(1.0f); }
        [ContextMenu("TestRecover")]
        void TestRecover() { SetGray(0f); }
#endif
    }
}
