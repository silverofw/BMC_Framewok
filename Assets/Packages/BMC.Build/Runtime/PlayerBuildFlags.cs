using System;

namespace BMC.Build
{
    public static class PlayerBuildFlags
    {
        /// <summary>Players use the caller's compiled value; Editor reads the live Build Profile.</summary>
        public static bool IsEnabled(string define, bool compiled)
        {
#if UNITY_EDITOR
            var defines = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile()?.scriptingDefines;
            return defines != null && Array.IndexOf(defines, define) >= 0;
#else
            return compiled;
#endif
        }

        public static string Label(bool demo, bool steam) =>
            demo ? (steam ? "Steam Demo" : "Demo") : (steam ? "Steam" : string.Empty);
    }
}
