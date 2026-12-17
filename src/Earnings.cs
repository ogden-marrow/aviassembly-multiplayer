using HarmonyLib;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    /// <summary>
    /// Counts money the game pays out as income: missions, contracts and fires. Selling parts back, undoing an
    /// edit or buying a plane also move money, but those are the player's own budget and are not shared.
    /// </summary>
    public static class Earnings
    {
        static float pending;
        static int depth;

        public static void Patch()
        {
            var harmony = new Harmony("aviassembly.multiplayer");
            foreach (var (type, method) in new[] { ("Quest", "CheckForCompletion"), ("Contract", "CompleteContract"), ("Fire", "Extinguish") })
            {
                var target = AccessTools.Method(AccessTools.TypeByName(type), method);
                if (target == null) { Plugin.Log.LogWarning($"Cannot watch {type}.{method}: earnings from it will not be shared"); continue; }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(Earnings), nameof(Before)), postfix: new HarmonyMethod(typeof(Earnings), nameof(After)));
            }
        }

        static float Money => Singleton<MoneyManager>.Instance != null ? Singleton<MoneyManager>.Instance.money : 0f;

        // A mission made of several deliveries completes its parts from inside itself: count the outermost call only.
        static void Before(out float __state) { __state = Money; depth++; }

        static void After(float __state)
        {
            if (--depth > 0) return;
            depth = 0;
            float gained = Money - __state;
            if (gained > 0f) pending += gained;
        }

        /// <summary>Income since the last call.</summary>
        public static float Take() { float e = pending; pending = 0f; return e; }

        public static void Clear() { pending = 0f; depth = 0; }
    }
}
