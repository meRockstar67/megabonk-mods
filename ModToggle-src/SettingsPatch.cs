using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ModToggle
{
    /// <summary>Adds a "MODS" tab to the game's own settings window.</summary>
    [HarmonyPatch]
    internal static class SettingsPatch
    {
        const string TabName = "B_Mods";

        static bool Russian
        {
            get
            {
                try
                {
                    var loc = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
                    return loc != null && loc.Identifier.Code.StartsWith("ru");
                }
                catch { return false; }
            }
        }
        static string T(string ru, string en) => Russian ? ru : en;

        // rows of the current window, refreshed whenever a mod is toggled
        static readonly List<Action> Refreshers = new();

        [HarmonyPatch(typeof(global::Settings), nameof(global::Settings.Start)), HarmonyPostfix]
        static void AfterStart(global::Settings __instance)
        {
            try { Inject(__instance); }
            catch (Exception ex) { Plugin.Instance.Log.LogError("Mods tab: " + ex); }
        }

        static void Inject(global::Settings settings)
        {
            var window = settings.settingsWindow != null ? settings.settingsWindow.transform : settings.transform;
            var tabOther = FindDeep(window, "B_Other");
            var otherScroll = settings.otherContent != null ? settings.otherContent.parent : null;
            var rowTemplate = FindDeep(window, "B_SyncProgress") ?? FindDeep(window, "B_ResetControls");
            if (tabOther == null || otherScroll == null || rowTemplate == null)
            {
                Plugin.Instance.Log.LogWarning($"Mods tab: layout not found (tab={tabOther != null} scroll={otherScroll != null} row={rowTemplate != null})");
                return;
            }
            if (tabOther.parent.Find(TabName) != null) return;
            ModManager.FillNames();
            Refreshers.Clear();

            // --- content page: copy of the "Other" page, emptied
            var page = Object.Instantiate(otherScroll.gameObject, otherScroll.parent).transform;
            page.name = "Mods";
            page.gameObject.SetActive(false);
            var content = page.GetChild(0);
            content.name = "Mods_Content";
            for (int i = content.childCount - 1; i >= 0; i--) Object.DestroyImmediate(content.GetChild(i).gameObject);

            // --- tab button: copy of "OTHER"
            var tabBtn = MakeTab(tabOther, page);

            // --- rows
            AddInfoRow(rowTemplate, content);
            foreach (var mod in ModManager.Mods) AddModRow(rowTemplate, content, mod);
            AddRestartRow(rowTemplate, content);
            if (ModManager.Mods.Count == 0)
                MakeRow(rowTemplate, content, "NoMods", T("Других модов нет в BepInEx/plugins", "No other mods in BepInEx/plugins"), false);

            RefreshButtons(settings);
            Plugin.Instance.Log.LogInfo($"Mods tab added with {ModManager.Mods.Count} mods");
            if (tabBtn != null) SelfTest.AfterInject(settings, tabBtn);
        }

        static MyButtonTabs MakeTab(Transform tabOther, Transform page)
        {
            var tab = Object.Instantiate(tabOther.gameObject, tabOther.parent).transform;
            tab.name = TabName;
            StripLocalization(tab);
            SetTabText(tab);
            var tabBtn = Comp<MyButtonTabs>(tab);
            if (tabBtn != null) { tabBtn.associatedContent = page.gameObject; tabBtn.selected = false; }
            return tabBtn;
        }

        static void SetTabText(Transform tab)
        {
            var tabText = InChildren<TMP_Text>(tab);
            if (tabText != null) tabText.text = T("МОДЫ", "MODS");
        }

        static void RefreshButtons(global::Settings settings)
        {
            try { settings.settingsWindow?.FindAllButtonsInWindow(); } catch { }
        }

        static void AddInfoRow(Transform tpl, Transform parent)
        {
            var row = MakeRow(tpl, parent, "Info", "", false);
            var label = Label(row);
            void Refresh() => label.text = ModManager.RestartNeeded
                ? T("<color=#ffd34d>Перезапусти игру, чтобы применить изменения</color>", "<color=#ffd34d>Restart the game to apply changes</color>")
                : T("Включай и выключай моды. Применяется после перезапуска игры.", "Turn mods on or off. Applies after restarting the game.");
            Refresh();
            Refreshers.Add(Refresh);
            var b = Comp<Button>(row);
            if (b != null) b.interactable = false;
        }

        static void AddModRow(Transform tpl, Transform parent, ModEntry mod)
        {
            var row = MakeRow(tpl, parent, "Mod_" + mod.Name, "", true);
            var label = Label(row);
            var status = Comp<TMP_Text>(FindDeep(row, "StatusText"));

            void Refresh()
            {
                string name = mod.Name + (string.IsNullOrEmpty(mod.Version) ? "" : $" <size=70%><color=#aaaaaa>v{mod.Version}</color></size>");
                if (mod.Error != null) name += $" <size=70%><color=#ff6060>{T("ошибка", "error")}: {mod.Error}</color></size>";
                else if (mod.Enabled != mod.EnabledAtStart)
                    name += " <size=70%><color=#ffd34d>" + (mod.Enabled ? T("(включится после перезапуска)", "(on after restart)") : T("(выключится после перезапуска)", "(off after restart)")) + "</color></size>";
                label.text = name;
                if (status != null)
                    status.text = mod.Enabled
                        ? T("Вкл", "On")
                        : T("Выкл", "Off");
            }
            void Flip()
            {
                Plugin.Instance.Log.LogInfo($"Toggle {mod.Name} -> {(!mod.Enabled ? "on" : "off")}");
                ModManager.SetEnabled(mod, !mod.Enabled);
                foreach (var r in Refreshers) r();
            }
            Refresh();
            Refreshers.Add(Refresh);

            Hook(Comp<Button>(row), Flip);
            Hook(Comp<Button>(FindDeep(row, "B_Left")), Flip);
            Hook(Comp<Button>(FindDeep(row, "B_Right")), Flip);
        }

        static void AddRestartRow(Transform tpl, Transform parent)
        {
            var row = MakeRow(tpl, parent, "Restart", T("<b>Перезапустить игру</b>", "<b>Restart game</b>"), false);
            Hook(Comp<Button>(row), ModManager.Restart);
        }

        static Transform MakeRow(Transform tpl, Transform parent, string name, string text, bool withSwitch)
        {
            var row = Object.Instantiate(tpl.gameObject, parent).transform;
            row.name = name;
            row.gameObject.SetActive(true);
            StripLocalization(row);
            var right = FindDeep(row, "Right");
            if (right != null) right.gameObject.SetActive(withSwitch);
            var overlay = FindDeep(row, "DisabledOverlay");
            if (overlay != null) overlay.gameObject.SetActive(false);
            var lbl = Label(row);
            if (lbl != null) { lbl.text = text; lbl.richText = true; }
            foreach (var b in AllInChildren<Button>(row)) b.onClick = new Button.ButtonClickedEvent();
            return row;
        }

        static TMP_Text Label(Transform row) => InChildren<TMP_Text>(FindDeep(row, "Left"));

        static void Hook(Button b, Action a)
        {
            if (b == null) return;
            b.onClick.AddListener((UnityAction)(() =>
            {
                try { a(); } catch (Exception ex) { Plugin.Instance.Log.LogError(ex); }
            }));
        }

        static void StripLocalization(Transform root)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var n = c.GetIl2CppType().Name;
                if (n == "LocalizeStringEvent" || n == "ResizeOnLocalization") Object.DestroyImmediate(c);
            }
        }

        static T Comp<T>(Transform t) where T : Component
        {
            if (t == null) return null;
            foreach (var c in t.GetComponents<Component>()) { var x = c?.TryCast<T>(); if (x != null) return x; }
            return null;
        }

        static T InChildren<T>(Transform t) where T : Component
        {
            if (t == null) return null;
            foreach (var c in t.GetComponentsInChildren<Component>(true)) { var x = c?.TryCast<T>(); if (x != null) return x; }
            return null;
        }

        static List<T> AllInChildren<T>(Transform t) where T : Component
        {
            var list = new List<T>();
            foreach (var c in t.GetComponentsInChildren<Component>(true)) { var x = c?.TryCast<T>(); if (x != null) list.Add(x); }
            return list;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
