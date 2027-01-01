using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace MoreSledders
{
    internal static class Updater
    {
        internal enum State
        {
            Idle,
            Looking,
            Newest,
            Offered,
            Fetching,
            Restart,
            Failed
        }

        internal sealed class Release
        {
            public Version Version;
            public string Name;
            public string Date;
            public string Url;
            public string Digest;
            public readonly List<string> Changes = new List<string>();
        }

        private const string Feed = "https://api.github.com/repos/ripoutis/more-sledders/releases?per_page=20";
        private const string Downloads = "https://github.com/ripoutis/more-sledders/releases/download/";
        private const string Package = "MoreSledders.zip";

        private static readonly List<Release> newer = new List<Release>();
        private static readonly List<Release> installed = new List<Release>();
        private static Pref<string> lastVersion;
        private static string feed;
        private static int percent = -1;
        private static string percentText;

        internal static Pref<bool> AtStart { get; private set; }
        internal static State Now { get; private set; }
        internal static bool JustUpdated { get; private set; }
        internal static IList<Release> Newer { get { return newer; } }
        internal static IList<Release> Installed { get { return installed; } }

        internal static void Init(Prefs prefs, bool usedBefore)
        {
            AtStart = prefs.Toggle("updates", true, "Update by itself", "Checks for a new version when you start the game and downloads it. You get it the next time you start Sledders.");
            lastVersion = prefs.Hidden("version", "");
            JustUpdated = lastVersion.Value != Boot.Version && (lastVersion.Value.Length > 0 || usedBefore);
            lastVersion.Value = Boot.Version;
            feed = Environment.GetEnvironmentVariable("MORESLEDDERS_UPDATES");
            if (string.IsNullOrEmpty(feed)) feed = Feed;
        }

        internal static void Begin()
        {
            CleanUp();
            ReadChangelog();
            if (JustUpdated) Announce("More Sledders is now " + Boot.Version + ". The menu shows what changed");
            if (AtStart.Value) Look(false);
        }

        private static void Announce(string text)
        {
            Host.Instance.StartCoroutine(OnceLoaded(text));
        }

        private static IEnumerator OnceLoaded(string text)
        {
            while (SceneManager.GetActiveScene().buildIndex <= 0) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            Toasts.Show(text, Toasts.Kind.Good, 12f);
        }

        internal static string Offer { get { return newer.Count > 0 ? newer[0].Name : null; } }

        internal static string BarText
        {
            get
            {
                switch (Now)
                {
                    case State.Offered: return "More Sledders " + Offer + " is out";
                    case State.Fetching: return percentText;
                    case State.Restart: return Offer + " is ready. Restart Sledders to use it";
                    case State.Failed: return Offer + " couldn't be installed";
                }
                return JustUpdated ? "You now have More Sledders " + Boot.Version : null;
            }
        }

        internal static string BarAction
        {
            get
            {
                switch (Now)
                {
                    case State.Offered: return "Update";
                    case State.Failed: return "Try again";
                    case State.Fetching:
                    case State.Restart: return null;
                }
                return JustUpdated ? "What's new" : null;
            }
        }

        internal static string RowLabel
        {
            get
            {
                switch (Now)
                {
                    case State.Looking: return "Looking for updates";
                    case State.Offered: return "Update to " + Offer;
                    case State.Fetching: return percentText;
                    case State.Restart: return "Restart Sledders to use " + Offer;
                    case State.Failed: return "Try " + Offer + " again";
                }
                return "Look for updates";
            }
        }

        internal static string RowValue
        {
            get { return Now == State.Newest ? Boot.Version + " is the newest" : "You have " + Boot.Version; }
        }

        internal static void ReadChanges()
        {
            JustUpdated = false;
        }

        internal static void Press()
        {
            if (Now == State.Offered || Now == State.Failed) Host.Instance.StartCoroutine(Fetch(newer[0]));
            else if (Now == State.Idle || Now == State.Newest) Look(true);
        }

        private static void Look(bool asked)
        {
            Now = State.Looking;
            Host.Instance.StartCoroutine(Ask(asked));
        }

        private static IEnumerator Ask(bool asked)
        {
            using (var request = UnityWebRequest.Get(feed))
            {
                request.timeout = 20;
                request.SetRequestHeader("Accept", "application/vnd.github+json");
                yield return request.SendWebRequest();
                Now = State.Idle;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Log.Info("Updates", "GitHub didn't answer: " + request.error);
                    if (asked) Toasts.Show(request.responseCode == 403 || request.responseCode == 429 ? "Your network asked GitHub too many times. Try again in an hour" : "Can't reach GitHub. Check your internet", Toasts.Kind.Error);
                    yield break;
                }
                try
                {
                    ReadFeed(request.downloadHandler.text);
                }
                catch (Exception e)
                {
                    newer.Clear();
                    Log.Warn("Updates", "GitHub's answer couldn't be read: " + e);
                    if (asked) Toasts.Show("GitHub sent back garbage. Check the console", Toasts.Kind.Error);
                    yield break;
                }
            }
            if (newer.Count == 0)
            {
                Now = State.Newest;
                Log.Info("Updates", Boot.Version + " is the newest version");
                if (asked) Toasts.Show("You have the newest version, " + Boot.Version, Toasts.Kind.Good);
                yield break;
            }
            Now = State.Offered;
            JustUpdated = false;
            Log.Info("Updates", Offer + " is out, this is " + Boot.Version);
            if (!asked)
            {
                yield return Fetch(newer[0]);
                yield break;
            }
            Announce("More Sledders " + Offer + " is out." + (Menu.IsOpen ? "" : " Press " + Menu.OpenHint + " to get it"));
        }

        private static void ReadFeed(string text)
        {
            newer.Clear();
            var mine = new Version(Boot.Version);
            foreach (var item in JArray.Parse(text))
            {
                if ((bool)item["draft"] || (bool)item["prerelease"]) continue;
                Version version;
                if (!Version.TryParse(((string)item["tag_name"]).TrimStart('v'), out version) || version <= mine) continue;
                var release = new Release { Version = version, Name = version.ToString() };
                foreach (var asset in item["assets"])
                {
                    if ((string)asset["name"] != Package) continue;
                    release.Url = (string)asset["browser_download_url"];
                    release.Digest = (string)asset["digest"];
                }
                if (release.Url == null || release.Digest == null || (feed == Feed && !release.Url.StartsWith(Downloads, StringComparison.Ordinal))) continue;
                AddChanges(release, ((string)item["body"] ?? "").Split('\n'));
                newer.Add(release);
            }
            newer.Sort((a, b) => b.Version.CompareTo(a.Version));
        }

        private static IEnumerator Fetch(Release release)
        {
            Now = State.Fetching;
            Percent(release, 0);
            using (var request = UnityWebRequest.Get(release.Url))
            {
                request.SendWebRequest();
                while (!request.isDone)
                {
                    Percent(release, Mathf.RoundToInt(Mathf.Clamp01(request.downloadProgress) * 100f));
                    yield return null;
                }
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Fail(release, "The download stopped: " + request.error, "You can't download " + release.Name + ". Check your internet");
                    yield break;
                }
                var data = request.downloadHandler.data;
                if (!string.Equals(Digest(data), release.Digest, StringComparison.OrdinalIgnoreCase))
                {
                    Fail(release, "The file isn't the one GitHub describes. Got " + Digest(data) + ", wanted " + release.Digest, "The download was broken. Nothing changed, try again");
                    yield break;
                }
                try
                {
                    Install(data);
                }
                catch (UnauthorizedAccessException e)
                {
                    Fail(release, e.ToString(), "You can't update from here, the Sledders folder is locked. Run the install command instead");
                    yield break;
                }
                catch (Exception e)
                {
                    Fail(release, e.ToString(), release.Name + " didn't install, so " + Boot.Version + " stays. Check the console");
                    yield break;
                }
            }
            Now = State.Restart;
            Log.Info("Updates", release.Name + " is in place and starts with the game next time");
            Announce("More Sledders " + release.Name + " is ready. Restart Sledders to use it");
        }

        private static void Percent(Release release, int value)
        {
            if (percent == value && percentText != null) return;
            percent = value;
            percentText = "Getting " + release.Name + ", " + value + "%";
        }

        private static void Fail(Release release, string reason, string say)
        {
            Now = State.Failed;
            percentText = null;
            Log.Error("Updates", release.Name + " wasn't installed. " + reason);
            Toasts.Show(say, Toasts.Kind.Error);
        }

        private static string Digest(byte[] data)
        {
            using (var sha = SHA256.Create())
                return "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private static void Install(byte[] data)
        {
            var targets = new List<string>();
            var swapped = new List<string>();
            try
            {
                using (var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
                    foreach (var entry in zip.Entries)
                    {
                        var target = Target(entry.FullName);
                        if (target == null) continue;
                        var bytes = Read(entry);
                        if (Same(target, bytes)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        targets.Add(target);
                        File.WriteAllBytes(target + ".new", bytes);
                    }
                if (!targets.Contains(Path.Combine(Boot.Root, "MoreSledders.dll"))) throw new InvalidDataException("There is no new MoreSledders.dll in the download.");
                foreach (var target in targets)
                {
                    File.Delete(target + ".old");
                    if (File.Exists(target)) File.Move(target, target + ".old");
                    swapped.Add(target);
                    File.Move(target + ".new", target);
                }
            }
            catch
            {
                foreach (var target in swapped)
                {
                    File.Delete(target);
                    if (File.Exists(target + ".old")) File.Move(target + ".old", target);
                }
                foreach (var target in targets) File.Delete(target + ".new");
                throw;
            }
            CleanUp();
        }

        private static string Target(string name)
        {
            if (name.EndsWith("/") || name.Contains("..") || name.IndexOfAny(new[] { ':', '\\' }) >= 0) return null;
            var parts = name.Split('/');
            if (parts[0] == "MoreSledders" && parts.Length > 1)
            {
                var path = Boot.Root;
                for (int i = 1; i < parts.Length; i++) path = Path.Combine(path, parts[i]);
                return path;
            }
            if (name == "Doorstop/winhttp.dll" && Boot.Loader == "Doorstop") return LoaderFile;
            if (name == "MelonLoader/MoreSledders.Melon.dll" && Boot.Loader == "MelonLoader") return StarterFile;
            return null;
        }

        private static string LoaderFile { get { return Path.Combine(Boot.GameRoot, "winhttp.dll"); } }
        private static string StarterFile { get { return Path.Combine(Path.Combine(Boot.GameRoot, "Mods"), "MoreSledders.Melon.dll"); } }

        private static byte[] Read(ZipArchiveEntry entry)
        {
            using (var from = entry.Open())
            using (var to = new MemoryStream())
            {
                from.CopyTo(to);
                return to.ToArray();
            }
        }

        private static bool Same(string path, byte[] bytes)
        {
            return File.Exists(path) && new FileInfo(path).Length == bytes.Length && Digest(File.ReadAllBytes(path)) == Digest(bytes);
        }

        private static void CleanUp()
        {
            var old = new List<string> { LoaderFile + ".old", StarterFile + ".old" };
            foreach (var name in new[] { "", "core", "licences", "ExampleMod" })
            {
                var folder = Path.Combine(Boot.Root, name);
                if (Directory.Exists(folder)) old.AddRange(Directory.GetFiles(folder, "*.old"));
            }
            foreach (var path in old)
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                catch (IOException e)
                {
                    Log.Debug("Updates", Path.GetFileName(path) + " is still in use and goes away next time: " + e.Message);
                }
                catch (UnauthorizedAccessException e)
                {
                    Log.Debug("Updates", Path.GetFileName(path) + " is still in use and goes away next time: " + e.Message);
                }
            }
        }

        private static void ReadChangelog()
        {
            var path = Path.Combine(Boot.Root, "CHANGELOG.md");
            if (!File.Exists(path)) return;
            var section = new List<string>();
            Release release = null;
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.StartsWith("## "))
                {
                    if (release != null) AddChanges(release, section);
                    section.Clear();
                    var parts = line.Substring(3).Split(new[] { ',' }, 2);
                    release = new Release { Name = parts[0].Trim(), Date = parts.Length > 1 ? parts[1].Trim() : null };
                    installed.Add(release);
                }
                else section.Add(line);
            }
            if (release != null) AddChanges(release, section);
        }

        private static void AddChanges(Release release, IEnumerable<string> lines)
        {
            foreach (var line in lines)
            {
                var text = line.Trim();
                if (text.StartsWith("- ")) release.Changes.Add(text.Substring(2));
                else if (text.Length > 0 && !text.StartsWith("[")) release.Changes.Add(text);
            }
        }
    }
}
