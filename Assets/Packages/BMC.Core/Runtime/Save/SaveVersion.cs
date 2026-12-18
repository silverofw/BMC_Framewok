using System;
using System.Collections.Generic;

namespace BMC.Core
{
    public enum SaveVersionResult
    {
        Unchanged,
        Initialized,
        Migrated,
        ResetRequired,
        SaveFailed,
    }

    /// <summary>Runs project-supplied migrations for the currently loaded slot.</summary>
    public static class SaveVersion
    {
        public static SaveVersionResult Check(SaveMgr save, string versionKey, bool isNewSave,
            int currentVersion, IReadOnlyDictionary<int, Func<bool>> steps, int initialVersion = 1)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (string.IsNullOrWhiteSpace(versionKey)) throw new ArgumentException("Version key is required.", nameof(versionKey));
            if (steps == null) throw new ArgumentNullException(nameof(steps));
            if (initialVersion < 1 || currentVersion < initialVersion)
                throw new ArgumentOutOfRangeException(nameof(currentVersion));

            if (isNewSave)
            {
                save.Set(versionKey, currentVersion);
                return SaveVersionResult.Initialized;
            }

            int version = save.Get(versionKey, initialVersion);
            if (version >= currentVersion) return SaveVersionResult.Unchanged;
            if (version < initialVersion) return SaveVersionResult.ResetRequired;

            // A missing version must be caught before a previous migration can modify the slot.
            var migration = new List<Func<bool>>();
            for (int from = version; from < currentVersion; from++)
            {
                if (!steps.TryGetValue(from + 1, out var step) || step == null)
                    return SaveVersionResult.ResetRequired;
                migration.Add(step);
            }

            // Returning false leaves the on-disk save alone. The caller decides whether to
            // reload, back up or reset the current slot before continuing.
            foreach (var step in migration)
                if (!step()) return SaveVersionResult.ResetRequired;

            save.Set(versionKey, currentVersion);
            // Leave the migrated state marked in memory when writing fails. Retry
            // persistence with SaveCurrentSlot, or reload the slot before replaying migrations.
            return save.SaveCurrentSlot() ? SaveVersionResult.Migrated : SaveVersionResult.SaveFailed;
        }
    }
}
