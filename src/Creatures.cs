// PotatoFighter - creature levels (Valheim), written from scratch to replace StarLevelSystem and Creature Level & Loot
// Control with something small. Fresh spawns roll stars by how far behind the world's progress their biome is (the
// biome being worked on stays close to the game's own odds; cleared biomes get more), up to Max stars; some with 2 or
// more stars get one modifier. Stars 1 and 2 keep the game's health (+100% a star) and damage (+50% a star); each star
// past 2 adds +50% health and +25% damage. The game passes a parent's level to its young; loot per star is toned down.
// Steps aside when StarLevelSystem or CLLC is installed.
using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    internal static class Creatures
    {
        internal const string SlsId = "MidnightsFX.StarLevelSystem", CllcId = "org.bepinex.plugins.creaturelevelcontrol";
        internal const bool Diagnostics = true;   // test builds: one log line per roll, re-roll and split, and pf_odds

        // ZDO keys: the modifier (0 none), "rolled" so a creature is never rolled twice, and the roll's version (1.1.0's
        // rolls have none; each wild one gets one new roll with today's odds when it loads).
        internal static readonly int ModKey = "PotatoFighter_Modifier".GetStableHashCode();
        private static readonly int RolledKey = "PotatoFighter_Rolled".GetStableHashCode();
        private static readonly int VersionKey = "PotatoFighter_RollVersion".GetStableHashCode();
        private const int RollVersion = 2;
        private static readonly int BountyKey = "BountyID".GetStableHashCode();   // Epic Loot's bounty creatures
        private const float FreshSeconds = 15f, OwnerWait = 10f;

        internal enum Modifier { None, Armored, Quick, Fierce, Regenerating, Splitting }
        internal static readonly string[] Names = { "", "Armored", "Quick", "Fierce", "Regenerating", "Splitting" };
        private const float ArmoredMaxBaseHealth = 800f;   // big creatures (Lox, Serpent and the like) never get Armored

        internal static readonly AccessTools.FieldRef<Character, ZNetView> View = AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
        private static readonly List<KeyValuePair<Character, float>> waiting = new List<KeyValuePair<Character, float>>();

        internal static bool StandAside => Chainloader.PluginInfos.ContainsKey(SlsId) || Chainloader.PluginInfos.ContainsKey(CllcId);
        internal static bool On => Plugin.CreatureLevels.Value && !StandAside;
        internal static int MaxLevel => 1 + Plugin.CreatureMaxStars.Value;

        internal static ZDO Zdo(Character c) => c ? View(c)?.GetZDO() : null;

        // A creature made on purpose (pf_champion) skips the roll.
        internal static void MarkRolled(Character c)
        {
            var zdo = Zdo(c);
            if (zdo == null) return;
            zdo.Set(RolledKey, true);
            zdo.Set(VersionKey, RollVersion);
        }
        internal static Modifier Get(Character c) => (Modifier)(Zdo(c)?.GetInt(ModKey) ?? 0);
        // For pf_odds: "new" (rolled with today's odds), "1.1.0" (waiting for its one re-roll) or "game" (never rolled).
        internal static string RollOf(Character c) =>
            Zdo(c)?.GetInt(VersionKey) >= RollVersion ? "new" : Zdo(c)?.GetBool(RolledKey) == true ? "1.1.0" : "game";

        // ------------------------------------------------------------------ rolls
        // Character.Awake reads the saved level; spawners set theirs right after Instantiate. Look a frame later.
        [HarmonyPatch(typeof(Character), "Awake")]
        internal static class Loaded
        {
            private static void Postfix(Character __instance)
            {
                if (__instance.IsPlayer() || !__instance.GetComponent<BaseAI>()) return;
                waiting.Add(new KeyValuePair<Character, float>(__instance, Time.time + OwnerWait));
                Champions.Attach(__instance, "loaded");   // already a champion (back in range, or another player's): its look goes on now
            }
        }

        // Called every frame by Ticker. Only the owner sets levels; a creature loaded while someone else owns it waits a
        // few seconds for ownership to come over.
        private static void CheckWaiting()
        {
            for (int i = waiting.Count - 1, done = 0; i >= 0 && done < 20; i--)
            {
                var c = waiting[i].Key;
                var view = c ? View(c) : null;
                if (view == null || !view.IsValid() || !On) { waiting.RemoveAt(i); continue; }
                if (!view.IsOwner())
                {
                    if (Time.time > waiting[i].Value) waiting.RemoveAt(i);
                    continue;
                }
                waiting.RemoveAt(i);
                done++;
                Check(c, view.GetZDO());
            }
        }

        private static void Check(Character c, ZDO zdo)
        {
            if (c.IsTamed() || c.IsBoss() || c.m_faction == Character.Faction.Players || zdo.GetString(BountyKey).Length > 0) return;
            bool rolledBefore = zdo.GetBool(RolledKey);
            if (rolledBefore && zdo.GetInt(VersionKey) >= RollVersion) return;
            var ai = c.GetComponent<BaseAI>();
            int level = c.GetLevel();
            bool fresh = ai && ai.GetTimeSinceSpawned().TotalSeconds < FreshSeconds;
            // Loaded from the save and never rolled by PotatoFighter: left as it is, unless over the cap.
            if (!fresh && !rolledBefore && level <= MaxLevel) return;
            var before = Get(c);
            int rolled = 1 + RollStars(c);
            // A fresh spawn keeps the game's own stars if they're more; a re-roll (1.1.0's roll, or over the cap) is new.
            int now = fresh ? Mathf.Min(Mathf.Max(level, rolled), MaxLevel) : rolled;
            if (now != level) c.SetLevel(now);
            zdo.Set(RolledKey, true);
            zdo.Set(VersionKey, RollVersion);
            if (fresh)
            {
                if (zdo.GetInt(ModKey) == 0) Assign(c, RollModifier(c, now - 1));
                Chances(c, out _, out _, out int mostHere, out _);
                Champions.TryMake(c, mostHere);
            }
            else
            {
                // A re-rolled creature takes a new modifier with the new odds (none below 2 stars).
                zdo.Set(ModKey, 0);
                Assign(c, RollModifier(c, now - 1));
                Apply(c);
            }
            if (Diagnostics)
            {
                Chances(c, out float first, out float next, out int most, out int behind);
                string why = fresh ? "spawned" : rolledBefore ? "re-rolled (1.1.0 roll)" : "over the cap";
                string mods = before == Get(c) ? (Get(c) != Modifier.None ? ", " + Get(c) : "") : $", {(before == Modifier.None ? "no modifier" : before.ToString())} -> {(Get(c) == Modifier.None ? "none" : Get(c).ToString())}";
                Plugin.Log.LogInfo($"[Levels] {Utils.GetPrefabName(c.gameObject)} {why} in {Heightmap.FindBiome(c.transform.position)}: {Stars(level)} -> {Stars(now)}{mods} (behind {behind}, first star {first:P0}, next {next:P0}, most {most}{(CanHaveStars(c) ? "" : ", no stars in vanilla")}, health x{HealthFactor(now):0.##}, damage x{DamageFactor(now - 1):0.##})");
            }
        }

        private static string Stars(int level) => level - 1 == 1 ? "1 star" : $"{level - 1} stars";

        // Stars by progress (the user's choice, 2026-11-08, replacing 1.1.0's table by biome): how many bosses a biome is
        // behind the furthest one beaten decides its odds. The biome being worked on (its boss not beaten) and biomes not
        // reached yet stay close to the game's own 10%; each cleared biome behind gets more. Star chance scales only the
        // first star. Creatures the game never gives stars roll two steps lower (none until two bosses behind).
        // Progress is the world's own boss keys, so everyone on a server shares it.
        private static readonly string[] BiomeBoss = { "defeated_eikthyr", "defeated_gdking", "defeated_bonemass", "defeated_dragon", "defeated_goblinking", "defeated_queen", "defeated_fader", "" };
        // By bosses behind (0 = frontier or not reached, 1, 2, 3 or more): chance of a first star, of each further star,
        // most stars.
        private static readonly float[] FirstStar = { 0.12f, 0.22f, 0.32f, 0.40f };
        private static readonly float[] NextStar = { 0.25f, 0.30f, 0.35f, 0.40f };
        private static readonly int[] MostStars = { 2, 3, 4, 5 };

        // Meadows 0, Black Forest 1, Swamp 2 (and the ocean), Mountain 3, Plains 4, Mistlands 5, Ashlands 6, Deep North 7.
        private static int Tier(Heightmap.Biome biome)
        {
            switch (biome)
            {
                case Heightmap.Biome.Meadows: return 0;
                case Heightmap.Biome.BlackForest: return 1;
                case Heightmap.Biome.Mountain: return 3;
                case Heightmap.Biome.Plains: return 4;
                case Heightmap.Biome.Mistlands: return 5;
                case Heightmap.Biome.AshLands: return 6;
                case Heightmap.Biome.DeepNorth: return 7;
                default: return 2;   // Swamp, Ocean
            }
        }

        private static bool Beaten(string key) => key.Length > 0 && ZoneSystem.instance && ZoneSystem.instance.GetGlobalKey(key);

        // TEST ONLY: pf_progress sets this for the session (-1: the world's own keys), so the odds of cleared biomes can be
        // tried in a world where no boss is beaten, without changing the world.
        internal static int ProgressOverride = -1;

        // How many biomes' bosses are beaten, counted to the furthest one (Meadows 1 after Eikthyr ... 7 after Fader).
        internal static int Progress()
        {
            if (Diagnostics && ProgressOverride >= 0) return ProgressOverride;
            for (int i = BiomeBoss.Length - 1; i >= 0; i--)
                if (Beaten(BiomeBoss[i])) return i + 1;
            return 0;
        }

        // How many bosses behind the progress a biome is (0: the frontier, or not reached yet).
        internal static int Behind(Heightmap.Biome biome) => Mathf.Max(0, Progress() - Tier(biome));

        // The chances and most stars for a creature where it stands; most 0 when it gets none.
        internal static void Chances(Character c, out float first, out float next, out int most, out int behind) =>
            Chances(Heightmap.FindBiome(c.transform.position), CanHaveStars(c), out first, out next, out most, out behind);

        internal static void Chances(Heightmap.Biome biome, bool canHaveStars, out float first, out float next, out int most, out int behind)
        {
            behind = Behind(biome);
            int row = canHaveStars ? behind : Progress() - Tier(biome) - 2;
            if (row < 0) { first = next = 0f; most = 0; return; }
            row = Mathf.Min(row, FirstStar.Length - 1);
            next = NextStar[row];
            first = Mathf.Min(0.95f, FirstStar[row] * Plugin.CreatureStarChance.Value / 100f);
            most = Mathf.Min(MostStars[row], Plugin.CreatureMaxStars.Value);
        }

        // Health and damage for a level: the game's own for stars 1 and 2 (x2, x3 health; +50% damage a star), then +50%
        // health and +25% damage for each star past 2 (5 stars: x4.5 health, x2.75 damage, not x6 and x3.5).
        internal static float HealthFactor(int level)
        {
            int stars = level - 1;
            return stars <= 2 ? Mathf.Max(1, level) : 3f + 0.5f * (stars - 2);
        }

        internal static float DamageFactor(int stars) => stars <= 2 ? 1f + 0.5f * Mathf.Max(0, stars) : 2f + 0.25f * (stars - 2);

        [HarmonyPatch(typeof(Character), "SetupMaxHealth")]
        internal static class Health
        {
            private static void Postfix(Character __instance)
            {
                if (!On || __instance.IsPlayer() || __instance.GetLevel() <= 3) return;
                __instance.SetMaxHealth(__instance.GetMaxHealthBase() * HealthFactor(__instance.GetLevel()));
            }
        }

        // The game's factor is 1 + 0.5 x stars; above 2 stars it's replaced.
        [HarmonyPatch(typeof(Attack), "GetLevelDamageFactor")]
        internal static class Damage3Up
        {
            private static void Postfix(ref float __result)
            {
                if (!On) return;
                int stars = Mathf.RoundToInt((__result - 1f) / 0.5f);
                if (stars > 2) __result = DamageFactor(stars);
            }
        }

        private static int RollStars(Character c)
        {
            Chances(c, out float first, out float next, out int most, out _);
            int stars = 0;
            while (stars < most && UnityEngine.Random.value < (stars == 0 ? first : next)) stars++;
            return stars;
        }

        // Creatures the game never gives stars (a fixed list: guessing from the spawn lists also caught dungeon skeletons,
        // which do get stars). Prefab names.
        private static readonly HashSet<string> NoStarsInVanilla = new HashSet<string> { "Lox", "Deathsquito", "Serpent", "Hatchling", "Wraith" };

        private static bool CanHaveStars(Character c) => !NoStarsInVanilla.Contains(Utils.GetPrefabName(c.gameObject));

        // ------------------------------------------------------------------ modifiers
        // The user's choice (2026-11-08): only from 2 stars, 20% at 2 and 10% more each star (50% at 5), scaled by
        // Modifier chance; one at most. (1.1.0: 35% at 1 star up to 75% at 5.)
        internal static float ModifierChance(int stars) =>
            stars < 2 ? 0f : Mathf.Min(0.95f, (0.20f + 0.10f * (stars - 2)) * Plugin.CreatureModifierChance.Value / 100f);

        private static Modifier RollModifier(Character c, int stars) =>
            UnityEngine.Random.value >= ModifierChance(stars) ? Modifier.None : PickModifier(c, true);

        // One modifier at random (champions: never Splitting); big creatures never get Armored.
        internal static Modifier PickModifier(Character c, bool allowSplitting)
        {
            var options = new List<Modifier> { Modifier.Quick, Modifier.Fierce, Modifier.Regenerating };
            if (allowSplitting) options.Add(Modifier.Splitting);
            if (c.m_health < ArmoredMaxBaseHealth) options.Add(Modifier.Armored);
            return options[UnityEngine.Random.Range(0, options.Count)];
        }

        internal static void Assign(Character c, Modifier modifier)
        {
            var zdo = Zdo(c);
            if (zdo == null || modifier == Modifier.None) return;
            zdo.Set(ModKey, (int)modifier);
            Apply(c);
        }

        // Speeds are set on the creature itself, per loaded copy, for the modifier it has now (a re-roll can change it, so
        // the old speed is undone first); damage, healing and splitting read the ZDO.
        private static readonly Dictionary<int, Modifier> applied = new Dictionary<int, Modifier>();

        private static float SpeedOf(Modifier modifier) => modifier == Modifier.Quick ? 1.35f : modifier == Modifier.Armored ? 0.75f : 1f;

        private static void Apply(Character c)
        {
            var modifier = Get(c);
            int id = c.GetInstanceID();
            if (applied.TryGetValue(id, out var had) ? had == modifier : modifier == Modifier.None) return;
            applied[id] = modifier;
            float speed = SpeedOf(modifier) / SpeedOf(had);
            if (speed == 1f) return;
            c.m_speed *= speed; c.m_walkSpeed *= speed; c.m_runSpeed *= speed; c.m_crouchSpeed *= speed;
            c.m_swimSpeed *= speed; c.m_flySlowSpeed *= speed; c.m_flyFastSpeed *= speed;
        }

        // Armored takes 35% less damage (1.1.0: half); a Fierce attacker hits 30% harder. On the owner, where damage is
        // applied.
        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        internal static class Damage
        {
            private static void Prefix(Character __instance, HitData hit)
            {
                if (!On || hit == null) return;
                Champions.OnHit(hit);
                if (Get(__instance) == Modifier.Armored) hit.ApplyModifier(0.65f);
                var attacker = hit.GetAttacker();
                if (attacker && Get(attacker) == Modifier.Fierce) hit.ApplyModifier(1.3f);
            }
        }

        // Splitting: on death, two of the same creature with half its stars (rounded down) take its place, once: the two
        // don't split again (the user's choice, 2026-11-08; in 1.1.0 a 5-star split down to 14 extra creatures).
        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        internal static class Split
        {
            private static void Prefix(Character __instance)
            {
                if (!On || Get(__instance) != Modifier.Splitting || __instance.GetLevel() < 2 || !View(__instance).IsOwner()) return;
                var prefab = ZNetScene.instance?.GetPrefab(Utils.GetPrefabName(__instance.gameObject));
                if (!prefab) return;
                int level = 1 + (__instance.GetLevel() - 1) / 2;
                bool tamed = __instance.IsTamed();
                for (int i = 0; i < 2; i++)
                {
                    var offset = Quaternion.Euler(0f, i * 180f + UnityEngine.Random.Range(-40f, 40f), 0f) * Vector3.forward * 0.8f;
                    var copy = UnityEngine.Object.Instantiate(prefab, __instance.transform.position + offset + Vector3.up * 0.3f, __instance.transform.rotation).GetComponent<Character>();
                    if (!copy) continue;
                    Zdo(copy)?.Set(RolledKey, true);
                    Zdo(copy)?.Set(VersionKey, RollVersion);
                    if (tamed) copy.SetTamed(true);
                    copy.SetLevel(level);
                }
                if (Diagnostics) Plugin.Log.LogInfo($"[Levels] {Utils.GetPrefabName(__instance.gameObject)} split into two with {Stars(level)}");
            }
        }

        // ------------------------------------------------------------------ loot
        // The game multiplies a creature's drops (amount and chance) by 2 for each star, 32x at 5 stars; it was made for 2
        // stars at most, and Potato Tweaks' Creature drops multiplies on top. Each star adds half instead (the user's
        // choice, 2026-10-26): 1.5x at 1 star, 2x at 2, 3.5x at 5. The game takes a whole number, so a half is a coin flip
        // per creature (1 star: 1x or 2x).
        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        internal static class Loot
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var pow = AccessTools.Method(typeof(Mathf), nameof(Mathf.Pow));
                var code = new List<CodeInstruction>(instructions);
                int found = 0;
                foreach (var instruction in code)
                    if (instruction.Calls(pow)) { instruction.operand = AccessTools.Method(typeof(Loot), nameof(Factor)); found++; }
                if (found != 1) throw new InvalidOperationException($"expected one Mathf.Pow in CharacterDrop.GenerateDropList, found {found}");
                return code;
            }

            private static float Factor(float two, float stars)
            {
                if (!On) return Mathf.Pow(two, stars);
                float factor = 1f + 0.5f * stars;
                float whole = Mathf.Floor(factor);
                return whole + (UnityEngine.Random.value < factor - whole ? 1f : 0f);
            }
        }

        // ------------------------------------------------------------------ offspring
        // The game gives a newborn its parent's level (Procreation), a grown-up its youngster's (Growup) and a hatchling
        // its egg's quality, each with SetLevel right after making it. While one of those runs, SetLevel on the new
        // creature takes the modifier along: a newborn keeps its parent's at Offspring modifier chance, a grown-up always
        // keeps its own. Eggs can't carry one (their stacks merge), so hatchlings get stars only.
        private static Character carryFrom;
        private static bool carryAlways;

        [HarmonyPatch(typeof(Procreation), "Procreate")]
        internal static class Birth
        {
            private static readonly AccessTools.FieldRef<Procreation, Character> Parent = AccessTools.FieldRefAccess<Procreation, Character>("m_character");
            private static void Prefix(Procreation __instance) { carryFrom = Parent(__instance); carryAlways = false; }
            private static void Finalizer() => carryFrom = null;
        }

        [HarmonyPatch(typeof(Growup), "GrowUpdate")]
        internal static class GrowUp
        {
            private static void Prefix(Growup __instance) { carryFrom = __instance.GetComponent<Character>(); carryAlways = true; }
            private static void Finalizer() => carryFrom = null;
        }

        [HarmonyPatch(typeof(Character), nameof(Character.SetLevel))]
        internal static class Carry
        {
            private static void Postfix(Character __instance)
            {
                if (!On || carryFrom == null || __instance == carryFrom) return;
                var from = carryFrom;
                carryFrom = null;   // one new creature per call
                Zdo(__instance)?.Set(RolledKey, true);
                Zdo(__instance)?.Set(VersionKey, RollVersion);
                var modifier = Get(from);
                bool keeps = modifier != Modifier.None && !(modifier == Modifier.Armored && __instance.m_health >= ArmoredMaxBaseHealth) &&
                    (carryAlways || UnityEngine.Random.value * 100f < Plugin.OffspringModifierChance.Value);
                if (keeps) Assign(__instance, modifier);
                if (Diagnostics)
                    Plugin.Log.LogInfo($"[Levels] {Utils.GetPrefabName(__instance.gameObject)} {(carryAlways ? "grew up" : "was born")} with {Stars(__instance.GetLevel())}: " +
                        (modifier == Modifier.None ? "no modifier to pass on" : keeps ? $"kept {modifier}" : $"didn't keep {modifier}"));
            }
        }

        // ------------------------------------------------------------------ every frame / every second
        internal class Ticker : MonoBehaviour
        {
            private float nextSecond;

            private void Update()
            {
                if (!On) return;
                if (waiting.Count > 0) CheckWaiting();
                if (Time.time < nextSecond) return;
                nextSecond = Time.time + 1f;
                foreach (var c in Character.GetAllCharacters())
                {
                    if (!c || c.IsPlayer()) continue;
                    Apply(c);   // also undoes a speed when the owner's re-roll took a modifier away
                    Champions.Attach(c);
                    var modifier = Get(c);
                    if (modifier == Modifier.None) continue;
                    // Regenerating: 1% of its health a second (at least 1), on the owner.
                    if (modifier == Modifier.Regenerating && !c.IsDead() && View(c).IsOwner() && c.GetHealth() < c.GetMaxHealth())
                        c.Heal(Mathf.Max(1f, c.GetMaxHealth() * 0.01f), false);
                }
            }
        }
    }
}
