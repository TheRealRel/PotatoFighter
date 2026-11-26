// PotatoFighter - weapon damage by level follows the upgrade materials (1.2.0 rc4). The user, 2026-11-26: "make sure the
// upgrades increase the damage properly for the required materials. i.e. the Rage- it starts in Swamp, but requried Ashlands
// to be fully upgraded." Spec docs/claude/potatofighter-level-damage-spec.md (the user: "Yes, build rc4").
// The game works a weapon's damage out from its level each time it's needed (ItemData.GetDamage: base + per level x (level
// - 1)), for the tooltip and for every hit and throw. A level that costs a later biome's materials multiplies all of it, so
// by level 4 the weapon fights like that biome's weapons (read from the game's files: Ashlands spears pierce 135, Deep North
// axes and one-handers 170-176): Rage of Hanaq (Ashlands flametal at level 4) x1.5 at 4; the Kraken Axe and Thrym's Pair
// (Deep North gold and frostwood at levels 3 and 4) x1.25 at 3 and x1.5 at 4. The Kraken's ice burst and Rage's flame jet,
// which work their damage out themselves, use Factor too.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    internal static class LevelDamage
    {
        // By item name; the index is the level (0 unused).
        private static readonly Dictionary<string, float[]> Factors = new Dictionary<string, float[]>
        {
            { "$item_potato_rage_of_hanaq", new[] { 1f, 1f, 1f, 1f, 1.5f } },
            { "$item_potato_kraken_axe", new[] { 1f, 1f, 1f, 1.25f, 1.5f } },
            { "$item_potato_thryms_pair", new[] { 1f, 1f, 1f, 1.25f, 1.5f } },
        };

        internal static float Factor(ItemDrop.ItemData item, int quality)
        {
            if (item?.m_shared == null || !Factors.TryGetValue(item.m_shared.m_name, out var f)) return 1f;
            return f[Mathf.Clamp(quality, 0, f.Length - 1)];
        }

        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetDamage), typeof(int), typeof(float))]
        internal static class ByLevel
        {
            private static void Postfix(ItemDrop.ItemData __instance, int quality, ref HitData.DamageTypes __result)
            {
                float f = Factor(__instance, quality);
                if (f != 1f) __result.Modify(f);
            }
        }
    }
}
