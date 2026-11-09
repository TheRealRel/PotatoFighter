// PotatoFighter - test builds only: the pf_odds console command prints the creature odds where you stand and the
// creatures loaded around you, so a test run shows the new curve without waiting for spawns.
using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using UnityEngine;

namespace PotatoFighter
{
    internal class CreatureOdds : ConsoleCommand
    {
        public override string Name => "pf_odds";
        public override string Help => "PotatoFighter test: star, modifier, health and damage odds where you stand, and the creatures loaded within 100 m";

        private static readonly string[] Bosses = { "Eikthyr", "The Elder", "Bonemass", "Moder", "Yagluth", "The Queen", "Fader" };

        public override void Run(string[] args, Terminal context)
        {
            var player = Player.m_localPlayer;
            if (!player) { context.AddString("pf_odds: no player"); return; }
            var lines = new List<string>();
            var biome = Heightmap.FindBiome(player.transform.position);
            int progress = Creatures.Progress();
            lines.Add($"[Odds] {biome}; bosses beaten ({(Creatures.ProgressOverride >= 0 ? "pf_progress " + Creatures.ProgressOverride : "world keys")}): {(progress == 0 ? "none" : string.Join(", ", Bosses.Take(progress)))}; Creature levels {(Creatures.On ? "on" : "off")}, max stars {Plugin.CreatureMaxStars.Value}, star chance {Plugin.CreatureStarChance.Value}%, modifier chance {Plugin.CreatureModifierChance.Value}%");
            foreach (bool vanillaStars in new[] { true, false })
            {
                Creatures.Chances(biome, vanillaStars, out float first, out float next, out int most, out int behind);
                lines.Add($"[Odds] {(vanillaStars ? "Creatures" : "Creatures the game never stars (Lox, Deathsquito...)")}: {behind} behind, first star {first:P0}, each next {next:P0}, most {most}: {Spread(first, next, most)}");
            }
            lines.Add($"[Odds] Modifier by stars: {string.Join(", ", Enumerable.Range(1, 5).Select(s => $"{s}: {Creatures.ModifierChance(s):P0}"))}");
            lines.Add($"[Odds] Health and damage by stars: {string.Join(", ", Enumerable.Range(0, 6).Select(s => $"{s}: x{Creatures.HealthFactor(s + 1):0.##}/x{Creatures.DamageFactor(s):0.##}"))}");
            var near = Character.GetAllCharacters().Where(c => c && !c.IsPlayer() && Vector3.Distance(c.transform.position, player.transform.position) < 100f).ToList();
            lines.Add($"[Odds] {near.Count} creatures within 100 m:");
            foreach (var c in near.OrderByDescending(c => c.GetLevel()))
            {
                var modifier = Creatures.Get(c);
                lines.Add($"[Odds]   {Utils.GetPrefabName(c.gameObject)}: {c.GetLevel() - 1} stars{(modifier != Creatures.Modifier.None ? ", " + modifier : "")}, health {c.GetHealth():0}/{c.GetMaxHealth():0} (base {c.GetMaxHealthBase():0}), roll {Creatures.RollOf(c)}{(c.IsTamed() ? ", tamed" : "")}{(c.IsBoss() ? ", boss" : "")}");
            }
            foreach (var line in lines)
            {
                context.AddString(line);
                Plugin.Log.LogInfo(line);
            }
        }

        internal static string[] BossNames => Bosses;

        // Share of spawns with 0..most stars.
        private static string Spread(float first, float next, int most)
        {
            var parts = new List<string>();
            float reach = 1f;
            for (int k = 0; k <= most; k++)
            {
                float chance = k == most ? reach : reach * (1f - (k == 0 ? first : next));
                parts.Add($"{k}: {chance:P1}");
                reach *= k == 0 ? first : next;
            }
            return most == 0 ? "never starred here" : string.Join(", ", parts);
        }
    }
}

namespace PotatoFighter
{
    // TEST ONLY: pf_progress <0-7> makes PotatoFighter's creature odds act as if that many bosses were beaten, for this
    // session only; pf_progress off goes back to the world's own keys. The world's keys are never touched.
    internal class CreatureProgress : Jotunn.Entities.ConsoleCommand
    {
        public override string Name => "pf_progress";
        public override string Help => "PotatoFighter test: pf_progress <0-7> = odds as if that many bosses were beaten (this session only, the world is untouched); pf_progress off = the world's own keys";

        public override void Run(string[] args, Terminal context)
        {
            string text;
            if (args.Length > 0 && args[0].Equals("off", System.StringComparison.OrdinalIgnoreCase))
            {
                Creatures.ProgressOverride = -1;
                text = $"[Odds] pf_progress off: the world's own keys again ({Creatures.Progress()} bosses beaten)";
            }
            else if (args.Length > 0 && int.TryParse(args[0], out int n) && n >= 0 && n <= 7)
            {
                Creatures.ProgressOverride = n;
                text = $"[Odds] pf_progress {n}: creature odds act as if {(n == 0 ? "no boss is" : string.Join(", ", System.Linq.Enumerable.Take(CreatureOdds.BossNames, n)) + (n == 1 ? " is" : " are"))} beaten, for this session only. New spawns and pf_odds use it; the world's keys are untouched.";
            }
            else
            {
                text = $"[Odds] pf_progress <0-7> or pf_progress off (now: {(Creatures.ProgressOverride >= 0 ? Creatures.ProgressOverride.ToString() : "off")}). 1 Eikthyr, 2 The Elder, 3 Bonemass, 4 Moder, 5 Yagluth, 6 The Queen, 7 Fader.";
            }
            context.AddString(text);
            Plugin.Log.LogInfo(text);
        }
    }
}
