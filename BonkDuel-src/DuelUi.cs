using System;
using UnityEngine;

namespace BonkDuel
{
    /// <summary>Per-frame driver: Steam polling, score sync, start logic, and the in-game duel window / overlay.</summary>
    public class DuelUi : MonoBehaviour
    {
        public DuelUi(IntPtr ptr) : base(ptr) { }

        float _nextPush, _nextHostCheck, _nextLockCheck, _nextStartTry;

        void Update()
        {
            try
            {
                Steam.Poll();
                if (SelfTest.On) SelfTest.Tick();
                DuelWindow.Tick();
                MapLock.TickFocus();
                Overlay.Tick();
                if (!Duel.InLobby) { if (MapLock.Locked) MapLock.Unlock(); return; }

                if (Duel.MyState == "run" && Time.unscaledTime >= _nextPush)
                {
                    _nextPush = Time.unscaledTime + 0.5f;
                    Duel.PushMine(Patches.Kills(), Patches.HpPercent(), Patches.Stage());
                }
                if (Duel.MyState == "run" || Duel.MyState == "out") Duel.Judge();

                // host: start as soon as both are ready, whoever pressed first
                if (Duel.IsHost && Duel.LobbyState == "lobby" && Duel.MyState == "ready" && Patches.MapUi != null
                    && Time.unscaledTime >= _nextHostCheck)
                {
                    _nextHostCheck = Time.unscaledTime + 0.5f;
                    var op = Duel.Opponent;
                    if (op != null && op.State == "ready")
                    {
                        Duel.HostPublishStart(MapLock.LobbyMap, "", MapLock.LobbyTier, "");
                        Duel.Status = "Старт!";
                    }
                }

                // keep the game's map screen showing (and locked to) the host's choice;
                // reaching that screen (= character confirmed) makes you ready, no second confirm needed
                if (Patches.MapUi != null && Duel.MyState != "run" && Time.unscaledTime >= _nextLockCheck)
                {
                    _nextLockCheck = Time.unscaledTime + 0.3f;
                    MapLock.Refresh(Patches.MapUi);
                }

                // synchronized start
                // (retried every 3 s if this PC did not get into the run)
                if (Duel.LobbyState == "countdown" && Duel.MyState == "ready" && Steam.ServerTime >= Duel.StartAt
                    && Time.unscaledTime >= _nextStartTry)
                {
                    _nextStartTry = Time.unscaledTime + 3f;
                    Plugin.Log.LogInfo($"Duel: countdown over, starting (mapUi={(Patches.MapUi != null)}, active={Patches.MapUi?.gameObject.activeInHierarchy})");
                    Patches.StartDuelRun();
                }
            }
            catch (Exception ex) { Plugin.Log.LogError(ex); }
        }
    }
}
