using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace BonkDuel
{
    /// <summary>
    /// Rows look like the game's own settings rows (dark, not the green "button" rows they are built from):
    /// the background colours and hover colours are copied from Settings.enumPrefab.
    /// </summary>
    internal static class Style
    {
        public static void Apply(Transform row, GameObject settingRowPrefab)
        {
            if (row == null || settingRowPrefab == null) return;
            try
            {
                var colors = new Dictionary<string, Color>();
                foreach (var c in settingRowPrefab.GetComponentsInChildren(Il2CppType.Of<Graphic>(), true))
                {
                    var g = c?.TryCast<Graphic>();
                    if (g != null && g.TryCast<TMPro.TMP_Text>() == null) colors[Path(settingRowPrefab.transform, g.transform)] = g.color;
                }
                foreach (var c in row.GetComponentsInChildren(Il2CppType.Of<Graphic>(), true))
                {
                    var g = c?.TryCast<Graphic>();
                    if (g == null || g.TryCast<TMPro.TMP_Text>() != null) continue;
                    var p = Path(row, g.transform);
                    if ((p == "" || p == "Content") && colors.TryGetValue(p, out var col)) g.color = col;
                }
                Color? def = null, hov = null;
                foreach (var c in settingRowPrefab.GetComponentsInChildren(Il2CppType.Of<MyButtonSetting>(), true))
                {
                    var s = c?.TryCast<MyButtonSetting>();
                    if (s != null) { def = s.defaultColor; hov = s.hoverColor; break; }
                }
                var mine = row.GetComponent(Il2CppType.Of<MyButtonNormal>())?.TryCast<MyButtonNormal>();
                if (mine != null && def.HasValue)
                {
                    mine.defaultColor = def.Value;
                    mine.hoverColor = hov ?? def.Value;
                    mine.colorInited = true;
                    if (mine.background != null) mine.background.color = def.Value;
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Style: " + ex.Message); }
        }

        static string Path(Transform root, Transform t)
        {
            var parts = new List<string>();
            while (t != null && t.Pointer != root.Pointer) { parts.Insert(0, t.name); t = t.parent; }
            return string.Join("/", parts);
        }

        /// <summary>Invisible, non-clickable target for gamepad left/right on a picker row.</summary>
        public static Selectable Dummy(Transform row, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(row, false);
            var s = go.AddComponent(Il2CppType.Of<Selectable>()).TryCast<Selectable>();
            s.transition = Selectable.Transition.None;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            return s;
        }
    }
}
