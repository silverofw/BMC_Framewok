using System;
using UnityEngine;

namespace BMC.Build
{
    [Serializable]
    public sealed class UpdateVersionPolicy
    {
        public string appVersion;
        public string minAppVersion;
        public string latestAppVersion;
        public string downloadUrl;

        public static UpdateVersionPolicy Parse(string json) =>
            string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<UpdateVersionPolicy>(json);

        public bool Allows(string installedVersion)
        {
            if (!string.IsNullOrEmpty(minAppVersion))
                return Compare(installedVersion, minAppVersion) >= 0;
            return string.IsNullOrEmpty(appVersion) || string.Equals(installedVersion, appVersion, StringComparison.Ordinal);
        }

        public bool HasNewerRelease(string installedVersion) =>
            !string.IsNullOrEmpty(latestAppVersion) && Compare(installedVersion, latestAppVersion) < 0;

        private static int Compare(string first, string second) =>
            Version.TryParse(first, out var a) && Version.TryParse(second, out var b) ? a.CompareTo(b) : 0;
    }
}
