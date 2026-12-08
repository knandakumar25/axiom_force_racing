using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Screen areas for one to four local players.</summary>
    internal static class SplitScreenLayout
    {
        /// <summary>Returns one normalised viewport per player; any other count gets the full screen.</summary>
        internal static Rect[] For(int players) => players switch
        {
            2 => new[] { new Rect(0f, 0f, 0.5f, 1f), new Rect(0.5f, 0f, 0.5f, 1f) },
            3 => new[] { new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0f, 0f, 0.5f, 0.5f) },
            4 => new[] { new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0f, 0f, 0.5f, 0.5f), new Rect(0.5f, 0f, 0.5f, 0.5f) },
            _ => new[] { new Rect(0f, 0f, 1f, 1f) }
        };
    }
}
