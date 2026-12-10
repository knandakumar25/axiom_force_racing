using System;
using System.Threading.Tasks;

namespace DriftCircuit
{
    /// <summary>
    /// A store platform that already knows who the player is, such as the Epic Games Store.
    /// The game works without one: records stay local and the browser sign-in is used.
    /// </summary>
    internal interface IPlatformServices
    {
        /// <summary>
        /// Signs in to the platform if needed and returns a current ID token for the racing API,
        /// or null when the platform refuses or cannot be reached.
        /// </summary>
        Task<string> SignInAsync();

        /// <summary>
        /// Unlocks achievements for the signed-in player. False when nobody is signed in or the
        /// platform refuses; unlocking one twice is harmless.
        /// </summary>
        Task<bool> UnlockAchievementsAsync(string[] ids);
    }

    /// <summary>Where an optional platform assembly registers itself.</summary>
    internal static class PlatformServices
    {
        /// <summary>Set by a platform assembly at load; returns null when the game was not started by it.</summary>
        internal static Func<IPlatformServices> Factory { get; set; }

        /// <summary>The platform in use, or null.</summary>
        internal static IPlatformServices Create() => Factory?.Invoke();
    }
}
