// PotatoFighter's own magical thrown weapons: the ones that fly back to the hand when called (Recall.cs) instead of being
// handed back where they lie. Each weapon registers itself when it's made: the Kraken Axe (2026-10-25) and Rage of Hanaq
// (2026-11-20, the user: "it can be called, like the kraken axe").
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotatoFighter
{
    internal sealed class Returning
    {
        internal string Prefab;
        // Past this many seconds in the air without a hit it turns round by itself (the Kraken Axe); 0: it falls and lands
        // like any spear, and comes back only when called.
        internal float MaxFlightSeconds;
        // Degrees a second it tumbles end over end on its way back; 0: it flies straight, butt first to the hand.
        internal float SpinPerSecond;
        // Degrees a second it rolls on its own long axis on its way back (Rage of Hanaq, like its throw); 0: no roll.
        internal float RollPerSecond;
        // Its model for the way back, under the given parent, in the weapon frame (haft +Z, head at +Z).
        internal Func<Transform, string, GameObject> Model;
        // The catch. null: the game's interact reach, the hand going out (the Kraken Axe). Otherwise a state of the player's
        // animator whose start is played so that CatchPeak seconds in (its pose then) meets the weapon's arrival, then
        // blended back to walking (Rage of Hanaq: the spear throw's wind-up, the hand raised back).
        internal string CatchState;
        internal float CatchPeak;
        // In its last CatchPeak seconds it turns from its flight into the hand's own grip, so it arrives lying as the hand
        // will hold it (Rage of Hanaq, after test-c31: "the spear flips in the hand").
        internal bool AlignToHand;
        // Comes back point first instead of butt first, turning round toward the player over its first moments (Rage of
        // Hanaq, the user after test-c39: "The spear arrives point facing out, but the spear is held downwards", then chose
        // "Point toward me").
        internal bool PointFirst;

        private static readonly Dictionary<string, Returning> all = new Dictionary<string, Returning>();

        internal static void Register(Returning weapon)
        {
            all[weapon.Prefab] = weapon;
            Plugin.OwnWeapons.Add(weapon.Prefab);
        }

        internal static Returning Get(string prefab) => prefab != null && all.TryGetValue(prefab, out var w) ? w : null;

        internal static Returning Of(ItemDrop.ItemData item) => item?.m_dropPrefab ? Get(item.m_dropPrefab.name) : null;
    }
}
