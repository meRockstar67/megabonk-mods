using System;
using System.IO;
using Assets.Scripts.Managers;
using BepInEx;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BonkDuel
{
    /// <summary>
    /// Solo check, only with BONKDUEL_SELFTEST=&lt;name&gt;: walks through the duel screens, saves in-game screenshots
    /// to BepInEx/duelshot_&lt;name&gt;_*.png, starts a run with a fixed seed and quits.
    /// </summary>
    internal static class SelfTest
    {
        public static string Tag => Environment.GetEnvironmentVariable("BONKDUEL_SELFTEST");
        public static bool On => !string.IsNullOrEmpty(Tag);
        static int _step;
        static float _at;

        static void Log(string s) => Plugin.Log.LogInfo("[SelfTest] " + s);
        static bool Wait(float s) => Time.unscaledTime - _at < s;
        static void Next(int step) { _step = step; _at = Time.unscaledTime; }
        static void Shot(string name)
        {
            var path = Path.Combine(Paths.BepInExRootPath, $"duelshot_{Tag}_{name}.png");
            try
            {
                Texture2D tex = null;
                try { tex = ScreenCapture.CaptureScreenshotAsTexture(); } catch (Exception ex) { Log("CaptureScreenshotAsTexture failed: " + ex.Message); }
                if (tex == null)
                {
                    tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                    tex.Apply();
                }
                int w = tex.width, h = tex.height, step = 2;
                int ow = w / step, oh = h / step;
                var px = tex.GetPixels32();
                var rgb = new byte[ow * oh * 3];
                for (int y = 0; y < oh; y++)
                    for (int x = 0; x < ow; x++)
                    {
                        var c = px[(h - 1 - y * step) * w + x * step];   // flip: texture rows go bottom-up
                        int o = (y * ow + x) * 3;
                        rgb[o] = c.r; rgb[o + 1] = c.g; rgb[o + 2] = c.b;
                    }
                Png.Write(path, ow, oh, rgb);
                UnityEngine.Object.Destroy(tex);
                Log("screenshot " + name);
            }
            catch (Exception ex) { Log("screenshot failed: " + ex); }
        }

        public static void Tick()
        {
            if (!On || _step < 0) return;
            try
            {
                switch (_step)
                {
                    case 0:
                        if (UnityEngine.Object.FindObjectOfType<MainMenu>() == null) return;
                        if (!Steam.Ready) { if (_at == 0) _at = Time.unscaledTime; if (Wait(20)) return; Log("steam not ready"); Quit(); return; }
                        Next(1); break;
                    case 1:
                        if (Wait(3)) return;
                        Log($"menu button present: {GameObject.Find("B_Duel") != null}");
                        Shot("1_menu");
                        UnityEngine.Object.FindObjectOfType<MainMenu>().GoToSettings();
                        Next(20); break;
                    case 20:
                        if (Wait(2.5f)) return;
                        Log($"upload setting value = {SaveManager.Instance?.config?.cfGameSettings?.upload_score_to_leaderboard}");
                        Shot("1b_settings");
                        {
                            var tab = GameObject.Find("B_Mods");
                            var tb = tab != null ? DuelWindow.Comp<UnityEngine.UI.Button>(tab.transform) : null;
                            Log($"mods tab: {tab != null}, down -> {tb?.navigation.selectOnDown?.name}");
                            tb?.onClick.Invoke();
                        }
                        Next(21); break;
                    case 21:
                        if (Wait(1.5f)) return;
                        Shot("1c_mods");
                        {
                            var row = GameObject.Find("Mod_BonkDuel") ?? GameObject.Find("Mod_BonkSquad");
                            var rb = row != null ? DuelWindow.Comp<UnityEngine.UI.Button>(row.transform) : null;
                            Log($"mod row {row?.name}: up -> {rb?.navigation.selectOnUp?.name}, down -> {rb?.navigation.selectOnDown?.name}, left -> {rb?.navigation.selectOnLeft?.name}");
                        }
                        {
                            // gamepad on the MODS tab: the game putting focus on an arrow target by itself must not toggle
                            var sq = GameObject.Find("Mod_BonkSquad");
                            var nr = sq != null ? DuelWindow.Find(sq.transform, "NavRight") : null;
                            if (nr != null) EventSystem.current.SetSelectedGameObject(nr.gameObject);
                        }
                        Next(22); break;
                    case 22:
                        if (Wait(0.3f)) return;
                        Log($"spurious focus on BonkSquad arrow: file now {SquadFile()}, focus on {EventSystem.current?.currentSelectedGameObject?.name}");
                        EventSystem.current.SetSelectedGameObject(GameObject.Find("Mod_BonkSquad"));   // real press: row first...
                        Next(23); break;
                    case 23:
                        if (Wait(0.2f)) return;
                        { var nr = DuelWindow.Find(GameObject.Find("Mod_BonkSquad").transform, "NavRight"); EventSystem.current.SetSelectedGameObject(nr.gameObject); }   // ...then right
                        Next(24); break;
                    case 24:
                        if (Wait(0.3f)) return;
                        Log($"real right press on BonkSquad: file now {SquadFile()}");
                        { var nr = DuelWindow.Find(GameObject.Find("Mod_BonkSquad").transform, "NavRight"); EventSystem.current.SetSelectedGameObject(nr.gameObject); }   // press again -> back
                        Next(25); break;
                    case 25:
                        if (Wait(0.3f)) return;
                        Log($"second right press: file now {SquadFile()}");
                        UnityEngine.Object.FindObjectOfType<MainMenu>().GoToMenu();
                        Next(2); break;
                    case 2:
                        if (Wait(1)) return;
                        DuelWindow.Open();
                        Log($"window open: {DuelWindow.IsOpen}, selected: {EventSystem.current?.currentSelectedGameObject?.name}");
                        Next(3); break;
                    case 3:
                        if (Wait(1.5f)) return;
                        Shot("2_window");
                        Duel.Create();
                        Next(4); break;
                    case 4:
                        if (!Duel.InLobby) { if (Wait(20)) return; Log("lobby not created: " + Duel.Status); Quit(); return; }
                        if (Wait(2)) return;
                        Shot("3_lobby");
                        Log($"lobby {Duel.Lobby}, map={MapLock.LobbyMap} tier={MapLock.LobbyTier}, selected: {EventSystem.current?.currentSelectedGameObject?.name}");
                        Next(5); break;
                    case 5:
                        {
                            // gamepad: focus the map picker, then "press right" (navigation moves to its right arrow)
                            var es = EventSystem.current;
                            var picker = GameObject.Find("Picker_Карта");
                            Log($"picker found: {picker != null}");
                            if (picker != null && es != null)
                            {
                                es.SetSelectedGameObject(picker);
                                DuelWindow.Tick();                                   // row selected this frame
                                var right = DuelWindow.Find(picker.transform, "NavRight");
                                string before = MapLock.LobbyMap;
                                if (right != null) es.SetSelectedGameObject(right.gameObject);   // "press right"
                                DuelWindow.Tick();
                                // and the game putting focus on the dummy by itself must NOT step
                                es.SetSelectedGameObject(right.gameObject); DuelWindow.Tick();
                                Log($"spurious focus on arrow target: map stays {MapLock.LobbyMap}");
                                Log($"gamepad right: map {before} -> {MapLock.LobbyMap}, focus back on {es.currentSelectedGameObject?.name}");
                            }
                            MapLock.StepTier(1);
                            var forceMap = Environment.GetEnvironmentVariable("BONKDUEL_MAP");
                            if (!string.IsNullOrEmpty(forceMap)) { Steam.SetData(Duel.Lobby, "map", forceMap); Steam.SetData(Duel.Lobby, "tier", "0"); Log("forced map " + forceMap); }
                            Steam.SetData(Duel.Lobby, "seed", Environment.GetEnvironmentVariable("BONKDUEL_SEED") ?? "424242");
                            Next(6);
                        }
                        break;
                    case 6:
                        if (Wait(1.5f)) return;
                        Shot("4_lobby_picked");
                        DuelWindow.Close();
                        UnityEngine.Object.FindObjectOfType<MainMenu>().GoToMapSelection();
                        Next(7); break;
                    case 7:
                        if (Wait(4)) return;
                        Shot("5_mapscreen");
                        {
                            // press another map (like A on a map in the list): must be refused and focus must go to «Подтвердить»
                            var ui0 = Patches.MapUi;
                            ui0?.mapSelectionGroup?.buttons[0]?.OnClick();
                        }
                        Next(70); break;
                    case 70:
                        if (Wait(0.05f)) return;
                        Log($"focus at +0.05s: {EventSystem.current?.currentSelectedGameObject?.name}");
                        Next(71); break;
                    case 71:
                        if (Wait(0.2f)) return;
                        Log($"focus at +0.25s: {EventSystem.current?.currentSelectedGameObject?.name}");
                        Next(72); break;
                    case 72:
                        if (Wait(0.4f)) return;
                        Log($"after pressing a map: ui map = {Patches.MapUi?.runConfig?.mapData?.name}, focus on {EventSystem.current?.currentSelectedGameObject?.name} (confirm = {Patches.MapUi?.btnConfirm?.gameObject.name})");
                        {
                            var ui = Patches.MapUi;
                            Log($"before confirm: my state = {Duel.MyState} (must not be ready yet)");
                            var confirm = ui?.btnConfirm?.GetButton();
                            Log($"confirm button: present={confirm != null} interactable={confirm?.interactable}; first map button interactable={ui?.mapSelectionGroup?.buttons[0]?.GetButton()?.interactable}");
                            confirm?.onClick.Invoke();   // what pressing «Подтвердить» does
                            Log($"after confirm: my state = {Duel.MyState}, status = {Duel.Status}");
                            Log($"map screen: ui map={ui?.runConfig?.mapData?.name} tier={ui?.runConfig?.mapTierIndex} locked={MapLock.Locked}");
                            Patches.StartDuelRun();
                        }
                        Next(8); break;
                    case 8:
                        if (Wait(9)) return;
                        Log($"in run: map={MapController.runConfig?.mapData?.name} kills={Patches.Kills()} hp={Patches.HpPercent()} stage={Patches.Stage()}");
                        Shot("6_hud");
                        Next(9); break;
                    case 9:
                        if (Wait(1)) return;
                        Duel.OnRunEnded(Patches.Kills());
                        Next(10); break;
                    case 10:
                        if (Wait(1.5f)) return;
                        Shot("7_out");
                        Next(11); break;
                    case 11:
                        if (Wait(1.5f)) return;
                        Duel.Leave(); Log("done, quitting"); Quit(); break;
                }
            }
            catch (Exception ex) { Plugin.Log.LogError("[SelfTest] " + ex); Quit(); }
        }

        static void Quit() { _step = -1; Application.Quit(); }

        static string SquadFile()
        {
            var dir = Path.Combine(Paths.PluginPath, "BonkSquad");
            return File.Exists(Path.Combine(dir, "BonkSquad.dll")) ? "BonkSquad.dll (on)" : File.Exists(Path.Combine(dir, "BonkSquad.dll.disabled")) ? "BonkSquad.dll.disabled (off)" : "missing";
        }
    }
}
