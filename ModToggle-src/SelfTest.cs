using System;
using System.IO;
using System.Text;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ModToggle
{
    /// <summary>Only active when the game is started with MODTOGGLE_SELFTEST=1: opens settings, clicks the Mods tab and dumps the result.</summary>
    [HarmonyPatch]
    internal static class SelfTest
    {
        public static bool On => Environment.GetEnvironmentVariable("MODTOGGLE_SELFTEST") == "1";

        [HarmonyPatch(typeof(global::MainMenu), nameof(global::MainMenu.Start)), HarmonyPostfix]
        static void AfterMenuStart(global::MainMenu __instance)
        {
            if (!On) return;
            try
            {
                __instance.GoToSettings();
                Plugin.Instance.Log.LogInfo("[SelfTest] settings opened");
            }
            catch (Exception ex) { Plugin.Instance.Log.LogError("[SelfTest] " + ex); }
        }

        public static void AfterInject(global::Settings settings, MyButtonTabs tab)
        {
            if (!On) return;
            try
            {
                _tab = tab; _settings = settings; _frames = 0;
            }
            catch (Exception ex) { Plugin.Instance.Log.LogError("[SelfTest] " + ex); }
        }

        static MyButtonTabs _tab;
        static global::Settings _settings;
        static int _frames = -1;

        [HarmonyPatch(typeof(global::Window), nameof(global::Window.Update)), HarmonyPostfix]
        static void Tick()
        {
            if (_frames < 0 || _tab == null) return;
            _frames++;
            try
            {
                if (_frames == 30)
                {
                    Plugin.Instance.Log.LogInfo($"[SelfTest] before click: game page active={_settings.gameContent.gameObject.activeInHierarchy}");
                    _tab.button.onClick.Invoke();
                    Plugin.Instance.Log.LogInfo($"[SelfTest] clicked: mods page active={_tab.associatedContent.activeInHierarchy} selected={_tab.selected}");
                }
                if (_frames == 90)
                {
                    Plugin.Instance.Log.LogInfo($"[SelfTest] later: mods page active={_tab.associatedContent.activeInHierarchy} selected={_tab.selected}");
                    Dump(_settings.settingsWindow.transform, "ModToggle_selftest_dump.txt");
                    _frames = -1;
                }
            }
            catch (Exception ex) { Plugin.Instance.Log.LogError("[SelfTest] " + ex); _frames = -1; }
        }

        public static void Dump(Transform root, string file)
        {
            var sb = new StringBuilder();
            Walk(root, 0, sb);
            File.WriteAllText(Path.Combine(Paths.BepInExRootPath, file), sb.ToString());
        }

        static void Walk(Transform t, int depth, StringBuilder sb)
        {
            if (depth > 14) return;
            sb.Append(' ', depth * 2).Append(t.gameObject.activeSelf ? "" : "(off) ").Append(t.name).Append("  [");
            foreach (var c in t.GetComponents<Component>())
            {
                if (c == null) continue;
                sb.Append(c.GetIl2CppType().Name).Append(' ');
                var tmp = c.TryCast<TMPro.TMP_Text>();
                if (tmp != null) sb.Append('"').Append(tmp.text?.Replace("\n", " ")).Append("\" ");
            }
            sb.Append(']');
            var rt = t.TryCast<RectTransform>();
            if (rt != null) sb.Append($" size={rt.rect.width:0}x{rt.rect.height:0}");
            sb.AppendLine();
            for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i), depth + 1, sb);
        }
    }
}
