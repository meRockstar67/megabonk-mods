using System;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BonkDuel
{
    /// <summary>
    /// Duel status on screen, drawn with the game's own font and frame (copied from its settings window):
    /// a strip while choosing character/map, the score panel in a run, the countdown and the result banner.
    /// Never catches clicks.
    /// </summary>
    internal static class Overlay
    {
        static GameObject _root;
        static GameObject _panel, _big;
        static TMP_Text _panelText, _bigText, _reasonText;
        static float _resultAt = -1;
        static Outcome _lastResult = Outcome.Pending;

        public static bool Ready => _root != null;
        static VerticalLayoutGroup _panelLayout;
        static string _placed;

        // where the score sits during a run (the top centre is the game's own timer)
        public static readonly string[] HudPositions = { "Bottom", "Right", "Left", "Top" };
        public static string HudPositionName(string p) => p switch { "Right" => "Справа", "Left" => "Слева", "Top" => "Сверху", _ => "Снизу" };

        public static void StepHudPosition(int dir)
        {
            int i = Array.IndexOf(HudPositions, Plugin.HudPosition.Value);
            i = ((i < 0 ? 0 : i + dir) % HudPositions.Length + HudPositions.Length) % HudPositions.Length;
            Plugin.HudPosition.Value = HudPositions[i];
        }

        /// <summary>Puts the panel where it belongs: the lobby strip at the top, the run score where the player chose.</summary>
        static void Place(bool run)
        {
            string key = run ? "run:" + Plugin.HudPosition.Value : "strip";
            if (key == _placed) return;
            _placed = key;
            var rt = Rt(_panel);
            Vector2 anchor, pivot, pos;
            switch (run ? Plugin.HudPosition.Value : "Top")
            {
                case "Right": anchor = pivot = new Vector2(1f, 0.5f); pos = new Vector2(-16, 0); break;
                case "Left": anchor = pivot = new Vector2(0f, 0.5f); pos = new Vector2(16, 0); break;
                case "Top": anchor = pivot = new Vector2(0.5f, 1f); pos = new Vector2(0, -14); break;
                default: anchor = pivot = new Vector2(0.5f, 0f); pos = new Vector2(0, 18); break;
            }
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos;
            _panelText.fontSize = run ? 21 : 26;
            if (_panelLayout != null)
                _panelLayout.padding = run ? new RectOffset { left = 16, right = 16, top = 5, bottom = 6 }
                                           : new RectOffset { left = 24, right = 24, top = 8, bottom = 10 };
        }

        /// <summary>Called in the main menu: copies the game's title font and header frame.</summary>
        public static void Build(MainMenu menu)
        {
            if (_root != null || menu?.settings == null) return;
            var src = menu.settings.transform;
            var titleSrc = DuelWindow.Find(src, "T_Title");
            var bgSrc = DuelWindow.Find(DuelWindow.Find(src, "Header"), "Background") ?? DuelWindow.Find(src, "Shadow");
            if (titleSrc == null || bgSrc == null) { Plugin.Log.LogWarning("Overlay: templates not found"); return; }

            _root = new GameObject("BonkDuelOverlay");
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent(Il2CppType.Of<Canvas>()).TryCast<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400;
            var scaler = _root.AddComponent(Il2CppType.Of<CanvasScaler>()).TryCast<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            // top panel: frame + text, grows with the text
            _panel = Object.Instantiate(bgSrc.gameObject, _root.transform);
            _panel.name = "DuelPanel";
            for (int i = _panel.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(_panel.transform.GetChild(i).gameObject);
            Strip(_panel);
            var prt = Rt(_panel);
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 1f);
            prt.pivot = new Vector2(0.5f, 1f);
            prt.anchoredPosition = new Vector2(0, -14);
            prt.sizeDelta = new Vector2(980, 70);
            var vlg = _panel.AddComponent(Il2CppType.Of<VerticalLayoutGroup>()).TryCast<VerticalLayoutGroup>();
            vlg.padding = new RectOffset { left = 28, right = 28, top = 10, bottom = 12 };
            vlg.childControlHeight = true; vlg.childControlWidth = true; vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;                       // text fills the frame...
            vlg.childAlignment = TextAnchor.MiddleCenter;           // ...and stays centred in it
            var fit = _panel.AddComponent(Il2CppType.Of<ContentSizeFitter>()).TryCast<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;   // as wide as the text, not half the screen
            _panelLayout = vlg;

            _panelText = Text(titleSrc, _panel.transform, "Text", 30, TextAlignmentOptions.Center);
            _panelText.enableWordWrapping = false;

            // big centre text (countdown / result)
            _big = new GameObject("DuelBig");
            _big.transform.SetParent(_root.transform, false);
            var brt = _big.AddComponent(Il2CppType.Of<RectTransform>()).TryCast<RectTransform>();
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.62f);
            brt.sizeDelta = new Vector2(1600, 300);
            _bigText = Text(titleSrc, _big.transform, "Big", 120, TextAlignmentOptions.Center);
            Rt(_bigText.gameObject).sizeDelta = new Vector2(1600, 160);
            _reasonText = Text(titleSrc, _big.transform, "Reason", 36, TextAlignmentOptions.Center);
            var rrt = Rt(_reasonText.gameObject);
            rrt.anchoredPosition = new Vector2(0, -135); rrt.sizeDelta = new Vector2(1600, 110);

            _panel.SetActive(false); _big.SetActive(false);
            Plugin.Log.LogInfo("Duel overlay built");
        }

        static TMP_Text Text(Transform template, Transform parent, string name, float size, TextAlignmentOptions align)
        {
            var go = Object.Instantiate(template.gameObject, parent);
            go.name = name;
            for (int i = go.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
            Strip(go);
            var t = DuelWindow.Comp<TMP_Text>(go.transform);
            t.richText = true; t.enableWordWrapping = true; t.fontSize = size; t.enableAutoSizing = false;
            t.alignment = align; t.raycastTarget = false; t.text = "";
            var rt = Rt(go);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            return t;
        }

        /// <summary>Removes everything that would make the copy interactive or re-localize it.</summary>
        static void Strip(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            {
                if (c == null) continue;
                var n = c.GetIl2CppType().Name;
                if (n is "LocalizeStringEvent" or "ResizeOnLocalization" or "LayoutElement" or "Button" or "MyButtonNormal" or "BackEscape" or "ContentSizeFitter" or "HorizontalLayoutGroup" or "TextSizer")
                    Object.DestroyImmediate(c);
            }
            foreach (var c in go.GetComponentsInChildren(Il2CppType.Of<Graphic>(), true))
            {
                var g = c?.TryCast<Graphic>();
                if (g != null) g.raycastTarget = false;
            }
        }

        static RectTransform Rt(GameObject go) => go.GetComponent(Il2CppType.Of<RectTransform>()).TryCast<RectTransform>();

        // ------------------------------------------------------------------ per-frame
        public static void Tick()
        {
            if (_root == null) return;
            try
            {
                if (Duel.Result != _lastResult) { _lastResult = Duel.Result; _resultAt = Duel.Result == Outcome.Pending ? -1 : Time.unscaledTime; }

                string panel = null, big = null, reason = null;
                if (Duel.InLobby)
                {
                    bool run = Duel.MyState == "run" || Duel.MyState == "out";
                    if (run) panel = HudText();
                    else if (!DuelWindow.IsOpen) panel = StripText();
                    Place(run);

                    if (Duel.LobbyState == "countdown" && Duel.MyState == "ready")
                    {
                        long left = Math.Max(0, Duel.StartAt - Steam.ServerTime);
                        big = left > 0 ? $"<color=#ffcc33>{left}</color>" : "<color=#ffcc33>В БОЙ!</color>";
                        reason = $"Дуэль на карте {MapLock.DisplayName(MapLock.LobbyMap)}, уровень {MapLock.LobbyTier + 1}";
                    }
                    else if (Duel.Result != Outcome.Pending && _resultAt >= 0 && Time.unscaledTime - _resultAt < 7f)
                    {
                        big = Duel.Result switch
                        {
                            Outcome.Won => "<color=#7dff7a>ПОБЕДА</color>",
                            Outcome.Lost => "<color=#ff6a6a>ПОРАЖЕНИЕ</color>",
                            _ => "<color=#ffcc33>НИЧЬЯ</color>",
                        };
                        var rec = Stats.Against(Duel.Opponent?.Id ?? 0);
                        reason = Duel.ResultReason + (rec != null ? $"\n<size=85%><color=#bbbbbb>Счёт с {rec.Name}:</color> {Stats.Score(rec)}</size>" : "");
                    }
                }
                Set(_panel, _panelText, panel);
                if (big == null) { if (_big.activeSelf) _big.SetActive(false); }
                else
                {
                    if (!_big.activeSelf) _big.SetActive(true);
                    if (_bigText.text != big) _bigText.text = big;
                    if (_reasonText.text != (reason ?? "")) _reasonText.text = reason ?? "";
                }
            }
            catch (Exception ex) { Plugin.Log.LogError("Overlay: " + ex); }
        }

        static void Set(GameObject go, TMP_Text t, string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            if (go.activeSelf != show) go.SetActive(show);
            if (show && t.text != text) t.text = text;
        }

        static string Short(string n) => string.IsNullOrEmpty(n) ? "?" : n.Length > 12 ? n.Substring(0, 12) + "…" : n;

        static string StripText()
        {
            var me = Duel.Me; var op = Duel.Opponent;
            string s = $"<color=#ffcc33>ДУЭЛЬ</color>   {MapLock.DisplayName(MapLock.LobbyMap)} · Уровень {MapLock.LobbyTier + 1}\n" +
                       $"<size=80%>Ты: {State(me)}     {(op == null ? "<color=#bbbbbb>ждём соперника</color>" : $"{op.Name}: {State(op)}")}</size>";
            if (op != null) s += $"     <size=80%><color=#bbbbbb>счёт</color> {Stats.Score(Stats.Against(op.Id))}</size>";
            if (!string.IsNullOrEmpty(Duel.Status)) s += $"\n<size=65%><color=#cccccc>{Duel.Status}</color></size>";
            return s;
        }

        static string HudText()
        {
            var me = Duel.Me; var op = Duel.Opponent;
            if (me == null) return null;
            // one short line; a second one only when something happened
            string opPart = op == null ? "<color=#bbbbbb>вышел</color>"
                : op.Out ? $"{Short(op.Name)} <b>{op.Kills}</b> <color=#ff7070>выбыл</color>"
                : $"{Short(op.Name)} <b>{op.Kills}</b> <size=75%><color=#bbbbbb>{op.Hp}%</color></size>";
            string s = $"Ты <b>{me.Kills}</b>{(me.Out ? " <color=#ff7070>выбыл</color>" : "")}  <color=#888888>|</color>  {opPart}";
            if (Duel.Result != Outcome.Pending)
            {
                string head = Duel.Result switch { Outcome.Won => "<color=#7dff7a>ПОБЕДА</color>", Outcome.Lost => "<color=#ff6a6a>ПОРАЖЕНИЕ</color>", _ => "<color=#ffcc33>НИЧЬЯ</color>" };
                s += $"\n<size=80%>{head}</size>";
            }
            else if (op != null && op.Out && me.Alive)
                s += $"\n<size=80%><color=#ffcc33>ещё {op.Kills - me.Kills + 1} до победы</color></size>";
            else if (op != null && me.Out)
                s += $"\n<size=80%><color=#ffcc33>{Short(op.Name)} догоняет</color></size>";
            return s;
        }

        static string State(Duelist d) => d?.State switch
        {
            "ready" => "<color=#7dff7a>готов</color>",
            "run" => "в забеге",
            "out" => $"выбыл ({d.Kills})",
            _ => "<color=#bbbbbb>выбирает</color>",
        };
    }
}
