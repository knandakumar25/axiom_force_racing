using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Stratos Docks revision 2. Station indices identify shared gates and scenery spans.</summary>
    internal static class HarborRoute
    {
        internal const float WaterHeight = -0.30f;
        internal const int BridgeStart = 8, BridgeEnd = 11;
        internal const int WaterStart = 13, WaterEnd = 18;
        internal const int TunnelStart = 20, TunnelEnd = 23;
        internal const int BranchJoin = 18;
        internal static readonly Station[] Main =
        {
            At(0, 0, -250), At(115, 0, -250), At(155, 0, -210), At(155, 0, -160),
            At(117, 0, -120), At(117, 0, -75), At(225, 0, -45, 9f), At(225, 7.4f, 22, 10.5f),
            At(225, 13.2f, 75, 10.5f), At(190, 19, 110), At(-210, 19, 110), At(-250, 14, 145),
            At(-250, 6, 215), At(-210, -0.18f, 250), At(-140, -0.18f, 250),
            At(-105, -0.18f, 222), At(-105, -0.18f, 178), At(-68, -0.18f, 148),
            At(0, -0.18f, 148), At(32, -0.18f, 129, 9.5f), At(32, -9, 48, 9.5f), At(32, -9, 8),
            At(0, -9, -24), At(-120, -9, -24), At(-154, -7, -56), At(-154, 0, -115),
            At(-205, 0, -165), At(-205, 0, -208), At(-165, 0, -250), At(-60, 0, -250)
        };

        internal static readonly Station[] Branch =
        {
            Main[14], At(-72, -0.18f, 250, 5.5f), At(-37, -0.18f, 214, 5.5f),
            At(-37, -0.18f, 175, 5.5f), At(-24, -0.18f, 148, 5.5f),
            Main[BranchJoin], Main[19]
        };

        internal static readonly Checkpoint[] Pickups =
        {
            Gate("RELAY BOOST", 0, 0.26f), Gate("RELAY BOOST", 9, 0.65f),
            Gate("PULSE SHIELD", 9, 0.2f), Gate("FLUX RIBBON", 9, 0.46f),
            Gate("SIGNAL TAP", 28, 0.72f), Gate("SLIPSTREAM LINK", 0, 0.64f)
        };

        /// <summary>Places the ordered race gates on shared stretches before and after the branch.</summary>
        internal static Checkpoint[] RaceGates() => new[]
        {
            Gate("Loading Yard", 2, 0.5f), Gate("Harbor Bridge", 9, 0.4f),
            Gate("Water Lane", 13, 0.46f), Gate("Freight Tunnel", 21, 0.5f),
            Gate("Quay Return", 26, 0.53f), Gate("Finish", 0, 0f)
        };

        /// <summary>Derives a gate plane from an authored road segment and its interpolated width.</summary>
        internal static Checkpoint Gate(string name, int segment, float fraction)
        {
            Station from = Main[segment], to = Main[segment + 1];
            Station at = Station.Lerp(from, to, fraction);
            Vector3 heading = to.Center - from.Center;
            heading.y = 0;
            return new Checkpoint(name, at.Center, heading, at.Width - 0.25f);
        }

        /// <summary>Converts sketch coordinates into the harbor's world scale.</summary>
        private static Station At(float x, float y, float z, float width = 8f) =>
            new(new Vector3(x * 0.52f, y, z * 0.65f), width);
    }
}
