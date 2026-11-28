using System;
using System.Collections.Generic;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BonkDuel
{
    /// <summary>
    /// Duel rules: some items/tomes are banished for every duel run, and score upload to the
    /// leaderboards is always off (forced in the config and locked in the settings window).
    /// </summary>
    [HarmonyPatch]
    internal static class Rules
    {
        public static readonly EItem[] BannedItems = { EItem.EchoShard, EItem.ShatteredWisdom, EItem.TimeBracelet };
        public static readonly ETome[] BannedTomes = { ETome.Xp };
        const string UploadSetting = "upload_score_to_leaderboard";

        static bool DuelRun => Duel.InLobby && Duel.MyState == "run";

        // ---------------------------------------------------------------- banned items
        [HarmonyPatch(typeof(RunUnlockables), nameof(RunUnlockables.OnNewRunStarted)), HarmonyPostfix]
        static void AfterNewRun()
        {
            if (!Safe.Run("AfterNewRun", () => DuelRun, false)) return;
            try { BanishAll(); } catch (Exception ex) { Plugin.Log.LogError("Duel bans: " + ex); }
        }

        public static void BanishAll()
        {
            var dm = DataManager.Instance;
            if (dm == null) return;
            var names = new List<string>();
            foreach (var e in BannedItems)
            {
                var item = dm.GetItem(e);
                if (item == null) continue;
                RunUnlockables.BanishItem(item);
                names.Add(e.ToString());
            }
            foreach (var t in BannedTomes)
            {
                var tome = dm.GetTome(t);
                if (tome == null) continue;
                RunUnlockables.BanishUpgradable(tome);
                names.Add("Tome" + t);
            }
            Plugin.Log.LogInfo($"Duel: banished {string.Join(", ", names)}; banished items now {RunUnlockables.banishedItems?.Count}, upgradables {RunUnlockables.banishedUpgradables?.Count}");
        }

        static bool IsBanned(ItemData d)
        {
            if (d == null) return false;
            foreach (var e in BannedItems) if (d.eItem == e) return true;
            return false;
        }

        // safety net: if any random roll still lands on a banned item, roll again
        [HarmonyPatch(typeof(ItemUtility), nameof(ItemUtility.GetRandomItem)), HarmonyPostfix]
        static void AfterRandomItem(float luck, ref ItemData __result)
        {
            try { if (!DuelRun) return; for (int i = 0; i < 20 && IsBanned(__result); i++) __result = ItemUtility.GetRandomItem(luck); }
            catch (Exception ex) { Safe.Fail("AfterRandomItem", ex); }
        }

        [HarmonyPatch(typeof(ItemUtility), nameof(ItemUtility.GetRandomChestItem)), HarmonyPostfix]
        static void AfterRandomChestItem(EChest chestType, float luck, ref ItemData __result)
        {
            try { if (!DuelRun) return; for (int i = 0; i < 20 && IsBanned(__result); i++) __result = ItemUtility.GetRandomChestItem(chestType, luck); }
            catch (Exception ex) { Safe.Fail("AfterRandomChestItem", ex); }
        }

        [HarmonyPatch(typeof(ItemUtility), nameof(ItemUtility.GetRandomItemFromRarity)), HarmonyPostfix]
        static void AfterRandomRarity(EItemRarity rarity, ref ItemData __result)
        {
            try { if (!DuelRun) return; for (int i = 0; i < 20 && IsBanned(__result); i++) __result = ItemUtility.GetRandomItemFromRarity(rarity); }
            catch (Exception ex) { Safe.Fail("AfterRandomRarity", ex); }
        }

        // ---------------------------------------------------------------- leaderboard upload: always off
        public static void ForceNoUpload()
        {
            try
            {
                var cfg = SaveManager.Instance?.config?.cfGameSettings;
                if (cfg != null && cfg.upload_score_to_leaderboard != 0)
                {
                    cfg.upload_score_to_leaderboard = 0;
                    try { SaveManager.Instance.SaveConfig(); } catch { }
                    Plugin.Log.LogInfo("Leaderboard upload switched off");
                }
            }
            catch (Exception ex) { Plugin.Log.LogError("ForceNoUpload: " + ex); }
        }

        // the upload rows, found once when a settings window starts; hot paths only compare pointers
        static readonly HashSet<IntPtr> _uploadRows = new();

        // and again right before a run starts / ends, in case it was switched on somewhere else
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.OnDied)), HarmonyPrefix]
        static void BeforeDied() => ForceNoUpload();

        [HarmonyPatch(typeof(RunUnlockables), nameof(RunUnlockables.OnNewRunStarted)), HarmonyPrefix]
        static void BeforeNewRun() => ForceNoUpload();

        static bool IsUpload(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase s) { try { return s != null && _uploadRows.Contains(s.Pointer); } catch { return false; } }

        [HarmonyPatch(typeof(global::Settings), nameof(global::Settings.Start)), HarmonyPostfix]
        static void AfterSettingsStart(global::Settings __instance)
        {
            try
            {
                ForceNoUpload();
                foreach (var c in __instance.GetComponentsInChildren(Il2CppType.Of<EnumSetting>(), true))
                {
                    var s = c?.TryCast<EnumSetting>();
                    if (s == null) continue;
                    string name = null;
                    try { name = s._settingName; } catch { }
                    if (name != UploadSetting) continue;
                    _uploadRows.Add(s.Pointer);
                    s.value = 0;
                    s.ShowValue();
                    s.Disable("Выключено модом BonkDuel");
                    Plugin.Log.LogInfo("Leaderboard upload setting locked");
                }
            }
            catch (Exception ex) { Plugin.Log.LogError("Lock upload setting: " + ex); }
        }

        [HarmonyPatch(typeof(BetterSetting), nameof(BetterSetting.Enable)), HarmonyPrefix]
        static bool BeforeEnable(BetterSetting __instance) => !IsUpload(__instance);

        [HarmonyPatch(typeof(BetterSetting), nameof(BetterSetting.SaveValue)), HarmonyPrefix]
        static void BeforeSave(BetterSetting __instance)
        {
            try { if (IsUpload(__instance)) __instance.value = 0; } catch (Exception ex) { Safe.Fail("BeforeSave", ex); }
        }

        [HarmonyPatch(typeof(BetterSetting), nameof(BetterSetting.ControllerInputDir)), HarmonyPrefix]
        static bool BeforeInput(BetterSetting __instance) => !IsUpload(__instance);

        [HarmonyPatch(typeof(EnumSetting), nameof(EnumSetting.ControllerInputDir)), HarmonyPrefix]
        static bool BeforeEnumInput(EnumSetting __instance) => !IsUpload(__instance);

        [HarmonyPatch(typeof(EnumSetting), nameof(EnumSetting.UpdateValue), new[] { typeof(int) }), HarmonyPrefix]
        static bool BeforeEnumUpdate(EnumSetting __instance) => !IsUpload(__instance);

        // NOTE: no patch on BetterSetting.OnSetting — Harmony's wrapper for that virtual method throws inside the game
        // (NullReferenceException before our code even runs) and the game then skips applying its settings.
    }
}
