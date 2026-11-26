// PotatoFighter - champion bands (Valheim). The user, 2026-11-16: "when a champion spawns, a small band of mobs spawn with
// it (biome specific). You can run away if you can, or kill it- the mobs will disperse." Choices: a biome mix, 2 to 4
// members, and on the champion's death "flee, then stay" (spec: docs\claude\potatofighter-bands-spec.md).
// - Made with the champion, on its owner: members are picked one by one from a fixed list of kinds for the champion's
//   biome (Lists below: the user's for Meadows and the Black Forest), 4-8 m around it, never inside a player base. They roll their stars like any fresh spawn and never become champions.
// - Each member keeps its champion's id (saved), follows it and turns alert when it does.
// - Champion gone (killed): the members run from the nearest player for 15 s, then are ordinary creatures again.
// - Got away: no player within 100 m of the champion for 5 minutes and the band breaks up (members become ordinary).
// - Bases: none of its own. They come into player bases like any monster (the user, 2026-11-19: "Always come in").
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    internal static class Bands
    {
        // ZDO keys: on a member, its champion's id; on a member, the end of its flee (world time) and what it runs from; on a
        // champion, the last time a player was near (world time) and "broken up".
        private static readonly KeyValuePair<int, int> LeaderKey = ZDO.GetHashZDOID("PotatoFighter_BandLeader");
        private static readonly int FleeUntilKey = "PotatoFighter_FleeUntil".GetStableHashCode();
        private static readonly int FleeFromKey = "PotatoFighter_FleeFrom".GetStableHashCode();
        private static readonly int NearKey = "PotatoFighter_BandNear".GetStableHashCode();
        private static readonly int BrokenKey = "PotatoFighter_BandBroken".GetStableHashCode();
        private const float FleeSeconds = 15f, NearRange = 100f, BreakUpSeconds = 300f, MissingSeconds = 3f;

        private static readonly Func<BaseAI, float, Vector3, bool> Flee = AccessTools.MethodDelegate<Func<BaseAI, float, Vector3, bool>>(AccessTools.Method(typeof(BaseAI), "Flee"));
        private static readonly AccessTools.FieldRef<MonsterAI, Character> TargetCreature = AccessTools.FieldRefAccess<MonsterAI, Character>("m_targetCreature");
        private static readonly AccessTools.FieldRef<BaseAI, Character> Owner = AccessTools.FieldRefAccess<BaseAI, Character>("m_character");
        private static readonly Dictionary<ZDOID, float> missingSince = new Dictionary<ZDOID, float>();

        internal static bool On => Plugin.ChampionBands.Value && Creatures.On;
        internal static ZDOID LeaderOf(Character c) => Creatures.Zdo(c)?.GetZDOID(LeaderKey) ?? ZDOID.None;
        internal static bool IsMember(Character c) => !LeaderOf(c).IsNone();
        internal static double Now => ZNet.instance ? ZNet.instance.GetTimeSeconds() : 0d;
        // World times are saved as tenths of a second in a long: the world clock runs into millions of seconds, where a
        // float loses whole seconds.
        private static void SetTime(ZDO zdo, int key, double seconds) => zdo.Set(key, (long)(seconds * 10d));
        private static double GetTime(ZDO zdo, int key, double fallback) { long t = zdo.GetLong(key, -1L); return t < 0 ? fallback : t / 10d; }

        // ------------------------------------------------------------------ made with the champion
        internal static void Make(Character champion)
        { MakeNow(champion); }
        private static void MakeNow(Character champion)
        {
            if (!On || !champion) return;
            var zdo = Creatures.Zdo(champion);
            if (zdo == null) return;
            SetTime(zdo, NearKey, Now);
            int low = Mathf.Max(0, Mathf.Min(Plugin.ChampionBandSmallest.Value, Plugin.ChampionBandLargest.Value));
            int high = Mathf.Max(low, Plugin.ChampionBandLargest.Value);
            int count = UnityEngine.Random.Range(low, high + 1);
            var center = champion.transform.position;
            var biome = Heightmap.FindBiome(center);
            var kinds = Kinds(biome);
            string name = Champions.NameOf(champion);
            if (count == 0 || kinds.Count == 0)
            {
                Plugin.Log.LogInfo($"[Band] {name} has no band ({(count == 0 ? "size 0" : $"no band kinds for the {biome}")})");
                return;
            }
            var made = new List<string>();
            for (int i = 0; i < count; i++)
            {
                var prefab = kinds[UnityEngine.Random.Range(0, kinds.Count)];
                if (!Spot(center, out var spot)) continue;
                var member = UnityEngine.Object.Instantiate(prefab, spot, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f)).GetComponent<Character>();
                var mz = Creatures.Zdo(member);
                if (mz == null) continue;
                mz.Set(LeaderKey, zdo.m_uid);   // set before its stars roll (a frame later), so it never becomes a champion
                (member.GetComponent<BaseAI>() as MonsterAI)?.SetFollowTarget(champion.gameObject);
                made.Add(prefab.name);
            }
            Plugin.Log.LogInfo($"[Band] {name}'s band: {made.Count} in {biome} ({string.Join(", ", made.GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key))}); its kinds: {string.Join(", ", kinds.Select(k => k.name))}");
        }

        // A fixed list of kinds per biome (the user, 2026-11-16, after test-c22: "Not all mobs (deer, necks, and boars) Let's
        // stick to Bjorn, greydwarf, brutes and shamans"; the other biomes' lists proposed by Claude and chosen by the user:
        // "My proposed lists"). test-c22 took the game's spawn list, where deer, necks and boars run on the monster AI too.
        // The game's own kinds only, no mods' creatures. Names the game doesn't have are skipped and logged once.
        private static readonly Dictionary<Heightmap.Biome, string[]> Lists = new Dictionary<Heightmap.Biome, string[]>
        {
            { Heightmap.Biome.Meadows, new[] { "Bjorn", "Greydwarf", "Greydwarf_Elite", "Greydwarf_Shaman" } },
            { Heightmap.Biome.BlackForest, new[] { "Bjorn", "Greydwarf", "Greydwarf_Elite", "Greydwarf_Shaman" } },
            { Heightmap.Biome.Swamp, new[] { "Draugr", "Draugr_Elite", "Skeleton_Poison" } },
            { Heightmap.Biome.Mountain, new[] { "Wolf", "Ulv", "Fenring" } },
            { Heightmap.Biome.Plains, new[] { "Goblin", "GoblinBrute", "GoblinShaman", "Unbjorn" } },
            { Heightmap.Biome.Mistlands, new[] { "Seeker", "SeekerBrute" } },
            { Heightmap.Biome.AshLands, new[] { "Charred_Melee", "Charred_Archer", "Charred_Twitcher" } },
        };
        private static readonly HashSet<string> missingLogged = new HashSet<string>();

        private static List<GameObject> Kinds(Heightmap.Biome biome)
        {
            var found = new List<GameObject>();
            if (!Lists.TryGetValue(biome, out var names) || !ZNetScene.instance) return found;
            foreach (var n in names)
            {
                var prefab = ZNetScene.instance.GetPrefab(n);
                if (prefab && prefab.GetComponent<Character>() && prefab.GetComponent<MonsterAI>()) found.Add(prefab);
                else if (missingLogged.Add(n)) Plugin.Log.LogWarning($"[Band] the game has no monster called {n}; {biome} bands go without it");
            }
            return found;
        }

        // A place 4-8 m from the champion, on the ground, out of the water and out of player bases.
        private static bool Spot(Vector3 center, out Vector3 spot)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                var dir = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
                spot = center + dir * UnityEngine.Random.Range(4f, 8f);
                if (!ZoneSystem.instance.GetGroundHeight(spot, out float height)) continue;
                spot.y = height + 0.5f;
                if (height < ZoneSystem.instance.m_waterLevel - 0.3f) continue;
                if (EffectArea.IsPointInsideArea(spot, EffectArea.Type.PlayerBase)) continue;
                return true;
            }
            spot = center;
            return false;
        }

        // ------------------------------------------------------------------ every second (Creatures.Ticker), on each owner
        internal static void Tick(Character c)
        { TickNow(c); }
        private static void TickNow(Character c)
        {
            if (!On || !c || c.IsDead()) return;
            var view = Creatures.View(c);
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            var zdo = view.GetZDO();
            // a champion: when a player was last near; broken up after 5 minutes without one
            if (Champions.Is(c))
            {
                if (zdo.GetBool(BrokenKey)) return;
                // written at most every 10 s: enough for a 5-minute rule, and every write is sent to the other players
                if (Player.IsPlayerInRange(c.transform.position, NearRange)) { if (Now - GetTime(zdo, NearKey, 0d) > 10d) SetTime(zdo, NearKey, Now); }
                else if (Now - GetTime(zdo, NearKey, Now) > BreakUpSeconds)
                {
                    zdo.Set(BrokenKey, true);
                    Plugin.Log.LogInfo($"[Band] {Champions.NameOf(c)}'s band breaks up: no player within {NearRange:0} m for {BreakUpSeconds / 60f:0} minutes");
                }
                return;
            }
            var id = zdo.GetZDOID(LeaderKey);
            if (id.IsNone()) return;
            var ai = c.GetComponent<BaseAI>() as MonsterAI;
            var leaderZdo = ZDOMan.instance.GetZDO(id);
            if (leaderZdo == null)
            {
                // its champion is gone (killed); seconds of grace, since after a load the champion can arrive a little later
                if (!missingSince.TryGetValue(zdo.m_uid, out float since)) { missingSince[zdo.m_uid] = Time.time; return; }
                if (Time.time - since < MissingSeconds) return;
                missingSince.Remove(zdo.m_uid);
                Leave(c, zdo, ai, true);
                return;
            }
            missingSince.Remove(zdo.m_uid);
            if (leaderZdo.GetBool(BrokenKey)) { Leave(c, zdo, ai, false); return; }
            var leader = ZNetScene.instance.FindInstance(id);
            if (!leader || !ai) return;
            if (ai.GetFollowTarget() != leader) ai.SetFollowTarget(leader);
            if (leaderZdo.GetBool(ZDOVars.s_alert) && !ai.IsAlerted()) ai.Alert();   // it fights, they fight
        }

        // The band is over for this member: no champion, no following. Killed: it runs from the nearest player for 15 s.
        private static void Leave(Character c, ZDO zdo, MonsterAI ai, bool killed)
        {
            zdo.Set(LeaderKey, ZDOID.None);
            if (ai) ai.SetFollowTarget(null);
            var player = killed ? Player.GetClosestPlayer(c.transform.position, 60f) : null;
            if (player)
            {
                SetTime(zdo, FleeUntilKey, Now + FleeSeconds);
                zdo.Set(FleeFromKey, player.transform.position);
                if (ai) ai.Alert();   // alerted creatures run, not walk
            }
            Plugin.Log.LogInfo($"[Band] {Utils.GetPrefabName(c.gameObject)} leaves its band ({(killed ? "its champion is gone" : "the band broke up")}){(player ? $", runs from {player.GetPlayerName()} for {FleeSeconds:0} s" : "")}");
        }

        // ------------------------------------------------------------------ AI: the flee after its champion's death
        [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
        internal static class Behaviour
        {
            private static bool Prefix(MonsterAI __instance, float dt, ref bool __result)
            { return PrefixNow(__instance, dt, ref __result); }
            private static bool PrefixNow(MonsterAI __instance, float dt, ref bool __result)
            {
                if (!On) return true;
                var c = Owner(__instance);   // the AI's own field: this runs for every monster every frame
                var view = c ? Creatures.View(c) : null;
                if (!view || !view.IsValid() || !view.IsOwner()) return true;
                var zdo = view.GetZDO();
                // fleeing after its champion's death
                double until = GetTime(zdo, FleeUntilKey, 0d);
                if (until > 0d)
                {
                    if (Now < until)
                    {
                        TargetCreature(__instance) = null;
                        Flee(__instance, dt, zdo.GetVec3(FleeFromKey, c.transform.position));
                        __result = true;
                        return false;
                    }
                    SetTime(zdo, FleeUntilKey, 0d);   // done: an ordinary creature again
                }
                // No base rule: a champion and its band come into player bases like any monster (the user, 2026-11-19, after
                // test-c24: "Always come in"). test-c22 to c24 stopped them at a base's edge by skipping the whole AI, so a
                // champion stood still and didn't fight back while it was shot from inside the base.
                return true;
            }
        }
    }
}
