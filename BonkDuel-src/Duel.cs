using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BonkDuel
{
    internal enum Outcome { Pending, Won, Lost, Draw }

    /// <summary>A player as seen through lobby member data.</summary>
    internal class Duelist
    {
        public ulong Id;
        public string Name;
        public string State;   // lobby | ready | run | out
        public int Kills;
        public int Hp;         // percent
        public int Stage;
        public long OutAt;     // ms of server time when the run ended (death or quit)
        public bool Alive => State == "run";
        public bool Out => State == "out";
    }

    /// <summary>
    /// Duel state machine. All shared state lives in Steam lobby data, so both players compute the same result.
    /// Lobby keys:  bonkduel=1, ver, state (lobby|countdown|run), map, stage, tier, challenge, seed, start
    /// Member keys: st (lobby|ready|run|out), k (kills), hp, sg (stage), out (ms)
    /// </summary>
    internal static class Duel
    {
        public const string Key = "bonkduel";
        public const string Version = "1";
        public const int CountdownSeconds = 5;

        public static ulong Lobby;
        public static bool InLobby => Lobby != 0;
        public static bool IsHost => InLobby && Steam.Owner(Lobby) == Steam.Me;
        public static string Status = "";

        // local run state
        public static string MyState = "lobby";
        public static long MyOutAt;
        public static Outcome Result = Outcome.Pending;
        public static string ResultReason = "";
        static ulong _opponentSeen;
        public static bool StartingNow;   // set while we call StartMap ourselves

        public static List<ulong> Found = new();
        public static bool Searching;

        // ---------- lobby lifecycle
        static bool SteamOk()
        {
            if (Steam.Ready) return true;
            Status = "Steam не подключён. Запусти игру через Steam.";
            return false;
        }

        public static void Create()
        {
            if (!SteamOk()) return;
            Status = "Создаю лобби...";
            Steam.CreateLobby(id =>
            {
                if (id == 0) { Status = "Не удалось создать лобби"; return; }
                Lobby = id;
                Steam.SetData(id, Key, "1");
                Steam.SetData(id, "ver", Version);
                Steam.SetData(id, "host", Steam.Name(Steam.Me));
                Steam.SetData(id, "state", "lobby");
                MapLock.SetDefaults();
                ResetLocal();
                Status = "Лобби создано. Ждём соперника.";
                Plugin.Log.LogInfo($"Duel lobby created {id}");
            });
        }

        public static void Search()
        {
            if (!SteamOk()) return;
            Searching = true; Status = "Ищу дуэли...";
            Steam.FindLobbies(Key, "1", list =>
            {
                Searching = false;
                Found = list.Where(l => Steam.GetData(l, "ver") == Version && Steam.GetData(l, "state") == "lobby").ToList();
                Status = Found.Count == 0 ? "Открытых дуэлей нет" : $"Найдено дуэлей: {Found.Count}";
            });
        }

        public static void Join(ulong lobby)
        {
            if (!SteamOk()) return;
            Status = "Подключаюсь...";
            Steam.JoinLobby(lobby, ok =>
            {
                if (!ok) { Status = "Не удалось войти (лобби полное или закрыто)"; return; }
                Lobby = lobby;
                ResetLocal();
                Status = "Ты в лобби дуэли.";
                Plugin.Log.LogInfo($"Joined duel lobby {lobby}");
            });
        }

        public static void Leave()
        {
            if (InLobby) Steam.Leave(Lobby);
            MapLock.Unlock();
            Lobby = 0; ResetLocal(); Status = "";
        }

        static void ResetLocal()
        {
            MyState = "lobby"; MyOutAt = 0; Result = Outcome.Pending; ResultReason = ""; _opponentSeen = 0;
            PushMine(0, 100, 0);
        }

        // ---------- members
        public static Duelist Read(ulong id) => new Duelist
        {
            Id = id,
            Name = Steam.Name(id),
            State = Steam.GetMember(Lobby, id, "st") is { Length: > 0 } s ? s : "lobby",
            Kills = Int(Steam.GetMember(Lobby, id, "k")),
            Hp = Int(Steam.GetMember(Lobby, id, "hp"), 100),
            Stage = Int(Steam.GetMember(Lobby, id, "sg")),
            OutAt = Long(Steam.GetMember(Lobby, id, "out")),
        };

        public static Duelist Me => InLobby ? Read(Steam.Me) : null;
        public static Duelist Opponent
        {
            get
            {
                if (!InLobby) return null;
                var op = Steam.Members(Lobby).FirstOrDefault(m => m != Steam.Me);
                return op == 0 ? null : Read(op);
            }
        }

        public static void PushMine(int kills, int hp, int stage)
        {
            if (!InLobby) return;
            Steam.SetMine(Lobby, "st", MyState);
            Steam.SetMine(Lobby, "k", kills.ToString(CultureInfo.InvariantCulture));
            Steam.SetMine(Lobby, "hp", hp.ToString(CultureInfo.InvariantCulture));
            Steam.SetMine(Lobby, "sg", stage.ToString(CultureInfo.InvariantCulture));
            Steam.SetMine(Lobby, "out", MyOutAt.ToString(CultureInfo.InvariantCulture));
        }

        public static string LobbyState => InLobby ? Steam.GetData(Lobby, "state") : "";
        public static long StartAt => Long(Steam.GetData(Lobby, "start"));

        // ---------- start
        /// <summary>Host: both are ready on the map screen -> publish the run and a start time.</summary>
        public static void HostPublishStart(string map, string stage, int tier, string challenge)
        {
            var seed = new Random().Next(1, int.MaxValue);
            Steam.SetData(Lobby, "map", map);
            Steam.SetData(Lobby, "stage", stage ?? "");
            Steam.SetData(Lobby, "tier", tier.ToString(CultureInfo.InvariantCulture));
            Steam.SetData(Lobby, "challenge", challenge ?? "");
            Steam.SetData(Lobby, "seed", seed.ToString(CultureInfo.InvariantCulture));
            Steam.SetData(Lobby, "start", (Steam.ServerTime + CountdownSeconds).ToString(CultureInfo.InvariantCulture));
            Steam.SetData(Lobby, "state", "countdown");
            Steam.SetJoinable(Lobby, false);
            Plugin.Log.LogInfo($"Duel start published: map={map} stage={stage} tier={tier} challenge={challenge} seed={seed}");
        }

        public static void OnRunStarted()
        {
            MyState = "run"; MyOutAt = 0; Result = Outcome.Pending; ResultReason = "";
            var opNow = Opponent;
            _opponentSeen = opNow?.Id ?? 0;
            _opponentName = opNow?.Name ?? "";
            if (IsHost) Steam.SetData(Lobby, "state", "run");
        }

        public static void OnRunEnded(int kills)
        {
            if (MyState != "run") return;
            MyState = "out";
            MyOutAt = (long)Steam.ServerTime * 1000 + DateTime.UtcNow.Millisecond;
            PushMine(kills, 0, 0);
            Plugin.Log.LogInfo($"Duel: my run ended with {kills} kills");
        }

        /// <summary>Host: back to lobby after a finished duel so a rematch can start.</summary>
        public static void BackToLobby()
        {
            MyState = "lobby"; MyOutAt = 0; Result = Outcome.Pending; ResultReason = "";
            PushMine(0, 100, 0);
            if (IsHost) { Steam.SetData(Lobby, "state", "lobby"); Steam.SetJoinable(Lobby, true); }
        }

        // ---------- the rule: whoever dies locks their kills; the survivor wins by beating that number
        public static void Judge()
        {
            if (Result != Outcome.Pending || MyState == "lobby" || MyState == "ready") return;
            var me = Me; var op = Opponent;
            if (op == null || (_opponentSeen != 0 && op.Id != _opponentSeen))
            {
                if (_opponentSeen != 0) Finish(Outcome.Won, "Соперник вышел из дуэли");
                return;
            }
            if (op.State == "lobby" || op.State == "ready") return;   // opponent has not started yet

            if (me.Out && op.Out)
            {
                bool meFirst = me.OutAt <= op.OutAt;
                var first = meFirst ? me : op; var later = meFirst ? op : me;
                if (later.Kills > first.Kills) Set(later == me, $"{later.Name} обогнал: {later.Kills} > {first.Kills}");
                else if (later.Kills == first.Kills) Finish(Outcome.Draw, $"Ничья: {me.Kills} = {op.Kills}");
                else Set(first == me, $"{later.Name} не догнал: {later.Kills} < {first.Kills}");
            }
            else if (op.Out && me.Alive && me.Kills > op.Kills) Set(true, $"Ты обогнал соперника: {me.Kills} > {op.Kills}");
            else if (me.Out && op.Alive && op.Kills > me.Kills) Set(false, $"{op.Name} обогнал тебя: {op.Kills} > {me.Kills}");
        }

        static void Set(bool iWon, string reason) => Finish(iWon ? Outcome.Won : Outcome.Lost, reason);

        /// <summary>The one place a duel gets its result — also writes it to the stats (once per duel).</summary>
        static void Finish(Outcome o, string reason)
        {
            if (Result != Outcome.Pending) return;
            Result = o; ResultReason = reason;
            Plugin.Log.LogInfo($"Duel result: {Result} ({reason})");
            Stats.Record(_opponentSeen, _opponentName, o);
        }

        static string _opponentName = "";

        static int Int(string s, int def = 0) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;
        static long Long(string s) => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
}
