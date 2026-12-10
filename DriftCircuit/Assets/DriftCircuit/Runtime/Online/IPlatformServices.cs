using System;
using System.Threading.Tasks;

namespace DriftCircuit
{
    /// <summary>How to sign in to the platform.</summary>
    internal enum PlatformSignIn
    {
        /// <summary>Without asking: the store launcher's code, or the choice the player made before.</summary>
        Remembered,
        /// <summary>The player chose to sign in with Epic.</summary>
        Epic,
        /// <summary>The player chose to play as a guest tied to this device.</summary>
        Guest
    }

    /// <summary>What came of adding an Epic account to a guest.</summary>
    internal enum PlatformLink
    {
        /// <summary>The guest's progress now belongs to the Epic account.</summary>
        Linked,
        /// <summary>The Epic account already had its own progress; the player now uses that.</summary>
        SwitchedToExisting,
        /// <summary>Nothing changed.</summary>
        Failed
    }

    /// <summary>The signed-in player.</summary>
    internal sealed class PlatformPlayer
    {
        /// <summary>Creates a player.</summary>
        internal PlatformPlayer(string name, bool isGuest)
        {
            Name = name;
            IsGuest = isGuest;
        }

        /// <summary>The name to show; a guest has no name of their own.</summary>
        internal string Name { get; }
        /// <summary>True for a guest tied to this device.</summary>
        internal bool IsGuest { get; }
    }

    /// <summary>
    /// The online platform that knows who the player is (Epic Online Services). The game works
    /// without one and while signed out: records stay on this computer.
    /// </summary>
    internal interface IPlatformServices
    {
        /// <summary>The signed-in player, or null.</summary>
        PlatformPlayer Player { get; }

        /// <summary>
        /// Signs in. False when it fails, or when <see cref="PlatformSignIn.Remembered"/> has
        /// nothing to go on; the platform is not contacted in that case.
        /// </summary>
        Task<bool> SignInAsync(PlatformSignIn how);

        /// <summary>Adds an Epic account to the signed-in guest.</summary>
        Task<PlatformLink> LinkEpicAsync();

        /// <summary>Signs out and forgets the choice. A guest can come back to the same progress.</summary>
        Task SignOutAsync();

        /// <summary>
        /// Deletes what the game may delete (cloud files, and a guest's device sign-in) and signs
        /// out. Achievements and stats stay with the platform. False when it fails.
        /// </summary>
        Task<bool> DeleteDataAsync();

        /// <summary>
        /// Unlocks achievements for the signed-in player. False when nobody is signed in or the
        /// platform refuses; unlocking one twice is harmless.
        /// </summary>
        Task<bool> UnlockAchievementsAsync(string[] ids);
    }

    /// <summary>Where an optional platform assembly registers itself.</summary>
    internal static class PlatformServices
    {
        /// <summary>Set by a platform assembly at load; returns null when its settings are missing.</summary>
        internal static Func<IPlatformServices> Factory { get; set; }

        /// <summary>The platform in use, or null.</summary>
        internal static IPlatformServices Create() => Factory?.Invoke();
    }
}
