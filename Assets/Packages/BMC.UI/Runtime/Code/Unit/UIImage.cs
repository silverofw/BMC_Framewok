using BMC.Core;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BMC.UI
{
    [RequireComponent(typeof(Image))]
    public class UIImage : MonoBehaviour
    {
        // 舊格式的一筆資料。只留著讀舊 prefab，新資料一律寫進 sprites。
        [Serializable]
        public struct LangSprite
        {
            public SystemLanguage language;
            public Sprite sprite;
        }

        // Unity 6.6 起原生序列化 Dictionary，查詢不用再逐筆比對。
        // 注意：比較器不會被序列化，重複的 key 只有第一筆有效。
        [SerializeField]
        private Dictionary<SystemLanguage, Sprite> sprites = new();

        // 舊格式。改型別會讓舊 prefab 的資料直接消失，所以保留欄位，
        // 由 Inspector 或選單 BMC/UI/轉換 UIImage 語系圖 轉進 sprites 後清空。
        // 還沒轉的物件執行期照樣讀得到。
        [SerializeField, HideInInspector]
        private List<LangSprite> localizedSprites = new();

        /// <summary>還有沒轉進 sprites 的舊資料。</summary>
        public bool HasLegacyData => localizedSprites != null && localizedSprites.Count > 0;

        /// <summary>
        /// 把舊清單併進 sprites 並清空舊清單。同一個語言兩邊都有時以 sprites 為準，
        /// 舊清單裡重複的語言取第一筆（跟舊的查詢行為一樣）。回傳有沒有改到資料。
        /// </summary>
        public bool MigrateLegacyData()
        {
            if (!HasLegacyData) return false;
            sprites ??= new();
            foreach (var item in localizedSprites)
            {
                sprites.TryAdd(item.language, item.sprite);
            }
            localizedSprites.Clear();
            return true;
        }

        private Image image;

        private void Awake()
        {
            image = GetComponent<Image>();
            if (image != null)
            {
                image.raycastTarget = false;
            }
        }

        // 翻譯與訂閱都放在 OnEnable：語言切換時要即時換圖，
        // 物件停用期間則不該持有訂閱。
        private void OnEnable()
        {
            Local();
            LocalMgr.Instance.OnLanguageChanged += OnLanguageChanged;
        }

        private void OnDisable()
        {
            LocalMgr.Instance.OnLanguageChanged -= OnLanguageChanged;
        }

        private void OnLanguageChanged(SystemLanguage language) => Local();

        // 改為大寫開頭的 public 方法，方便 Editor 腳本呼叫
        public void Local() => Local(LocalMgr.Instance.CrtLang);

        public void Local(SystemLanguage language)
        {
            if (image == null) image = GetComponent<Image>();
            if (image == null) return;

            var sprite = Find(language);
            if (sprite != null)
            {
                image.sprite = sprite;
            }
        }

        private Sprite Find(SystemLanguage language)
        {
            if (sprites != null && sprites.TryGetValue(language, out var sprite))
            {
                return sprite;
            }

            // 還沒轉換的舊資料
            if (localizedSprites != null)
            {
                foreach (var item in localizedSprites)
                {
                    if (item.language == language) return item.sprite;
                }
            }
            return null;
        }
    }
}