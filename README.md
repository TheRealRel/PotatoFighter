Combat changes for Valheim. Creatures spawn with more stars in the lands you've already conquered, up to five, and some carry a modifier you can read from their coloured name. Now and then a champion turns up: a named Greydwarf or Troll with a body of its own, an element and a warband of monsters at its back. Weapon switches no longer slow you to a walk, a loaded crossbow stays loaded, blocking cancels an attack mid-swing, and a few bow fixes round it out. At the bottom are PotatoFighter's own weapons: the Kraken Axe, Rage of Hanaq and Thrym's Pair.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-stars.png)

**Creatures get more stars in the lands you've already conquered.** A fresh spawn can get extra stars on top of the game's own. Where you're still working, the biome whose boss isn't beaten yet, the odds stay close to the game's. Each biome further behind your furthest boss gets more. Progress is the world's own boss kills, so everyone on a server shares it.

| Biome | Chance of a star | Each further star | Most stars |
|---|---|---|---|
| The one you're working on, or not reached yet | 12% | 25% | 2 |
| One boss behind | 22% | 30% | 3 |
| Two bosses behind | 32% | 35% | 4 |
| Three or more bosses behind | 40% | 40% | 5 |

Lox, Deathsquitos, Serpents, Drakes and Wraiths, which the game never gives stars, only start getting them two bosses behind. Tamed animals, bosses and Epic Loot bounty targets keep their level. Creatures already in your world keep theirs too, except wild ones above the server's star limit and ones rolled by PotatoFighter 1.1.0, which get one new roll when they load.

The first two stars work as in the game: +100% health and +50% damage each. Each star past two adds +50% health and +25% damage, so a five-star creature has four and a half times the health, not six. Past two stars a creature also grows a little bigger with each one. Loot grows more gently than the game's doubling: half again per star, so a two-star creature drops about twice the normal amount instead of four times.

**From two stars, some come with a modifier,** shown by the colour of their name: a fifth of two-star creatures, and 10% more for every further star.

| Modifier | Name colour | What it does |
|---|---|---|
| Armored | Blue | Takes 35% less damage and moves a quarter slower. Never on very big creatures like Lox or Serpents. |
| Quick | Magenta | Moves about a third faster. |
| Fierce | Red | Hits 30% harder. |
| Regenerating | Green | Heals 1% of its health every second. |
| Splitting | Cyan | On death, splits into two with half its stars. The two don't split again. |

**Their young can inherit it.** A newborn gets its parent's stars, as in the game, and keeps its modifier half the time. A youngster always keeps its own when it grows up. Eggs pass on stars only.

Creature levels stay off by themselves while StarLevelSystem or Creature Level and Loot Control is installed.

**Now and then a champion turns up.** About one fresh Greydwarf or Troll in a hundred is a champion, never two within 250 metres of each other. It has a body of its own, a quarter bigger than its kind, with cracks and eyes glowing in the colour of its element, and a Norse name and title over its head. It has three to five stars and a modifier.

**Each champion carries one of six elements:** fire, frost, lightning, smoke, spirit or poison. It wears its element, puts it into 30% of every hit, and resists it. Fire and frost champions are weak to each other.

**You'll know when one is near.** Within 90 metres of one that hasn't seen you yet, its name comes up in the middle of the screen with its call. When it notices you it roars, the screen shakes a little, and a boss health bar with its stars appears at the top of the screen. While it's near, the map marks it with its trophy. When it dies, its element bursts around the body a moment later, about four metres out, so step back. It always drops exactly one trophy.

**A champion never travels alone.** It spawns with a warband of two to four monsters from its biome, who follow it and fight beside it. Kill the champion and they run from you for fifteen seconds, then go back to being ordinary monsters. Get away from it for five minutes and the warband breaks up by itself. Champions and their warbands come into bases like any monster.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-shield.png)

