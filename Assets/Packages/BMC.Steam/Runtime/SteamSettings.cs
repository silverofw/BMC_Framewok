using UnityEngine;

namespace BMC.Steam
{
    [CreateAssetMenu(menuName = "BMC/Steam Settings")]
    public sealed class SteamSettings : ScriptableObject
    {
        [SerializeField] private uint appId;
        [SerializeField] private bool restartThroughSteam = true;
        [SerializeField] private bool quitIfLibraryMissing = true;
        [Tooltip("編輯器裡也初始化 Steam（Steam 用戶端要開著、帳號要擁有這個 App ID）。預設關閉。")]
        [SerializeField] private bool initializeInEditor;

        public uint AppId => appId;
        public bool RestartThroughSteam => restartThroughSteam;
        public bool QuitIfLibraryMissing => quitIfLibraryMissing;
        public bool InitializeInEditor => initializeInEditor;

        /// <summary>
        /// 不用資產、直接在程式裡建一份設定。App ID 跟著建置旗標決定（例如試玩版與正式版不同 App ID）時用這個。
        /// </summary>
        public static SteamSettings Create(uint appId, bool restartThroughSteam = true,
            bool quitIfLibraryMissing = true, bool initializeInEditor = false)
        {
            var settings = CreateInstance<SteamSettings>();
            settings.appId = appId;
            settings.restartThroughSteam = restartThroughSteam;
            settings.quitIfLibraryMissing = quitIfLibraryMissing;
            settings.initializeInEditor = initializeInEditor;
            settings.hideFlags = HideFlags.DontSave;
            return settings;
        }
    }
}
