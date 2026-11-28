using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;

namespace BonkDuel
{
    /// <summary>
    /// Duel record on this PC: wins / losses / draws in total and against each opponent.
    /// Kept in BepInEx/config/BonkDuel_stats.txt, one line per opponent: steamId|name|wins|losses|draws.
    /// </summary>
    internal static class Stats
    {
        public class Record_ { public ulong Id; public string Name = ""; public int W, L, D; }

        static Dictionary<ulong, Record_> _all;
        static string FilePath => Path.Combine(Paths.ConfigPath, "BonkDuel_stats.txt");

        static Dictionary<ulong, Record_> All
        {
            get
            {
                if (_all != null) return _all;
                _all = new Dictionary<ulong, Record_>();
                try
                {
                    if (File.Exists(FilePath))
                        foreach (var line in File.ReadAllLines(FilePath))
                        {
                            var p = line.Split('|');
                            if (p.Length < 5 || !ulong.TryParse(p[0], out var id)) continue;
                            _all[id] = new Record_ { Id = id, Name = p[1], W = I(p[2]), L = I(p[3]), D = I(p[4]) };
                        }
                }
                catch (Exception ex) { Plugin.Log.LogError("Stats load: " + ex); }
                return _all;
            }
        }

        public static void Record(ulong opponent, string name, Outcome o)
        {
            if (o == Outcome.Pending) return;
            try
            {
                if (!All.TryGetValue(opponent, out var r)) All[opponent] = r = new Record_ { Id = opponent };
                if (!string.IsNullOrEmpty(name)) r.Name = name.Replace("|", "/");
                if (o == Outcome.Won) r.W++; else if (o == Outcome.Lost) r.L++; else r.D++;
                File.WriteAllLines(FilePath, All.Values.Select(x =>
                    string.Join("|", x.Id.ToString(CultureInfo.InvariantCulture), x.Name, x.W, x.L, x.D)));
                Plugin.Log.LogInfo($"Stats: vs {r.Name} {r.W}-{r.L}-{r.D}, total {Wins}-{Losses}-{Draws}");
            }
            catch (Exception ex) { Plugin.Log.LogError("Stats save: " + ex); }
        }

        public static int Wins => All.Values.Sum(r => r.W);
        public static int Losses => All.Values.Sum(r => r.L);
        public static int Draws => All.Values.Sum(r => r.D);
        public static int Games => Wins + Losses + Draws;

        public static Record_ Against(ulong id) => All.TryGetValue(id, out var r) ? r : null;
        public static IEnumerable<Record_> TopOpponents(int n) => All.Values.OrderByDescending(r => r.W + r.L + r.D).Take(n);

        /// <summary>"5–3" (+ draws if any) for one opponent.</summary>
        public static string Score(Record_ r) => r == null ? "0–0" : $"{r.W}–{r.L}" + (r.D > 0 ? $" ({r.D} н.)" : "");

        public static string WinRate => Games == 0 ? "—" : $"{Math.Round(100.0 * Wins / Games)}%";

        static int I(string s) => int.TryParse(s, out var v) ? v : 0;
    }
}