**Attack cancel.** Press block during an attack's windup or recovery and the attack stops at once, with your guard up, so you can parry mid-swing. A hit the swing hasn't reached never lands, while stamina already paid and a hit already dealt stay. Cancelling never lets you attack faster.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-bow.png)

**Fast bow shots aren't lost.** With a quick draw (high Bows skill, or Epic Loot's Quick Draw), the next arrow is fully drawn before the last shot's animation ends, and the game quietly dropped a release made then. Now the arrow stays drawn and flies as soon as the bow can fire. Blocking, switching weapons or dying before then cancels it without using the arrow. With Epic Loot, a cancelled attack no longer fires a Triple Shot volley.

**Weapon switches don't slow you.** Switching weapons, shields, torches or tools, and sheathing or drawing with R, no longer drops you from a run to a walk while the animation plays. Armor keeps the game's own equip time. Two choices are off by default: a switch made while sprinting can go ahead for a little stamina instead of being cancelled, and an attack can cut a switch short to swing the new weapon at once. The idea comes from Skarif's FastSwap; PotatoFighter's version is its own code, and it steps aside when FastSwap is installed.

**A loaded crossbow stays loaded.** Switch to something else and back, and it's still loaded. Each crossbow keeps its own load, modded ones too, and the bolt is only used when you fire.

If you had Potato Tweaks before, PotatoFighter takes over your attack cancel and bow choices from its settings the first time it starts.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-back.png)

**The Kraken Axe is a one-handed frost axe that always comes back.** It swings with the game's own axe attacks and fells trees. Middle mouse throws it in a straight, spinning line, and it hits whatever it meets. With your hand empty, press middle mouse again and it turns in the air, or lifts off the ground, and flies back to your hand, hitting enemies on the way. If it flies about 55 metres without hitting anything, it turns round by itself.

![Throwing the Kraken Axe out over the sea and catching it on the way back](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/catch.gif)

**Shift and middle mouse is the overhead chop.** Where it lands, the ice bursts: one blast of frost about three metres around, which slows what it hits. The chop costs less stamina as your Axes skill grows.

![The ice burst from the overhead chop](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/ice-burst.gif)

It's made from Mountains materials, and its later upgrades need materials from the Deep North. The frost in its grooves glows softly; with Potato Tweaks installed, the glow follows its "Upgrade glow" settings. An Epic Loot enchantment stays on it through every throw, and Epic Loot's Throwable isn't offered for it, since it already throws.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-back.png)

**Rage of Hanaq is a spear of black stone with fire still burning in its cracks.** It pokes with the game's own spear attacks. Middle mouse throws it point first, and once your hand is empty, middle mouse calls it back, as with the Kraken Axe.

**Hold Shift and middle mouse and it breathes fire.** A straight jet of flame runs from its tip toward where you aim, about 8 metres out and further once it's upgraded, burning whatever it touches. The jet runs on eitr, not stamina: a little to start and a little more each second, less as your Spears skill grows.

![Rage of Hanaq in the swamp at dusk](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/rage-of-hanaq.jpg)

It's made from Swamp materials, and its last upgrade needs materials from the Ashlands.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-back.png)

**Thrym's Pair is a frost axe and a warhammer, one for each hand.** They fight with the game's own dual-axe stance and its four-swing chain. The axe cuts and trains Axes, the hammer crushes and trains Clubs, and both bite with frost, with a cold mist hanging around their heads.

**Both of them throw, and both come back by themselves.** Middle mouse throws the axe, Shift and middle mouse the hammer. Each flies straight back to its hand the moment it hits something or its flight runs out, so there's nothing to call. You can throw one while the other is still out. Alt and middle mouse is a leap that strikes with both.

