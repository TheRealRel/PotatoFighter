Combat changes for Valheim. Creatures spawn with more stars in the lands you've already conquered, up to five, and some carry a modifier you can read from their coloured name. Now and then a champion turns up: a named Greydwarf or Troll with a body of its own, an element and a warband of monsters at its back. Weapon switches no longer slow you to a walk, a loaded crossbow stays loaded, blocking cancels an attack mid-swing, and a few bow fixes round it out. Archers get eight quivers, a zoom, arrows that fly true and can be picked up again, and a kick. At the bottom are PotatoFighter's own weapons: the Kraken Axe, Rage of Hanaq and Thrym's Pair.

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

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-quiver-meadows.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-quiver-blackforest.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-quiver-swamp.png)

**Eight quivers, one for each biome from the Meadows to the Deep North.** Each is made where that biome's bow is made, and each draws your bow quicker than the last. The first three:

| Quiver | Draw | Arrows | Perk |
|---|---|---|---|
| Hunter's Quiver (Meadows) | 5% quicker | 3 stacks | |
| Greywood Quiver (Black Forest) | 6.25% quicker | 3 stacks | |
| Bog Quiver (Swamp) | 7.5% quicker | 3 stacks | +8 poison on every arrow |

The other five are yours to find, each with an element of its own and, further on, a perk to go with it.

Right-click a quiver to put it on. With Equipment and Quick Slots it goes in a quiver slot, and the arrow slots next to it hold its stacks; without it, the best quiver you carry counts as worn. It hangs on the right hip, across the back, or tilted across the small of the back, in three sizes, and other players see it where you put it. With Potato Dye you can nudge it into place.

![The quivers](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/quivers.jpg)

**Better archery.** Hold right mouse while drawing to zoom in, with a quiet breath as you settle; let the arrow go with it still held and the zoom stays for the next shot. Press E to let a draw down without shooting, and no arrow is used. Arrows fly faster and straighter and drop a little more, so aim a touch high far out. Some arrows can be picked up again where they land, by how sturdy they are; the rest stay stuck for a minute, darkened. You can make 20 wooden arrows from 8 wood anywhere. With a bow out, middle mouse kicks. The arrow shows on the string as you draw, and drawing while crouched keeps you crouched.

PotatoFighter takes over from Better Archery, so remove it. Its leather quiver goes with it: take your arrows out of its slots first.

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-axe-back.png)

**The Kraken Axe** is a frost axe that always comes back.

![The Kraken Axe](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/kraken-axe.jpg)

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-hanaq-back.png)

**Rage of Hanaq** is a spear of black stone with fire still burning in its cracks.

![Rage of Hanaq in the swamp at dusk](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/rage-of-hanaq.jpg)

![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-front.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-turned.png) ![](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/icon-thrym-back.png)

**Thrym's Pair** is a frost axe and a warhammer, one for each hand.

![Thrym's Pair in the snow](https://raw.githubusercontent.com/TheRealRel/PotatoFighter/main/docs/images/thryms-pair.jpg)

The rest is for you to find out.

## Settings

Under PotatoFighter in Configuration Manager, in four sections. The ones marked server are set by the server and sent to every player.

| Setting | Default | What it does |
|---|---|---|
| **1 - Weapons** | | |
| Weapon recall (server) | On | Middle mouse calls a thrown weapon back while the hand it was thrown from is empty. |
| Recall uses stamina (server) | On | The call costs stamina: 15 at skill 0 in the weapon's own skill, less with skill, nothing at 100. Off: free. |
| Recall map pin | On | A thrown weapon has a pin on the map until it's back in your hands. |
| Light beam | On | A beam of light over a thrown weapon lying on the ground. |
| Light beam color | Gold | The beam's colour. Its alpha is how strong the beam is at the bottom. |
| Explosion size (server) | 100 | The size of every PotatoFighter weapon's explosions, in percent of their own size (50-200). |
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
| **4 - Archery** | | |
| Quiver place | Hip | Where your quiver hangs: Hip, Back, LowerBack or Hidden. |
| Quiver size | Whole | Half, ThreeQuarters or Whole (about 60 cm long). |
| Bow zoom | On | Holding Bow zoom key while drawing zooms in. |
| Bow zoom key | Mouse1 | The key held to zoom (Mouse1 is right mouse). While drawing, it no longer raises the bow to block. |
| Bow zoom strength | 2 | How far the zoom goes (1.25-4). |
| Bow zoom breath | On | A quiet breath in and out with the zoom. |
| Bow draw cancel | On | Bow draw cancel key lets a draw down without shooting. |
| Bow draw cancel key | E | The key that cancels a draw. |
| Arrow speed (server) | 70 | Bow arrows' speed at full draw, in m/s (0-150). They fly without spread and leave from the bow hand. 0: the game's own. |
| Arrow drop (server) | 15 | How fast bow arrows fall (0-40). 0: the game's own. |
| Arrow pickup (server) | On | Shot arrows and bolts can come back, by the odds in Arrow pickup chances. |
| Arrow pickup chances (server) | List | Each ammo's chance from 0 to 1, split by semicolons. After a > comes what comes back instead. |
| Wooden arrows anywhere (server) | On | 20 wooden arrows from 8 wood without a workbench. |
| Bow kick | On | Middle mouse with a bow out kicks. |
| Nocked arrow | On | The arrow shows on the string as you draw. Only you see it. |
| Crouch draw | On | Drawing crouched keeps you crouched. |

Bug reports go to [GitHub Issues](https://github.com/TheRealRel/PotatoFighter/issues), where the source lives too. Questions are welcome on Discord: [relanebeis](https://discord.com/users/373574370267889674).

Every player and the server need PotatoFighter, along with [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/) and [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/). Attack cancel and the bow fix are adapted from EpicLoot Progression Fix (MIT). The archery is written to play the way Better Archery did; the breath in is "083571_inhale" from Pixabay (Pixabay Content License).

The code is under the MIT License. The models and textures of the Kraken Axe, Rage of Hanaq, Thrym's Pair, the champions and the quivers, the icon, page icons and screenshots are © TheRealRel under [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/): free to share and adapt with credit, but not for commercial use. See LICENSE for the details.
