using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BonkDuel
{
    /// <summary>Adds a "ДУЭЛЬ" button to the main menu, made from a copy of one of the game's own buttons.</summary>
    internal static class MenuButton
    {
        public static void Add(MainMenu menu)
        {
            var template = menu.btnUnlocks ?? menu.btnQuests ?? menu.btnShop;
            if (template == null) { Plugin.Log.LogWarning("Duel: no menu button to copy"); return; }
            var parent = template.transform.parent;
            if (parent.Find("B_Duel") != null) return;

            var go = Object.Instantiate(template, parent);
            go.name = "B_Duel";
            go.SetActive(true);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var n = c.GetIl2CppType().Name;
                if (n == "LocalizeStringEvent" || n == "ResizeOnLocalization") Object.DestroyImmediate(c);
            }
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                var t = c?.TryCast<TMP_Text>();
                if (t != null) t.text = "ДУЭЛЬ";
            }
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                var b = c?.TryCast<Button>();
                if (b == null) continue;
                b.onClick = new Button.ButtonClickedEvent();
                b.onClick.AddListener((UnityAction)(() => Safe.Run("DuelButton", DuelWindow.Open)));
            }

            // right after "Play" when both live in the same list
            var play = menu.btnPlay != null ? menu.btnPlay.transform : null;
            if (play != null && play.parent == parent) go.transform.SetSiblingIndex(play.GetSiblingIndex() + 1);
            Plugin.Log.LogInfo("Duel button added to main menu");
        }
    }
}