![Thrym's Pair in the snow](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/thryms-pair.jpg)

It's made from Mountains materials, and its later upgrades need materials from the Deep North. Put away, the two hang at your hips.

**Calling a weapon back** costs a little stamina: 15 at skill 0 in the weapon's own skill, less as the skill grows, nothing at 100. A Kraken Axe or Rage of Hanaq lying on the ground has a beam of light over it and a pin on your map until it's back in your hand, and it's remembered through a relog. It only answers when it's nearby, in the part of the world that's loaded around you.

## Settings

Under PotatoFighter in Configuration Manager, in three sections. The ones marked server are set by the server and sent to every player.

| Setting | Default | What it does |
|---|---|---|
| **1 - Weapons** | | |
| Weapon recall (server) | On | Middle mouse calls a thrown Kraken Axe or Rage of Hanaq back while the hand it was thrown from is empty. |
| Recall uses stamina (server) | On | The call costs stamina: 15 at skill 0 in the weapon's own skill, less with skill, nothing at 100. Off: free. |
| Recall map pin | On | A thrown weapon has a pin on the map until it's back in your hands. |
| Light beam | On | A beam of light over a thrown weapon lying on the ground. |
| Light beam color | Gold | The beam's colour. Its alpha is how strong the beam is at the bottom. |
| Explosion size (server) | 100 | The size of every PotatoFighter weapon's explosions, in percent of their own size (50-200). At 100 the Kraken Axe's ice burst reaches 2.9 m. |
| **2 - Combat** | | |
| Attack cancel (server) | On | Block cancels an attack's windup or recovery. |
| Keep fast bow shots | On | A fully drawn arrow let go too early waits and flies as soon as the bow can fire. |
| Fast swap (server) | On | Weapon switches and sheathing with R don't slow you to a walk. |
| Fast swap while sprinting (server) | Off | A switch made while sprinting goes ahead instead of being cancelled by the sprint, for stamina. |
| Fast swap stamina while sprinting (server) | 10 | The stamina that costs (0-50). Without that much, the switch doesn't happen. |
| Attack cuts a swap short (server) | Off | Attacking or drawing a bow during a switch finishes it at once and goes ahead with the new weapon. |
| Crossbows stay loaded (server) | On | A loaded crossbow stays loaded when you switch away and back. |
| **3 - Creatures** | | |
| Creature levels (server) | On | Extra stars and modifiers on fresh spawns, as above. |
| Creature max stars (server) | 5 | Most stars a creature can spawn with (2-10). |
| Creature star chance (server) | 100 | How likely the first extra star is, in percent of the table's chance (0-300; 0: only the game's own stars). |
| Creature modifier chance (server) | 100 | How likely a creature with two or more stars gets a modifier, in percent of the normal chance (0-300; 0: none). |
| Offspring modifier chance (server) | 50 | Chance in percent that a newborn keeps its parent's modifier. |
| Champions (server) | On | Champions, as above. Needs Creature levels. |
| Champion chance (server) | 100 | How often a Greydwarf or Troll spawns as a champion, in percent of the normal chance (0-500; 0: no champions). |
| Champion effects | On | Champions' flames, frost, sparks and smoke on your screen. Off saves a little frame time; they still fight with their element. |
| Champion warbands (server) | On | A champion spawns with a warband of monsters from its biome. |
| Champion warband smallest (server) | 2 | The fewest monsters in a warband, not counting the champion (0-8). |
| Champion warband largest (server) | 4 | The most monsters in a warband, not counting the champion (0-8). |

Bug reports go to [GitHub Issues](https://github.com/TheRealRel/PotatoFighter/issues), where the source lives too. Questions are welcome on Discord: [relanebeis](https://discord.com/users/373574370267889674).

Every player and the server need PotatoFighter, along with [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/). Attack cancel and the bow fix are adapted from EpicLoot Progression Fix (MIT).

The code is under the MIT License. The models and textures of the Kraken Axe, Rage of Hanaq, Thrym's Pair and the champions, the icon, page icons and screenshots are © TheRealRel under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/): free to share and adapt with credit, but not for commercial use. See LICENSE for the details.
