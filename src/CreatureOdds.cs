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
            lines.Add($"[Odds] Champions {(Plugin.ChampionsOn.Value ? "on" : "off")}: {0.01f * Plugin.ChampionChance.Value / 100f * Champions.RateOverride:P2} of fresh monster spawns (pf_rate x{Champions.RateOverride:0.##}), none within 250 m of another; effects on screen {(Plugin.ChampionEffects.Value ? "on" : "off")}");
            lines.Add($"[Odds] Modifier by stars: {string.Join(", ", Enumerable.Range(1, 5).Select(s => $"{s}: {Creatures.ModifierChance(s):P0}"))}");
            lines.Add($"[Odds] Health and damage by stars: {string.Join(", ", Enumerable.Range(0, 6).Select(s => $"{s}: x{Creatures.HealthFactor(s + 1):0.##}/x{Creatures.DamageFactor(s):0.##}"))}");
            var near = Character.GetAllCharacters().Where(c => c && !c.IsPlayer() && Vector3.Distance(c.transform.position, player.transform.position) < 100f).ToList();
            lines.Add($"[Odds] {near.Count} creatures within 100 m:");
            foreach (var c in near.OrderByDescending(c => c.GetLevel()))
            {
                var modifier = Creatures.Get(c);
                var element = Champions.Get(c);
                lines.Add($"[Odds]   {Utils.GetPrefabName(c.gameObject)}{(element != Champions.Element.None ? $" (champion {Champions.NameOf(c)}, {Champions.ElementNames[(int)element]})" : "")}: {c.GetLevel() - 1} stars{(modifier != Creatures.Modifier.None ? ", " + modifier : "")}, health {c.GetHealth():0}/{c.GetMaxHealth():0} (base {c.GetMaxHealthBase():0}), roll {Creatures.RollOf(c)}{(c.IsTamed() ? ", tamed" : "")}{(c.IsBoss() ? ", boss" : "")}");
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

namespace PotatoFighter
{
    // TEST ONLY: pf_champion [creature] [element] makes a champion 12 m in front of you (default Greydwarf, random element).
    internal class ChampionCommand : Jotunn.Entities.ConsoleCommand
    {
        public override string Name => "pf_champion";
        public override string Help => "PotatoFighter test: pf_champion [creature] [fire|frost|lightning|smoke|spirit|poison] = a champion 12 m in front of you";
        internal static readonly System.Collections.Generic.List<ZDOID> Made = new System.Collections.Generic.List<ZDOID>();

        public override void Run(string[] args, Terminal context)
        {
            var player = Player.m_localPlayer;
            string prefabName = args.Length > 0 ? args[0] : "Greydwarf";
            var prefab = ZNetScene.instance ? ZNetScene.instance.GetPrefab(prefabName) : null;
            if (!player || !prefab || !prefab.GetComponent<Character>()) { Say(context, $"[Champion] pf_champion: no creature called {prefabName}"); return; }
            var element = Champions.Element.None;
            if (args.Length > 1)
            {
                int index = System.Array.FindIndex(Champions.ElementNames, n => n.Length > 0 && n.Equals(args[1], System.StringComparison.OrdinalIgnoreCase));
                if (index < 0) { Say(context, $"[Champion] pf_champion: no element called {args[1]} (fire, frost, lightning, smoke, spirit, poison)"); return; }
                element = (Champions.Element)index;
            }
            var forward = player.transform.forward; forward.y = 0f;
            var spot = player.transform.position + forward.normalized * 12f + Vector3.up;
            var c = Object.Instantiate(prefab, spot, Quaternion.LookRotation(-forward)).GetComponent<Character>();
            Creatures.MarkRolled(c);
            Creatures.Chances(Heightmap.FindBiome(spot), true, out _, out _, out int most, out _);
            Champions.Make(c, Mathf.Max(most, 2), element);
            var zdo = Creatures.Zdo(c);
            if (zdo != null) Made.Add(zdo.m_uid);
            Say(context, $"[Champion] pf_champion: {Champions.NameOf(c)} ({prefabName}, {Champions.ElementNames[(int)Champions.Get(c)]}, {c.GetLevel() - 1} stars, {Creatures.Get(c)}) 12 m in front of you (frame {Time.frameCount})");
        }

        internal static void Say(Terminal context, string text)
        {
            context.AddString(text);
            Plugin.Log.LogInfo(text);
        }
    }

    // TEST ONLY: pf_burst [element] shows a champion's death burst 8 m in front of you without a champion (hurts nobody);
    // with no element, all six, one every 4 s.
    internal class ChampionBurst : Jotunn.Entities.ConsoleCommand
    {
        public override string Name => "pf_burst";
        public override string Help => "PotatoFighter test: pf_burst [fire|frost|lightning|smoke|spirit|poison] = a death burst 8 m in front of you (no element: all six, 4 s apart)";

        public override void Run(string[] args, Terminal context)
        {
            if (args.Length == 0)
            {
                if (Player.m_localPlayer) Player.m_localPlayer.StartCoroutine(All());
                ChampionCommand.Say(context, "[Champion] pf_burst: all six, 4 s apart: fire, frost, lightning, smoke, spirit, poison");
                return;
            }
            int index = System.Array.FindIndex(Champions.ElementNames, n => n.Length > 0 && n.Equals(args[0], System.StringComparison.OrdinalIgnoreCase));
            if (index < 0) { ChampionCommand.Say(context, $"[Champion] pf_burst: no element called {args[0]} (fire, frost, lightning, smoke, spirit, poison)"); return; }
            ChampionCommand.Say(context, "[Champion] pf_burst: " + ChampionFx.TestBurst((Champions.Element)index));
        }

        private static System.Collections.IEnumerator All()
        {
            for (int i = 1; i < Champions.ElementNames.Length; i++)
            {
                Plugin.Log.LogInfo("[Champion] pf_burst: " + ChampionFx.TestBurst((Champions.Element)i));
                yield return new WaitForSeconds(4f);
            }
        }
    }

    // TEST ONLY: pf_rate <x> multiplies the champion chance for this session (pf_rate 1: normal).
    internal class ChampionRate : Jotunn.Entities.ConsoleCommand
    {
        public override string Name => "pf_rate";
        public override string Help => "PotatoFighter test: pf_rate <x> = champion chance times x for this session (pf_rate 1: normal)";

        public override void Run(string[] args, Terminal context)
        {
            if (args.Length > 0 && float.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) && x >= 0f && x <= 100f)
                Champions.RateOverride = x;
            ChampionCommand.Say(context, $"[Champion] pf_rate x{Champions.RateOverride:0.##}: {0.01f * Plugin.ChampionChance.Value / 100f * Champions.RateOverride:P2} of fresh monster spawns become champions (0 to 100)");
        }
    }

    // TEST ONLY: pf_clear removes the champions pf_champion made (those still loaded).
    internal class ChampionClear : Jotunn.Entities.ConsoleCommand
    {
        public override string Name => "pf_clear";
        public override string Help => "PotatoFighter test: pf_clear = remove the champions pf_champion made";

        public override void Run(string[] args, Terminal context)
        {
            int removed = 0;
            foreach (var id in ChampionCommand.Made)
            {
                var view = ZNetScene.instance ? ZNetScene.instance.FindInstance(id) : null;
                if (view && view.GetComponent<ZNetView>() is ZNetView nv && nv.IsValid())
                {
                    nv.ClaimOwnership();
                    ZNetScene.instance.Destroy(view);
                    removed++;
                }
            }
            ChampionCommand.Made.Clear();
            ChampionCommand.Say(context, $"[Champion] pf_clear: removed {removed} test champion(s)");
        }
    }
}
