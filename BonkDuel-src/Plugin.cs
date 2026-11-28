using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace BonkDuel
{
    [BepInPlugin("local.BonkDuel", "BonkDuel", "0.4.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource Log;
        static ConfigEntry<float> _x, _y;
        static ConfigEntry<bool> _collapsed;
        internal static ConfigEntry<string> HudPosition;

        public override void Load()
        {
            Log = base.Log;
            _x = Config.Bind("Window", "X", -1f, "Позиция окна дуэли (сохраняется сама).");
            _y = Config.Bind("Window", "Y", -1f, "Позиция окна дуэли (сохраняется сама).");
            _collapsed = Config.Bind("Window", "Collapsed", false, "Окно дуэли свёрнуто.");
            HudPosition = Config.Bind("Hud", "Position", "Bottom", "Где показывать счёт дуэли в забеге: Bottom, Right, Left, Top. Меняется и в окне дуэли.");
            AddComponent<DuelUi>();
            var h = new HarmonyLib.Harmony("local.BonkDuel");
            h.PatchAll(typeof(Patches));
            h.PatchAll(typeof(MapLock));
            h.PatchAll(typeof(Rules));
            Log.LogInfo("BonkDuel ready");
        }

        internal static Vector2 LoadPanelPos(out bool collapsed)
        {
            collapsed = _collapsed.Value;
            return new Vector2(_x.Value, _y.Value);
        }

        internal static void SavePanelPos(Vector2 p, bool collapsed)
        {
            _x.Value = p.x; _y.Value = p.y; _collapsed.Value = collapsed;
        }
    }
}
