using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace BonkDuel
{
    /// <summary>
    /// In a duel the host picks map and tier in the duel window; on the game's map screen
    /// those choices are shown pre-selected and locked for both players.
    /// </summary>
    [HarmonyPatch]
    internal static class MapLock
    {
        public const int Tiers = 3;
        static List<MapData> _maps;
        static bool _forcing;
        static string _missingMap;
        static string _appliedMap;
        static int _appliedTier = -1;
        static readonly List<Button> _disabled = new();

        public static List<MapData> Maps
        {
            get
            {
                if (_maps != null && _maps.Count > 0) return _maps;
                _maps = new List<MapData>();
                foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<MapData>()))
                {
                    var m = o?.TryCast<MapData>();
                    if (m != null && _maps.All(x => x.name != m.name)) _maps.Add(m);
                }
                _maps = _maps.OrderBy(m => m.unlockOrder).ThenBy(m => m.name).ToList();
                return _maps;
            }
        }

        public static string DisplayName(string mapName)
        {
            var m = Maps.FirstOrDefault(x => x.name == mapName);
            if (m == null) return string.IsNullOrEmpty(mapName) ? "?" : mapName;
            try { var n = m.GetName(); if (!string.IsNullOrEmpty(n)) return n; } catch { }
            return m.name.StartsWith("Map") ? m.name.Substring(3) : m.name;
        }

        public static string LobbyMap => Duel.InLobby ? Steam.GetData(Duel.Lobby, "map") : "";
        public static int LobbyTier => int.TryParse(Duel.InLobby ? Steam.GetData(Duel.Lobby, "tier") : "", out var t) ? t : 0;

        /// <summary>Host: step the map or tier in the duel window.</summary>
        public static void StepMap(int dir)
        {
            var maps = Maps;
            if (maps.Count == 0 || !Duel.IsHost) return;
            int i = maps.FindIndex(m => m.name == LobbyMap);
            i = ((i < 0 ? 0 : i + dir) % maps.Count + maps.Count) % maps.Count;
            Steam.SetData(Duel.Lobby, "map", maps[i].name);
            int max = TierCount(maps[i].name);
            if (LobbyTier >= max) Steam.SetData(Duel.Lobby, "tier", (max - 1).ToString());
        }

        public static void StepTier(int dir)
        {
            if (!Duel.IsHost) return;
            int n = TierCount(LobbyMap);
            Steam.SetData(Duel.Lobby, "tier", (((LobbyTier + dir) % n + n) % n).ToString());
        }

        /// <summary>How many tiers a map has: StageDesert1..3 -> 3, StageGraveyard -> 1.</summary>
        public static int TierCount(string map)
        {
            if (string.IsNullOrEmpty(map)) return 1;
            string prefix = "Stage" + (map.StartsWith("Map") ? map.Substring(3) : map);
            int n = 0;
            for (int t = 1; t <= Tiers; t++) if (StageFor(map, t - 1) != null) n = t;
            return Math.Max(1, n);
        }

        public static void SetDefaults()
        {
            var first = Maps.FirstOrDefault();
            Steam.SetData(Duel.Lobby, "map", first != null ? first.name : "");
            Steam.SetData(Duel.Lobby, "tier", "0");
        }

        // ---- the game's map screen
        public static void Refresh(MapSelectionUi ui)
        {
            if (ui == null || !ui.gameObject.activeInHierarchy) return;
            if (!Duel.InLobby) { Unlock(); return; }
            string map = LobbyMap; int tier = LobbyTier;
            var rc = ui.runConfig;
            bool matches = rc != null && (string.IsNullOrEmpty(map) || rc.mapData?.name == map || map == _missingMap) && rc.mapTierIndex == tier;
            if (matches && _locked) return;   // the game may switch back on its own, so this is checked every few frames

            _forcing = true;
            try
            {
                if (rc != null && !string.IsNullOrEmpty(map) && rc.mapData?.name != map && map != _missingMap)
                {
                    var entries = ui.GetComponentsInChildren(Il2CppType.Of<MapEntry>(), true)
                        .Select(c => c.TryCast<MapEntry>()).Where(e => e != null).ToList();
                    var entry = entries.FirstOrDefault(e => e.mapData != null && e.mapData.name == map);
                    if (entry?.buttonScript != null)
                    {
                        Try("map OnMapSelected", () => ui.OnMapSelected(entry.buttonScript));
                        ShowSelected(entries.Select(e => e.buttonScript), entry.buttonScript);
                    }
                    else
                    {
                        // not unlocked on this PC: the screen cannot show it, the run still starts on it
                        _missingMap = map;
                        Plugin.Log.LogInfo($"MapLock: {map} is not unlocked here, the run will use it anyway");
                    }
                }
                var tg = ui.tierSelectionGroup;
                if (rc != null && rc.mapTierIndex != tier)
                {
                    if (tg != null && tier < tg.buttons.Count)
                    {
                        var b = tg.buttons[tier];
                        Try("tier OnTierSelected", () => ui.OnTierSelected(b));
                        ShowSelected(Enumerable.Range(0, tg.buttons.Count).Select(i => tg.buttons[i]), b);
                    }
                    if (rc.mapTierIndex != tier)
                    {
                        rc.mapTierIndex = tier;
                        var st = StageFor(map, tier);
                        if (st != null) rc.stageData = st;
                    }
                }
            }
            catch (Exception ex) { Plugin.Log.LogError("MapLock select: " + ex); }
            finally { _forcing = false; }

            Lock(ui);
            Plugin.Log.LogInfo($"Map screen locked to {map} tier {tier}; ui now {rc?.mapData?.name} tier {rc?.mapTierIndex} stage {rc?.stageData?.name}");
        }

        /// <summary>The first stage of a map at a tier: StageForest1, StageDesert2 ...</summary>
        public static StageData StageFor(string map, int tier)
        {
            if (string.IsNullOrEmpty(map)) return null;
            string name = "Stage" + (map.StartsWith("Map") ? map.Substring(3) : map) + (tier + 1);
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<StageData>()))
                if (o != null && o.name == name) return o.TryCast<StageData>();
            return null;
        }

        static void ShowSelected(IEnumerable<SelectionGroupToggleSingleButton> all, SelectionGroupToggleSingleButton chosen)
        {
            foreach (var b in all)
            {
                if (b == null) continue;
                if (b.Pointer == chosen.Pointer) Try("select look", () => b.Select());
                else if (b.isSelected) Try("deselect look", () => b.Deselect());
            }
        }

        static void Try(string what, Action a)
        {
            try { a(); } catch (Exception ex) { Plugin.Log.LogWarning($"MapLock {what}: {ex.Message}"); }
        }

        static int IndexOf(SelectionGroupToggleSingle group, SelectionGroupToggleSingleButton btn)
        {
            if (group == null) return -2;
            var list = group.buttons;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].Pointer == btn.Pointer) return i;
            return -1;
        }

        /// <summary>
        /// The buttons stay clickable/focusable (disabling them broke gamepad focus on the map screen,
        /// so «Подтвердить» could not be reached); instead every attempt to change map/tier/challenge is refused
        /// and the host's choice is put back a few times per second.
        /// </summary>
        static bool _locked;
        static void Lock(MapSelectionUi ui) => _locked = true;

        public static void Unlock()
        {
            foreach (var b in _disabled) try { if (b != null) b.interactable = true; } catch { }
            _disabled.Clear();
            _locked = false;
            _appliedMap = null; _appliedTier = -1;
        }

        public static bool Locked => _locked;

        // keyboard / controller can still move the selection: refuse it while locked
        [HarmonyPatch(typeof(SelectionGroupToggleSingle), nameof(SelectionGroupToggleSingle.OnButtonSelect)), HarmonyPrefix]
        static bool BeforeSelect(SelectionGroupToggleSingle __instance, SelectionGroupToggleSingleButton __0) => Safe.Run("MapLock.BeforeSelect", () =>
        {
            if (_forcing || !Duel.InLobby || !Locked || __instance == null) return true;
            var ui = Patches.MapUi;
            if (ui == null || !ui.gameObject.activeInHierarchy) return true;
            var p = __instance.Pointer;
            var stats = ui.mapStatsWindow;
            bool mapGroup = ui.mapSelectionGroup != null && ui.mapSelectionGroup.Pointer == p;
            bool tierGroup = ui.tierSelectionGroup != null && ui.tierSelectionGroup.Pointer == p;
            bool challengeGroup = stats != null && stats.challengeSelection != null && stats.challengeSelection.Pointer == p;
            if (!mapGroup && !tierGroup && !challengeGroup) return true;

            // pressing a map/tier (e.g. A on the gamepad) is how players move on to «Подтвердить»:
            // the host's own choice may go through as usual, anything else is refused — either way focus goes to confirm
            FocusConfirmSoon();
            if (__0 == null) return false;
            if (mapGroup)
            {
                foreach (var c in ui.GetComponentsInChildren(Il2CppType.Of<MapEntry>(), true))
                {
                    var e = c.TryCast<MapEntry>();
                    if (e?.buttonScript != null && e.buttonScript.Pointer == __0.Pointer) return e.mapData != null && e.mapData.name == LobbyMap;
                }
                return false;
            }
            if (tierGroup)
            {
                var tg = ui.tierSelectionGroup;
                int t = LobbyTier;
                return t >= 0 && t < tg.buttons.Count && tg.buttons[t] != null && tg.buttons[t].Pointer == __0.Pointer;
            }
            return false;
        }, true);

        // pressing a map / tier calls these directly (not always through the selection group)
        [HarmonyPatch(typeof(MapSelectionUi), nameof(MapSelectionUi.OnMapSelected)), HarmonyPrefix]
        static bool BeforeMapSelected(MapSelectionUi __instance, SelectionGroupToggleSingleButton __0) => Safe.Run("MapLock.BeforeMapSelected", () =>
        {
            if (_forcing || !Duel.InLobby || !Locked) return true;
            FocusConfirmSoon();
            foreach (var c in __instance.GetComponentsInChildren(Il2CppType.Of<MapEntry>(), true))
            {
                var e = c.TryCast<MapEntry>();
                if (e?.buttonScript != null && __0 != null && e.buttonScript.Pointer == __0.Pointer) return e.mapData != null && e.mapData.name == LobbyMap;
            }
            return false;
        }, true);

        [HarmonyPatch(typeof(MapSelectionUi), nameof(MapSelectionUi.OnTierSelected)), HarmonyPrefix]
        static bool BeforeTierSelected(MapSelectionUi __instance, SelectionGroupToggleSingleButton __0) => Safe.Run("MapLock.BeforeTierSelected", () =>
        {
            if (_forcing || !Duel.InLobby || !Locked) return true;
            FocusConfirmSoon();
            var tg = __instance.tierSelectionGroup;
            int t = LobbyTier;
            return tg != null && __0 != null && t >= 0 && t < tg.buttons.Count && tg.buttons[t] != null && tg.buttons[t].Pointer == __0.Pointer;
        }, true);

        /// <summary>Until when the focus is kept on the map screen's «Подтвердить» button.</summary>
        static float _focusConfirmUntil = -1;
        static void FocusConfirmSoon() => _focusConfirmUntil = Time.unscaledTime + 0.35f;

        /// <summary>
        /// Called every frame. For a moment after a map/tier press the focus is kept on «Подтвердить»
        /// (the game puts it back on the pressed map a few frames later). Only taken from map/tier buttons.
        /// </summary>
        public static void TickFocus()
        {
            if (_focusConfirmUntil < 0) return;
            if (Time.unscaledTime > _focusConfirmUntil) { _focusConfirmUntil = -1; return; }
            var ui = Patches.MapUi;
            var btn = ui != null && ui.gameObject.activeInHierarchy ? ui.btnConfirm : null;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (btn == null || es == null) return;
            var sel = es.currentSelectedGameObject;
            if (sel != null && sel.Pointer == btn.gameObject.Pointer) return;
            bool fromMapOrTier = sel == null
                || sel.GetComponentInParent(Il2CppType.Of<MapEntry>()) != null
                || (ui.tierSelectionGroup != null && sel.transform.IsChildOf(ui.tierSelectionGroup.transform))
                || (ui.mapSelectionGroup != null && sel.transform.IsChildOf(ui.mapSelectionGroup.transform));
            Plugin.Log.LogInfo($"FocusConfirm: selected {sel?.name}, fromMapOrTier={fromMapOrTier}");
            if (fromMapOrTier) es.SetSelectedGameObject(btn.gameObject);
        }

        [HarmonyPatch(typeof(MapSelectionUi), nameof(MapSelectionUi.OnEnable)), HarmonyPostfix]
        static void AfterMapUiOpened(MapSelectionUi __instance) => Safe.Run("MapLock.AfterMapUiOpened", () =>
        {
            Patches.MapUi = __instance;
            _appliedMap = null;
            Refresh(__instance);
        });

        /// <summary>Back in the main menu the old screens are gone: forget them.</summary>
        public static void Forget()
        {
            foreach (var b in _disabled) try { if (b != null) b.interactable = true; } catch { }
            _disabled.Clear();
            _locked = false;
            _appliedMap = null; _appliedTier = -1; _missingMap = null;
        }
    }
}
