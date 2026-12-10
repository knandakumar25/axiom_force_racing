#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Epic.OnlineServices;
using Epic.OnlineServices.Achievements;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.PlayerDataStorage;
using Epic.OnlineServices.Stats;
using PlayEveryWare.EpicOnlineServices;
using UnityEditor;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Phase 0 of the move to EOS: tries each service the game will depend on and logs what works,
    /// so a missing portal setting shows up before anything is built on it. Needs Play mode. The Epic
    /// version also needs the Developer Authentication Tool; the guest version needs neither that nor
    /// an Epic account, and also unlocks "first_lap" for the guest. Each writes and then deletes one small file, adds 1 to the
    /// "probe" stat and creates and closes a lobby.
    /// </summary>
    internal static class EosTrialMenu
    {
        private const string Path = "Drift Circuit/EOS Trial (Play mode)";
        private const string GuestPath = "Drift Circuit/EOS Trial as guest (Play mode)";
        private const string FileName = "trial-probe.txt";
        private const string StatName = "probe";
        private const int TimeoutMilliseconds = 30000;

        /// <summary>Runs the trial and logs one report.</summary>
        [MenuItem(Path)]
        private static async void Run()
        {
            var report = new List<string>();
            try
            {
                await RunSteps(report);
            }
            catch (Exception error)
            {
                report.Add("Stopped: " + error.Message);
                Debug.LogException(error);
            }
            Debug.Log("EOS trial\n" + string.Join("\n", report));
        }

        /// <summary>Runs the same checks as a guest tied to this PC (EOS Connect Device ID).</summary>
        [MenuItem(GuestPath)]
        private static async void RunAsGuest()
        {
            var report = new List<string>();
            try
            {
                await RunGuestSteps(report);
            }
            catch (Exception error)
            {
                report.Add("Stopped: " + error.Message);
                Debug.LogException(error);
            }
            Debug.Log("EOS trial (guest)\n" + string.Join("\n", report));
        }

        /// <summary>The menu items work only while the game is playing.</summary>
        [MenuItem(Path, true)]
        [MenuItem(GuestPath, true)]
        private static bool CanRun() => Application.isPlaying;

        /// <summary>Signs in with this device's id, then tries each service.</summary>
        private static async Task RunGuestSteps(List<string> report)
        {
            EosPlatformServices.EnsureManager();
            ConnectInterface connect = EOSManager.Instance.GetEOSPlatformInterface().GetConnectInterface();
            var made = new TaskCompletionSource<Result>();
            var device = new CreateDeviceIdOptions { DeviceModel = SystemInfo.deviceModel };
            connect.CreateDeviceId(ref device, null,
                (ref CreateDeviceIdCallbackInfo info) => made.TrySetResult(info.ResultCode));
            Result result = await Wait(made);
            // This PC already having a device id is the normal case after the first run.
            if (result != Result.Success && result != Result.DuplicateNotAllowed)
            {
                report.Add("Guest device id: " + Describe(result));
                return;
            }
            report.Add("Guest device id: ok");

            var signedIn = new TaskCompletionSource<ProductUserId>();
            var login = new LoginOptions
            {
                Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken },
                UserLoginInfo = new UserLoginInfo { DisplayName = "Trial guest" }
            };
            Result refused = Result.TimedOut;
            EOSManager.Instance.StartConnectLoginWithOptions(login, info =>
            {
                refused = info.ResultCode;
                if (info.ResultCode == Result.Success)
                    signedIn.TrySetResult(info.LocalUserId);
                else if (info.ResultCode == Result.InvalidUser)
                    EOSManager.Instance.CreateConnectUserWithContinuanceToken(info.ContinuanceToken, created =>
                    {
                        refused = created.ResultCode;
                        signedIn.TrySetResult(created.ResultCode == Result.Success ? created.LocalUserId : null);
                    });
                else
                    signedIn.TrySetResult(null);
            });
            Task finished = await Task.WhenAny(signedIn.Task, Task.Delay(TimeoutMilliseconds));
            ProductUserId user = finished == signedIn.Task ? signedIn.Task.Result : null;
            if (user == null)
            {
                report.Add("Guest sign-in: " + Describe(refused));
                return;
            }
            report.Add("Guest sign-in: ok");
            await TryStorage(user, report);
            report.Add("Stat 'probe': " + await IngestStat(user));
            report.Add("Achievement 'first_lap': " + await UnlockFirstLap(user));
            await TryLobby(user, report);
        }

        /// <summary>Unlocks one achievement, which must first be defined in the developer portal.</summary>
        private static async Task<string> UnlockFirstLap(ProductUserId user)
        {
            var done = new TaskCompletionSource<Result>();
            var options = new UnlockAchievementsOptions
            {
                UserId = user,
                AchievementIds = new Utf8String[] { "first_lap" }
            };
            EOSManager.Instance.GetEOSPlatformInterface().GetAchievementsInterface().UnlockAchievements(
                ref options, null,
                (ref OnUnlockAchievementsCompleteCallbackInfo info) => done.TrySetResult(info.ResultCode));
            return Describe(await Wait(done));
        }

        /// <summary>Signs in, then tries each service; a failed step does not stop the later ones.</summary>
        private static async Task RunSteps(List<string> report)
        {
            EosPlatformServices platform = EosPlatformServices.ForDevTool();
            if (!await platform.SignInAsync(PlatformSignIn.Epic))
            {
                report.Add("Epic sign-in: FAILED. The warning above gives Epic's reason; the sign-in tool must also be running on port 8888.");
                return;
            }
            report.Add("Epic sign-in: ok");
            ProductUserId user = platform.UserId;
            await TryStorage(user, report);
            report.Add("Stat 'probe': " + await IngestStat(user));
            await TryLobby(user, report);
        }

        /// <summary>Writes a file, reads it back, compares and deletes it.</summary>
        private static async Task TryStorage(ProductUserId user, List<string> report)
        {
            PlayerDataStorageInterface storage =
                EOSManager.Instance.GetEOSPlatformInterface().GetPlayerDataStorageInterface();
            byte[] sent = Encoding.UTF8.GetBytes("written " + DateTime.UtcNow.ToString("O"));

            var written = new TaskCompletionSource<Result>();
            bool supplied = false;
            var write = new WriteFileOptions
            {
                LocalUserId = user,
                Filename = FileName,
                ChunkLengthBytes = 4096,
                WriteFileDataCallback = (ref WriteFileDataCallbackInfo info, out ArraySegment<byte> buffer) =>
                {
                    buffer = supplied ? new ArraySegment<byte>(Array.Empty<byte>()) : new ArraySegment<byte>(sent);
                    supplied = true;
                    return WriteResult.CompleteRequest;
                }
            };
            var writing = storage.WriteFile(ref write, null,
                (ref WriteFileCallbackInfo info) => written.TrySetResult(info.ResultCode));
            Result result = await Wait(written);
            writing?.Release();
            report.Add("Cloud file write: " + Describe(result));
            if (result != Result.Success)
                return;

            var read = new TaskCompletionSource<Result>();
            var received = new List<byte>();
            var readOptions = new ReadFileOptions
            {
                LocalUserId = user,
                Filename = FileName,
                ReadChunkLengthBytes = 4096,
                ReadFileDataCallback = (ref ReadFileDataCallbackInfo info) =>
                {
                    received.AddRange(info.DataChunk);
                    return ReadResult.ContinueReading;
                }
            };
            var reading = storage.ReadFile(ref readOptions, null,
                (ref ReadFileCallbackInfo info) => read.TrySetResult(info.ResultCode));
            result = await Wait(read);
            reading?.Release();
            bool same = Encoding.UTF8.GetString(received.ToArray()) == Encoding.UTF8.GetString(sent);
            report.Add("Cloud file read: " + Describe(result) + (same ? ", contents match" : ", CONTENTS DIFFER"));

            var deleted = new TaskCompletionSource<Result>();
            var delete = new DeleteFileOptions { LocalUserId = user, Filename = FileName };
            storage.DeleteFile(ref delete, null,
                (ref DeleteFileCallbackInfo info) => deleted.TrySetResult(info.ResultCode));
            report.Add("Cloud file delete: " + Describe(await Wait(deleted)));
        }

        /// <summary>Adds 1 to a stat, which must first be defined in the developer portal.</summary>
        private static async Task<string> IngestStat(ProductUserId user)
        {
            var done = new TaskCompletionSource<Result>();
            var options = new IngestStatOptions
            {
                LocalUserId = user,
                TargetUserId = user,
                Stats = new[] { new IngestData { StatName = StatName, IngestAmount = 1 } }
            };
            EOSManager.Instance.GetEOSPlatformInterface().GetStatsInterface().IngestStat(ref options, null,
                (ref IngestStatCompleteCallbackInfo info) => done.TrySetResult(info.ResultCode));
            return Describe(await Wait(done));
        }

        /// <summary>Creates a ten-player lobby and closes it again.</summary>
        private static async Task TryLobby(ProductUserId user, List<string> report)
        {
            LobbyInterface lobbies = EOSManager.Instance.GetEOSPlatformInterface().GetLobbyInterface();
            var created = new TaskCompletionSource<Result>();
            Utf8String lobby = null;
            var create = new CreateLobbyOptions
            {
                LocalUserId = user,
                MaxLobbyMembers = 10,
                PermissionLevel = LobbyPermissionLevel.Publicadvertised,
                BucketId = "trial"
            };
            lobbies.CreateLobby(ref create, null, (ref CreateLobbyCallbackInfo info) =>
            {
                lobby = info.LobbyId;
                created.TrySetResult(info.ResultCode);
            });
            Result result = await Wait(created);
            report.Add("Lobby create: " + Describe(result));
            if (result != Result.Success)
                return;

            var destroyed = new TaskCompletionSource<Result>();
            var destroy = new DestroyLobbyOptions { LocalUserId = user, LobbyId = lobby };
            lobbies.DestroyLobby(ref destroy, null,
                (ref DestroyLobbyCallbackInfo info) => destroyed.TrySetResult(info.ResultCode));
            report.Add("Lobby close: " + Describe(await Wait(destroyed)));
        }

        /// <summary>The callback's result, or <see cref="Result.TimedOut"/> when it never comes.</summary>
        private static async Task<Result> Wait(TaskCompletionSource<Result> source)
        {
            Task finished = await Task.WhenAny(source.Task, Task.Delay(TimeoutMilliseconds));
            return finished == source.Task ? source.Task.Result : Result.TimedOut;
        }

        /// <summary>"ok", or FAILED with Epic's result name.</summary>
        private static string Describe(Result result) => result == Result.Success ? "ok" : "FAILED (" + result + ")";
    }
}
#endif
