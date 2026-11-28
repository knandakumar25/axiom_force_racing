using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Exercises the HTTP save store with scripted API responses and isolated credentials.</summary>
    public sealed class RacingApiClientTests
    {
        private const string SavedPair = "{\"access\":\"old-access\",\"refresh\":\"old-refresh\",\"username\":\"Old name\"}";
        private const string RotatedPair = "{\"access\":\"new-access\",\"refresh\":\"new-refresh\"}";
        private string tokenPath;

        /// <summary>Provides a saved session without changing Unity's real player data.</summary>
        [SetUp]
        public void SaveCredentials()
        {
            tokenPath = Path.GetTempFileName();
            File.WriteAllText(tokenPath, SavedPair);
        }

        /// <summary>Removes the isolated credential file.</summary>
        [TearDown]
        public void RemoveCredentials() => File.Delete(tokenPath);

        /// <summary>Promotes the cached session using the profile route and live account name.</summary>
        [Test]
        public async Task RestoresSessionFromProfile()
        {
            using var store = CreateStore(request => Task.FromResult(Profile(request, "old-access")));
            Assert.That(store.IsSignedIn, Is.False);
            Assert.That(await store.TryRestoreSessionAsync(), Is.True);
            Assert.That(store.Username, Is.EqualTo("Racer"));
        }

        /// <summary>Rotates the pair, persists it, and retries the original profile request once.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public async Task RetriesUnauthorizedProfileWithRotatedPair(bool retrySucceeds)
        {
            var calls = new List<string>();
            using var store = CreateStore(async request =>
            {
                calls.Add(request.RequestUri.AbsolutePath);
                if (request.RequestUri.AbsolutePath == "/api/auth/token/refresh/")
                {
                    Assert.That(await request.Content.ReadAsStringAsync(), Is.EqualTo("{\"refresh\":\"old-refresh\"}"));
                    return Reply(HttpStatusCode.OK, RotatedPair);
                }
                return retrySucceeds && request.Headers.Authorization?.Parameter == "new-access"
                    ? Profile(request, "new-access") : Reply(HttpStatusCode.Unauthorized);
            });

            Assert.That(await store.TryRestoreSessionAsync(), Is.EqualTo(retrySucceeds));
            Assert.That(store.IsSignedIn, Is.EqualTo(retrySucceeds));
            CollectionAssert.AreEqual(new[] { "/api/auth/profile/", "/api/auth/token/refresh/", "/api/auth/profile/" }, calls);
            Assert.That(File.ReadAllText(tokenPath), Does.Contain("\"access\":\"new-access\"").And.Contain("\"refresh\":\"new-refresh\""));
        }

        /// <summary>A stale record request and preference write share one rotated pair even if a 401 arrives late.</summary>
        [Test]
        public async Task ConcurrentUnauthorizedRequestsReuseRotatedToken()
        {
            int staleWrites = 0;
            int refreshes = 0;
            var retried = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var store = CreateStore(async request =>
            {
                string path = request.RequestUri.AbsolutePath;
                if (path == "/api/auth/profile/")
                    return Profile(request, "old-access");
                if (path == "/api/auth/token/refresh/")
                {
                    refreshes++;
                    return Reply(HttpStatusCode.OK, RotatedPair);
                }
                if (request.Headers.Authorization?.Parameter == "old-access")
                {
                    if (++staleWrites == 1)
                        Assert.That(await Task.WhenAny(retried.Task, Task.Delay(3000)), Is.SameAs(retried.Task));
                    return Reply(HttpStatusCode.Unauthorized);
                }
                Assert.That(request.Headers.Authorization?.Parameter, Is.EqualTo("new-access"));
                switch (path)
                {
                    case "/api/game/account-docs/user_settings/":
                        retried.TrySetResult(true);
                        return Reply(HttpStatusCode.OK);
                    case "/api/game/slots/":
                        return Reply(HttpStatusCode.OK, "[{\"id\":2,\"character\":\"drift_circuit\",\"revision\":0}]");
                    case "/api/game/slots/2/commit/":
                        return Reply(HttpStatusCode.OK, "{\"slot\":{\"id\":2,\"revision\":1}}");
                    default:
                        throw new InvalidOperationException(path);
                }
            });

            Assert.That(await store.TryRestoreSessionAsync(), Is.True);
            var circuit = CourseDefinition.CyberGrave;
            var record = new TrialRecord { Version = 1, Circuit = circuit.Id, Revision = circuit.Revision, BestLap = 30, BestTotal = 95 };
            bool[] saved = await Task.WhenAll(store.SyncRecordAsync(circuit, record), store.SyncSettingsAsync(false, true));
            CollectionAssert.AreEqual(new[] { true, true }, saved);
            Assert.That(staleWrites, Is.EqualTo(2));
            Assert.That(refreshes, Is.EqualTo(1));
        }

        /// <summary>Writes the later settings snapshot last even if the first needs an access-token rotation.</summary>
        [Test]
        public async Task PreferenceWritesKeepTheLatestSnapshot()
        {
            var releaseFirstWrite = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stored = new List<string>();
            int attempts = 0;
            using var store = CreateStore(async request =>
            {
                switch (request.RequestUri.AbsolutePath)
                {
                    case "/api/auth/profile/":
                        return Profile(request, "old-access");
                    case "/api/auth/token/refresh/":
                        return Reply(HttpStatusCode.OK, RotatedPair);
                    case "/api/game/account-docs/user_settings/":
                        attempts++;
                        if (request.Headers.Authorization?.Parameter == "old-access")
                        {
                            await releaseFirstWrite.Task;
                            return Reply(HttpStatusCode.Unauthorized);
                        }
                        stored.Add(await request.Content.ReadAsStringAsync());
                        return Reply(HttpStatusCode.OK);
                    default:
                        throw new InvalidOperationException(request.RequestUri.AbsolutePath);
                }
            });
            Assert.That(await store.TryRestoreSessionAsync(), Is.True);
            Task<bool> first = store.SyncSettingsAsync(true, false);
            Task<bool> second = store.SyncSettingsAsync(false, true);
            int attemptsBeforeRelease = attempts;
            releaseFirstWrite.SetResult(true);
            CollectionAssert.AreEqual(new[] { true, true }, await Task.WhenAll(first, second));
            Assert.That(attemptsBeforeRelease, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[]
            {
                "{\"showGhost\":true,\"showBeacon\":false}",
                "{\"showGhost\":false,\"showBeacon\":true}",
            }, stored);
        }

        /// <summary>A network outage keeps local play available and preserves the saved session for a later launch.</summary>
        [Test]
        public async Task OfflineRestoreKeepsCredentialsAndDisablesUploads()
        {
            using var store = CreateStore(_ => throw new HttpRequestException("API is offline"));
            Assert.That(await store.TryRestoreSessionAsync(), Is.False);
            Assert.That(store.IsSignedIn, Is.False);
            Assert.That(store.StatusText, Does.Contain("local records"));
            Assert.That(await store.SyncSettingsAsync(true, false), Is.False);
            Assert.That(File.ReadAllText(tokenPath), Is.EqualTo(SavedPair));
        }

        /// <summary>Sign-out during refresh prevents stale work from restoring the session or writing credentials.</summary>
        [Test]
        public async Task SignOutInvalidatesPendingRestore()
        {
            var rotation = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var store = CreateStore(request => request.RequestUri.AbsolutePath == "/api/auth/token/refresh/"
                ? rotation.Task : Task.FromResult(Reply(HttpStatusCode.Unauthorized)));
            Task<bool> restore = store.TryRestoreSessionAsync();
            Assert.That(store.IsSignedIn, Is.False);
            store.SignOut();
            rotation.SetResult(Reply(HttpStatusCode.OK, RotatedPair));
            Assert.That(await restore, Is.False);
            Assert.That(store.IsSignedIn, Is.False);
            Assert.That(File.Exists(tokenPath), Is.False);
        }

        /// <summary>Completes a one-time browser approval even when its credentials cannot be saved.</summary>
        [Test]
        public async Task BrowserApprovalSurvivesCredentialStorageFailure()
        {
            File.Delete(tokenPath);
            Directory.CreateDirectory(tokenPath);
            try
            {
                using var store = CreateStore(request => Task.FromResult(request.RequestUri.AbsolutePath switch
                {
                    "/api/auth/browser-start/" => Reply(HttpStatusCode.OK,
                        "{\"session_id\":\"challenge\",\"secret\":\"proof\",\"auth_url\":\"https://example.invalid/approve\"}"),
                    "/api/auth/browser-poll/" => Reply(HttpStatusCode.OK, RotatedPair),
                    _ => throw new InvalidOperationException(request.RequestUri.AbsolutePath),
                }));
                Assert.That(await store.StartBrowserSignInAsync(), Is.Not.Null);
                Assert.That(await store.PollBrowserSignInAsync(), Is.True);
                Assert.That(store.SignInPending, Is.False);
                Assert.That(store.IsSignedIn, Is.True);
                Assert.That(store.StatusText, Does.Contain("session not saved"));
            }
            finally
            {
                Directory.Delete(tokenPath);
            }
        }

        /// <summary>Posts the versioned record and receipt, reuses both on conflict, and trims large cloud ghosts only.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public async Task CommitsRecordToDedicatedSlot(bool oversized)
        {
            var circuit = CourseDefinition.CyberGrave;
            var record = new TrialRecord
            {
                Version = 1, Circuit = circuit.Id, Revision = circuit.Revision, BestLap = 25, BestTotal = 80,
                DriverId = "oceanus", DriverName = "Oceanus", Checkpoints = new[] { 25d, 52d, 80d },
                Poses = new GhostPose[oversized ? 5000 : 2],
            };
            for (int i = 0; i < record.Poses.Length; i++)
                record.Poses[i] = new GhostPose(i, Vector3.right, Quaternion.identity);
            string local = JsonUtility.ToJson(record);
            var commits = new List<CommitBody>();
            using var store = CreateStore(async request =>
            {
                switch (request.RequestUri.AbsolutePath)
                {
                    case "/api/auth/profile/":
                        return Profile(request, "old-access");
                    case "/api/game/slots/" when request.Method == HttpMethod.Get:
                        return Reply(HttpStatusCode.OK, "[{\"id\":1,\"character\":\"oceanus\",\"revision\":20}]");
                    case "/api/game/slots/" when request.Method == HttpMethod.Post:
                        Assert.That(await request.Content.ReadAsStringAsync(), Is.EqualTo("{\"character\":\"drift_circuit\"}"));
                        return Reply(HttpStatusCode.Created, "{\"id\":2,\"character\":\"drift_circuit\",\"revision\":0}");
                    case "/api/game/slots/2/commit/":
                        commits.Add(JsonUtility.FromJson<CommitBody>(await request.Content.ReadAsStringAsync()));
                        return commits.Count == 1
                            ? Reply(HttpStatusCode.Conflict, "{\"error\":\"revision_conflict\",\"slot\":{\"id\":2,\"revision\":4}}")
                            : Reply(HttpStatusCode.OK, "{\"slot\":{\"id\":2,\"revision\":5}}");
                    default:
                        throw new InvalidOperationException(request.RequestUri.AbsolutePath);
                }
            });
            Assert.That(await store.TryRestoreSessionAsync(), Is.True);
            Assert.That(await store.SyncRecordAsync(circuit, record), Is.True);
            Assert.That(commits.Count, Is.EqualTo(2));
            Assert.That(commits[0].expectRevision, Is.Zero);
            Assert.That(commits[1].expectRevision, Is.EqualTo(4));
            Assert.That(Guid.TryParseExact(commits[0].token, "D", out _), Is.True);
            Assert.That(commits[1].token, Is.EqualTo(commits[0].token));
            foreach (CommitBody commit in commits)
            {
                Assert.That(commit.receipt.kind, Is.EqualTo("trial_record"));
                Assert.That(commit.receipt.value.key, Is.EqualTo("trial_cyber_grave_circuit_r2"));
                Assert.That(commit.docs[0].key, Is.EqualTo(commit.receipt.value.key));
                Assert.That(commit.docs[0].schemaVersion, Is.EqualTo(1));
                Assert.That(commit.docs[0].value.DriverId, Is.EqualTo(record.DriverId));
                CollectionAssert.AreEqual(record.Checkpoints, commit.docs[0].value.Checkpoints);
                Assert.That(commit.docs[0].value.Poses?.Length ?? 0, Is.EqualTo(oversized ? 0 : 2));
            }
            Assert.That(JsonUtility.ToJson(record), Is.EqualTo(local));
        }

        /// <summary>Creates a store with the supplied request script.</summary>
        private HttpRacingSaveStore CreateStore(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) =>
            new("http://localhost:8001", tokenPath, new ScriptedHandler(send));

        /// <summary>Checks the profile route and credentials before returning the signed-in username.</summary>
        private static HttpResponseMessage Profile(HttpRequestMessage request, string access)
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/auth/profile/"));
            Assert.That(request.Headers.Authorization?.Parameter, Is.EqualTo(access));
            return Reply(HttpStatusCode.OK, "{\"username\":\"Racer\"}");
        }

        /// <summary>Creates an HTTP response for the test script.</summary>
        private static HttpResponseMessage Reply(HttpStatusCode status, string json = "{}") =>
            new(status) { Content = new StringContent(json) };

        /// <summary>Routes HttpClient traffic to an in-process API script.</summary>
        private sealed class ScriptedHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> send;

            /// <summary>Stores the response script for all requests.</summary>
            internal ScriptedHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => this.send = send;

            /// <summary>Dispatches the request to the script for this test.</summary>
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                send(request);
        }

        /// <summary>Deserializes the commit body for contract assertions.</summary>
        [Serializable]
        private sealed class CommitBody
        {
            public long expectRevision = -1;
            public string token = null;
            public Receipt receipt = null;
            public Document[] docs = null;
        }

        /// <summary>Reads the receipt kind and its circuit key.</summary>
        [Serializable]
        private sealed class Receipt
        {
            public string kind = null;
            public Document value = null;
        }

        /// <summary>Reads the key, schema and existing record shape from an upload.</summary>
        [Serializable]
        private sealed class Document
        {
            public string key = null;
            public int schemaVersion = 0;
            public TrialRecord value = null;
        }
    }
}
