using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace DriftCircuit
{
    /// <summary>The HTTP store's Epic calls, with scripted API replies and an isolated token file.</summary>
    public sealed class EpicSignInTests
    {
        private const string Saved = "{\"access\":\"saved-access\",\"refresh\":\"saved-refresh\",\"username\":\"Saved\"}";
        private const string AutoReply =
            "{\"access\":\"epic-access\",\"refresh\":\"epic-refresh\",\"user\":{\"username\":\"Driver-1\"},\"linked\":false}";
        private const string LinkedReply =
            "{\"access\":\"linked-access\",\"refresh\":\"linked-refresh\",\"user\":{\"username\":\"Ada\"},\"linked\":true}";

        private readonly List<string> calls = new();
        private string tokenPath;

        /// <summary>Starts each test with a saved browser sign-in.</summary>
        [SetUp]
        public void SaveCredentials()
        {
            calls.Clear();
            tokenPath = Path.GetTempFileName();
            File.WriteAllText(tokenPath, Saved);
        }

        /// <summary>Removes the isolated credential file.</summary>
        [TearDown]
        public void RemoveCredentials() => File.Delete(tokenPath);

        /// <summary>An Epic session lives in memory and leaves a saved browser sign-in alone.</summary>
        [Test]
        public async Task SignInKeepsTheSessionInMemory()
        {
            using var store = Store(HttpStatusCode.OK, AutoReply);

            Assert.That(await store.SignInWithEpicAsync("epic-token"), Is.True);

            Assert.That(store.Username, Is.EqualTo("Driver-1"));
            Assert.That(store.StatusText, Is.EqualTo("Epic: Driver-1"));
            Assert.That(store.PlatformAccountLinked, Is.False);
            Assert.That(File.ReadAllText(tokenPath), Is.EqualTo(Saved));
            CollectionAssert.AreEqual(new[] { "/api/auth/epic/ - {\"id_token\":\"epic-token\",\"confirmation\":\"\"}" }, calls);
        }

        /// <summary>A refused token leaves the player offline.</summary>
        [Test]
        public async Task RefusedSignInStaysOffline()
        {
            using var store = Store(HttpStatusCode.Forbidden, "{}");

            Assert.That(await store.SignInWithEpicAsync("epic-token"), Is.False);

            Assert.That(store.IsSignedIn, Is.False);
            Assert.That(store.StatusText, Is.EqualTo("Epic sign-in failed (local records)"));
        }

        /// <summary>Linking sends the account's own token, adopts the reply and forgets the browser sign-in.</summary>
        [Test]
        public async Task LinkUsesTheSignedInAccount()
        {
            using var store = new HttpRacingSaveStore("http://localhost:8001", tokenPath, new Script(async request =>
            {
                string path = request.RequestUri.AbsolutePath;
                calls.Add($"{path} {request.Headers.Authorization?.Parameter}");
                await Task.Yield();
                return Reply(HttpStatusCode.OK,
                    path == "/api/auth/profile/" ? "{\"username\":\"Ada\"}" : LinkedReply);
            }));
            Assert.That(await store.TryRestoreSessionAsync(), Is.True);

            Assert.That(await store.LinkEpicAsync("epic-token"), Is.True);

            Assert.That(store.PlatformAccountLinked, Is.True);
            Assert.That(File.Exists(tokenPath), Is.False);
            CollectionAssert.Contains(calls, "/api/auth/epic/link/ saved-access");
        }

        /// <summary>Deleting sends the confirmation word and signs out without touching the saved file.</summary>
        [Test]
        public async Task DeleteSendsTheConfirmation()
        {
            using var store = Store(HttpStatusCode.OK, AutoReply);
            await store.SignInWithEpicAsync("epic-token");
            calls.Clear();

            Assert.That(await store.DeleteEpicAccountAsync("epic-token"), Is.True);

            Assert.That(store.IsSignedIn, Is.False);
            Assert.That(File.Exists(tokenPath), Is.True);
            CollectionAssert.AreEqual(
                new[] { "/api/auth/epic/delete/ - {\"id_token\":\"epic-token\",\"confirmation\":\"DELETE\"}" }, calls);
        }

        /// <summary>A store whose every request gets one reply and is recorded.</summary>
        private HttpRacingSaveStore Store(HttpStatusCode status, string reply) =>
            new("http://localhost:8001", tokenPath, new Script(async request =>
            {
                string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync();
                calls.Add($"{request.RequestUri.AbsolutePath} {request.Headers.Authorization?.Parameter ?? "-"} {body}");
                return Reply(status, reply);
            }));

        /// <summary>A JSON response.</summary>
        private static HttpResponseMessage Reply(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        /// <summary>Answers requests from a function instead of the network.</summary>
        private sealed class Script : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> send;

            /// <summary>Stores the response script.</summary>
            internal Script(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => this.send = send;

            /// <summary>Runs the script for one request.</summary>
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                send(request);
        }
    }
}
