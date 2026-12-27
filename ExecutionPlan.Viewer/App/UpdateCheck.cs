using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace ExecutionPlan.Viewer
{
    // Is there a newer release? GitHub is asked for the latest one (no drafts or pre-releases) at most once in 12 hours
    // (Interval), on a worker while the window comes up; the answer is kept in the settings. A newer version is a link to its page on the status bar
    // Nothing is sent but the request (GitHub sees the address and the User-Agent "ExecutionPlanViewer/<version>")
    // No network, rate limit, proxy: nothing is shown, the next start asks again. "Not found" (no release yet, or a
    // private repository) is an answer, kept like a release's
    public static class UpdateCheck
    {
        public const string Repository = "sergiisyrovatchenko/ExecutionPlanViewer";
        public const string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
        public static readonly TimeSpan Interval = TimeSpan.FromHours(12);

        public sealed class Release
        {
            public Version Version; // null: GitHub answered that there is no release
            public string Url; // The release's page
        }

        // The answer for every window of the process: a newer release, or null (none, not asked, no answer)
        public static Task<Release> Available { get; private set; } = Task.FromResult<Release>(null);

        // Once per process, on the UI thread (the settings are read and written there)
        public static void Start(UserSettings settings)
        {
            Available = Find(settings, Current, DateTime.UtcNow, LatestUrl);
        }

        public static Version Current => Normalize(typeof(UpdateCheck).Assembly.GetName().Version);

        // The settings' answer while younger than Interval, else GitHub's (kept in the settings); null when not newer than current
        public static async Task<Release> Find(UserSettings settings, Version current, DateTime nowUtc, string url)
        {
            var known = new Release { Version = VersionOf(settings.Get("update.version")), Url = settings.Get("update.url") };
            var checkedAt = DateTime.TryParse(settings.Get("update.checked"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at : DateTime.MinValue;
            if (nowUtc - checkedAt >= Interval || checkedAt > nowUtc)
            {
                var latest = await Task.Run(() => Fetch(url, current));
                if (latest != null)
                {
                    known = latest;
                    settings.Set("update.version", latest.Version?.ToString(3));
                    settings.Set("update.url", latest.Url);
                    settings.Set("update.checked", nowUtc.ToString("o", CultureInfo.InvariantCulture));
                    settings.Save();
                }
            }
            return known.Version != null && known.Version > current && IsReleasePage(known.Url) ? known : null;
        }

        // GitHub's latest release, one without a version when it has none (404), null without an answer (no network, rate limit, refusal)
        public static Release Fetch(string url, Version current)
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
            catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound)
            {
                Program.Trace("update    no release: " + ex.Message);
                return new Release();
            }
            catch (Exception ex) when (ex is WebException || ex is IOException || ex is SerializationException || ex is NotSupportedException || ex is UriFormatException)
            {
                Program.Trace("update    no answer: " + ex.Message);
                return null;
            }
        }

        [DataContract]
        private sealed class GitHubRelease
        {
            [DataMember(Name = "tag_name")] public string TagName { get; set; }
            [DataMember(Name = "html_url")] public string HtmlUrl { get; set; }
        }

        // Release of GitHub's JSON: its tag as the version ("v1.2.0" or "1.2.0"; "-beta" dropped) and its page
        public static Release Read(Stream json)
        {
            var release = (GitHubRelease)new DataContractJsonSerializer(typeof(GitHubRelease)).ReadObject(json);
            var version = VersionOf(release?.TagName);
            return version == null ? null : new Release { Version = version, Url = release.HtmlUrl };
        }

        public static Version VersionOf(string tag)
        {
            tag = (tag ?? "").Trim();
            if (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)) tag = tag.Substring(1);
            var cut = tag.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) tag = tag.Substring(0, cut);
            if (tag.IndexOf('.') < 0) tag += ".0";
            return Version.TryParse(tag, out var v) ? Normalize(v) : null;
        }

        // Major.Minor.Build, a missing part 0: 1.2 and 1.2.0 are the same version, the revision does not count
        private static Version Normalize(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        // Only a page of this repository is opened: what the settings or the answer hold is never run as is
        public static bool IsReleasePage(string url) =>
            url != null && url.StartsWith("https://github.com/" + Repository + "/", StringComparison.OrdinalIgnoreCase);
    }
}
