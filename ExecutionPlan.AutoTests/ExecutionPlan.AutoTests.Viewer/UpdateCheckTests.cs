using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ExecutionPlan.Viewer;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ExecutionPlan.Tests.FormProbe;

namespace ExecutionPlan.Tests
{
    // UpdateCheck against a server on this machine that answers like GitHub's releases/latest: the version from the tag, at most
    // one question per Interval (the answer kept in the settings), no answer is no offer, the status bar's link to the release
    [TestClass]
    public class UpdateCheckTests
    {
        private static readonly Version Current = new Version(0, 2, 0);
        private static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc);
        private const string Page = "https://github.com/" + UpdateCheck.Repository + "/releases/tag/v0.3.0";

        // GitHub's answer: the release's own html_url first, the author's inside an object of its own
        private static string Answer(string tag, string page = Page) =>
            "{\"url\":\"https://api.github.com/x\",\"html_url\":\"" + page + "\",\"id\":1,\"author\":{\"login\":\"someone\",\"html_url\":\"https://github.com/someone\"},"
            + "\"tag_name\":\"" + tag + "\",\"name\":\"" + tag + "\",\"draft\":false,\"prerelease\":false,\"assets\":[]}";

        [TestMethod]
        public void TheTag_IsTheVersion()
        {
            Assert.AreEqual(new Version(1, 2, 0), UpdateCheck.VersionOf("v1.2.0"));
            Assert.AreEqual(new Version(1, 2, 0), UpdateCheck.VersionOf("1.2"), "a missing part is 0");
            Assert.AreEqual(new Version(1, 0, 0), UpdateCheck.VersionOf("V1"));
            Assert.AreEqual(new Version(2, 0, 1), UpdateCheck.VersionOf("v2.0.1-beta.1"), "a suffix is dropped");
            Assert.AreEqual(new Version(1, 2, 3), UpdateCheck.VersionOf("1.2.3.4"), "the revision does not count");
            Assert.IsNull(UpdateCheck.VersionOf("latest"));
            Assert.IsNull(UpdateCheck.VersionOf(null));
            Assert.AreEqual(3, UpdateCheck.Current.ToString().Split('.').Length, "the program's version is compared in three parts too");
        }

        [TestMethod]
        public void GitHubsAnswer_GivesTheReleaseAndItsPage()
        {
            var release = UpdateCheck.Read(new MemoryStream(Encoding.UTF8.GetBytes(Answer("v0.3.0"))));
            Assert.AreEqual(new Version(0, 3, 0), release.Version);
            Assert.AreEqual(Page, release.Url, "the release's page, not its author's");
            Assert.IsTrue(UpdateCheck.IsReleasePage(Page));
            Assert.IsFalse(UpdateCheck.IsReleasePage("https://github.com/someone"), "nothing outside the repository is opened");
            Assert.IsFalse(UpdateCheck.IsReleasePage("file:///C:/Windows/notepad.exe"));
        }

        [TestMethod]
        public void ANewerRelease_IsFound_AndAskedOncePerInterval()
        {
            var settings = new UserSettings();
            using (var server = new FakeGitHub(Answer("v0.3.0")))
            {
                var found = UpdateCheck.Find(settings, Current, Now, server.Url).Result;
                Assert.AreEqual(new Version(0, 3, 0), found.Version);
                Assert.AreEqual(Page, found.Url);
                Assert.AreEqual(1, server.Requests);
                StringAssert.StartsWith(server.UserAgent, "ExecutionPlanViewer/0.2.0", "the request says who asks");
                Assert.AreEqual("0.3.0", settings.Get("update.version"), "the answer is kept");

                var within = Now + UpdateCheck.Interval - TimeSpan.FromMinutes(1);
                found = UpdateCheck.Find(settings, Current, within, server.Url).Result;
                Assert.AreEqual(1, server.Requests, "within the interval: not asked again");
                Assert.AreEqual(new Version(0, 3, 0), found.Version, "the kept answer is offered");

                Assert.IsNull(UpdateCheck.Find(settings, new Version(0, 3, 0), within, server.Url).Result, "not newer than what runs: nothing offered");

                UpdateCheck.Find(settings, Current, Now + UpdateCheck.Interval, server.Url).Wait();
                Assert.AreEqual(2, server.Requests, "after the interval: asked again");
            }
        }

