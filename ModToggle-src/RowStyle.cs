using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModToggle
{
    /// <summary>
    /// Look and gamepad handling shared by our rows.
    /// Colours are copied from the game's own setting row (Settings.enumPrefab), so rows are dark like the
    /// real settings instead of the green "button" rows they are built from.
    /// </summary>
    internal static class RowStyle
    {
        /// <summary>Copies colours of every graphic with the same relative path, plus the hover colours.</summary>
        public static void Apply(Transform row, GameObject settingRowPrefab)
        {
            if (row == null || settingRowPrefab == null) return;
            try
            {
                var colors = new Dictionary<string, Color>();
                foreach (var c in settingRowPrefab.GetComponentsInChildren(Il2CppType.Of<Graphic>(), true))
                {
                    var g = c?.TryCast<Graphic>();
                    if (g != null && !(g.TryCast<TMPro.TMP_Text>() != null)) colors[Path(settingRowPrefab.transform, g.transform)] = g.color;
                }
                foreach (var c in row.GetComponentsInChildren(Il2CppType.Of<Graphic>(), true))
                {
                    var g = c?.TryCast<Graphic>();
                    if (g == null || g.TryCast<TMPro.TMP_Text>() != null) continue;
                    var p = Path(row, g.transform);
                    if (colors.TryGetValue(p, out var col) && (p == "" || p == "Content")) g.color = col;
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
            catch (Exception ex) { Plugin.Instance.Log.LogWarning("RowStyle: " + ex.Message); }
        }

        static string Path(Transform root, Transform t)
        {
            var parts = new List<string>();
            while (t != null && t.Pointer != root.Pointer) { parts.Insert(0, t.name); t = t.parent; }
            return string.Join("/", parts);
        }

        /// <summary>
        /// Invisible, non-clickable targets for gamepad left/right on a row. Navigation moves the focus there,
        /// <see cref="NavPoller"/> turns that into a step and puts the focus back on the row.
        /// (Using the visible arrows as targets would fire twice on a mouse click: once on select, once on click.)
        /// </summary>
        public static Selectable Dummy(Transform row, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(row, false);
            var s = go.AddComponent(Il2CppType.Of<Selectable>()).TryCast<Selectable>();
            s.transition = Selectable.Transition.None;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            return s;
        }

        /// <summary>Explicit up/down chain (plus left/right dummies) over the given row buttons.</summary>
        public static void Chain(List<(Button btn, Selectable left, Selectable right)> rows, Selectable top)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnUp = i > 0 ? rows[i - 1].btn : top;
                nav.selectOnDown = i < rows.Count - 1 ? rows[i + 1].btn : null;
                nav.selectOnLeft = rows[i].left;
                nav.selectOnRight = rows[i].right;
                rows[i].btn.navigation = nav;
            }
        }
    }

    /// <summary>Turns focus landing on a row's left/right dummy into a step (gamepad / keyboard left-right).</summary>
    public class NavPoller : MonoBehaviour
    {
        public NavPoller(IntPtr ptr) : base(ptr) { }

        internal static readonly List<(GameObject row, GameObject left, GameObject right, Action<int> step)> Rows = new();
        static IntPtr _prev;   // what was selected last frame

        void Update()
        {
            try
            {
                var es = EventSystem.current;
                var sel = es != null ? es.currentSelectedGameObject : null;
                var prev = _prev;
                _prev = sel != null ? sel.Pointer : IntPtr.Zero;
                if (sel == null) return;
                for (int i = Rows.Count - 1; i >= 0; i--)
                {
                    var r = Rows[i];
                    if (r.row == null) { Rows.RemoveAt(i); continue; }
                    int dir = r.left != null && sel.Pointer == r.left.Pointer ? -1 : r.right != null && sel.Pointer == r.right.Pointer ? 1 : 0;
                    if (dir == 0) continue;
                    // only a real left/right press from this very row counts; if the game put the focus here by itself
                    // (window opened, focus restored...) just move it back to the row without switching anything
                    if (prev == r.row.Pointer) r.step(dir);
                    es.SetSelectedGameObject(r.row);
                    _prev = r.row.Pointer;
                    return;
                }
            }
            catch { }
        }
    }
}
