// Upgrade materials that start at a given level, and battle idols, for PotatoFighter's weapons (2026-11-20).
// The game asks for the same materials on every upgrade (Piece.Requirement.GetAmount: the craft amount, then the
// per-level amount x1, x2 and x4 for levels 2, 3 and 4). The user's weapons get harder to upgrade later on: Rage of
// Hanaq needs Ashlands materials for level 4, the frost weapons far-north materials from level 3 (the user, 2026-11-20:
// "lvl 3 is a good space to start making it harder to upgrade. and yes, include the need for an idol").
// A requirement added here counts 0 below its level and per-level x (level - from + 1) from it on.
// Battle idols (UpgraderNWeapon) are the game's own: asked for at the craft, with the amounts of the game recipe given.
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Managers;

namespace PotatoFighter
{
    internal static class LevelRequirements
    {
        private sealed class Later { public string Item, Resource; public int From, PerLevel; }
        private sealed class IdolNeed { public string Item, Idol, LikeRecipeOf; }

        private static readonly List<Later> laters = new List<Later>();
        private static readonly List<IdolNeed> idols = new List<IdolNeed>();
        // The game's requirement objects made from the lists above, with the level they start at.
        private static readonly Dictionary<Piece.Requirement, Later> made = new Dictionary<Piece.Requirement, Later>();
        private static bool hooked;

        internal static void FromLevel(string item, string resource, int from, int perLevel)
        {
            laters.Add(new Later { Item = item, Resource = resource, From = from, PerLevel = perLevel });
            Hook();
        }

        internal static void AddIdol(string item, string idol, string likeRecipeOf)
        {
            idols.Add(new IdolNeed { Item = item, Idol = idol, LikeRecipeOf = likeRecipeOf });
            Hook();
        }

        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            ItemManager.OnItemsRegistered += Apply;   // each time the item database is built, after every mod's items are in
        }

        private static void Apply()
        {
            var db = ObjectDB.instance;
            if (!db) return;
            foreach (var l in laters)
            {
                try
                {
                    var recipe = db.m_recipes.Find(r => r && r.m_item && r.m_item.name == l.Item);
                    var res = db.GetItemPrefab(l.Resource)?.GetComponent<ItemDrop>();
                    if (!recipe || !res) { Plugin.Log.LogWarning($"{l.Item}: no recipe or no {l.Resource} in this game, so no level {l.From} material"); continue; }
                    if (System.Array.Exists(recipe.m_resources, r => made.ContainsKey(r) && r.m_resItem == res)) continue;
                    var req = new Piece.Requirement { m_resItem = res, m_amount = 0, m_amountPerLevel = l.PerLevel, m_recover = true };
                    made[req] = l;
                    recipe.m_resources = new List<Piece.Requirement>(recipe.m_resources) { req }.ToArray();
                    if (Plugin.TestBuild || Creatures.Diagnostics) Plugin.Log.LogInfo($"{l.Item}: {l.Resource} from level {l.From}, {l.PerLevel} for that level and {l.PerLevel} more each level after");
                }
                catch (System.Exception e) { Plugin.Log.LogWarning($"{l.Item}: the level {l.From} material {l.Resource} couldn't be added: {e.Message}"); }
            }
            foreach (var i in idols)
            {
                try
                {
                    var recipe = db.m_recipes.Find(r => r && r.m_item && r.m_item.name == i.Item);
                    if (!recipe || System.Array.Exists(recipe.m_resources, r => r.m_upgraderResource)) continue;
                    var idol = db.GetItemPrefab(i.Idol)?.GetComponent<ItemDrop>();
                    if (!idol) { Plugin.Log.LogInfo($"No battle idol {i.Idol} in this game: {i.Item} upgrades without one."); continue; }
                    var reference = db.m_recipes.Find(r => r && r.m_item && r.m_item.name == i.LikeRecipeOf);
                    var like = reference ? System.Array.Find(reference.m_resources, r => r.m_upgraderResource) : null;
                    recipe.m_resources = new List<Piece.Requirement>(recipe.m_resources)
                    {
                        new Piece.Requirement { m_resItem = idol, m_amount = like?.m_amount ?? 1, m_amountPerLevel = like?.m_amountPerLevel ?? 0, m_recover = like?.m_recover ?? false, m_upgraderResource = true }
                    }.ToArray();
                    Plugin.Log.LogInfo($"{i.Item}: battle idol {i.Idol} x{like?.m_amount ?? 1} (+{like?.m_amountPerLevel ?? 0} a level, {(like != null ? "as " + i.LikeRecipeOf : "no " + i.LikeRecipeOf + " recipe to copy")}).");
                }
                catch (System.Exception e) { Plugin.Log.LogWarning($"{i.Item}: the battle idol couldn't be added: {e.Message}"); }
            }
        }

        // The game's count for one requirement at a quality level: ours count 0 below their level.
        [HarmonyPatch(typeof(Piece.Requirement), nameof(Piece.Requirement.GetAmount))]
        private static class Amount
        {
            private static void Postfix(Piece.Requirement __instance, int qualityLevel, ref int __result)
            {
                if (made.Count == 0 || !made.TryGetValue(__instance, out var l)) return;
                __result = qualityLevel < l.From ? 0 : (qualityLevel - l.From + 1) * l.PerLevel;
            }
        }
    }
}
