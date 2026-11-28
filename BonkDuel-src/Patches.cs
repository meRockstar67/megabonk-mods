using System;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Managers;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BonkDuel
{
    [HarmonyPatch]
    internal static class Patches
    {
        public static MapSelectionUi MapUi;
        public static bool ApplyConfig;

        // ---- "Start" on the map screen: in a duel it means "I'm ready"; the real start happens on the countdown
        [HarmonyPatch(typeof(MapSelectionUi), nameof(MapSelectionUi.StartMap)), HarmonyPrefix]
        static bool BeforeStartMap(MapSelectionUi __instance) => Safe.Run("BeforeStartMap", () => StartMapGate(__instance), true);

        static bool StartMapGate(MapSelectionUi __instance)
        {
            if (!Duel.InLobby || Duel.StartingNow) return true;
            try { MapUi = __instance; MarkReady(); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
            return false;
        }

        static bool _newMapCalled;

        /// <summary>
        /// Starts the duel run on this PC. The game's own start refuses maps/tiers this player has not unlocked yet
        /// (a fresh install has only the Forest) — then the run is started directly with the host's settings.
        /// </summary>
        public static void StartDuelRun()
        {
            if (MapUi == null)
                foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<MapSelectionUi>()))
                { MapUi = o.TryCast<MapSelectionUi>(); if (MapUi != null) break; }
            Duel.StartingNow = true;
            ApplyConfig = true;
            _newMapCalled = false;
            Duel.OnRunStarted();
            try { MapUi?.StartMap(); }
            catch (Exception ex) { Plugin.Log.LogError("StartMap: " + ex); }
            finally { Duel.StartingNow = false; }
            if (_newMapCalled) return;

            Plugin.Log.LogWarning("Duel: the game did not start the run (map or tier not unlocked here?) — starting it directly");
            try
            {
                ApplyConfig = true;
                var rc = MapUi?.runConfig ?? new RunConfig();
                MapController.StartNewMap(rc);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Direct start failed: " + ex);
                Duel.MyState = "ready";
                Duel.Status = "Не удалось запустить забег — смотри LogOutput.log";
            }
        }

        /// <summary>
        /// "I'm ready". Happens by itself as soon as the map screen opens after the character was confirmed
        /// (map and tier come from the lobby anyway), so nothing has to be pressed there.
        /// </summary>
        public static void MarkReady()
        {
            if (!Duel.InLobby || Duel.LobbyState != "lobby") return;
            if (Duel.MyState != "ready")
            {
                Duel.MyState = "ready";
                Duel.PushMine(0, 100, 0);
                Plugin.Log.LogInfo("Duel: ready");
            }
            Duel.Status = Duel.Opponent == null ? "Ты готов. Ждём соперника в лобби..."
                        : Duel.Opponent.State != "ready" ? $"Ты готов. Ждём, пока {Duel.Opponent.Name} подтвердит выбор карты."
                        : "Оба готовы — старт!";
        }

        // ---- leaving the map screen takes back "ready"
        [HarmonyPatch(typeof(MapSelectionUi), nameof(MapSelectionUi.OnDisable)), HarmonyPostfix]
        static void AfterMapUiClosed()
        {
            try
            {
                if (!Duel.InLobby || Duel.StartingNow || Duel.MyState != "ready" || Duel.LobbyState == "countdown") return;
                Duel.MyState = "lobby";
                Duel.PushMine(0, 100, 0);
                Duel.Status = "Ты вышел из выбора карты — больше не готов.";
            }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }

        // ---- force the host's map / tier / challenge / seed on both players
        [HarmonyPatch(typeof(MapController), nameof(MapController.StartNewMap)), HarmonyPrefix]
        static void BeforeStartNewMap(RunConfig newRunConfig) => Safe.Run("BeforeStartNewMap", () => ApplyDuelConfig(newRunConfig));

        static void ApplyDuelConfig(RunConfig newRunConfig)
        {
            _newMapCalled = true;
            if (!ApplyConfig || !Duel.InLobby || newRunConfig == null) return;
            ApplyConfig = false;
            try
            {
                var map = FindAsset<MapData>(Steam.GetData(Duel.Lobby, "map"));
                var stage = FindAsset<StageData>(Steam.GetData(Duel.Lobby, "stage"));
                var challenge = FindAsset<ChallengeData>(Steam.GetData(Duel.Lobby, "challenge"));
                if (map != null) newRunConfig.mapData = map;
                if (stage != null) newRunConfig.stageData = stage;
                newRunConfig.challenge = challenge;
                if (int.TryParse(Steam.GetData(Duel.Lobby, "tier"), out var tier)) newRunConfig.mapTierIndex = tier;
                var first = MapLock.StageFor(newRunConfig.mapData?.name, newRunConfig.mapTierIndex);
                if (first != null) newRunConfig.stageData = first;
                if (int.TryParse(Steam.GetData(Duel.Lobby, "seed"), out var seed))
                {
                    UnityEngine.Random.InitState(seed);
                    Utility.MyRandom.random = new ConsistentRandom(seed);
                }
                Plugin.Log.LogInfo($"Duel config applied: map={newRunConfig.mapData?.name} stage={newRunConfig.stageData?.name} tier={newRunConfig.mapTierIndex} challenge={newRunConfig.challenge?.name} seed={seed}");
            }
            catch (Exception ex) { Plugin.Log.LogError("Duel config: " + ex); }
        }

        // ---- the map generator picks its own seed; give it the duel seed (different per stage, same for both players)
        static int StageSeed()
        {
            if (!Duel.InLobby || Duel.MyState != "run") return 0;
            if (!int.TryParse(Steam.GetData(Duel.Lobby, "seed"), out var seed)) return 0;
            int stage = 0;
            try { stage = MapController.GetStageIndex(); } catch { }
            return unchecked(seed + stage * 7919);
        }

        [HarmonyPatch(typeof(MapGenerationController), nameof(MapGenerationController.Awake)), HarmonyPostfix]
        static void AfterGeneratorAwake(MapGenerationController __instance)
        {
            try
            {
                int s = StageSeed();
                Plugin.Log.LogInfo($"Generator awake: game seed {MapGenerationController.mapSeed}, duel seed {s}, state {Duel.MyState}");
                if (s == 0) return;
                MapGenerationController.mapSeed = s;
                UnityEngine.Random.InitState(s);
                Utility.MyRandom.random = new ConsistentRandom(s);
                Plugin.Log.LogInfo($"Duel map seed {s}");
            }
            catch (Exception ex) { Plugin.Log.LogError("Duel seed: " + ex); }
        }

        // Objects are placed over several frames while other systems also draw random numbers,
        // so every placement step gets its own fixed seed.
        static int _reseeds;
        static void Reseed(int salt) => Safe.Run("Reseed" + salt, () =>
        {
            int s = StageSeed();
            if (s == 0) return;
            int v = unchecked(s * 31 + salt * 1009 + _reseeds++ * 17);
            UnityEngine.Random.InitState(v);
            Utility.MyRandom.random = new ConsistentRandom(v);
        });

        [HarmonyPatch(typeof(ProceduralTileGeneration), nameof(ProceduralTileGeneration.Generate)), HarmonyPrefix]
        static void P1() { _reseeds = 0; Reseed(1); }
        [HarmonyPatch(typeof(GenerateTileObjects), nameof(GenerateTileObjects.Generate)), HarmonyPrefix]
        static void P2() => Reseed(2);
        [HarmonyPatch(typeof(RandomObjectPlacer), nameof(RandomObjectPlacer.GenerateInteractables)), HarmonyPrefix]
        static void P3() => Reseed(3);
        [HarmonyPatch(typeof(RandomObjectPlacer), nameof(RandomObjectPlacer.RandomObjectSpawner)), HarmonyPrefix]
        static void P4() => Reseed(4);
        [HarmonyPatch(typeof(SpawnInteractables), nameof(SpawnInteractables.SpawnChests)), HarmonyPrefix]
        static void P5() => Reseed(5);
        [HarmonyPatch(typeof(SpawnInteractables), nameof(SpawnInteractables.SpawnShrines)), HarmonyPrefix]
        static void P6() => Reseed(6);
        [HarmonyPatch(typeof(SpawnInteractables), nameof(SpawnInteractables.SpawnOther)), HarmonyPrefix]
        static void P7() => Reseed(7);
        [HarmonyPatch(typeof(SpawnInteractables), nameof(SpawnInteractables.SpawnShit)), HarmonyPrefix]
        static void P8() => Reseed(8);
        [HarmonyPatch(typeof(SpawnInteractables), nameof(SpawnInteractables.SpawnRails)), HarmonyPrefix]
        static void P9() => Reseed(9);

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.OnDied)), HarmonyPostfix]
        static void AfterDied()
        {
            try { if (Duel.InLobby) Duel.OnRunEnded(Kills()); }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }

        [HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Start)), HarmonyPostfix]
        static void AfterMainMenu(MainMenu __instance)
        {
            try
            {
                if (Duel.InLobby && Duel.MyState == "run") Duel.OnRunEnded(LastKills);   // quit to menu = out
                MapUi = null; MapLock.Forget();
                Rules.ForceNoUpload();
                MenuButton.Add(__instance);
                DuelWindow.Build(__instance);
                Overlay.Build(__instance);
            }
            catch (Exception ex) { Plugin.Log.LogError("Duel menu: " + ex); }
        }

        public static int LastKills;

        public static int Kills()
        {
            try { LastKills = RunStats.GetStat(EMyStat.kills); } catch { }
            return LastKills;
        }

        public static int HpPercent()
        {
            try
            {
                var h = GameManager.Instance?.GetPlayerInventory()?.playerHealth;
                if (h == null || h.maxHp <= 0) return 0;
                return Mathf.Clamp(Mathf.RoundToInt(100f * h.hp / h.maxHp), 0, 100);
            }
            catch { return 0; }
        }

        public static int Stage()
        {
            try { return MapController.GetStageIndex() + 1; } catch { return 0; }
        }

        static T FindAsset<T>(string name) where T : Object
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>()))
                if (o != null && o.name == name) return o.TryCast<T>();
            return null;
        }
    }
}
