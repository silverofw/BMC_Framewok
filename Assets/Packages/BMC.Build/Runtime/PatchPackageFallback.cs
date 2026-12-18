using System.Collections;
using UnityEngine;
using YooAsset;

namespace BMC.Build
{
    public static class PatchPackageFallback
    {
        private static string LastGoodKey(string packageName, string appVersion) =>
            $"YooLastGoodVersion_{packageName}_{appVersion}";

        public static void SaveLastGoodVersion(string packageName, string appVersion, string packageVersion)
        {
            if (string.IsNullOrEmpty(packageVersion))
                return;

            PlayerPrefs.SetString(LastGoodKey(packageName, appVersion), packageVersion);
            PlayerPrefs.Save();
        }

        public static string GetLastGoodVersion(string packageName, string appVersion) =>
            PlayerPrefs.GetString(LastGoodKey(packageName, appVersion), string.Empty);

        public static IEnumerator RemovePackage(string packageName)
        {
            if (!YooAssets.TryGetPackage(packageName, out var package))
                yield break;

            if (package.InitializeStatus != EOperationStatus.None)
                yield return package.DestroyPackageAsync();

            YooAssets.RemovePackage(packageName);
        }
    }
}
