using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace BonkUpdater
{
    /// <summary>
    /// Keeps the mods up to date from GitHub. On every game start it reads manifest.json from the repository,
    /// downloads every file whose SHA-256 differs from the local one, checks the hash, and swaps it in:
    /// a loaded DLL cannot be overwritten but can be renamed, so the old one becomes *.old and the new one
    /// takes its name — it is used from the next start. A mod switched off in ModToggle (*.dll.disabled) stays off.
    /// </summary>
    [BepInPlugin("local.BonkUpdater", "BonkUpdater", "1.1.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource L;
        static ConfigEntry<string> _repo;
        static ConfigEntry<bool> _enabled;

        internal static volatile string Notice;      // shown in the main menu
        internal static volatile bool Updated;

        public override void Load()
        {
            L = Log;
            _enabled = Config.Bind("Updates", "Enabled", true, "Проверять и ставить обновления модов при запуске игры.");
            _repo = Config.Bind("Updates", "Repository", "meRockstar67/megabonk-mods",
                "GitHub-репозиторий, откуда брать обновления (в нём manifest.json).");
            CleanupOld();
            AddComponent<Notifier>();
            if (_enabled.Value) Task.Run(CheckAsync);
        }

        static string GameDir => Paths.GameRootPath;

        /// <summary>Old versions renamed during the last session are no longer loaded: delete them.</summary>
        static void CleanupOld()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Paths.PluginPath, "*.old", SearchOption.AllDirectories))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        class ManifestFile { public string path { get; set; } public string sha256 { get; set; } }
        class Manifest { public string version { get; set; } public List<ManifestFile> files { get; set; } }

        static async Task CheckAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("BonkUpdater/1.1");
                // raw.githubusercontent.com caches every file separately for minutes, so "main" can mix an old manifest
                // with new files. Ask for the exact latest commit and read everything from that commit instead.
                string repo = _repo.Value.Trim().Trim('/');
                string commit = "main";
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/commits/main");
                    req.Headers.Accept.ParseAdd("application/vnd.github.sha");
                    using var resp = await http.SendAsync(req);
                    if (resp.IsSuccessStatusCode) commit = (await resp.Content.ReadAsStringAsync()).Trim();
                }
                catch (Exception ex) { L.LogWarning("Updater: latest commit unknown (" + ex.Message + "), using main"); }
                string baseUrl = $"https://raw.githubusercontent.com/{repo}/{commit}/";
                var json = await http.GetStringAsync(baseUrl + "manifest.json");
                var m = JsonSerializer.Deserialize<Manifest>(json.TrimStart('﻿'));
                if (m?.files == null) { L.LogWarning("Updater: empty manifest"); return; }

                var updated = new List<string>();
                int skipped = 0;
                foreach (var f in m.files)
                {
                    if (string.IsNullOrEmpty(f.path) || f.path.Contains("..") || !f.path.StartsWith("BepInEx/plugins/")) continue;
                    var target = Path.Combine(GameDir, f.path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(target) && File.Exists(target + ".disabled")) target += ".disabled";   // switched off: update, keep off
                    if (File.Exists(target) && Sha(File.ReadAllBytes(target)) == f.sha256.ToLowerInvariant()) continue;

                    var data = await http.GetByteArrayAsync(baseUrl + f.path);
                    if (Sha(data) != f.sha256.ToLowerInvariant()) { L.LogError($"Updater: {f.path} hash mismatch, skipped"); skipped++; continue; }

                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    var tmp = target + ".new";
                    File.WriteAllBytes(tmp, data);
                    if (File.Exists(target))
                    {
                        var old = target + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(target, old);          // works even while the DLL is loaded
                    }
                    File.Move(tmp, target);
                    updated.Add(Path.GetFileNameWithoutExtension(f.path));
                    L.LogInfo($"Updater: {f.path} updated");
                }

                if (updated.Count > 0)
                {
                    Updated = true;
                    Notice = $"Моды обновлены до версии {m.version} ({string.Join(", ", updated)}) — перезапусти игру";
                }
                else if (skipped == 0) L.LogInfo($"Updater: mods are up to date ({m.version})");
                else L.LogWarning($"Updater: {skipped} file(s) not updated, will retry next start");
            }
            catch (Exception ex) { L.LogWarning("Updater: no update check (" + ex.Message + ")"); }
        }

        static string Sha(byte[] data)
        {
            using var s = SHA256.Create();
            return string.Concat(s.ComputeHash(data).Select(b => b.ToString("x2")));
        }
    }

    /// <summary>Small note in the main menu after an update was downloaded.</summary>
    public class Notifier : MonoBehaviour
    {
        public Notifier(IntPtr ptr) : base(ptr) { }
        GUIStyle _style;

        void OnGUI()
        {
            var text = Plugin.Notice;
            if (string.IsNullOrEmpty(text)) return;
            bool menu;
            try { menu = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu"; } catch { menu = false; }
            if (!menu) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(20 * Screen.height / 1080f), wordWrap = true, alignment = TextAnchor.MiddleCenter };
                _style.normal.textColor = new Color(1f, 0.85f, 0.3f);
            }
            float w = Screen.width * 0.5f, h = Screen.height * 0.06f;
            GUI.Box(new Rect((Screen.width - w) / 2, Screen.height - h - 12, w, h), text, _style);
        }
    }
}
