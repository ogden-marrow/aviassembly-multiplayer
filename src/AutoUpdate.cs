using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace AviassemblyMultiplayer
{
    /// <summary>
    /// Looks for a newer release on GitHub and saves its file next to the mod. The updater in BepInEx/patchers
    /// puts it in place the next time the game starts, because the running file cannot be replaced.
    /// </summary>
    public static class AutoUpdate
    {
        const string Repo = "ogden-marrow/aviassembly-multiplayer";
        const int MinBytes = 20 * 1024, MaxBytes = 8 * 1024 * 1024;

        /// <summary>Finds a newer release, and calls found with its version.</summary>
        public static IEnumerator Check(string current, Action<string> found)
        {
            yield return new WaitForSecondsRealtime(5f);
            string latest = null;
            using (var request = UnityWebRequest.Get($"https://api.github.com/repos/{Repo}/releases/latest"))
            {
                request.timeout = 20;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) { Plugin.Log.LogInfo("Update check failed: " + request.error); yield break; }
                var tag = Regex.Match(request.downloadHandler.text, "\"tag_name\"\\s*:\\s*\"v?(\\d+\\.\\d+\\.\\d+)\"");
                if (tag.Success) latest = tag.Groups[1].Value;
            }
            if (latest == null || !Version.TryParse(latest, out var newest) || !Version.TryParse(current, out var mine) || newest <= mine) yield break;
            var path = StagedPath();
            if (path == null) yield break;
            // Already downloaded: only the restart is missing.
            if (File.Exists(path) && ReadVersion(path) == latest) { found(latest); yield break; }
            found(latest);
        }

        /// <summary>Downloads a version next to the mod. done gets true when it is ready for the next start.</summary>
        public static IEnumerator Download(string version, Action<bool> done)
        {
            var path = StagedPath();
            if (path == null) { done(false); yield break; }
            if (File.Exists(path) && ReadVersion(path) == version) { done(true); yield break; }
            using (var request = UnityWebRequest.Get($"https://github.com/{Repo}/releases/download/v{version}/AviassemblyMultiplayer.dll"))
            {
                request.timeout = 120;
                yield return request.SendWebRequest();
                var bytes = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.data : null;
                // Something that is not a .NET program is thrown away, so a broken download can never stop the mod from loading.
                if (bytes == null || bytes.Length < MinBytes || bytes.Length > MaxBytes || bytes[0] != 'M' || bytes[1] != 'Z')
                {
                    Plugin.Log.LogWarning("The update to " + version + " could not be downloaded");
                    done(false);
                    yield break;
                }
                try
                {
                    File.WriteAllBytes(path, bytes);
                    File.WriteAllText(path + ".version", version);
                }
                catch (Exception e) { Plugin.Log.LogWarning("Could not save the update: " + e.Message); done(false); yield break; }
            }
            Plugin.Log.LogInfo("Update to " + version + " is ready and installs when the game restarts");
            done(true);
        }

        static string StagedPath()
        {
            try { return Assembly.GetExecutingAssembly().Location + ".new"; }
            catch (Exception) { return null; }
        }

        static string ReadVersion(string path)
        {
            try { return File.ReadAllText(path + ".version").Trim(); } catch (Exception) { return null; }
        }
    }
}
