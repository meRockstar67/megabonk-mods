using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace ModToggle
{
    [BepInPlugin(Guid, "ModToggle", "2.1.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "local.ModToggle";
        internal static Plugin Instance;

        public override void Load()
        {
            Instance = this;
            ModManager.Scan();
            AddComponent<NavPoller>();
            var h = new HarmonyLib.Harmony(Guid);
            h.PatchAll(typeof(SettingsPatch));
            if (SelfTest.On) h.PatchAll(typeof(SelfTest));
            Log.LogInfo($"ModToggle ready, {ModManager.Mods.Count} mods found");
        }
    }

    /// <summary>One switchable mod: a folder in plugins/ or a single dll lying in plugins/ directly.</summary>
    internal class ModEntry
    {
        public string Name;
        public string Version;
        public List<string> Files = new();   // current paths (.dll or .dll.disabled)
        public bool EnabledAtStart;
        public bool Enabled => Files.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        public string Error;
    }

    internal static class ModManager
    {
        const string Off = ".disabled";
        const string SteamAppId = "3405340";

        public static List<ModEntry> Mods = new();
        public static bool RestartNeeded => Mods.Any(m => m.Enabled != m.EnabledAtStart);

        static bool IsDll(string f) =>
            f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll" + Off, StringComparison.OrdinalIgnoreCase);

        /// <summary>Called once at startup: what is on disk now is what got loaded.</summary>
        public static void Scan()
        {
            var plugins = Paths.PluginPath;
            var self = Path.GetFullPath(typeof(Plugin).Assembly.Location);
            var selfDir = Path.GetDirectoryName(self);
            var list = new List<ModEntry>();

            foreach (var dir in Directory.GetDirectories(plugins))
            {
                if (string.Equals(Path.GetFullPath(dir), selfDir, StringComparison.OrdinalIgnoreCase)) continue;
                var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(IsDll).ToList();
                if (files.Count > 0) list.Add(new ModEntry { Name = Path.GetFileName(dir), Files = files });
            }
            foreach (var f in Directory.GetFiles(plugins).Where(IsDll))
            {
                if (string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase)) continue;
                var n = Path.GetFileName(f);
                list.Add(new ModEntry { Name = n.Substring(0, n.IndexOf(".dll", StringComparison.OrdinalIgnoreCase)), Files = new List<string> { f } });
            }
            foreach (var m in list) m.EnabledAtStart = m.Enabled;
            Mods = list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Plugins are loaded after our Load() only partly, so names/versions are filled in lazily.</summary>
        public static void FillNames()
        {
            var loaded = new Dictionary<string, BepInEx.PluginInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in IL2CPPChainloader.Instance.Plugins.Values)
                if (!string.IsNullOrEmpty(p.Location)) loaded[Path.GetFullPath(p.Location)] = p;
            foreach (var m in Mods)
                foreach (var f in m.Files)
                    if (loaded.TryGetValue(Path.GetFullPath(f), out var info))
                    {
                        m.Name = info.Metadata.Name; m.Version = info.Metadata.Version.ToString(); break;
                    }
        }

        public static void SetEnabled(ModEntry m, bool on)
        {
            m.Error = null;
            var result = new List<string>();
            foreach (var f in m.Files)
            {
                string target = f;
                bool isOff = f.EndsWith(Off, StringComparison.OrdinalIgnoreCase);
                if (on && isOff) target = f.Substring(0, f.Length - Off.Length);
                else if (!on && !isOff) target = f + Off;
                if (target != f)
                {
                    try
                    {
                        if (File.Exists(target)) File.Delete(target);
                        File.Move(f, target);
                    }
                    catch (Exception ex)
                    {
                        m.Error = ex.Message; target = f;
                        Plugin.Instance.Log.LogError($"Could not rename {f}: {ex}");
                    }
                }
                result.Add(target);
            }
            m.Files = result;
        }

        public static void Restart()
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    $"/c ping -n 5 127.0.0.1 >nul & start \"\" \"steam://rungameid/{SteamAppId}\"")
                { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch (Exception ex) { Plugin.Instance.Log.LogError(ex); }
            Application.Quit();
        }
    }
}
