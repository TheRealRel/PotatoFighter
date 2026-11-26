// PotatoFighter - champions (Valheim): a rare fresh spawn becomes a named champion with more stars, a modifier and one of
// six elements (the user's choice, 2026-11-08: fire, frost, lightning, smoke, spirit, poison; random). The element is worn
// as the game's own status effect look (the flames, frost, sparks or smoke the game puts on a burning, frozen or shocked
// creature), part of each hit becomes that element's damage (so the game's own burning, frost, lightning, poison and
// spirit effects follow), and the champion resists its own element. Its trophy always drops, exactly one.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    internal static class Champions
    {
        internal enum Element { None, Fire, Frost, Lightning, Smoke, Spirit, Poison }
        internal static readonly string[] ElementNames = { "", "fire", "frost", "lightning", "smoke", "spirit", "poison" };

        // ZDO key: the champion's element (0: not a champion). Its name goes in the game's own hover-name key, which every
        // player's game already shows.
        internal static readonly int Key = "PotatoFighter_Champion".GetStableHashCode();

        private const float BaseChance = 0.01f, Spacing = 250f, Growth = 1.25f, DungeonHeight = 4500f;
        internal const float ElementShare = 0.3f;

        internal static Element Get(Character c) => (Element)(Creatures.Zdo(c)?.GetInt(Key) ?? 0);
        internal static bool Is(Character c) => Get(c) != Element.None;
        internal static string NameOf(Character c) => Creatures.Zdo(c)?.GetString(ZDOVars.s_overrideHoverName) ?? "";

        // A fresh natural spawn, on its owner, after its stars and modifier are rolled. Monsters only (not deer, birds...),
        // never event creatures, never two champions within Spacing of each other (among loaded creatures).
        internal static bool TryMake(Character c, int most)
        {
            if (!Plugin.ChampionsOn.Value || most <= 0) return false;
            if (!(c.GetComponent<BaseAI>() is MonsterAI ai) || ai.IsEventCreature()) return false;
            // Only the creatures with their own champion body: Greydwarf and Troll (the user, 2026-11-21: "We have two
            // champions- greydwarf and troll", then "Greydwarf and Troll only"; until test-c36 any monster could be one).
            if (!ChampionBody.Has(c)) return false;
            if (Bands.IsMember(c)) return false;   // a champion's band member stays an ordinary creature
            float chance = BaseChance * Plugin.ChampionChance.Value / 100f;
            if (Random.value >= chance) return false;
            if (Character.GetAllCharacters().Any(o => o && o != c && Is(o) && Vector3.Distance(o.transform.position, c.transform.position) < Spacing)) return false;
            Make(c, most, Element.None);
            return true;
        }

        // Stars: the place's most + 1, at least 3, capped by Creature max stars and 5. One modifier (never Splitting).
        internal static void Make(Character c, int most, Element element)
        { MakeNow(c, most, element); }
        private static void MakeNow(Character c, int most, Element element)
        {
            var zdo = Creatures.Zdo(c);
            if (zdo == null) return;
            int stars = Mathf.Min(Mathf.Max(most + 1, 3), Mathf.Min(5, Plugin.CreatureMaxStars.Value));
            if (c.GetLevel() != stars + 1) c.SetLevel(stars + 1);
            zdo.Set(Creatures.ModKey, 0);
            Creatures.Assign(c, Creatures.PickModifier(c, false));
            if (element == Element.None) element = (Element)Random.Range(1, ElementNames.Length);
            string name = MakeName(element);
            zdo.Set(Key, (int)element);
            zdo.Set(ZDOVars.s_overrideHoverName, name);
            var p = c.transform.position;
            Plugin.Log.LogInfo($"[Champion] {Utils.GetPrefabName(c.gameObject)} became {name} ({ElementNames[(int)element]}, {stars} stars, {Creatures.Get(c)}) in {Heightmap.FindBiome(p)} at ({p.x:0}, {p.z:0})");
            Bands.Make(c);       // its band first (Bands.cs), so the warning the look can show at once names it (test-c22)
            Attach(c, "made");   // its look goes on now, on its owner's game, before it is drawn as a plain creature
        }

        // ------------------------------------------------------------------ names
        private static readonly string[] Given =
        {
            "Ulfrik", "Hrafna", "Bjarni", "Sigrun", "Thorgrim", "Ragna", "Eirik", "Astrid", "Halvard", "Gunnhild", "Skarde", "Ingrid",
            "Vemund", "Thyra", "Orm", "Ylva", "Brand", "Svala", "Kolbein", "Hild", "Grimar", "Asa", "Steinar", "Jorunn",
        };

        private static readonly string[][] Titles =
        {
            new string[0],
            new[] { "Emberhand", "the Scorched", "Ashmaw", "Flamebeard", "the Kindler", "Cinderjaw" },
            new[] { "Frostborn", "the Rimecold", "Icefang", "Winterheart", "the Frozen", "Hoarbreath" },
            new[] { "Stormcaller", "the Thunderstruck", "Sparkfang", "Skyfire", "the Crackling", "Thundermaw" },
            new[] { "Smokecloak", "the Smothering", "Ashveil", "the Choking", "the Hazed", "Reekmantle" },
            new[] { "the Hollow", "Ghostfire", "the Grave-lit", "the Pale", "Soulburner", "the Unresting" },
            new[] { "Venomtongue", "the Blighted", "Rotfang", "Bilebrand", "the Festering", "Gallmaw" },
        };

        private static string MakeName(Element element) =>
            Given[Random.Range(0, Given.Length)] + " " + Titles[(int)element][Random.Range(0, Titles[(int)element].Length)];

        // Name colours on the health bar: fire orange, frost ice blue, lightning pale yellow, smoke grey, spirit violet
        // (a light one, readable as text; blue until test-c7), poison green.
        internal static readonly Color[] Colors =
        {
            Color.white, new Color(1f, 0.55f, 0.15f), new Color(0.55f, 0.85f, 1f), new Color(1f, 0.95f, 0.55f),
            new Color(0.7f, 0.7f, 0.7f), new Color(0.70f, 0.50f, 1f), new Color(0.45f, 0.95f, 0.3f),
        };

        // Tameable kinds (wolves, boars, lox...) show their name through Tameable, which skips the hover-name key. A tamed
        // champion keeps its champion name until its owner gives it one.
        [HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverName))]
        internal static class TameableName
        {
            private static void Postfix(Tameable __instance, ref string __result)
            {
                if (!Creatures.On) return;
                var c = __instance.GetComponent<Character>();
                if (!c || !Is(c)) return;
                if (c.IsTamed() && __instance.GetText().RemoveRichTextTags().Length > 0) return;
                string name = NameOf(c);
                if (name.Length > 0) __result = name;
            }
        }

        // ------------------------------------------------------------------ fighting
        // On the owner of the one hit (where damage is applied): a champion's hit turns ElementShare of its physical damage
        // into its element (smoke: no damage type, so nothing yet).
        internal static void OnHit(HitData hit)
        {
            var attacker = hit.GetAttacker();
            if (!attacker) return;
            var element = Get(attacker);
            if (element == Element.None || element == Element.Smoke) return;
            float physical = hit.m_damage.GetTotalPhysicalDamage();
            if (physical <= 0f) return;
            float keep = 1f - ElementShare, moved = physical * ElementShare;
            hit.m_damage.m_blunt *= keep; hit.m_damage.m_slash *= keep; hit.m_damage.m_pierce *= keep;
            switch (element)
            {
                case Element.Fire: hit.m_damage.m_fire += moved; break;
                case Element.Frost: hit.m_damage.m_frost += moved; break;
                case Element.Lightning: hit.m_damage.m_lightning += moved; break;
                case Element.Spirit: hit.m_damage.m_spirit += moved; break;
                case Element.Poison: hit.m_damage.m_poison += moved; break;
            }
        }

        // Resists its own element; fire and frost are weak to each other. Set on every player's copy (damage is applied on
        // the owner's, which may change).
        private static void Resist(Character c, Element element)
        {
            switch (element)
            {
                case Element.Fire: c.m_damageModifiers.m_fire = HitData.DamageModifier.Resistant; c.m_damageModifiers.m_frost = HitData.DamageModifier.Weak; break;
                case Element.Frost: c.m_damageModifiers.m_frost = HitData.DamageModifier.Resistant; c.m_damageModifiers.m_fire = HitData.DamageModifier.Weak; break;
                case Element.Lightning: c.m_damageModifiers.m_lightning = HitData.DamageModifier.Resistant; break;
                case Element.Spirit: c.m_damageModifiers.m_spirit = HitData.DamageModifier.Resistant; break;
                case Element.Poison: c.m_damageModifiers.m_poison = HitData.DamageModifier.Resistant; break;
            }
        }

        // ------------------------------------------------------------------ loot and death
        // Its trophy always drops, exactly one; everything else drops as for any creature of its stars. On the owner,
        // when it dies. It runs after the other mods' drop patches (Priority.Last): Potato Tweaks' "Multiply trophies
        // too" turned a champion's trophy into 3 and this kept them (test-c14, the user: "4 trophies all at once is too
        // much"). The old x3 on its other drops is gone: on top of the stars' x2.5 and Tweaks' x3 it made about x22 of a
        // plain Troll (the user, 2026-11-15: "Why the fuck would 22x drops be okay?", then "Yes, remove it").
        [HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        internal static class Loot
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(CharacterDrop __instance, List<KeyValuePair<GameObject, int>> __result)
            {
                if (!Creatures.On || __result == null) return;
                var c = __instance.GetComponent<Character>();
                if (!c || !Is(c)) return;
                GameObject trophy = null;
                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    var item = __result[i];
                    if (!IsTrophy(item.Key)) continue;
                    if (!trophy) trophy = item.Key;
                    __result.RemoveAt(i);
                }
                if (!trophy) trophy = __instance.m_drops?.FirstOrDefault(d => d != null && IsTrophy(d.m_prefab))?.m_prefab;
                if (trophy) __result.Add(new KeyValuePair<GameObject, int>(trophy, 1));
            }

            private static bool IsTrophy(GameObject prefab)
            {
                var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
                return item && item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy;
            }
        }

        // On the owner, an untamed champion bursts (ChampionFx.SendBurst).
        [HarmonyPatch(typeof(Character), nameof(Character.OnDeath))]
        internal static class Death
        {
            private static void Prefix(Character __instance)
            { PrefixNow(__instance); }
            private static void PrefixNow(Character __instance)
            {
                if (!Creatures.On || !Is(__instance)) return;
                var element = Get(__instance);
                ChampionBody.Dying = element;                       // its corpse gets its body (Ragdoll.Setup runs inside OnDeath)
                var p = __instance.transform.position;
                Plugin.Log.LogInfo($"[Champion] {NameOf(__instance)} ({Utils.GetPrefabName(__instance.gameObject)}, {ElementNames[(int)element]}) died at ({p.x:0}, {p.z:0})");
                var view = Creatures.View(__instance);
                if (!view || !view.IsValid() || !view.IsOwner()) return;
                if (!__instance.IsTamed()) ChampionFx.SendBurst(__instance, element);
            }

            private static void Finalizer() => ChampionBody.Dying = Element.None;
        }

        // ------------------------------------------------------------------ look
        // On every player's game, the moment a champion exists there: when it is made (Make, on its owner), when it is
        // loaded already a champion (Creatures.Loaded, Character.Awake), and by the Ticker's sweep once a second for the
        // rest (a champion whose element reached this game after the creature did). In test-c6 only the sweep did this,
        // so a champion stood up to a second as a plain creature and then changed (the user, 2026-11-12: "the greydwarf
        // spawns in, then converts to our champion").
        internal static void Attach(Character c, string how = "sweep")
        {
            if (!Creatures.On || !Is(c) || c.GetComponent<Look>()) return;
            c.gameObject.AddComponent<Look>().Begin(how);
        }

        // The element's look is the game's own status effect look (StatusEffect.TriggerStartEffects: centred, sized to the
        // creature's radius x 2, parented). The game's copies are networked objects with a burning sound loop; ours are
        // local copies without the network parts and sounds, made on every player's game from the champion's ZDO key.
        private static readonly Dictionary<Element, GameObject> templates = new Dictionary<Element, GameObject>();
        private static GameObject holder;

        internal static GameObject Template(Element element)
        {
            if (templates.TryGetValue(element, out var made)) return made;
            templates[element] = null;
            string seName = element == Element.Frost ? "Frost" : element == Element.Lightning ? "Lightning" : element == Element.Smoke ? "Smoked" : "Burning";
            // Burning: orange (0), blue (1), green (2). Spirit wore the blue one until test-c7: white flames in a cyan
            // glow and light, beside violet cracks and eyes. The user, 2026-11-12: "Keeping it one color would be best".
            // Violet is the one hue no other element uses, so spirit's flame becomes violet: the green copy (the only
            // one whose flames carry a tint: the game made it by colouring the same parts) with every colour turned to
            // the violet of its cracks.
            int variant = element == Element.Poison || element == Element.Spirit ? 2 : 0;
            var se = ObjectDB.instance ? ObjectDB.instance.GetStatusEffect(seName.GetStableHashCode()) : null;
            var data = se?.m_startEffects?.m_effectPrefabs?.FirstOrDefault(d => d != null && d.m_enabled && d.m_prefab &&
                (d.m_variant < 0 || d.m_variant == variant) && d.m_prefab.GetComponentInChildren<ParticleSystem>(true));
            if (data == null)
            {
                Plugin.Log.LogWarning($"[Champion] the game's {seName} look wasn't found; {ElementNames[(int)element]} champions show none.");
                return null;
            }
            if (!holder)
            {
                holder = new GameObject("PotatoFighter_ChampionLooks");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);
            }
            var copy = Object.Instantiate(data.m_prefab, holder.transform);   // inactive: no Awake runs
            copy.name = "PotatoFighter_Champion_" + ElementNames[(int)element];
            foreach (var sync in copy.GetComponentsInChildren<ZSyncTransform>(true)) Object.DestroyImmediate(sync);
            foreach (var view in copy.GetComponentsInChildren<ZNetView>(true)) Object.DestroyImmediate(view);
            foreach (var timed in copy.GetComponentsInChildren<TimedDestruction>(true)) Object.DestroyImmediate(timed);
            foreach (var audio in copy.GetComponentsInChildren<AudioSource>(true))
                if (audio && audio.gameObject != copy) Object.DestroyImmediate(audio.gameObject);
            string recoloured = element == Element.Spirit ? ", " + Rehue(copy, ChampionBody.HueOf(element)) : "";
            templates[element] = copy;
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {ElementNames[(int)element]} look from the game's {data.m_prefab.name} (variant {data.m_variant}){recoloured}");
            return copy;
        }

        // Turns every clearly coloured colour in a copied effect to one hue, the way the game made its green and blue
        // burning looks from the orange one: particle start colours, colours over a particle's life, lights, and the
        // particle materials' own colours (as copies; the game's materials aren't touched). Greys, whites and blacks
        // stay. Saturation is held to 0.8 so a violet doesn't go too dark to see.
        private const float RehueFrom = 0.25f, RehueSaturation = 0.8f;

        internal static string Rehue(GameObject copy, float hue)
        {
            int colours = 0, lights = 0, materials = 0;
            Color Turn(Color c)
            {
                Color.RGBToHSV(c, out _, out float sat, out float value);
                if (sat < RehueFrom || value < 0.05f) return c;
                var turned = Color.HSVToRGB(hue, Mathf.Min(sat, RehueSaturation), value, true);
                turned.a = c.a;
                colours++;
                return turned;
            }
            Gradient TurnGradient(Gradient g)
            {
                if (g == null) return null;
                var keys = g.colorKeys;
                for (int i = 0; i < keys.Length; i++) keys[i].color = Turn(keys[i].color);
                var turned = new Gradient { mode = g.mode };
                turned.SetKeys(keys, g.alphaKeys);
                return turned;
            }
            ParticleSystem.MinMaxGradient TurnAll(ParticleSystem.MinMaxGradient g)
            {
                switch (g.mode)
                {
                    case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(Turn(g.color));
                    case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(Turn(g.colorMin), Turn(g.colorMax));
                    case ParticleSystemGradientMode.Gradient: return new ParticleSystem.MinMaxGradient(TurnGradient(g.gradient));
                    case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(TurnGradient(g.gradientMin), TurnGradient(g.gradientMax));
                    default: return new ParticleSystem.MinMaxGradient(TurnGradient(g.gradient)) { mode = g.mode };
                }
            }
            var remade = new Dictionary<Material, Material>();
            foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = TurnAll(main.startColor);
                var life = ps.colorOverLifetime;
                if (life.enabled) life.color = TurnAll(life.color);
            }
            foreach (var renderer in copy.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var mats = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (!mat) continue;
                    if (!remade.TryGetValue(mat, out var turned))
                    {
                        turned = null;
                        foreach (var name in new[] { "_Color", "_TintColor", "_EmissionColor" })
                        {
                            if (!mat.HasProperty(name)) continue;
                            var before = mat.GetColor(name);
                            int counted = colours;
                            var after = Turn(before);
                            if (colours == counted) continue;
                            if (!turned) { turned = new Material(mat); materials++; }
                            turned.SetColor(name, after);
                        }
                        remade[mat] = turned;
                    }
                    if (turned) { mats[i] = turned; changed = true; }
                }
                if (changed) renderer.sharedMaterials = mats;
            }
            foreach (var light in copy.GetComponentsInChildren<Light>(true))
            {
                int counted = colours;
                light.color = Turn(light.color);
                if (colours != counted) lights++;
            }
            return $"{colours} colours turned to hue {hue * 360f:0} ({lights} lights, {materials} materials copied)";
        }

        internal class Look : MonoBehaviour
        {
            private Character character;
            private GameObject effect;
            private GameObject endEffect;   // the look on its club's end (ChampionBody.ClubEnd)
            private Vector3 lastSet;
            private float next;
            private bool alerted, warned;   // warned: the 90 m warning shown for this approach
            private float growth = Growth;
            // Its marker on the minimap and the map (the user, 2026-11-21: "Champions need a map marker on the mini map and
            // map"; chose the creature's trophy as the icon and "while it's nearby"). Only on this player's game, never
            // saved: your game only has the champions near you (roughly 100-150 m), so the marker follows it live and goes
            // when it dies, is tamed, or is no longer near. Pin type Boss (its filter and size); icon its trophy.
            private Minimap.PinData pin;

            // Called right after the component is added (not Unity's Start, which waits for the next frame): body, size
            // and element look are all on before the creature is first drawn.
            internal void Begin(string how)
            { BeginNow(how); }
            private void BeginNow(string how)
            {
                character = GetComponent<Character>();
                Resist(character, Get(character));
                alerted = Creatures.Zdo(character)?.GetBool(ZDOVars.s_alert) ?? false;   // already alert when loaded: no roar
                ChampionBody.Wear(character, Get(character));   // a new body, for creatures that have one (ChampionBody)
                ChampionBody.EnsureClubSet(character);          // a champion Troll always swings its club (the Log set)
                growth = ChampionBody.Has(character) ? ChampionBody.Growth : Growth;
                Grow();   // before the element look: its size comes from the creature's radius, which includes the size
                Tick();
                next = Time.time + 0.5f;
            }

            // 25% bigger (ChampionBody.Growth with a new body; also 25% now) (not in dungeons). Grows again only when
            // something else has changed the size since. Checked every frame: one comparison.
            private void Grow()
            {
                if (transform.position.y < DungeonHeight && transform.localScale != lastSet)
                {
                    transform.localScale *= growth;
                    lastSet = transform.localScale;
                }
            }

            private void Update()
            {
                if (!character) return;
                Grow();
                if (pin != null) pin.m_pos = transform.position;
                if (Time.time < next) return;
                next = Time.time + 0.5f;
                Tick();
            }

            private void Tick()
            { TickNow(); }
            private void TickNow()
            {
                var element = Get(character);
                if (element == Element.None || !Creatures.On) { Destroy(this); return; }
                // Roar: it has just turned alert (the game's synced flag), you're near, and it isn't tame.
                var zdo = Creatures.Zdo(character);
                bool alertNow = zdo != null && zdo.GetBool(ZDOVars.s_alert);
                // The earlier warning (the user, 2026-11-16: "needs to happen to give people enough time to run or fight"; chose
                // the warning only): within 90 m (3x the game's 30 m sight) of a champion that hasn't noticed you, once per approach
                // (again after you were 110 m away).
                if (Player.m_localPlayer && !character.IsTamed() && !character.IsDead())
                {
                    float d = Vector3.Distance(Player.m_localPlayer.transform.position, transform.position);
                    if (!warned && !alertNow && d < ChampionFx.WarnRange) { warned = true; ChampionFx.Warn(character, element); }
                    else if (warned && d > ChampionFx.WarnReset) warned = false;
                }
                if (alertNow && !alerted && !character.IsTamed() && !character.IsDead() && Player.m_localPlayer &&
                    Vector3.Distance(Player.m_localPlayer.transform.position, transform.position) < ChampionFx.NoticeRange)
                    ChampionFx.Notice(character, element);
                alerted = alertNow;
                Mark(!character.IsDead() && !character.IsTamed());
                ChampionBody.Refresh();   // the body's glow follows the bloom setting
                ChampionBody.KeepClub(character);   // the club in its hand, at the champion's size
                bool show = Plugin.ChampionEffects.Value && !character.IsDead() && !ChampionFx.Headless;   // a dedicated server draws nothing
                // A champion with a club has its look only on the club's end (no palm, no whole-body look).
                if (show && !effect && !ChampionBody.LookOnClubOnly(character))
                {
                    var template = Template(element);
                    if (template)
                    {
                        // With a new body the look sits in its big claw hand, smaller (ChampionBody.Palm); otherwise
                        // on the whole creature, as the game puts a status effect's look.
                        var palm = ChampionBody.Palm(character);
                        float scale = character.GetRadius() * 2f * (palm ? ChampionBody.PalmShare : 1f);
                        effect = Instantiate(template, palm ? palm.position : character.GetCenterPoint(), palm ? palm.rotation : transform.rotation);
                        effect.transform.localScale = new Vector3(scale, scale, scale);
                        effect.transform.SetParent(palm ? palm : transform, true);
                    }
                }
                else if (!show && effect) Destroy(effect);
                // The same look, half the Greydwarf palm's share, on the club's end (the user, 2026-11-14: "subtle"). It goes with the
                // club when the club goes, and is made again here when the club is back.
                var end = ChampionBody.ClubEnd(character);
                if (show && end && !endEffect)
                {
                    var template = Template(element);
                    if (template)
                    {
                        float scale = character.GetRadius() * 2f * ChampionBody.ClubEndShare;
                        endEffect = Instantiate(template, end.position, end.rotation);
                        endEffect.transform.localScale = new Vector3(scale, scale, scale);
                        endEffect.transform.SetParent(end, true);
                        if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {NameOf(character)}'s {ElementNames[(int)element]} look on its club's end: size {scale:0.###}");
                    }
                }
                else if ((!show || !end) && endEffect) Destroy(endEffect);
            }

            private void Mark(bool want)
            {
                if (!Minimap.instance) return;   // a dedicated server has no map
                if (!want)
                {
                    if (pin != null) { Minimap.instance.RemovePin(pin); pin = null; }
                    return;
                }
                if (pin != null) return;
                // The champion's own name from its ZDO. Not GetHoverName: the first mark is made inside Character.Awake, before
                // the creature's Tameable is awake, and its GetName threw (test-c37's log, a NullReferenceException).
                string name = NameOf(character);
                pin = Minimap.instance.AddPin(transform.position, Minimap.PinType.Boss, Localization.instance.Localize(string.IsNullOrEmpty(name) ? character.m_name : name), false, false);
                var icon = TrophyIcon(character);
                if (icon) pin.m_icon = icon;   // read when the map draws the marker; the boss icon if it has no trophy
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {NameOf(character)}: map marker on ({(icon ? "trophy " + icon.name : "boss icon, no trophy")})");
            }

            private void OnDestroy()
            {
                if (pin != null && Minimap.instance) Minimap.instance.RemovePin(pin);
                pin = null;
                if (effect) Destroy(effect);
                if (endEffect) Destroy(endEffect);
                ChampionBody.Undress(gameObject);
            }
        }

        // The creature's trophy picture (the first trophy in its drop list), or null.
        private static Sprite TrophyIcon(Character c)
        {
            var drops = c.GetComponent<CharacterDrop>()?.m_drops;
            if (drops == null) return null;
            foreach (var d in drops)
            {
                var item = d?.m_prefab ? d.m_prefab.GetComponent<ItemDrop>() : null;
                if (item && item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy) return item.m_itemData.GetIcon();
            }
            return null;
        }
    }
}
