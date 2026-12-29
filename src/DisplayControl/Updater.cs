using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DisplayControl
{
    // Looks for a newer version on GitHub and installs it when the user asks. This is the app's only network use.
    // All members are used on the UI thread; awaits return to it.
    class Updater
    {
        const string Repo = "riyajkm/display-control";
        const string LatestUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{67A6CAD9-6110-4A7C-B3CC-195E3A18830F}_is1";
        const long LargestSetup = 500L * 1024 * 1024;

        public class Release
        {
            public Version Version;
            public string Url, Sha256;   // null while the release has no setup file that can be verified
            public long Size;
        }

        // The Microsoft Store updates its own copies.
        public static bool Supported { get { return !AppInfo.IsPackaged; } }

        public static Version Current
        {
            get { return Short(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version); }
        }

        public Release Available;            // a newer version, once found
        public string Status = "";           // what to show in Settings
        public bool Busy, Installing;
        public Action Changed;

        // Returns true when a newer version was found.
        public async Task<bool> Check()
        {
            if (!Supported || Busy) return false;
            Busy = true;
            try
            {
                Tell("Checking…");
                using (var http = Client(TimeSpan.FromSeconds(20)))
                {
                    var latest = Parse(await http.GetStringAsync(LatestUrl));
                    bool newer = latest != null && latest.Version > Current;
                    Available = newer && latest.Url != null ? latest : null;
                    if (newer && latest.Url == null)
                    {
                        Log.Write("Version " + latest.Version + " has no setup file that can be verified");
                        Busy = false;
                        Tell("Version " + latest.Version + " is being published. Check again later.");
                        return false;   // and look again within the hour
                    }
                    Settings.Current.LastUpdateCheck = DateTime.UtcNow;
                    Settings.Current.Save();
                }
                Busy = false;
                Tell(Available != null ? "Version " + Available.Version + " is available" : "You have the latest version");
                return Available != null;
            }
            catch (Exception e)
            {
                Log.Write("Update check failed: " + e.Message);
                Busy = false;
                Tell(Available != null ? "Version " + Available.Version + " is available" : "Couldn't check for updates. Are you online?");
                return false;
            }
        }

        // Null unless it's a normal release. Url is only set for a setup file from this project that can be verified.
        public static Release Parse(string json)
        {
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                Version v;
                if (Flag(root, "draft") || Flag(root, "prerelease") || !Version.TryParse(Text(root, "tag_name").TrimStart('v', 'V'), out v)) return null;
                v = Short(v);
                var release = new Release { Version = v };
                JsonElement assets;
                if (!root.TryGetProperty("assets", out assets) || assets.ValueKind != JsonValueKind.Array) return release;
                foreach (var a in assets.EnumerateArray())
                {
                    if (Text(a, "name") != "DisplayControl-" + v + "-setup.exe") continue;
                    string url = Text(a, "browser_download_url"), digest = Text(a, "digest");
                    JsonElement size;
                    long bytes;
                    if (!url.StartsWith(DownloadPrefix, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal) || digest.Length != 7 + 64
                        || !a.TryGetProperty("size", out size) || !size.TryGetInt64(out bytes) || bytes <= 0 || bytes > LargestSetup) break;
                    release.Url = url;
                    release.Sha256 = digest.Substring(7);
                    release.Size = bytes;
                    break;
                }
                return release;
            }
        }

        // An installed copy (rather than an unzipped one) can be updated by the setup file.
        public static bool Installed { get { return File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe")); } }

        // Downloads and runs the new setup, which closes this app, replaces it and starts it again.
        // mayClose says whether this is a good moment for the app to close.
        public async Task Install(Func<bool> mayClose)
        {
            var release = Available;
            if (release == null || Busy) return;
            Busy = Installing = true;
            string file = null;
            try
            {
                file = await Download(release, percent => Tell("Downloading version " + release.Version + "… " + percent + "%"));
                // Kept open while the setup starts, so nothing can swap the file after it was checked.
                using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!await Matches(locked, release)) throw new InvalidDataException("The download doesn't match the published file");
                    if (!mayClose()) { Tell("Finish matching your screens, then choose Update again."); return; }
                    Tell("Installing version " + release.Version + "…");
                    Log.Write("Updating to " + release.Version);
                    using (var setup = Process.Start(new ProcessStartInfo(file, SetupArguments()) { UseShellExecute = true }))
                        await setup.WaitForExitAsync();
                }
                // Still here: the setup never got as far as closing this app.
                Tell("The update wasn't installed. You can try again.");
            }
            catch (Exception e)
            {
                Log.Write("Update failed: " + e.Message);
                Tell(e is InvalidDataException ? "The download was damaged, so it wasn't installed. Try again later." : "The update didn't work. Try again later.");
            }
            finally
            {
                Busy = Installing = false;
                if (file != null) try { File.Delete(file); } catch { }
                if (Changed != null) Changed();
            }
        }

        static string Folder { get { return Path.Combine(AppInfo.DataFolder, "updates"); } }

        // The setup file can't be deleted while it's running, so the updated app clears it up.
        public static void CleanUp()
        {
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
            catch (Exception) { }   // still finishing; next start gets it
        }

        public static async Task<string> Download(Release release, Action<int> progress)
        {
            Directory.CreateDirectory(Folder);
            string file = Path.Combine(Folder, "DisplayControl-" + release.Version + "-setup.exe");
            try { await Save(release, file, progress); }
            catch
            {
                try { File.Delete(file); } catch { }
                throw;
            }
            return file;
        }

        static async Task Save(Release release, string file, Action<int> progress)
        {
            using (var http = Client(Timeout.InfiniteTimeSpan))
            using (var stalled = new CancellationTokenSource())
            {
                stalled.CancelAfter(60000);
                using (var response = await http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, stalled.Token))
                {
                    response.EnsureSuccessStatusCode();
                    using (var from = await response.Content.ReadAsStreamAsync(stalled.Token))
                    using (var to = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[128 * 1024];
                        long done = 0;
                        int n, shown = -1;
                        while ((n = await from.ReadAsync(buffer, 0, buffer.Length, stalled.Token)) > 0)
                        {
                            stalled.CancelAfter(60000);   // a slow connection is fine, a dead one isn't
                            done += n;
                            if (done > release.Size) throw new InvalidDataException("The download is larger than the published file");
                            await to.WriteAsync(buffer, 0, n, stalled.Token);
                            int percent = (int)(done * 100 / release.Size) / 5 * 5;
                            if (percent != shown && progress != null) progress(shown = percent);
                        }
                    }
                }
            }
        }

        public static async Task<bool> Matches(Stream file, Release release)
        {
            if (file.Length != release.Size) return false;
            using (var sha = SHA256.Create())
                return string.Equals(Convert.ToHexString(await sha.ComputeHashAsync(file)), release.Sha256, StringComparison.OrdinalIgnoreCase);
        }

        // Same kind of install as now. "Start with Windows" is left as the user has it: the installer would
        // otherwise repeat the choice made the first time.
        public static string SetupArguments()
        {
            return (InstalledForMe() ? "/CURRENTUSER" : "/ALLUSERS") + " /SILENT /SUPPRESSMSGBOXES /NORESTART /MERGETASKS=\"!startup\" /RELAUNCH=1";
        }

        static bool InstalledForMe()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
            {
                var at = k == null ? null : k.GetValue("InstallLocation") as string;
                return at != null && string.Equals(at.TrimEnd('\\'), AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
        }

        static HttpClient Client(TimeSpan timeout)
        {
            var http = new HttpClient { Timeout = timeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DisplayControl");   // GitHub refuses requests without one
            return http;
        }

        void Tell(string status)
        {
            Status = status;
            if (Changed != null) Changed();
        }

        static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        static bool Flag(JsonElement e, string name) { JsonElement v; return e.TryGetProperty(name, out v) && v.ValueKind == JsonValueKind.True; }
        static string Text(JsonElement e, string name) { JsonElement v; return e.TryGetProperty(name, out v) && v.ValueKind == JsonValueKind.String ? v.GetString() : ""; }
    }
}
