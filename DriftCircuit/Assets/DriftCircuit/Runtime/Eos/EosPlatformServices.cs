using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Epic.OnlineServices;
using Epic.OnlineServices.Achievements;
using Epic.OnlineServices.Auth;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Leaderboards;
using Epic.OnlineServices.PlayerDataStorage;
using Epic.OnlineServices.Presence;
using Epic.OnlineServices.Stats;
using Epic.OnlineServices.UserInfo;
using PlayEveryWare.EpicOnlineServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DriftCircuit
{
    /// <summary>
    /// Sign-in through the EOS plugin: with an Epic account, or as a guest tied to this device
    /// (EOS Connect Device ID). This assembly exists only when the plugin is installed and not
    /// switched off. Nothing contacts Epic until the player chooses a sign-in, has chosen one
    /// before, or the Epic Games Launcher started the game.
    /// </summary>
    internal sealed partial class EosPlatformServices : IPlatformServices, IPlatformCloud
    {
        /// <summary>Editor preference that makes "Sign In With Epic" use the Developer Authentication Tool.</summary>
        internal const string DevAuthPreference = "DriftCircuit.EpicDevAuth";
        /// <summary>PlayerPrefs key holding the player's last choice: "epic", "guest" or absent.</summary>
        private const string ChoiceKey = "DriftCircuit.SignInChoice";
        private const string EpicChoice = "epic";
        private const string GuestChoice = "guest";
        /// <summary>Address to give the Developer Authentication Tool.</summary>
        private const string DevAuthHost = "localhost:8888";
        /// <summary>Credential name to give the Developer Authentication Tool.</summary>
        private const string DevAuthCredential = "dev";
        /// <summary>How long to wait for an answer that needs nothing from the player.</summary>
        private const int TimeoutMilliseconds = 30000;
        /// <summary>How long the player has to finish signing in at Epic's own screen.</summary>
        private const int PlayerTimeoutMilliseconds = 300000;

        /// <summary>How much of a cloud file moves per callback.</summary>
        private const int ChunkBytes = 65536;
        /// <summary>Places shown on a leaderboard.</summary>
        private const uint BoardPlaces = 50;

        /// <summary>One instance for the whole run, so the sign-in survives scene changes.</summary>
        private static EosPlatformServices shared;

        private readonly string exchangeCode;
        private bool codeUsed;
        /// <summary>True for the Editor trial: always use the dev tool and remember nothing.</summary>
        private bool forTrial;
        private EpicAccountId account;

        private EosPlatformServices(string exchangeCode) => this.exchangeCode = exchangeCode;

        /// <summary>The signed-in player, or null.</summary>
        public PlatformPlayer Player { get; private set; }

        /// <summary>The player's game-services id, or null while signed out.</summary>
        internal ProductUserId UserId { get; private set; }

        /// <summary>The instance the game uses, or null before one is made.</summary>
        internal static EosPlatformServices Current => shared;

#if UNITY_EDITOR
        /// <summary>Sign-in through the Developer Authentication Tool, for the Editor trial.</summary>
        internal static EosPlatformServices ForDevTool() => new(null) { forTrial = true };
#endif

        /// <summary>Registers this platform before the first scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            // The Editor may keep statics between plays, so start again each time.
            shared = null;
            PlatformServices.Factory = CreateIfConfigured;
        }

        /// <summary>The plugin's settings file for the system the game runs on.</summary>
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        private const string ConfigFile = "eos_macos_config.json";
#elif UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX
        private const string ConfigFile = "eos_linux_config.json";
#elif UNITY_IOS && !UNITY_EDITOR
        private const string ConfigFile = "eos_ios_config.json";
#elif UNITY_ANDROID && !UNITY_EDITOR
        private const string ConfigFile = "eos_android_config.json";
#else
        private const string ConfigFile = "eos_windows_config.json";
#endif

        /// <summary>Whether the settings were shipped or entered.</summary>
        private static bool Configured()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // StreamingAssets sit inside the Android package, where File cannot look. A missing
            // setting then shows up as a failed sign-in.
            return true;
#else
            return File.Exists(Path.Combine(Application.streamingAssetsPath, "EOS", ConfigFile));
#endif
        }

        /// <summary>The platform when its settings exist, else null.</summary>
        private static IPlatformServices CreateIfConfigured()
        {
            if (!Configured())
                return null;
            return shared ??= new EosPlatformServices(
                EOSManager.EOSSingleton.GetCommandLineArgsFromEpicLauncher().authPassword);
        }

        /// <summary>Creates the plugin's manager, which initialises the SDK and ticks it each frame.</summary>
        internal static void EnsureManager()
        {
            if (Object.FindAnyObjectByType<EOSManager>() == null)
                new GameObject("EOS").AddComponent<EOSManager>();
        }

        /// <summary>
        /// Signs in. "Remembered" uses the launcher's code or the earlier choice, and does nothing
        /// when there is neither.
        /// </summary>
        public async Task<bool> SignInAsync(PlatformSignIn how)
        {
            if (Player != null)
                return true;
            bool launched = !string.IsNullOrEmpty(exchangeCode) && !codeUsed;
            string choice = PlayerPrefs.GetString(ChoiceKey);
            if (how == PlatformSignIn.Remembered && !launched && choice != EpicChoice && choice != GuestChoice)
                return false;
            try
            {
                EnsureManager();
                if (how == PlatformSignIn.Guest || (how == PlatformSignIn.Remembered && !launched && choice == GuestChoice))
                    return await SignInAsGuestAsync();
                EpicAccountId epic = await LogInToEpicAsync(how == PlatformSignIn.Remembered);
                if (epic == null)
                    return false;
                ProductUserId user = await ConnectAsync(epic);
                if (user == null)
                    return false;
                account = epic;
                await UseAsync(user, false);
                return true;
            }
            catch (Exception error)
            {
                // A broken or missing SDK must leave the game playable.
                Debug.LogWarning("Epic sign-in failed: " + error.Message);
                return false;
            }
        }

        /// <summary>Adds an Epic account to the signed-in guest, so the progress follows the account.</summary>
        public async Task<PlatformLink> LinkEpicAsync()
        {
            if (Player is not { IsGuest: true })
                return PlatformLink.Failed;
            ProductUserId guest = UserId;
            EpicAccountId epic = await LogInToEpicAsync(false);
            if (epic == null)
                return PlatformLink.Failed;
            var result = new TaskCompletionSource<(PlatformLink, ProductUserId)>();
            EOSManager.Instance.StartConnectLoginWithEpicAccount(epic, info =>
            {
                if (info.ResultCode == Result.Success)
                {
                    // This Epic account already has a game user of its own.
                    result.TrySetResult((PlatformLink.SwitchedToExisting, info.LocalUserId));
                }
                else if (info.ResultCode == Result.InvalidUser)
                {
                    var options = new Epic.OnlineServices.Connect.LinkAccountOptions
                    {
                        LocalUserId = guest,
                        ContinuanceToken = info.ContinuanceToken
                    };
                    Connect().LinkAccount(ref options, null, (ref Epic.OnlineServices.Connect.LinkAccountCallbackInfo linked) =>
                        result.TrySetResult(linked.ResultCode == Result.Success
                            ? (PlatformLink.Linked, guest) : (PlatformLink.Failed, null)));
                }
                else
                {
                    Debug.LogWarning($"Epic account link failed: {info.ResultCode}");
                    result.TrySetResult((PlatformLink.Failed, null));
                }
            });
            (PlatformLink outcome, ProductUserId user) = await Within(result.Task, TimeoutMilliseconds,
                (PlatformLink.Failed, null));
            if (outcome != PlatformLink.Failed)
            {
                account = epic;
                await UseAsync(user, false);
            }
            return outcome;
        }

        /// <summary>Signs out of both services and forgets the choice and Epic's saved login.</summary>
        public async Task SignOutAsync()
        {
            // The others must not keep seeing a player who signed out.
            await LeaveRoomAsync();
            PlayerPrefs.DeleteKey(ChoiceKey);
            PlayerPrefs.Save();
            ProductUserId user = UserId;
            EpicAccountId epic = account;
            Player = null;
            UserId = null;
            account = null;
            if (user != null)
            {
                var done = new TaskCompletionSource<bool>();
                EOSManager.Instance.StartConnectLogout(user, _ => done.TrySetResult(true));
                await Within(done.Task, TimeoutMilliseconds, false);
            }
            if (epic != null)
            {
                EOSManager.Instance.RemovePersistentToken();
                var done = new TaskCompletionSource<bool>();
                EOSManager.Instance.StartAuthLogout(epic,
                    (ref Epic.OnlineServices.Auth.LogoutCallbackInfo _) => done.TrySetResult(true));
                await Within(done.Task, TimeoutMilliseconds, false);
            }
        }

        /// <summary>
        /// Deletes this player's cloud files and, for a guest, the device sign-in, then signs out.
        /// A client cannot delete achievements or stats.
        /// </summary>
        public async Task<bool> DeleteDataAsync()
        {
            if (Player == null || !await DeleteCloudFilesAsync())
                return false;
            if (Player.IsGuest)
            {
                var done = new TaskCompletionSource<Result>();
                var options = new DeleteDeviceIdOptions();
                Connect().DeleteDeviceId(ref options, null,
                    (ref DeleteDeviceIdCallbackInfo info) => done.TrySetResult(info.ResultCode));
                Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
                if (result != Result.Success && result != Result.NotFound)
                {
                    Debug.LogWarning($"Guest sign-in could not be deleted: {result}");
                    return false;
                }
            }
            await SignOutAsync();
            return true;
        }

        /// <summary>
        /// Unlocks achievements once the player has signed in. It never starts a sign-in itself:
        /// what is refused here is sent again after the next sign-in.
        /// </summary>
        public async Task<bool> UnlockAchievementsAsync(string[] ids)
        {
            ProductUserId player = UserId;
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
            return await Within(result.Task, TimeoutMilliseconds, false);
        }

        /// <summary>The SDK's game-services (Connect) interface.</summary>
        private static ConnectInterface Connect() =>
            EOSManager.Instance.GetEOSPlatformInterface().GetConnectInterface();

        /// <summary>The task's result, or the fallback when Epic never answers.</summary>
        private static async Task<T> Within<T>(Task<T> task, int milliseconds, T fallback)
        {
            // Never leave the menu waiting for a callback that does not come.
            Task finished = await Task.WhenAny(task, Task.Delay(milliseconds));
            return finished == task ? task.Result : fallback;
        }

        /// <summary>
        /// Signs in to the Epic account: the launcher's one-time code, then (when remembered) the
        /// saved login, otherwise Epic's own sign-in screen or the dev tool in the Editor.
        /// </summary>
        private async Task<EpicAccountId> LogInToEpicAsync(bool remembered)
        {
            var result = new TaskCompletionSource<EpicAccountId>();
            void Done(Epic.OnlineServices.Auth.LoginCallbackInfo info)
            {
                if (info.ResultCode != Result.Success)
                    Debug.LogWarning($"Epic sign-in failed: {info.ResultCode}");
                result.TrySetResult(info.ResultCode == Result.Success ? info.LocalUserId : null);
            }

            bool devTool = forTrial;
#if UNITY_EDITOR
            devTool |= UnityEditor.EditorPrefs.GetBool(DevAuthPreference);
#endif
            if (!string.IsNullOrEmpty(exchangeCode) && !codeUsed)
            {
                // The launcher's code works once.
                codeUsed = true;
                EOSManager.Instance.StartLoginWithLoginTypeAndToken(LoginCredentialType.ExchangeCode, null,
                    exchangeCode, Done);
            }
            else if (devTool)
            {
                EOSManager.Instance.StartLoginWithLoginTypeAndToken(LoginCredentialType.Developer, DevAuthHost,
                    DevAuthCredential, Done);
            }
            else if (remembered)
            {
                EOSManager.Instance.StartPersistentLogin(Done);
            }
            else
            {
                EOSManager.Instance.StartLoginWithLoginTypeAndToken(LoginCredentialType.AccountPortal, null, null, Done);
            }
            return await Within(result.Task, remembered ? TimeoutMilliseconds : PlayerTimeoutMilliseconds, null);
        }

        /// <summary>The game-services id of an Epic account, creating it on first use; null on failure.</summary>
        private static async Task<ProductUserId> ConnectAsync(EpicAccountId epic)
        {
            var result = new TaskCompletionSource<ProductUserId>();
            EOSManager.Instance.StartConnectLoginWithEpicAccount(epic, info => FinishConnect(info, result));
            return await Within(result.Task, TimeoutMilliseconds, null);
        }

        /// <summary>Completes a Connect login, creating the game user when there is none yet.</summary>
        private static void FinishConnect(Epic.OnlineServices.Connect.LoginCallbackInfo info,
            TaskCompletionSource<ProductUserId> result)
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
        }

        /// <summary>Signs in with this device's id, making the id the first time.</summary>
        private async Task<bool> SignInAsGuestAsync()
        {
            var made = new TaskCompletionSource<Result>();
            var device = new CreateDeviceIdOptions { DeviceModel = SystemInfo.deviceModel };
            Connect().CreateDeviceId(ref device, null,
                (ref CreateDeviceIdCallbackInfo info) => made.TrySetResult(info.ResultCode));
            Result result = await Within(made.Task, TimeoutMilliseconds, Result.TimedOut);
            // This device already having an id is the normal case after the first time.
            if (result != Result.Success && result != Result.DuplicateNotAllowed)
            {
                Debug.LogWarning($"Guest sign-in failed: {result}");
                return false;
            }
            var signedIn = new TaskCompletionSource<ProductUserId>();
            var login = new Epic.OnlineServices.Connect.LoginOptions
            {
                Credentials = new Epic.OnlineServices.Connect.Credentials { Type = ExternalCredentialType.DeviceidAccessToken },
                UserLoginInfo = new UserLoginInfo { DisplayName = "Guest" }
            };
            EOSManager.Instance.StartConnectLoginWithOptions(login, info => FinishConnect(info, signedIn));
            ProductUserId user = await Within(signedIn.Task, TimeoutMilliseconds, null);
            if (user == null)
                return false;
            await UseAsync(user, true);
            return true;
        }

        /// <summary>Records who is signed in and, outside the trial, remembers the choice.</summary>
        private async Task UseAsync(ProductUserId user, bool guest)
        {
            UserId = user;
            Player = new PlatformPlayer(guest ? "Guest" : await EpicNameAsync(), guest);
            if (forTrial)
                return;
            PlayerPrefs.SetString(ChoiceKey, guest ? GuestChoice : EpicChoice);
            PlayerPrefs.Save();
        }

        /// <summary>The Epic account's display name, or a plain fallback.</summary>
        private async Task<string> EpicNameAsync()
        {
            UserInfoInterface users = EOSManager.Instance.GetEOSPlatformInterface().GetUserInfoInterface();
            var query = new QueryUserInfoOptions { LocalUserId = account, TargetUserId = account };
            var done = new TaskCompletionSource<bool>();
            users.QueryUserInfo(ref query, null,
                (ref QueryUserInfoCallbackInfo info) => done.TrySetResult(info.ResultCode == Result.Success));
            if (!await Within(done.Task, TimeoutMilliseconds, false))
                return "Epic player";
            var copy = new CopyUserInfoOptions { LocalUserId = account, TargetUserId = account };
            return users.CopyUserInfo(ref copy, out UserInfoData? data) == Result.Success && data.HasValue
                ? data.Value.DisplayName.ToString() : "Epic player";
        }

        /// <summary>The names of the player's cloud files, or null when they cannot be listed.</summary>
        internal async Task<string[]> ListFilesAsync()
        {
            ProductUserId user = UserId;
            if (user == null)
                return null;
            PlayerDataStorageInterface storage = Storage();
            var listed = new TaskCompletionSource<(Result, uint)>();
            var query = new QueryFileListOptions { LocalUserId = user };
            storage.QueryFileList(ref query, null, (ref QueryFileListCallbackInfo info) =>
                listed.TrySetResult((info.ResultCode, info.FileCount)));
            (Result result, uint count) = await Within(listed.Task, TimeoutMilliseconds, (Result.TimedOut, 0u));
            if (result == Result.NotFound)
                return Array.Empty<string>();
            if (result != Result.Success)
            {
                Debug.LogWarning($"Cloud files could not be listed: {result}");
                return null;
            }
            var names = new string[count];
            for (uint i = 0; i < count; i++)
            {
                var copy = new CopyFileMetadataAtIndexOptions { LocalUserId = user, Index = i };
                if (storage.CopyFileMetadataAtIndex(ref copy, out FileMetadata? file) != Result.Success)
                    return null;
                names[i] = file.Value.Filename.ToString();
            }
            return names;
        }

        /// <summary>Reads a cloud file; a missing file is a successful read with no text.</summary>
        public async Task<PlatformFile> ReadFileAsync(string name)
        {
            ProductUserId user = UserId;
            if (user == null)
                return PlatformFile.Failed;
            var received = new List<byte>();
            var done = new TaskCompletionSource<Result>();
            var options = new ReadFileOptions
            {
                LocalUserId = user,
                Filename = name,
                ReadChunkLengthBytes = ChunkBytes,
                ReadFileDataCallback = (ref ReadFileDataCallbackInfo info) =>
                {
                    received.AddRange(info.DataChunk);
                    return ReadResult.ContinueReading;
                }
            };
            PlayerDataStorageFileTransferRequest request = Storage().ReadFile(ref options, null,
                (ref ReadFileCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            request?.Release();
            if (result == Result.NotFound)
                return new PlatformFile(true, null);
            if (result != Result.Success)
            {
                Debug.LogWarning($"Cloud file could not be read: {result}");
                return PlatformFile.Failed;
            }
            return new PlatformFile(true, Encoding.UTF8.GetString(received.ToArray()));
        }

        /// <summary>Creates or replaces a cloud file, handing the SDK one chunk at a time.</summary>
        public async Task<bool> WriteFileAsync(string name, string text)
        {
            ProductUserId user = UserId;
            if (user == null)
                return false;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int sent = 0;
            var done = new TaskCompletionSource<Result>();
            var options = new WriteFileOptions
            {
                LocalUserId = user,
                Filename = name,
                ChunkLengthBytes = ChunkBytes,
                WriteFileDataCallback = (ref WriteFileDataCallbackInfo info, out ArraySegment<byte> buffer) =>
                {
                    int length = Math.Min((int)info.DataBufferLengthBytes, bytes.Length - sent);
                    buffer = new ArraySegment<byte>(bytes, sent, length);
                    sent += length;
                    return sent >= bytes.Length ? WriteResult.CompleteRequest : WriteResult.ContinueWriting;
                }
            };
            PlayerDataStorageFileTransferRequest request = Storage().WriteFile(ref options, null,
                (ref WriteFileCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            request?.Release();
            if (result != Result.Success)
                Debug.LogWarning($"Cloud file could not be written: {result}");
            return result == Result.Success;
        }

        /// <summary>Adds a value to the stat behind a leaderboard; the portal makes it keep the lowest.</summary>
        public async Task<bool> SubmitScoreAsync(string board, int value)
        {
            ProductUserId user = UserId;
            if (user == null)
                return false;
            var done = new TaskCompletionSource<Result>();
            var options = new IngestStatOptions
            {
                LocalUserId = user,
                TargetUserId = user,
                Stats = new[] { new IngestData { StatName = board, IngestAmount = value } }
            };
            EOSManager.Instance.GetEOSPlatformInterface().GetStatsInterface().IngestStat(ref options, null,
                (ref IngestStatCompleteCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            if (result != Result.Success)
                Debug.LogWarning($"Time could not be sent to the leaderboard: {result}");
            return result == Result.Success;
        }

        /// <summary>The first 50 places of a board; empty when the portal has no such board yet.</summary>
        public async Task<PlatformScore[]> QueryBoardAsync(string board)
        {
            ProductUserId user = UserId;
            if (user == null)
                return null;
            LeaderboardsInterface boards = EOSManager.Instance.GetEOSPlatformInterface().GetLeaderboardsInterface();
            var done = new TaskCompletionSource<Result>();
            var query = new QueryLeaderboardRanksOptions { LeaderboardId = board, LocalUserId = user };
            boards.QueryLeaderboardRanks(ref query, null,
                (ref OnQueryLeaderboardRanksCompleteCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            if (result == Result.NotFound)
                return Array.Empty<PlatformScore>();
            if (result != Result.Success)
            {
                Debug.LogWarning($"Leaderboard could not be read: {result}");
                return null;
            }
            var count = new GetLeaderboardRecordCountOptions();
            uint total = Math.Min(boards.GetLeaderboardRecordCount(ref count), BoardPlaces);
            var records = new List<LeaderboardRecord>();
            for (uint i = 0; i < total; i++)
            {
                var copy = new CopyLeaderboardRecordByIndexOptions { LeaderboardRecordIndex = i };
                if (boards.CopyLeaderboardRecordByIndex(ref copy, out LeaderboardRecord? record) == Result.Success
                    && record.HasValue)
                    records.Add(record.Value);
            }
            Dictionary<ProductUserId, string> names = await NamesAsync(user, records);
            return records.ConvertAll(record => new PlatformScore((int)record.Rank,
                names.TryGetValue(record.UserId, out string name) ? name : record.UserDisplayName?.ToString(),
                record.Score)).ToArray();
        }

        /// <summary>
        /// The display names of the ranked players, which the board itself often leaves empty. Players
        /// without a name, or a refused lookup, are simply left out.
        /// </summary>
        private static async Task<Dictionary<ProductUserId, string>> NamesAsync(ProductUserId user,
            List<LeaderboardRecord> records)
        {
            var names = new Dictionary<ProductUserId, string>();
            if (records.Count == 0)
                return names;
            var done = new TaskCompletionSource<Result>();
            var query = new QueryProductUserIdMappingsOptions
            {
                LocalUserId = user,
                ProductUserIds = records.ConvertAll(record => record.UserId).ToArray()
            };
            Connect().QueryProductUserIdMappings(ref query, null,
                (ref QueryProductUserIdMappingsCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            if (result != Result.Success)
            {
                Debug.LogWarning($"Leaderboard names could not be read: {result}");
                return names;
            }
            foreach (LeaderboardRecord record in records)
            {
                var copy = new CopyProductUserInfoOptions { TargetUserId = record.UserId };
                if (Connect().CopyProductUserInfo(ref copy, out ExternalAccountInfo? account) == Result.Success
                    && account.HasValue && !string.IsNullOrEmpty(account.Value.DisplayName?.ToString()))
                    names[record.UserId] = account.Value.DisplayName.ToString();
            }
            return names;
        }

        public void SetPresence(string templateId, IReadOnlyDictionary<string, string> parameters = null)
        {
            if (account == null || string.IsNullOrWhiteSpace(templateId))
                return;
            PresenceInterface presence = EOSManager.Instance.GetEOSPlatformInterface().GetPresenceInterface();
            if (presence == null)
                return;
            var createOptions = new CreatePresenceModificationOptions { LocalUserId = account };
            if (presence.CreatePresenceModification(ref createOptions, out PresenceModification handle) != Result.Success
                || handle == null)
                return;
            try
            {
                var templateOptions = new PresenceModificationSetTemplateIdOptions { TemplateId = templateId };
                handle.SetTemplateId(ref templateOptions);
                if (parameters != null)
                {
                    foreach (KeyValuePair<string, string> entry in parameters)
                    {
                        if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null)
                            continue;
                        var dataOptions = new PresenceModificationSetTemplateDataOptions
                        {
                            Key = entry.Key,
                            Value = entry.Value
                        };
                        handle.SetTemplateData(ref dataOptions);
                    }
                }
                var setOptions = new SetPresenceOptions
                {
                    LocalUserId = account,
                    PresenceModificationHandle = handle
                };
                presence.SetPresence(ref setOptions, null, null);
            }
            finally
            {
                handle.Release();
            }
        }

        /// <summary>The SDK's cloud file interface.</summary>
        private static PlayerDataStorageInterface Storage() =>
            EOSManager.Instance.GetEOSPlatformInterface().GetPlayerDataStorageInterface();

        /// <summary>Deletes every cloud file the player has. True when none is left.</summary>
        private async Task<bool> DeleteCloudFilesAsync()
        {
            ProductUserId user = UserId;
            string[] names = await ListFilesAsync();
            if (names == null)
                return false;
            foreach (string name in names)
            {
                var deleted = new TaskCompletionSource<Result>();
                var options = new DeleteFileOptions { LocalUserId = user, Filename = name };
                Storage().DeleteFile(ref options, null,
                    (ref DeleteFileCallbackInfo info) => deleted.TrySetResult(info.ResultCode));
                Result result = await Within(deleted.Task, TimeoutMilliseconds, Result.TimedOut);
                if (result != Result.Success && result != Result.NotFound)
                {
                    Debug.LogWarning($"A cloud file could not be deleted: {result}");
                    return false;
                }
            }
            return true;
        }
    }
}
