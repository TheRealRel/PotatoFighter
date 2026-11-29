// PotatoFighter - combat pieces and weapons for Valheim. Weapon recall is written from scratch; attack cancel and the bow
// fixes moved here from Potato Tweaks (adapted from EpicLoot Progression Fix, MIT; see LICENSE).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Utils;
using UnityEngine;

namespace PotatoFighter
{
    // Pieces will come later (they must be on the server and every player), so no process filter: dedicated servers
    // load it too, and server settings sync to players.
    [BepInPlugin(Id, "PotatoFighter", Version)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    // Optional: when Epic Loot is installed it loads first, so its Triple Shot and Throwable code can be found by name.
    [BepInDependency("randyknapp.mods.epicloot", BepInDependency.DependencyFlags.SoftDependency)]
    // Optional: so their presence is known when PotatoFighter decides whether its creature levels stand aside.
    [BepInDependency(Creatures.SlsId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Creatures.CllcId, BepInDependency.DependencyFlags.SoftDependency)]
    // Optional: when Equipment and Quick Slots is installed it loads first, so the quiver and arrow slots can be added to it.
    [BepInDependency("randyknapp.mods.equipmentandquickslots", BepInDependency.DependencyFlags.SoftDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Id = "potato.fighter", Version = "1.3.0";
        // Test builds let every thrown weapon be recalled (the game's spears, modded javelins and throwing axes) so the
        // recall can be tried before PotatoFighter has weapons of its own. Release builds recall only OwnWeapons.
        internal const bool TestBuild = false;
        // Prefab names of PotatoFighter's own returning weapons; each weapon adds itself when it's made (Returning.Register).
        internal static readonly System.Collections.Generic.HashSet<string> OwnWeapons = new System.Collections.Generic.HashSet<string>();
        // Three sections, so Configuration Manager stays short; settings sharing one start with what they belong to.
        // No apostrophes or = \ " [ ] in names: BepInEx rejects them.
        private const string WeaponSection = "1 - Weapons";
        private const string CombatSection = "2 - Combat";
        private const string CreatureSection = "3 - Creatures";
        private const string ArcherySection = "4 - Archery";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> RecallEnabled, RecallPin, Beam, AttackCancelEnabled, KeepFastShots, FastSwapEnabled, FastSwapSprint, FastSwapAttack, CrossbowsStayLoaded;
        internal static ConfigEntry<int> FastSwapStamina;
        internal static ConfigEntry<Color> BeamColor;
        internal static ConfigEntry<int> ExplosionSize;
        internal static ConfigEntry<bool> RecallStamina, CreatureLevels;
        internal static ConfigEntry<int> CreatureMaxStars, CreatureStarChance, CreatureModifierChance, OffspringModifierChance, ChampionChance, ChampionBandSmallest, ChampionBandLargest;
        internal static ConfigEntry<bool> ChampionsOn, ChampionEffects, ChampionBands;
        internal static ConfigEntry<QuiverPlace> QuiverPlacement;
        internal static ConfigEntry<QuiverSizeChoice> QuiverSize;
        internal static ConfigEntry<bool> BowZoom, BowZoomBreath, BowDrawCancel, ArrowPickup, WoodenArrowsAnywhere, BowKick, NockedArrow, CrouchDraw;
        internal static ConfigEntry<KeyCode> BowZoomKey, BowDrawCancelKey;
        internal static ConfigEntry<float> BowZoomStrength;
        internal static ConfigEntry<int> ArrowSpeed, ArrowDrop;
        internal static ConfigEntry<string> ArrowPickupChances;
        internal const float RecallStaminaCost = 15f;   // at skill 0; less with skill, free at 100

        private void Awake()
        {
            Log = Logger;
            var serverSet = new ConfigurationManagerAttributes { IsAdminOnly = true };
            RecallEnabled = Config.Bind(WeaponSection, "Weapon recall", true,
                new ConfigDescription("After a throw, the throw button (middle mouse, or the gamepad's) calls a thrown weapon back to the hotbar slot it came from, while the hand it was thrown from is empty. Set by the server.", null, serverSet));
            RecallStamina = Config.Bind(WeaponSection, "Recall uses stamina", true,
                new ConfigDescription("Calling a weapon back costs stamina: 15 at skill 0 in the weapon's own skill (Axes for an axe), less as the skill grows, nothing at 100. Off: free. Set by the server.", null, serverSet));
            RecallPin = Config.Bind(WeaponSection, "Recall map pin", true, "Mark a thrown weapon on the map until it's back in your hands.");
            Beam = Config.Bind(WeaponSection, "Light beam", true, "Show a beam of light over a thrown weapon lying on the ground.");
            BeamColor = Config.Bind(WeaponSection, "Light beam color", new Color(1f, 0.85f, 0.45f, 0.85f),
                "The beam's colour. Its alpha is how strong the beam is at the bottom; it fades out towards the top.");
            bool hadCancel = File.Exists(Config.ConfigFilePath) && File.ReadAllText(Config.ConfigFilePath).Contains("[" + CombatSection + "]");
            AttackCancelEnabled = Config.Bind(CombatSection, "Attack cancel", true,
                new ConfigDescription("Pressing block during an attack's windup or recovery abandons the attack and raises the guard at once, so you can parry mid-swing. A hit the swing hasn't reached never lands; stamina already paid and a hit already dealt stay. Cancelling never lets you attack faster. Set by the server.", null, serverSet));
            KeepFastShots = Config.Bind(CombatSection, "Keep fast bow shots", true,
                "With a fast draw (high Bows skill, Quick Draw), letting go of a fully drawn arrow before the last shot's animation ends no longer loses the shot: the arrow stays drawn and flies as soon as the bow can fire. Blocking, switching weapons or dying before then cancels it without using an arrow.");
            FastSwapEnabled = Config.Bind(CombatSection, "Fast swap", true,
                new ConfigDescription("Switching weapons, shields, torches and tools, and sheathing or drawing with R, no longer slows you from a run to a walk. Armor keeps its normal equip time. Off by itself when Skarif's FastSwap is installed. Set by the server.", null, serverSet));
            FastSwapSprint = Config.Bind(CombatSection, "Fast swap while sprinting", false,
                new ConfigDescription("A weapon switch made while sprinting goes ahead instead of being cancelled by the sprint, for the stamina in Fast swap stamina while sprinting. Needs Fast swap. Set by the server.", null, serverSet));
            FastSwapStamina = Config.Bind(CombatSection, "Fast swap stamina while sprinting", 10,
                new ConfigDescription("Stamina a weapon switch or sheathing costs while sprinting on the ground, with Fast swap while sprinting on. Without that much stamina, the switch doesn't happen. 0: free. Set by the server.", new AcceptableValueRange<int>(0, 50), serverSet));
            FastSwapAttack = Config.Bind(CombatSection, "Attack cuts a swap short", false,
                new ConfigDescription("Attacking (or drawing a bow) during a weapon switch finishes the switch at once and goes ahead with the new weapon, instead of waiting for it. Needs Fast swap. Set by the server.", null, serverSet));
            CrossbowsStayLoaded = Config.Bind(CombatSection, "Crossbows stay loaded", true,
                new ConfigDescription("A loaded crossbow stays loaded when you switch to something else and back (each crossbow keeps its own load). The bolt is still used only when it fires. Set by the server.", null, serverSet));
            ExplosionSize = Config.Bind(WeaponSection, "Explosion size", 100,
                new ConfigDescription("The size of every PotatoFighter weapon's explosions, in percent of its own size (the Kraken Axe's ice explosion: 2.9 m at 100). Both the reach of the damage and the effect grow and shrink with it. Set by the server.", new AcceptableValueRange<int>(50, 200), serverSet));
            CreatureLevels = Config.Bind(CreatureSection, "Creature levels", true,
                new ConfigDescription("Creatures spawn with extra stars, more in the biomes you've already cleared: the biome whose boss isn't beaten yet stays close to the game's own odds (12% chance of a star, at most 2), and each biome further behind gets more (up to 40% and 5 stars three bosses back). Stars past 2 add less than the game's (+50% health and +25% damage each). Creatures with 2 or more stars can get a modifier (Armored, Quick, Fierce, Regenerating, Splitting) that their young can inherit. Creatures loaded from the world keep their level, except wild ones above Creature max stars and wild ones rolled by PotatoFighter 1.1.0, which get one new roll with these odds. Off by itself when StarLevelSystem or Creature Level and Loot Control is installed. Set by the server.", null, serverSet));
            CreatureMaxStars = Config.Bind(CreatureSection, "Creature max stars", 5,
                new ConfigDescription("Most stars a creature can spawn with. Set by the server.", new AcceptableValueRange<int>(2, 10), serverSet));
            CreatureStarChance = Config.Bind(CreatureSection, "Creature star chance", 100,
                new ConfigDescription("How likely a creature is to get its first extra star, in percent of the normal chance (0: only the game's own stars). Each further star keeps its own chance. Set by the server.", new AcceptableValueRange<int>(0, 300), serverSet));
            CreatureModifierChance = Config.Bind(CreatureSection, "Creature modifier chance", 100,
                new ConfigDescription("How likely a creature with 2 or more stars spawns with a modifier, in percent of the normal chance (20% at 2 stars, 10% more each star, 50% at 5). 0: no modifiers. Set by the server.", new AcceptableValueRange<int>(0, 300), serverSet));
            OffspringModifierChance = Config.Bind(CreatureSection, "Offspring modifier chance", 50,
                new ConfigDescription("Chance in percent that a newborn keeps its parent's modifier. A youngster always keeps its own when it grows up. Set by the server.", new AcceptableValueRange<int>(0, 100), serverSet));
            ChampionsOn = Config.Bind(CreatureSection, "Champions", true,
                new ConfigDescription("Now and then a freshly spawned monster becomes a champion: a name over its head, 3 to 5 stars, a modifier, and one of six elements (fire, frost, lightning, smoke, spirit, poison) that it wears, fights with (part of each hit is that element's damage) and resists. It always drops exactly one trophy. Needs Creature levels. Set by the server.", null, serverSet));
            ChampionChance = Config.Bind(CreatureSection, "Champion chance", 100,
                new ConfigDescription("How often a monster spawns as a champion, in percent of the normal chance (about 1 spawn in 100, never two champions within 250 m). 0: no champions. Set by the server.", new AcceptableValueRange<int>(0, 500), serverSet));
            ChampionEffects = Config.Bind(CreatureSection, "Champion effects", true,
                "Show champions' flames, frost, sparks and smoke on your screen. Off saves a little frame time; champions still fight with their element.");
            ChampionBands = Config.Bind(CreatureSection, "Champion warbands", true,
                new ConfigDescription("A champion spawns with a small warband of the monsters that live in its biome. They follow it and fight with it. Kill the champion and they run off for a while; get away from it for five minutes and they go their own ways. Champions and their bands come into player bases like any monster. You get a warning when you come within 90 m of a champion that hasn't noticed you yet. Set by the server.", null, serverSet));
            ChampionBandSmallest = Config.Bind(CreatureSection, "Champion warband smallest", 2,
                new ConfigDescription("The fewest monsters in a champion's warband, not counting the champion. Set by the server.", new AcceptableValueRange<int>(0, 8), serverSet));
            ChampionBandLargest = Config.Bind(CreatureSection, "Champion warband largest", 4,
                new ConfigDescription("The most monsters in a champion's warband, not counting the champion. Set by the server.", new AcceptableValueRange<int>(0, 8), serverSet));
            QuiverPlacement = Config.Bind(ArcherySection, "Quiver place", QuiverPlace.Hip,
                "Where your worn quiver hangs: Hip (on the right hip from the belt), Back (across the back), LowerBack (tilted across the small of the back) or Hidden (not shown). Other players see it where you put it.");
            QuiverSize = Config.Bind(ArcherySection, "Quiver size", QuiverSizeChoice.Whole,
                "Your quiver's size: Half, ThreeQuarters or Whole (about 60 cm long). Other players see it at the size you pick.");
            BowZoom = Config.Bind(ArcherySection, "Bow zoom", true,
                "Holding Bow zoom key while drawing a bow zooms in, further the longer you draw (as fast as a full draw, quicker with Bows skill). Let go of the arrow with the key still held and the zoom stays for up to 2 seconds for the next shot. While drawing, the key no longer raises the bow to block.");
            BowZoomKey = Config.Bind(ArcherySection, "Bow zoom key", KeyCode.Mouse1, "The key held to zoom while drawing. Mouse1 is the right mouse button.");
            BowZoomStrength = Config.Bind(ArcherySection, "Bow zoom strength", 2f,
                new ConfigDescription("How far the zoom goes: 2 shows things twice as large.", new AcceptableValueRange<float>(1.25f, 4f)));
            BowZoomBreath = Config.Bind(ArcherySection, "Bow zoom breath", true, "A quiet breath in when the zoom starts and out when it ends.");
            BowDrawCancel = Config.Bind(ArcherySection, "Bow draw cancel", true,
                "Pressing Bow draw cancel key while drawing lets the draw down without shooting; no arrow is used. Let go of the attack button to draw again.");
            BowDrawCancelKey = Config.Bind(ArcherySection, "Bow draw cancel key", KeyCode.E, "The key that cancels a bow draw.");
            ArrowSpeed = Config.Bind(ArcherySection, "Arrow speed", 70,
                new ConfigDescription("Speed of your bow arrows at full draw, in metres a second (the arrow's own speed is added on top). Arrows also fly without spread, leave from the bow hand and are aimed a touch high. 0: the game's own speed, spread and aim. Set by the server.", new AcceptableValueRange<int>(0, 150), serverSet));
            ArrowDrop = Config.Bind(ArcherySection, "Arrow drop", 15,
                new ConfigDescription("How fast your bow arrows fall, in metres a second per second. 0: the game's own. Set by the server.", new AcceptableValueRange<int>(0, 40), serverSet));
            ArrowPickup = Config.Bind(ArcherySection, "Arrow pickup", true,
                new ConfigDescription("A shot arrow or bolt can come back: by the odds in Arrow pickup chances it drops where it strikes, to be picked up again. One that won't come back stays stuck for a minute, darkened. Set by the server.", null, serverSet));
            ArrowPickupChances = Config.Bind(ArcherySection, "Arrow pickup chances",
                "ArrowWood=0.2;ArrowFlint=0.3;ArrowBronze=0.5;ArrowIron=0.7;ArrowObsidian=0.7;ArrowNeedle=0.1;ArrowFire=0;ArrowPoison=0.7>ArrowObsidian;ArrowSilver=0.5;ArrowFrost=0.7>ArrowObsidian;ArrowCarapace=0.7;ArrowCharred=0.7;BoltBone=0.3;BoltIron=0.5;BoltBlackmetal=0.7;BoltCarapace=0.7;BoltCharred=0.7",
                new ConfigDescription("For each arrow or bolt, its chance from 0 to 1 of coming back, split by semicolons. After a > comes the item that comes back instead (a poison arrow comes back as an obsidian one). Ammo not listed never comes back. Set by the server.", null, serverSet));
            WoodenArrowsAnywhere = Config.Bind(ArcherySection, "Wooden arrows anywhere", true,
                new ConfigDescription("20 wooden arrows can be made from 8 wood without a workbench, in 7 seconds. Set by the server.", null, serverSet));
            BowKick = Config.Bind(ArcherySection, "Bow kick", true, "The secondary attack button (middle mouse) with a bow out kicks, as you would unarmed, when you aren't drawing.");
            NockedArrow = Config.Bind(ArcherySection, "Nocked arrow", true, "Show the arrow on the string while you draw. Only you see it.");
            CrouchDraw = Config.Bind(ArcherySection, "Crouch draw", true, "Drawing a bow while crouched keeps you crouched, with the bow raised.");
            if (!hadCancel) CarryOverFromTweaks();

            harmony = new Harmony(Id);
            var nested = typeof(Recall).GetNestedTypes(AccessTools.all).Concat(typeof(Flight).GetNestedTypes(AccessTools.all))
                .Concat(typeof(AttackCancel).GetNestedTypes(AccessTools.all)).Concat(typeof(FastSwap).GetNestedTypes(AccessTools.all)).Concat(typeof(EpicLootThrowable).GetNestedTypes(AccessTools.all)).Concat(typeof(KrakenAxe).GetNestedTypes(AccessTools.all)).Concat(typeof(RageOfHanaq).GetNestedTypes(AccessTools.all)).Concat(typeof(ThrymsPair).GetNestedTypes(AccessTools.all)).Concat(typeof(LevelRequirements).GetNestedTypes(AccessTools.all)).Concat(typeof(LevelDamage).GetNestedTypes(AccessTools.all)).Concat(typeof(CrossbowLoad).GetNestedTypes(AccessTools.all)).Concat(typeof(Quivers).GetNestedTypes(AccessTools.all)).Concat(typeof(Archery).GetNestedTypes(AccessTools.all));
            if (Creatures.StandAside) Log.LogWarning("StarLevelSystem or Creature Level and Loot Control is installed, so PotatoFighter's creature levels stay off. Remove it to use them.");
            else nested = nested.Concat(typeof(Creatures).GetNestedTypes(AccessTools.all)).Concat(typeof(CreatureHud).GetNestedTypes(AccessTools.all)).Concat(typeof(Champions).GetNestedTypes(AccessTools.all)).Concat(typeof(ChampionFx).GetNestedTypes(AccessTools.all)).Concat(typeof(ChampionBody).GetNestedTypes(AccessTools.all)).Concat(typeof(Bands).GetNestedTypes(AccessTools.all));
            foreach (var type in nested) Patch(type);
            foreach (var type in new[] { typeof(Probe), typeof(BowRelease), typeof(QueuedBowRelease), typeof(TripleShotCancel), typeof(QuiverSlotLabels) }) Patch(type);
            // Epic Loot may have set its effect list up before this patch was in place.
            try { EpicLootThrowable.NoThrowableRoll.Exclude(); } catch (Exception e) { Log.LogWarning($"Couldn't keep Throwable off the Kraken Axe: {e.Message}"); }
            gameObject.AddComponent<Recall>();
            if (!Creatures.StandAside) gameObject.AddComponent<Creatures.Ticker>();
            Assets.Dir = Path.Combine(Path.GetDirectoryName(Info.Location), "assets");
            KrakenAxe.Register();
            RageOfHanaq.Register();
            ThrymsPair.Register();
            Quivers.Register();
            Archery.Register();
        }

        private Harmony harmony;

        // One feature at a time, so a patch that no longer fits the game turns off only its own feature.
        private void Patch(Type type)
        {
            if (!type.GetCustomAttributes(typeof(HarmonyPatch), true).Any()) return;
            try { harmony.CreateClassProcessor(type).Patch(); }
            catch (Exception e) { Log.LogError($"{type.Name} is disabled: {e.GetBaseException().Message}"); }
        }

        // Attack cancel and the bow fix came from Potato Tweaks (up to 1.5.16): the first time, take the player's choices
        // from its settings file. Potato Tweaks 1.5.17 then drops its old attack-cancel line.
        private void CarryOverFromTweaks()
        {
            var tweaks = Read(Path.Combine(BepInEx.Paths.ConfigPath, "potato.tweaks.cfg"));
            bool changed = false;
            if (tweaks.TryGetValue("8 - Attack cancel|Enabled", out var cancel) && bool.TryParse(cancel, out bool on)) { AttackCancelEnabled.Value = on; changed = true; }
            if ((tweaks.TryGetValue("10 - Bug fixes|Game bug fixes", out var fixes) || tweaks.TryGetValue("1 - General|Game bug fixes", out fixes)) && bool.TryParse(fixes, out bool fix)) { KeepFastShots.Value = fix; changed = true; }
            if (changed)
            {
                Config.Save();
                Log.LogInfo($"Attack cancel ({AttackCancelEnabled.Value}) and keeping fast bow shots ({KeepFastShots.Value}) carried over from Potato Tweaks' settings.");
            }
        }

        // "section|key" -> value from a BepInEx .cfg file; empty when it doesn't exist.
        private static Dictionary<string, string> Read(string path)
        {
            var values = new Dictionary<string, string>();
            try
            {
                if (!File.Exists(path)) return values;
                string section = "";
                foreach (var raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                    int equals = line.IndexOf('=');
                    if (equals > 0) values[section + "|" + line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
                }
            }
            catch (Exception e) { Log.LogWarning($"Couldn't read {Path.GetFileName(path)}: {e.Message}"); }
            return values;
        }
    }
}
