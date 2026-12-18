using UnityEngine;

namespace BMC.Build
{
    public static class UpdateCdnPath
    {
        public const string ChannelResource = "BMCCdnChannel";

        public static string ActiveChannel()
        {
#if UNITY_EDITOR
            return UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile()?.name;
#else
            return Resources.Load<TextAsset>(ChannelResource)?.text.Trim();
#endif
        }

        public static RuntimePlatform ActivePlatform()
        {
#if UNITY_EDITOR
            switch (UnityEditor.EditorUserBuildSettings.activeBuildTarget)
            {
                case UnityEditor.BuildTarget.Android: return RuntimePlatform.Android;
                case UnityEditor.BuildTarget.iOS: return RuntimePlatform.IPhonePlayer;
                case UnityEditor.BuildTarget.WebGL: return RuntimePlatform.WebGLPlayer;
                default: return RuntimePlatform.WindowsPlayer;
            }
#else
            switch (Application.platform)
            {
                case RuntimePlatform.Android:
                case RuntimePlatform.IPhonePlayer:
                case RuntimePlatform.WebGLPlayer:
                    return Application.platform;
                default: return RuntimePlatform.WindowsPlayer;
            }
#endif
        }

        public static string Root(string cdnUrl, RuntimePlatform platform, string channel)
        {
            string root = $"{cdnUrl.TrimEnd('/')}/CDN/{platform}";
            return string.IsNullOrEmpty(channel) ? root : $"{root}/{channel}";
        }
    }
}
