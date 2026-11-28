using System;
using System.Collections.Generic;

namespace BonkDuel
{
    /// <summary>
    /// Every patch on a game method goes through here: an error in the mod must never break the game's own method
    /// (an exception inside a patch makes the game skip it). The first few errors per place are logged with a stack.
    /// </summary>
    internal static class Safe
    {
        static readonly Dictionary<string, int> _count = new();

        public static void Fail(string where, Exception ex)
        {
            _count.TryGetValue(where, out var n);
            _count[where] = ++n;
            if (n <= 3) Plugin.Log.LogError($"[{where}] {ex}");
            else if (n == 4) Plugin.Log.LogError($"[{where}] keeps failing, further errors hidden");
        }

        public static void Run(string where, Action a)
        {
            try { a(); } catch (Exception ex) { Fail(where, ex); }
        }

        public static bool Run(string where, Func<bool> f, bool onError)
        {
            try { return f(); } catch (Exception ex) { Fail(where, ex); return onError; }
        }
    }
}
