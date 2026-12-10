using System;
using System.IO;
using System.Threading.Tasks;
using Epic.OnlineServices;
using Epic.OnlineServices.Achievements;
using Epic.OnlineServices.Auth;
using PlayEveryWare.EpicOnlineServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DriftCircuit
{
    /// <summary>
    /// Epic sign-in through the EOS plugin. This assembly exists only when the plugin is installed
    /// and not switched off. It touches Epic only when the Epic Games Launcher started the game, or
    /// in the Editor after the developer turned dev sign-in on.
    /// </summary>
    internal sealed class EosPlatformServices : IPlatformServices
    {
        /// <summary>Editor preference that turns on sign-in through Epic's Developer Authentication Tool.</summary>
        internal const string DevAuthPreference = "DriftCircuit.EpicDevAuth";
        /// <summary>Address to give the Developer Authentication Tool.</summary>
        private const string DevAuthHost = "localhost:8888";
        /// <summary>Credential name to give the Developer Authentication Tool.</summary>
        private const string DevAuthCredential = "dev";
        private const int TimeoutMilliseconds = 60000;

        private readonly string exchangeCode;
        private bool codeUsed;
        private Task<string> signingIn;
        private Task<ProductUserId> connecting;

        /// <summary>Uses the launcher's one-time code, or the dev tool when the code is null.</summary>
        private EosPlatformServices(string exchangeCode) => this.exchangeCode = exchangeCode;

        /// <summary>Registers this platform before the first scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => PlatformServices.Factory = CreateIfLaunchedByEpic;

        /// <summary>The platform when this run belongs to Epic and the settings exist, else null.</summary>
        private static IPlatformServices CreateIfLaunchedByEpic()
        {
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "EOS", "eos_windows_config.json")))
                return null;
            string code = EOSManager.EOSSingleton.GetCommandLineArgsFromEpicLauncher().authPassword;
            if (!string.IsNullOrEmpty(code))
                return new EosPlatformServices(code);
#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetBool(DevAuthPreference))
                return new EosPlatformServices(null);
#endif
            return null;
        }

        /// <summary>Signs in once; later calls return a fresh copy of the ID token.</summary>
        public Task<string> SignInAsync()
        {
            EnsureManager();
            EpicAccountId user = EOSManager.Instance.GetLocalUserId();
            if (user != null && user.IsValid())
                return Task.FromResult(CopyIdToken(user));
            if (signingIn == null || signingIn.IsCompleted)
                signingIn = LogInAsync();
            return signingIn;
        }

        /// <summary>Creates the plugin's manager, which initialises the SDK and ticks it each frame.</summary>
        private static void EnsureManager()
        {
            if (Object.FindAnyObjectByType<EOSManager>() == null)
                new GameObject("EOS").AddComponent<EOSManager>();
        }

        /// <summary>Logs in with the launcher's one-time code, or through the dev tool in the Editor.</summary>
        private async Task<string> LogInAsync()
        {
            LoginCredentialType type = LoginCredentialType.ExchangeCode;
            string id = null, secret = exchangeCode;
            if (exchangeCode == null)
            {
                type = LoginCredentialType.Developer;
                id = DevAuthHost;
                secret = DevAuthCredential;
            }
            else if (codeUsed)
            {
                // The launcher's code works once; a retry would only be refused.
                return null;
            }
            codeUsed = true;
            var result = new TaskCompletionSource<string>();
            EOSManager.Instance.StartLoginWithLoginTypeAndToken(type, id, secret, info =>
            {
                if (info.ResultCode == Result.Success)
                {
                    result.TrySetResult(CopyIdToken(info.LocalUserId));
                }
                else
                {
                    Debug.LogWarning($"Epic sign-in failed: {info.ResultCode}");
                    result.TrySetResult(null);
                }
            });
            // Never leave the menu waiting for a callback that does not come.
            Task finished = await Task.WhenAny(result.Task, Task.Delay(TimeoutMilliseconds));
            return finished == result.Task ? result.Task.Result : null;
        }

        /// <summary>
        /// Unlocks achievements once the player has signed in. It never starts a sign-in itself:
        /// what is refused here is sent again after the next sign-in.
        /// </summary>
        public async Task<bool> UnlockAchievementsAsync(string[] ids)
        {
            if (Object.FindAnyObjectByType<EOSManager>() == null)
                return false;
            EpicAccountId user = EOSManager.Instance.GetLocalUserId();
            if (user == null || !user.IsValid())
                return false;
            ProductUserId player = await ConnectAsync(user);
            if (player == null)
                return false;
            var options = new UnlockAchievementsOptions
            {
                UserId = player,
                AchievementIds = Array.ConvertAll(ids, id => new Utf8String(id))
            };
            var result = new TaskCompletionSource<bool>();
            EOSManager.Instance.GetEOSPlatformInterface().GetAchievementsInterface().UnlockAchievements(
                ref options, null, (ref OnUnlockAchievementsCompleteCallbackInfo info) =>
                {
                    if (info.ResultCode != Result.Success)
                        Debug.LogWarning($"Achievement unlock failed: {info.ResultCode}");
                    result.TrySetResult(info.ResultCode == Result.Success);
                });
            Task finished = await Task.WhenAny(result.Task, Task.Delay(TimeoutMilliseconds));
            return finished == result.Task && result.Task.Result;
        }

        /// <summary>
        /// The player's game-services id (EOS Connect), creating it on first use. Concurrent callers
        /// share one attempt.
        /// </summary>
        private async Task<ProductUserId> ConnectAsync(EpicAccountId user)
        {
            ProductUserId known = EOSManager.Instance.GetProductUserId();
            if (known != null && known.IsValid())
                return known;
            if (connecting == null || connecting.IsCompleted)
                connecting = LogInToConnectAsync(user);
            return await connecting;
        }

        /// <summary>Connect login with the Epic account, or null when it fails.</summary>
        private static async Task<ProductUserId> LogInToConnectAsync(EpicAccountId user)
        {
            var result = new TaskCompletionSource<ProductUserId>();
            EOSManager.Instance.StartConnectLoginWithEpicAccount(user, info =>
            {
                if (info.ResultCode == Result.Success)
                    result.TrySetResult(info.LocalUserId);
                else if (info.ResultCode == Result.InvalidUser)
                    EOSManager.Instance.CreateConnectUserWithContinuanceToken(info.ContinuanceToken,
                        created => result.TrySetResult(
                            created.ResultCode == Result.Success ? created.LocalUserId : null));
                else
                {
                    Debug.LogWarning($"Epic game-services sign-in failed: {info.ResultCode}");
                    result.TrySetResult(null);
                }
            });
            Task finished = await Task.WhenAny(result.Task, Task.Delay(TimeoutMilliseconds));
            return finished == result.Task ? result.Task.Result : null;
        }

        /// <summary>The Auth ID token of a signed-in Epic account, or null.</summary>
        private static string CopyIdToken(EpicAccountId user)
        {
            var options = new CopyIdTokenOptions { AccountId = user };
            Result result = EOSManager.Instance.GetEOSAuthInterface().CopyIdToken(ref options, out IdToken? token);
            return result == Result.Success && token.HasValue ? token.Value.JsonWebToken.ToString() : null;
        }
    }
}
