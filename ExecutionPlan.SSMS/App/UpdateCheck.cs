using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace ExecutionPlan.SSMS
{
    // Is there a newer release? As the application's check, with SSMS's own registry for the answer: GitHub is asked for the
    // latest one when a plan is shown, at most once a day (SSMS runs for days, its start is left alone)
    // Nothing is sent but the request. Without an answer nothing is shown, a plan an hour later asks again
    internal static class UpdateCheck
    {
        public const string GitHubUrl = "https://github.com/" + Repository;

        private const string Repository = "sergiisyrovatchenko/ExecutionPlanViewer";
        private const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
        private const string Key = "ExecutionPlanViewer"; // Under SSMS's user settings
        private static readonly TimeSpan Interval = TimeSpan.FromDays(1), Retry = TimeSpan.FromHours(1);

        public sealed class Release
        {
            public Version Version; // null: GitHub answered that there is no release
            public string Url; // The release's page
        }

        private static Task<Release> _asked; // One request for the plans shown meanwhile
        private static DateTime _askedAt;

        // A newer release, null for none. On the UI thread
        public static Task<Release> FindAsync()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_asked != null && (!_asked.IsCompleted || DateTime.UtcNow - _askedAt < Retry)) return _asked;
            _askedAt = DateTime.UtcNow;
            return _asked = AskAsync(_askedAt);
        }

        private static async Task<Release> AskAsync(DateTime now)
        {
            var current = Normalize(typeof(UpdateCheck).Assembly.GetName().Version);
            Release known;
            DateTime checkedAt;
            using (var root = VSRegistry.RegistryRoot(__VsLocalRegistryType.RegType_UserSettings, false))
            using (var key = root.OpenSubKey(Key))
            {
                known = new Release { Version = VersionOf(key?.GetValue("Version") as string), Url = key?.GetValue("Url") as string };
                if (!DateTime.TryParse(key?.GetValue("Checked") as string, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out checkedAt)) checkedAt = DateTime.MinValue;
            }
            if (now - checkedAt >= Interval || checkedAt > now)
            {
                var latest = await Task.Run(() => Fetch(LatestUrl, current));
                if (latest != null)
                {
                    known = latest;
                    using (var root = VSRegistry.RegistryRoot(__VsLocalRegistryType.RegType_UserSettings, true))
                    using (var key = root.CreateSubKey(Key))
                    {
                        key.SetValue("Version", latest.Version?.ToString(3) ?? "");
                        key.SetValue("Url", latest.Url ?? "");
                        key.SetValue("Checked", now.ToString("o", CultureInfo.InvariantCulture));
                    }
                }
            }
            return known.Version != null && known.Version > current && IsReleasePage(known.Url) ? known : null;
        }

        // GitHub's latest release, one without a version when it has none (404), null without an answer (no network, rate limit, refusal)
        private static Release Fetch(string url, Version current)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = "ExecutionPlanViewer/" + current.ToString(3);
                request.Accept = "application/vnd.github+json";
                request.Timeout = request.ReadWriteTimeout = 10000;
                using (var response = request.GetResponse())
                using (var body = response.GetResponseStream())
                    return Read(body);
            }
            catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound) { return new Release(); }
            catch (Exception ex) when (ex is WebException || ex is IOException || ex is SerializationException) { return null; }
        }

        [DataContract]
        private sealed class GitHubRelease
        {
            [DataMember(Name = "tag_name")] public string TagName { get; set; }
            [DataMember(Name = "html_url")] public string HtmlUrl { get; set; }
        }

        // Release of GitHub's JSON: its tag as the version ("v1.2.0" or "1.2.0"; "-beta" dropped) and its page
        private static Release Read(Stream json)
        {
            var release = (GitHubRelease)new DataContractJsonSerializer(typeof(GitHubRelease)).ReadObject(json);
            var version = VersionOf(release?.TagName);
            return version == null ? null : new Release { Version = version, Url = release.HtmlUrl };
        }

        private static Version VersionOf(string tag)
        {
            tag = (tag ?? "").Trim();
            if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)) tag = tag.Substring(1);
            var cut = tag.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) tag = tag.Substring(0, cut);
            if (tag.IndexOf('.') < 0) tag += ".0";
            return Version.TryParse(tag, out var v) ? Normalize(v) : null;
        }

        // Major.Minor.Build, a missing part 0; the revision does not count
        private static Version Normalize(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        // Only a page of this repository is opened: what the registry or the answer hold is never run as is
        private static bool IsReleasePage(string url) => url != null && url.StartsWith(GitHubUrl + "/", StringComparison.OrdinalIgnoreCase);
    }
}
