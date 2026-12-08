using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Where the Rustrail shortcut barrier stands and how big it is, in the original layout's
    /// coordinates. Route designs, the barrier itself and the AI all measure from these values.
    /// </summary>
    internal static class RailBarrier
    {
        internal static readonly Vector3 Center = new(-90, 0.65f, -12);
        internal static readonly Vector3 Size = new(7.2f, 1.3f, 0.55f);
    }
}
