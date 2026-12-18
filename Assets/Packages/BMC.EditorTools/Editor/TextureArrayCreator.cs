using UnityEngine;
using UnityEditor;

namespace BMC.EditorTools
{

    public class TextureArrayCreator
    {
        [MenuItem("Assets/Create/Texture2D Array (For Preview)")]
        static void CreateTextureArray()
        {
            // 獲取你在 Project 視窗中選取的貼圖
            Object[] selectedObjects = Selection.GetFiltered(typeof(Texture2D), SelectionMode.Assets);
            if (selectedObjects.Length == 0)
            {
                Debug.LogWarning("請先在 Project 視窗選取幾張 Texture2D 貼圖！");
                return;
            }

            Texture2D firstTex = (Texture2D)selectedObjects[0];
            // 建立陣列
            Texture2DArray texArray = new Texture2DArray(firstTex.width, firstTex.height, selectedObjects.Length, firstTex.format, false);
            texArray.filterMode = FilterMode.Point;
            texArray.wrapMode = TextureWrapMode.Clamp;

            // 將選取的貼圖塞入陣列
            for (int i = 0; i < selectedObjects.Length; i++)
            {
                Texture2D tex = (Texture2D)selectedObjects[i];
                Graphics.CopyTexture(tex, 0, 0, texArray, i, 0);
            }

            // 存成實體檔案
            AssetDatabase.CreateAsset(texArray, "Assets/PreviewTexArray.asset");
            AssetDatabase.SaveAssets();
            Debug.Log("預覽用 Texture2D Array 建立完成！");
        }
    }
}