        [TestMethod]
        public void NoAnswer_OffersNothing_AndAsksAgainNextStart()
        {
            var settings = new UserSettings();
            using (var server = new FakeGitHub(null)) // Hangs up without an answer (a closed port takes Windows 2 s to refuse)
                Assert.IsNull(UpdateCheck.Find(settings, Current, Now, server.Url).Result);
            Assert.AreEqual("", settings.Get("update.checked"), "not counted as asked");

            using (var server = new FakeGitHub(Answer("v0.1.0")))
                Assert.IsNull(UpdateCheck.Find(settings, Current, Now, server.Url).Result, "an older release is no offer");
            using (var server = new FakeGitHub(Answer("v9.0.0", "https://example.com/v9")))
                Assert.IsNull(UpdateCheck.Find(settings, Current, Now + UpdateCheck.Interval + UpdateCheck.Interval, server.Url).Result, "a page outside the repository is no offer");
        }

        // GitHub's 404 (no release yet, a private repository) is an answer, none: kept, so asked once per interval, and
        // a release kept from before is no longer offered
        [TestMethod]
        public void NotFound_IsAnAnswer_AskedOncePerInterval()
        {
            var settings = new UserSettings();
            using (var released = new FakeGitHub(Answer("v0.3.0")))
                Assert.IsNotNull(UpdateCheck.Find(settings, Current, Now, released.Url).Result);
            using (var server = new FakeGitHub("{\"message\":\"Not Found\",\"status\":\"404\"}", "404 Not Found"))
            {
                var later = Now + UpdateCheck.Interval;
                Assert.IsNull(UpdateCheck.Find(settings, Current, later, server.Url).Result, "no release: nothing offered");
                Assert.AreEqual(1, server.Requests);
                Assert.AreEqual("", settings.Get("update.version"), "the release kept from before is gone");
                Assert.AreNotEqual("", settings.Get("update.checked"), "counted as asked");

                Assert.IsNull(UpdateCheck.Find(settings, Current, later + TimeSpan.FromHours(1), server.Url).Result);
                Assert.AreEqual(1, server.Requests, "within the interval: not asked again");
            }
        }

        // Newer release shows at the left end of the status bar
        [TestMethod, TestCategory("Live")]
        public void TheStatusBar_LinksToTheNewRelease()
        {
            WithWindow(form =>
            {
                var item = Field<DevExpress.XtraBars.BarButtonItem>(form, "_statusUpdate");
                var bar = Field<DevExpress.XtraBars.Bar>(form, "_statusBar");
                Assert.AreSame(item, bar.ItemLinks[0].Item, "the first item of the status bar");
                Assert.IsTrue(bar.ItemLinks[1].BeginGroup, "a separator between it and the open time, as between the other labels");
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Never, item.Visibility, "no release known: no link");
                Field<MainStatusBar>(form, "_status").ShowRelease(new UpdateCheck.Release { Version = new Version(0, 3, 0), Url = Page });
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Always, item.Visibility);
                Assert.AreEqual("Version 0.3.0 is available", item.Caption);
                Assert.AreEqual(Page, item.Tag);
            });
        }

        // Answers every request with the JSON and status and counts them (null: hangs up without an answer)
        private sealed class FakeGitHub : IDisposable
        {
            private readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly string _json, _status;
            private int _requests;
            public string UserAgent;

            public FakeGitHub(string json, string status = "200 OK")
            {
                _json = json;
                _status = status;
                _listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/repos/x/y/releases/latest";
                Task.Run(Serve);
            }

            public string Url { get; }
            public int Requests => Volatile.Read(ref _requests);

            private void Serve()
            {
                while (true)
                {
                    TcpClient client;
                    try { client = _listener.AcceptTcpClient(); }
                    catch (Exception) { return; } // Stopped
                    using (client)
                    using (var stream = client.GetStream())
                    {
                        if (_json == null) continue;
                        var reader = new StreamReader(stream, Encoding.ASCII);
                        string line;
                        while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                            if (line.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase)) UserAgent = line.Substring(11).Trim();
                        var body = Encoding.UTF8.GetBytes(_json);
                        var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + _status + "\r\nContent-Type: application/json\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(head, 0, head.Length);
                        stream.Write(body, 0, body.Length);
                        Interlocked.Increment(ref _requests);
                    }
                }
            }

            public void Dispose() => _listener.Stop();
        }
    }
}
