using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BonkDuel
{
    /// <summary>
    /// The duel window, built from a copy of the game's own settings window: same frame, rows, arrows,
    /// fonts and sounds, and it is driven by the game's window/focus system, so mouse, keyboard and gamepad all work.
    /// </summary>
    internal static class DuelWindow
    {
        static MainMenu _menu;
        static GameObject _window;
        static Transform _content;
        static GameObject _rowTpl, _headerTpl;
        static Window _windowComp;

        // rows of the current layout
        class Row
        {
            public GameObject Go;
            public Button Button;
            public TMP_Text Label, Value;
            public Button Left, Right;
            public Selectable NavL, NavR;     // invisible gamepad targets for left/right
            public Action<int> Step;      // pickers
            public Action Press;          // buttons
            public Func<string> LabelText, ValueText;
            public bool HideWhenEmpty;
        }
        static readonly List<Row> _rows = new();
        static string _layoutKey;

        public static bool IsOpen => _window != null && _window.activeInHierarchy;

        // ------------------------------------------------------------------ creation
        public static void Build(MainMenu menu)
        {
            _menu = menu;
            if (_window != null) return;
            var settingsGo = menu.settings;
            if (settingsGo == null) { Plugin.Log.LogWarning("DuelWindow: no settings window to copy"); return; }
            var settings = settingsGo.GetComponentInChildren(Il2CppType.Of<global::Settings>(), true)?.TryCast<global::Settings>();
            _settingRowPrefab = settings?.enumPrefab;

            bool wasActive = settingsGo.activeSelf;
            if (wasActive) settingsGo.SetActive(false);     // copy while inactive so no Awake/Start runs on the copy yet
            _window = Object.Instantiate(settingsGo, settingsGo.transform.parent);
            if (wasActive) settingsGo.SetActive(true);
            _window.name = "W_Duel";

            // the copy must not act as the real settings
            foreach (var c in _window.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            {
                if (c == null) continue;
                var n = c.GetIl2CppType().Name;
                if (n == "Settings" || n == "LocalizeStringEvent" || n == "ResizeOnLocalization" || n == "UpdateNavOnSettingChanged" || n == "AboutText")
                    Object.DestroyImmediate(c);
            }
            _windowComp = _window.GetComponent(Il2CppType.Of<Window>())?.TryCast<Window>();

            // title
            var title = Find(_window.transform, "T_Title");
            if (title != null) SetText(title, "ДУЭЛЬ 1 НА 1");

            // back button closes the window
            var back = Find(_window.transform, "B_Back");
            var backBtn = Comp<Button>(back);
            if (backBtn != null) { backBtn.onClick = new Button.ButtonClickedEvent(); backBtn.onClick.AddListener((UnityAction)(() => Close())); }

            // no tabs; keep a single page (copy of "Other")
            var tabs = Find(_window.transform, "TabButtons");
            if (tabs != null) tabs.gameObject.SetActive(false);
            var mask = Find(_window.transform, "SettingsMask");
            Transform page = null;
            if (mask != null)
                for (int i = mask.childCount - 1; i >= 0; i--)
                {
                    var p = mask.GetChild(i);
                    if (p.name == "Other") page = p; else Object.DestroyImmediate(p.gameObject);
                }
            if (page == null) { Plugin.Log.LogWarning("DuelWindow: page not found"); return; }
            page.name = "Duel"; page.gameObject.SetActive(true);
            _content = page.GetChild(0);
            _content.name = "Duel_Content";

            // row template from the page itself (the "Sync progress" row), kept hidden
            var tpl = Find(_content, "B_SyncProgress") ?? (_content.childCount > 0 ? _content.GetChild(0) : null);
            if (tpl == null) { Plugin.Log.LogWarning("DuelWindow: row template not found"); return; }
            _rowTpl = Object.Instantiate(tpl.gameObject, _window.transform);
            _rowTpl.name = "RowTemplate"; _rowTpl.SetActive(false);
            if (settings != null && settings.headerPrefab != null)
            {
                _headerTpl = Object.Instantiate(settings.headerPrefab, _window.transform);
                _headerTpl.name = "HeaderTemplate"; _headerTpl.SetActive(false);
                foreach (var c in _headerTpl.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
                    if (c != null && c.GetIl2CppType().Name is "SettingsHeaderMonoObject" or "LocalizeStringEvent") Object.DestroyImmediate(c);
            }
            for (int i = _content.childCount - 1; i >= 0; i--) Object.DestroyImmediate(_content.GetChild(i).gameObject);

            _window.SetActive(false);
            _layoutKey = null;
            Plugin.Log.LogInfo("Duel window built");
        }

        public static void Open()
        {
            if (_window == null && _menu != null) Build(_menu);
            if (_window == null || _menu == null) return;
            _layoutKey = null;
            _menu.SetWindow(_window);
            Rebuild(true);
        }

        public static void Close()
        {
            if (_menu != null && IsOpen) _menu.GoToMenu();
        }

        // ------------------------------------------------------------------ per-frame
        public static void Tick()
        {
            if (!IsOpen) return;
            var key = LayoutKey();
            if (key != _layoutKey) Rebuild(false);
            foreach (var r in _rows)
            {
                if (r.LabelText != null && r.Label != null)
                {
                    var t = r.LabelText();
                    if (r.Label.text != t) r.Label.text = t;
                    if (r.HideWhenEmpty) { bool show = !string.IsNullOrWhiteSpace(t); if (r.Go.activeSelf != show) r.Go.SetActive(show); }
                }
                if (r.ValueText != null && r.Value != null) { var t = r.ValueText(); if (r.Value.text != t) r.Value.text = t; }
            }
            GamepadLeftRight();
        }

        /// <summary>Gamepad/keyboard left-right on a picker: navigation moves focus to its arrow, we turn that into a step and stay on the row.</summary>
        static void GamepadLeftRight()
        {
            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            var prev = _prevSel;
            _prevSel = sel != null ? sel.Pointer : IntPtr.Zero;
            if (sel == null) return;
            foreach (var r in _rows)
            {
                if (r.Step == null) continue;
                int dir = r.NavL != null && sel.Pointer == r.NavL.gameObject.Pointer ? -1 : r.NavR != null && sel.Pointer == r.NavR.gameObject.Pointer ? 1 : 0;
                if (dir == 0) continue;
                // a step only for a real left/right press from this row, not when the game moved the focus here itself
                if (prev == r.Go.Pointer) r.Step(dir);
                es.SetSelectedGameObject(r.Go);
                _prevSel = r.Go.Pointer;
                return;
            }
        }

        static GameObject _settingRowPrefab;
        static IntPtr _prevSel;

        static string LayoutKey()
        {
            if (!Duel.InLobby)
                return "out|" + string.Join(",", Duel.Found) + "|" + Duel.Searching;
            var op = Duel.Opponent;
            return $"in|{Duel.IsHost}|{op != null}|{Duel.LobbyState}|{Duel.MyState}|{Duel.Result}";
        }

        // ------------------------------------------------------------------ layout
        static void Rebuild(bool focusFirst)
        {
            if (_content == null || _rowTpl == null) return;
            var es = EventSystem.current;
            int focusIndex = -1;
            if (es != null && es.currentSelectedGameObject != null)
                focusIndex = _rows.FindIndex(r => r.Go != null && r.Go.Pointer == es.currentSelectedGameObject.Pointer);

            for (int i = _content.childCount - 1; i >= 0; i--) Object.DestroyImmediate(_content.GetChild(i).gameObject);
            _rows.Clear();
            _layoutKey = LayoutKey();

            if (!Duel.InLobby) BuildOutside(); else BuildInside();

            // navigation, focus and the window's own button list
            var nav = _content.GetComponent(Il2CppType.Of<Assets.Scripts.UI.Menu.Windows.TabsExplicitNavigation>())
                ?.TryCast<Assets.Scripts.UI.Menu.Windows.TabsExplicitNavigation>();
            WireNavigation();
            try { nav?.Refresh(); } catch { }
            WireNavigation();   // our explicit chain wins
            try { _windowComp?.FindAllButtonsInWindow(); } catch { }

            var interactive = _rows.Where(r => r.Button != null && r.Button.interactable).ToList();
            if (interactive.Count > 0)
            {
                var my = interactive[0].Go.GetComponent(Il2CppType.Of<MyButton>())?.TryCast<MyButton>();
                if (_windowComp != null && my != null) { _windowComp.startBtn = my; }
                var target = focusIndex >= 0 && focusIndex < _rows.Count && _rows[focusIndex].Button != null && _rows[focusIndex].Button.interactable
                    ? _rows[focusIndex] : interactive[0];
                if (es != null) es.SetSelectedGameObject(target.Go);
            }
        }

        static void BuildOutside()
        {
            Info("Оба играете каждый в своём мире на одной карте и стартуете одновременно. Кто умер — фиксирует свои убийства. Выживший побеждает, если обгонит этот счёт.");
            Button("Создать дуэль", Duel.Create);
            Button(Duel.Searching ? "Ищу дуэли..." : "Найти дуэли", () => { if (!Duel.Searching) Duel.Search(); });
            Info(null, () => Duel.Status);
            if (Duel.Found.Count > 0)
            {
                Header("ОТКРЫТЫЕ ДУЭЛИ");
                foreach (var l in Duel.Found.ToArray())
                {
                    var lobby = l;
                    Button($"Дуэль от <b>{Steam.GetData(lobby, "host")}</b>  <size=70%><color=#bbbbbb>{MapLock.DisplayName(Steam.GetData(lobby, "map"))}</color></size>", () => Duel.Join(lobby));
                }
            }
            StatsSection(0);
        }

        /// <summary>Wins / losses / draws in total, against the current opponent and the most-played opponents.</summary>
        static void StatsSection(ulong opponent)
        {
            Header("СТАТИСТИКА");
            Status(() => "Всего дуэлей", () => Stats.Games == 0 ? "<color=#bbbbbb>пока нет</color>"
                : $"<color=#7dff7a>{Stats.Wins} побед</color> · <color=#ff7070>{Stats.Losses} пораж.</color>" + (Stats.Draws > 0 ? $" · {Stats.Draws} нич." : ""));
            if (Stats.Games > 0) Status(() => "Процент побед", () => Stats.WinRate);
            if (opponent != 0)
                Status(() => $"Против {Duel.Opponent?.Name ?? "соперника"}", () => Stats.Score(Stats.Against(opponent)));
            foreach (var r in Stats.TopOpponents(5))
            {
                if (r.Id == opponent) continue;
                var rec = r;
                Status(() => $"<color=#bbbbbb>Против {rec.Name}</color>", () => Stats.Score(rec));
            }
        }

        static void BuildInside()
        {
            bool canEdit = Duel.IsHost && Duel.LobbyState == "lobby";
            Header("ИГРОКИ");
            Status(() => $"{Steam.Name(Steam.Me)}{(Duel.IsHost ? "  <size=70%><color=#ffcc33>хост</color></size>" : "")}", () => StateText(Duel.Me));
            Status(() => Duel.Opponent == null ? "<color=#aaaaaa>Ждём соперника...</color>"
                                               : $"{Duel.Opponent.Name}{(!Duel.IsHost ? "  <size=70%><color=#ffcc33>хост</color></size>" : "")}",
                   () => Duel.Opponent == null ? "" : StateText(Duel.Opponent));

            Header("НАСТРОЙКИ ДУЭЛИ");
            Picker("Карта", () => MapLock.DisplayName(MapLock.LobbyMap), canEdit ? MapLock.StepMap : null);
            Picker("Сложность", () => $"Уровень {MapLock.LobbyTier + 1}", canEdit ? MapLock.StepTier : null);
            Picker("Счёт в забеге", () => Overlay.HudPositionName(Plugin.HudPosition.Value), Overlay.StepHudPosition);
            Info(null, () => canEdit ? "<color=#bbbbbb>Карту и сложность выбираешь ты — у соперника они заблокированы.</color>"
                                     : "<color=#bbbbbb>Карту и сложность выбирает хост — в выборе карты они заблокированы.</color>");

            Header("КАК НАЧАТЬ");
            Info($"Выбери персонажа, на экране карты нажми «Подтвердить» — это «готов» (карта и уровень уже выставлены). Когда готовы оба, через {Duel.CountdownSeconds} сек. забег стартует одновременно. В дуэли нет Эхо-фрагмента, Разбитого знания, Часового браслета и Тома опыта.");
            Info(null, () => Duel.Status);
            if (Duel.LobbyState == "lobby" && Duel.MyState == "lobby") Button("<b>Выбрать персонажа</b>", () => { try { _menu?.GoToCharacterSelection(); } catch (Exception ex) { Plugin.Log.LogError(ex); } });
            if (Duel.MyState == "out" || Duel.Result != Outcome.Pending) Button("Реванш — вернуться в лобби", Duel.BackToLobby);
            Button("Выйти из дуэли", Duel.Leave);
            StatsSection(Duel.Opponent?.Id ?? 0);
        }

        static string StateText(Duelist d) => d?.State switch
        {
            "ready" => "<color=#7dff7a>Готов</color>",
            "run" => "В забеге",
            "out" => $"Выбыл · {d.Kills}",
            _ => "<color=#bbbbbb>Выбирает</color>",
        };

        // ------------------------------------------------------------------ row kinds
        static Row NewRow(string name)
        {
            var go = Object.Instantiate(_rowTpl, _content);
            go.name = name; go.SetActive(true);
            var r = new Row { Go = go };
            r.Button = Comp<Button>(go.transform);
            if (r.Button != null) r.Button.onClick = new Button.ButtonClickedEvent();
            r.Label = InChildren<TMP_Text>(Find(go.transform, "Left"));
            if (r.Label != null) { r.Label.richText = true; r.Label.enableWordWrapping = true; }
            var right = Find(go.transform, "Right");
            r.Value = InChildren<TMP_Text>(Find(go.transform, "Center"));
            r.Left = Comp<Button>(Find(go.transform, "B_Left"));
            r.Right = Comp<Button>(Find(go.transform, "B_Right"));
            foreach (var b in new[] { r.Left, r.Right }) if (b != null) b.onClick = new Button.ButtonClickedEvent();
            var overlay = Find(go.transform, "DisabledOverlay");
            if (overlay != null) overlay.gameObject.SetActive(false);
            if (right != null) right.gameObject.SetActive(false);
            Style.Apply(go.transform, _settingRowPrefab);
            _rows.Add(r);
            return r;
        }

        static void Button(string text, Action press)
        {
            var r = NewRow("Btn");
            r.Label.text = text;
            r.Press = press;
            Hook(r.Button, r.Go, () => r.Press());
        }

        static void Picker(string label, Func<string> value, Action<int> step)
        {
            var r = NewRow("Picker_" + label);
            r.Label.text = label;
            r.ValueText = value;
            Find(r.Go.transform, "Right")?.gameObject.SetActive(true);
            if (step != null)
            {
                r.Step = step;
                Hook(r.Button, r.Go, () => step(1));
                Hook(r.Left, r.Go, () => step(-1));
                Hook(r.Right, r.Go, () => step(1));
                r.NavL = Style.Dummy(r.Go.transform, "NavLeft");
                r.NavR = Style.Dummy(r.Go.transform, "NavRight");
            }
            else
            {
                if (r.Left != null) r.Left.gameObject.SetActive(false);
                if (r.Right != null) r.Right.gameObject.SetActive(false);
                r.ValueText = () => value() + "  <size=70%><color=#bbbbbb>(хост)</color></size>";
                if (r.Button != null) r.Button.interactable = false;
            }
            if (r.Value != null) r.Value.text = r.ValueText();
        }

        static void Status(Func<string> label, Func<string> value)
        {
            var r = NewRow("Status");
            r.LabelText = label; r.ValueText = value;
            Find(r.Go.transform, "Right")?.gameObject.SetActive(true);
            if (r.Left != null) r.Left.gameObject.SetActive(false);
            if (r.Right != null) r.Right.gameObject.SetActive(false);
            if (r.Button != null) r.Button.interactable = false;
            r.Label.text = label(); if (r.Value != null) r.Value.text = value();
        }

        /// <summary>Plain text without the green bar; a dynamic one hides itself while empty.</summary>
        static void Info(string text, Func<string> dynamicText = null)
        {
            var r = NewRow("Info");
            r.LabelText = dynamicText;
            r.HideWhenEmpty = dynamicText != null;
            r.Label.text = text ?? dynamicText?.Invoke() ?? "";
            r.Label.color = new Color(0.86f, 0.88f, 0.92f);
            foreach (var c in r.Go.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            {
                if (c == null) continue;
                var n = c.GetIl2CppType().Name;
                if (n is "MyButtonNormal" or "Button") { Object.DestroyImmediate(c); continue; }
                var img = c.TryCast<RawImage>();
                if (img != null) img.color = new Color(0, 0, 0, 0);
            }
            r.Button = null;
        }

        static void Header(string text)
        {
            if (_headerTpl == null) { Info($"<b>{text}</b>"); return; }
            var go = Object.Instantiate(_headerTpl, _content);
            go.name = "Header"; go.SetActive(true);
            var t = InChildren<TMP_Text>(go.transform);
            if (t != null) t.text = text;
        }

        static void Hook(Button b, GameObject row, Action a)
        {
            if (b == null) return;
            b.onClick.AddListener((UnityAction)(() =>
            {
                try
                {
                    row?.GetComponent(Il2CppType.Of<MyButton>())?.TryCast<MyButton>()?.PlaySfx();
                    a();
                }
                catch (Exception ex) { Plugin.Log.LogError(ex); }
            }));
        }

        /// <summary>Explicit up/down chain over the interactive rows; left/right on pickers lead to their arrows (turned into steps).</summary>
        static void WireNavigation()
        {
            var list = _rows.Where(r => r.Button != null && r.Button.interactable).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnUp = i > 0 ? list[i - 1].Button : null;
                nav.selectOnDown = i < list.Count - 1 ? list[i + 1].Button : null;
                if (list[i].Step != null) { nav.selectOnLeft = list[i].NavL; nav.selectOnRight = list[i].NavR; }
                list[i].Button.navigation = nav;
            }
            foreach (var r in _rows)
                foreach (var b in new[] { r.Left, r.Right })
                    if (b != null) b.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        // ------------------------------------------------------------------ helpers
        static void SetText(Transform t, string text)
        {
            var tmp = InChildren<TMP_Text>(t);
            if (tmp != null) tmp.text = text;
        }

        internal static Transform Find(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++) { var r = Find(root.GetChild(i), name); if (r != null) return r; }
            return null;
        }

        internal static T Comp<T>(Transform t) where T : Component
        {
            if (t == null) return null;
            foreach (var c in t.GetComponents(Il2CppType.Of<Component>())) { var x = c?.TryCast<T>(); if (x != null) return x; }
            return null;
        }

        internal static T InChildren<T>(Transform t) where T : Component
        {
            if (t == null) return null;
            foreach (var c in t.GetComponentsInChildren(Il2CppType.Of<Component>(), true)) { var x = c?.TryCast<T>(); if (x != null) return x; }
            return null;
        }
    }
}
