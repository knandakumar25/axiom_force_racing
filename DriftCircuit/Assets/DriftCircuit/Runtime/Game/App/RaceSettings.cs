using UnityEngine;

namespace DriftCircuit
{
    /// <summary>The two saved display preferences. Each toggle writes PlayerPrefs at once.</summary>
    internal sealed class RaceSettings
    {
        internal bool ShowGhost { get; private set; } = PlayerPrefs.GetInt(GameApp.GhostPreference, 1) != 0;
        internal bool ShowBeacon { get; private set; } = PlayerPrefs.GetInt(GameApp.BeaconPreference, 0) != 0;

        /// <summary>Turns the personal-best ghost on or off.</summary>
        internal void ToggleGhost()
        {
            ShowGhost = !ShowGhost;
            Save(GameApp.GhostPreference, ShowGhost);
        }

        /// <summary>Turns the route beacon on or off.</summary>
        internal void ToggleBeacon()
        {
            ShowBeacon = !ShowBeacon;
            Save(GameApp.BeaconPreference, ShowBeacon);
        }

        /// <summary>Writes one preference as 0 or 1 and flushes it to disk.</summary>
        private static void Save(string key, bool value)
        {
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
