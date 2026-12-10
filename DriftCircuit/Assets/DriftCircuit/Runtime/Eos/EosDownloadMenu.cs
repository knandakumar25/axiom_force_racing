#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Editor menu that copies the signed-in test player's cloud files to this computer, so what is
    /// stored with Epic can be read. Needs Play mode and a signed-in player.
    /// </summary>
    internal static class EosDownloadMenu
    {
        private const string Item = "Drift Circuit/Download My EOS Files (Play mode)";

        /// <summary>Downloads every file into a folder that is emptied first.</summary>
        [MenuItem(Item)]
        private static async void Run()
        {
            EosPlatformServices platform = EosPlatformServices.Current;
            string[] names = platform?.Player == null ? null : await platform.ListFilesAsync();
            if (names == null)
            {
                Debug.LogWarning("EOS download: sign in on Race Setup first (Account button).");
                return;
            }
            string folder = Path.Combine(Application.persistentDataPath, "eos-download");
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            int saved = 0;
            foreach (string name in names)
            {
                PlatformFile file = await platform.ReadFileAsync(name);
                // The name comes from the server, so keep only its last part.
                if (file.Ok && file.Text != null)
                {
                    File.WriteAllText(Path.Combine(folder, Path.GetFileName(name)), file.Text);
                    saved++;
                }
            }
            Debug.Log($"EOS download: {saved} of {names.Length} files in {folder}");
        }

        /// <summary>The menu item works only while the game is playing.</summary>
        [MenuItem(Item, true)]
        private static bool CanRun() => Application.isPlaying;
    }
}
#endif
