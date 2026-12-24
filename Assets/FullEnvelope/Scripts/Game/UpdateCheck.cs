using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace FullEnvelope.Game
{
    public enum UpdateState { Checking, Off, UpToDate, Available, Unavailable }

    /// <summary>The newest answer from the update check.</summary>
    public sealed class UpdateStatus
    {
        public UpdateState state;
        /// <summary>The release's title, and a direct link to its file.</summary>
        public string name = "", url = "", reason = "";
        public static UpdateStatus Of(UpdateState s, string reason = "") => new UpdateStatus { state = s, reason = reason };
    }

    /// <summary>
    /// An app installed from a file has no update channel, so without this nothing would ever say a new
    /// version exists. Reads GitHub's public releases, which needs no login, so there is no token in the
    /// app. It works only while the repository is public.
    /// </summary>
    public static class UpdateCheck
    {
        private const string Api = "https://api.github.com/repos/Blueangelman36/full-envelope-unity/releases";

        [Serializable] public sealed class Asset { public string name; public string browser_download_url; }
        [Serializable] public sealed class Release { public string tag_name; public string name; public bool draft; public bool prerelease; public Asset[] assets; }
        [Serializable] private sealed class Page { public Release[] items; }

        /// <summary>The build this is: the last figure of the version, which is also the release tag's ("build-12" is 0.1.12).</summary>
        public static int Installed(string version)
        {
            var parts = version.Split('.');
            return int.TryParse(parts[parts.Length - 1], out int n) ? n : 0;
        }

        private static string Ending => Application.platform == RuntimePlatform.Android ? ".apk" : ".zip";

        public static IEnumerator Check(Action<UpdateStatus> tell)
        {
            tell(UpdateStatus.Of(UpdateState.Checking));
            using (var r = UnityWebRequest.Get(Api))
            {
                r.timeout = 30;
                r.SetRequestHeader("Accept", "application/vnd.github+json");
                yield return r.SendWebRequest();
                if (r.responseCode == 404) tell(UpdateStatus.Of(UpdateState.Unavailable, "GitHub didn't show the releases. Update checks work only while the repository is public."));
                else if (r.result == UnityWebRequest.Result.ConnectionError) tell(UpdateStatus.Of(UpdateState.Unavailable, "Couldn't reach GitHub. No connection?"));
                else if (r.result != UnityWebRequest.Result.Success) tell(UpdateStatus.Of(UpdateState.Unavailable, "GitHub answered HTTP " + r.responseCode + ". Try again later."));
                else tell(Decide(r.downloadHandler.text, Installed(Application.version), Ending));
            }
        }

        /// <summary>
        /// What to tell the user, given GitHub's answer and the build installed. The whole list, not only the latest: a
        /// release without a file to install is passed over. Tags are compared as numbers: build-10 is newer than build-9.
        /// </summary>
        public static UpdateStatus Decide(string body, int installed, string ending)
        {
            Page page;
            try { page = JsonUtility.FromJson<Page>("{\"items\":" + body + "}"); }
            catch (ArgumentException) { page = null; }
            if (page?.items == null || !body.TrimStart().StartsWith("[")) return UpdateStatus.Of(UpdateState.Unavailable, "GitHub's answer couldn't be read. Try again later.");
            int newest = installed;
            var best = UpdateStatus.Of(UpdateState.UpToDate);
            foreach (var r in page.items)
            {
                if (r.draft || r.prerelease || r.tag_name == null || !r.tag_name.StartsWith("build-") || !int.TryParse(r.tag_name.Substring(6), out int n) || n <= newest) continue;
                var file = Array.Find(r.assets ?? Array.Empty<Asset>(), a => a.name != null && a.name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
                if (file == null) continue;
                newest = n;
                best = new UpdateStatus { state = UpdateState.Available, name = string.IsNullOrWhiteSpace(r.name) ? "build " + n : r.name, url = file.browser_download_url };
            }
            return best;
        }
    }
}
