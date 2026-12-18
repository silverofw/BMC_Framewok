using UnityEngine;

namespace BMC.Steam
{
    [CreateAssetMenu(menuName = "BMC/Steam Settings")]
    public sealed class SteamSettings : ScriptableObject
    {
        [SerializeField] private uint appId;
        [SerializeField] private bool restartThroughSteam = true;
        [SerializeField] private bool quitIfLibraryMissing = true;

        public uint AppId => appId;
        public bool RestartThroughSteam => restartThroughSteam;
        public bool QuitIfLibraryMissing => quitIfLibraryMissing;
    }
}
