#if UNITY_EDITOR
using UnityEditor;

namespace DriftCircuit
{
    /// <summary>Editor menu that turns Epic dev sign-in on or off for Play mode.</summary>
    internal static class EosDevSignInMenu
    {
        private const string Item = "Drift Circuit/Epic Dev Sign-In (localhost 8888, credential dev)";

        /// <summary>Flips the preference.</summary>
        [MenuItem(Item)]
        private static void Toggle() => EditorPrefs.SetBool(EosPlatformServices.DevAuthPreference,
            !EditorPrefs.GetBool(EosPlatformServices.DevAuthPreference));

        /// <summary>Shows the tick beside the item while it is on.</summary>
        [MenuItem(Item, true)]
        private static bool Validate()
        {
            Menu.SetChecked(Item, EditorPrefs.GetBool(EosPlatformServices.DevAuthPreference));
            return true;
        }
    }
}
#endif
