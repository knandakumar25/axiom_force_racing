using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// The player's achievement progress on this machine: unlocked ids and circuits won. It is a
    /// separate file so that time-trial record files are never touched by other race modes.
    /// </summary>
    internal sealed class AchievementStore
    {
        private const int Version = 1;

        /// <summary>The file's shape.</summary>
        [Serializable]
        private sealed class Progress
        {
            public int Version;
            public List<string> Unlocked = new();
            public List<string> WonCircuits = new();
        }

        private readonly string path;
        private readonly Progress progress;
        // A file written by a newer game is left as it is.
        private readonly bool readOnly;

        /// <summary>Reads the file; a missing or damaged one starts empty.</summary>
        internal AchievementStore(string path)
        {
            this.path = path;
            try
            {
                if (File.Exists(path))
                    progress = JsonUtility.FromJson<Progress>(File.ReadAllText(path));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning($"Achievement progress could not be read: {error.Message}");
            }
            readOnly = progress != null && progress.Version > Version;
            progress ??= new Progress();
            progress.Unlocked ??= new List<string>();
            progress.WonCircuits ??= new List<string>();
        }

        internal IReadOnlyList<string> Unlocked => progress.Unlocked;
        internal ICollection<string> WonCircuits => progress.WonCircuits;

        /// <summary>Marks an achievement; true the first time only.</summary>
        internal bool Unlock(string id) => Add(progress.Unlocked, id);

        /// <summary>Remembers a Quick Race win on a circuit.</summary>
        internal void Win(string circuitId) => Add(progress.WonCircuits, circuitId);

        /// <summary>Adds a new value and saves.</summary>
        private bool Add(List<string> list, string value)
        {
            if (list.Contains(value))
                return false;
            list.Add(value);
            Save();
            return true;
        }

        /// <summary>Writes through a temporary file, so a crash cannot leave half a file.</summary>
        private void Save()
        {
            if (readOnly)
                return;
            progress.Version = Version;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(progress));
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Achievement progress could not be saved: {error.Message}");
            }
        }
    }
}
