// PotatoFighter - champions, round 2 (Valheim; the user's picks, 2026-11-09): the boss health bar, the roar and "NAME has
// noticed you", enrage below 30% health (attacks come sooner) and a burst of
// its element when it dies. Champions.Look (on every player's game) drives the roar and the enrage.
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotatoFighter
{
    internal static class ChampionFx
    {
        // A dedicated server draws nothing: no sounds or effects there.
        internal static bool Headless => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        // ------------------------------------------------------------------ boss health bar
        // The game gives a creature the boss bar (top of the screen, wide, shown while it's alerted within 100 m) when
        // Character.IsBoss() is true, checked in EnemyHud's TestShow, ShowHud and UpdateHuds. Champions get the same bar
        // there only, so nothing else in the game treats them as bosses (music, boss counts, kill stats). Tamed champions
        // keep the normal bar.
        internal static bool HudBoss(Character c) => c.IsBoss() || (Creatures.On && Champions.Is(c) && !c.IsTamed());

        private static bool ChampionBar(Character c) => c && !c.IsBoss() && HudBoss(c);

        private static readonly AccessTools.FieldRef<EnemyHud, Vector3> RefPoint = AccessTools.FieldRefAccess<EnemyHud, Vector3>("m_refPoint");
        private static readonly AccessTools.FieldRef<EnemyHud, System.Collections.IDictionary> Huds = AccessTools.FieldRefAccess<EnemyHud, System.Collections.IDictionary>("m_huds");
        private static readonly System.Type HudType = AccessTools.Inner(typeof(EnemyHud), "HudData");
        private static readonly FieldInfo HudAlerted = AccessTools.Field(HudType, "m_alerted");
        internal static readonly FieldInfo HudGui = AccessTools.Field(HudType, "m_gui");

        // The game's boss rule is "alerted and within 100 m", and nothing closer. A champion also shows its bar within the
        // normal 10 m, so walking up to one still shows it.
        [HarmonyPatch(typeof(EnemyHud), "TestShow")]
        internal static class BarShow
        {
            private static bool Prefix(EnemyHud __instance, Character c, ref bool __result)
            {
                if (!ChampionBar(c)) return true;
                float d = (c.transform.position - RefPoint(__instance)).sqrMagnitude;
                var ai = c.GetBaseAI();
                __result = d < __instance.m_maxShowDistance * __instance.m_maxShowDistance ||
                           (ai && ai.IsAlerted() && d < __instance.m_maxShowDistanceBoss * __instance.m_maxShowDistanceBoss);
                return false;
            }
        }

        [HarmonyPatch(typeof(EnemyHud), "ShowHud")]
        internal static class BarMake
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) => SwapIsBoss(code, "ShowHud", 1);
        }

        // A bar's kind is picked once, when it's made. A champion tamed while its boss bar is up (or a bar made before the
        // champion's name arrived) is taken down first, so the game makes the right kind again: the boss bar has no
        // alert icons, and the normal path would read them.
        [HarmonyPatch(typeof(EnemyHud), "UpdateHuds")]
        internal static class BarUpdate
        {
            private static readonly List<Character> wrong = new List<Character>();

            private static void Prefix(EnemyHud __instance)
            {
                if (!Creatures.On || HudAlerted == null) return;
                var huds = Huds(__instance);
                if (huds == null) return;
                wrong.Clear();
                foreach (System.Collections.DictionaryEntry pair in huds)
                {
                    var c = pair.Key as Character;
                    if (!c || c.IsPlayer() || c.IsBoss() || pair.Value == null || !Champions.Is(c)) continue;   // players' bars have no alert icons either
                    bool bossKind = HudAlerted.GetValue(pair.Value) == null;
                    if (bossKind != HudBoss(c)) wrong.Add(c);
                }
                foreach (var c in wrong) __instance.RemoveCharacterHud(c);
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) => SwapIsBoss(code, "UpdateHuds", 3);
        }

        private static IEnumerable<CodeInstruction> SwapIsBoss(IEnumerable<CodeInstruction> code, string where, int expected)
        {
            var isBoss = AccessTools.Method(typeof(Character), nameof(Character.IsBoss));
            var mine = AccessTools.Method(typeof(ChampionFx), nameof(HudBoss));
            int swapped = 0;
            foreach (var i in code)
            {
                if ((i.opcode == OpCodes.Callvirt || i.opcode == OpCodes.Call) && i.operand is MethodInfo m && m == isBoss)
                {
                    i.opcode = OpCodes.Call;
                    i.operand = mine;
                    swapped++;
                }
                yield return i;
            }
            if (swapped != expected) Plugin.Log.LogWarning($"[Champion] boss bar: EnemyHud.{where} has {swapped} boss checks, expected {expected}; the champion bar may be off.");
            else if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] boss bar: EnemyHud.{where}: {swapped} boss check(s) swapped");
        }

        // The boss bar has no star row: a copy of the normal bar's 2-star row goes under the boss bar's health line, centred
        // (CreatureHud adds the stars past 2).
        internal static RectTransform BossStars(EnemyHud hud, object data)
        {
            var gui = HudGui?.GetValue(data) as GameObject;
            if (!gui || !hud.m_baseHud) return null;
            var row = gui.transform.Find("PotatoBossStars") as RectTransform;
            if (row) return row;
            var template = hud.m_baseHud.transform.Find("level_3") as RectTransform;
            if (!template) return null;
            row = Object.Instantiate(template, gui.transform);
            row.name = "PotatoBossStars";
            row.anchoredPosition = new Vector2(0f, -26f);
            row.gameObject.SetActive(true);
            return row;
        }

        // Centre a star row of `stars` stars (the game's two at -8 and 8, ours one step further each).
        internal static void CentreRow(RectTransform row, int stars)
        {
            RectTransform first = null, second = null;
            foreach (RectTransform child in row)
            {
                if (child.name.StartsWith("PotatoStar")) continue;
                if (!first) first = child; else if (!second) { second = child; break; }
            }
            if (!first || !second) return;
            float step = second.anchoredPosition.x - first.anchoredPosition.x;
            float centre = first.anchoredPosition.x + step * (stars - 1) / 2f;
            row.anchoredPosition = new Vector2(-centre, row.anchoredPosition.y);
        }

        // ------------------------------------------------------------------ roar
        // When a champion near you turns alert (the game's synced alert flag, so every player's game sees it): its name and
        // "has noticed you" in the middle of the screen, a deeper, louder copy of its own alert sound, a small camera shake.
        // Only on your own screen; the game's own alert sound still plays where it always did.
        internal const float NoticeRange = 40f;
        private static readonly Dictionary<GameObject, GameObject> sounds = new Dictionary<GameObject, GameObject>();
        private static GameObject holder;

        internal static void Notice(Character c, Champions.Element element)
        {
            if (Headless) return;
            string name = Champions.NameOf(c);
            if (name.Length > 0) MessageHud.instance?.ShowMessage(MessageHud.MessageType.Center,
                $"<color=#{ColorUtility.ToHtmlStringRGB(Champions.Colors[(int)element])}>{name}</color> has noticed you");
            int played = 0;
            var ai = c.GetBaseAI();
            if (ai != null && ai.m_alertedEffects?.m_effectPrefabs != null)
                foreach (var data in ai.m_alertedEffects.m_effectPrefabs)
                {
                    if (data == null || !data.m_enabled || !data.m_prefab || !data.m_prefab.GetComponentInChildren<ZSFX>(true)) continue;
                    var template = SoundTemplate(data.m_prefab);
                    if (!template) continue;
                    var copy = Object.Instantiate(template, c.transform.position, Quaternion.identity);
                    foreach (var sfx in copy.GetComponentsInChildren<ZSFX>())
                    {
                        sfx.SetPitchModifier(0.72f);
                        sfx.SetVolumeModifier(1.5f);
                    }
                    Object.Destroy(copy, 12f);
                    played++;
                }
            GameCamera.instance?.AddShake(c.transform.position, NoticeRange, 1f, false);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {name} noticed you: {played} alert sound(s) played deeper");
        }

        // A local copy of an alert sound: no network parts (some effect prefabs are networked objects).
        private static GameObject SoundTemplate(GameObject prefab)
        {
            if (sounds.TryGetValue(prefab, out var made)) return made;
            if (!holder)
            {
                holder = new GameObject("PotatoFighter_ChampionSounds");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);
            }
            var copy = Object.Instantiate(prefab, holder.transform);
            copy.name = prefab.name;
            foreach (var sync in copy.GetComponentsInChildren<ZSyncTransform>(true)) Object.DestroyImmediate(sync);
            foreach (var view in copy.GetComponentsInChildren<ZNetView>(true)) Object.DestroyImmediate(view);
            sounds[prefab] = copy;
            return copy;
        }

        // ------------------------------------------------------------------ enrage
        // Below 30% health a champion attacks sooner: on its owner (where its AI runs), the gap the AI keeps between attacks
        // and each weapon's wait before it's used again are cut to 60%. Nothing changes on screen (the user left the
        // visible enrage out).
        internal const float EnrageHealth = 0.3f, EnrageInterval = 0.6f;

        internal static bool Enraged(Character c) => c && !c.IsDead() && c.GetHealthPercentage() < EnrageHealth;

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        internal static class EnragedAttack
        {
            private static void Postfix(Humanoid __instance, bool __result)
            {
                if (!__result || !Creatures.On || __instance.IsPlayer() || !Champions.Is(__instance) || !Enraged(__instance)) return;
                var weapon = __instance.GetCurrentWeapon();
                if (weapon != null) weapon.m_lastAttackTime -= weapon.m_shared.m_aiAttackInterval * (1f - EnrageInterval);
            }
        }

        // ------------------------------------------------------------------ death: the burst
        // The burst: when a champion dies its element gathers for 1.5 s where it fell, then bursts. Any player within
        // its reach takes 30% of one of its hits as that element (the game then adds its own burning, frost, shock,
        // poison or spirit effect); smoke has no damage type, so its burst gives the game's own "Smoked" status
        // instead. The reach is 4 m, the same for every element (the user, 2026-11-12, after test-c9 at 3 m: "Let's make
        // them a little bigger than 3m. 4m is good"); a creature bigger than a Greydwarf gets more (2.3 m + twice its
        // size), so the burst still clears its body. (3 m + twice its size until test-c8: 4.7 m for the Greydwarf champion. The user, 2026-11-12, on
        // changing it to the game's 3 m: "Yea, make the change- I want it to be the same across the board, but not
        // so large".)
        // instead. The owner sends one message to everybody; each player's game shows it and hurts only its own player,
        // so the damage is always applied where that player is simulated. Tamed champions don't burst.
        //
        // Its look (test-c7). Until test-c6 the burst was the element's status effect look blown up to 4.5 x the
        // creature's size. The recording of 2026-11-11 showed a white ball while it gathered and then a pale veil over
        // most of the screen for 3 s, cut off at once. Read from the game's files: vfx_Burning (and its blue and green
        // copies) carry a `flare`, one glow sprite 4 m wide that never dies and has no screen-size limit; scaled with the
        // look it was 7-10 m wide while gathering and 15.6 m after the burst, and stopping the emitters doesn't remove a
        // particle that never dies. Now: the element's look gathers small on the corpse (from the size of the flame in
        // the champion's hand to twice that), and the burst itself is one of the game's own one-shot bursts for that
        // element, sized so it covers the burst's reach, over in a second or two.
        internal const float BurstDelay = 1.5f;
        private const float GatherFrom = 0.22f, GatherTo = 0.44f;   // of the whole-body look (ChampionBody.PalmShare = 0.22)
        private const string BurstRpc = "PotatoFighter_ChampionBurst";

        // One of the game's bursts per element. lead: how long after it is made its own particles fire (it is made that
        // long before the burst, so its own build-up, a light fading in, plays while the element gathers). reach: the
        // radius its own picture covers (it is scaled so that covers the burst's radius: the ring's edge is where the
        // burst hurts). The user, 2026-11-12: "The explosion shouldn't be the entire screen": test-c7 scaled from the
        // radius the game hurts with instead (its ring is 1.5 x that), which made fire, lightning, smoke and spirit
        // 1.57 x the game's size; never run. lift: how far above the ground the game puts it. off: parts left out.
        // sound: the sound the game plays with it, when the effect carries none. rehue: recoloured to the element's hue.
        //   fire      fx_fireskeleton_nova: the fire skeleton's nova; its shockwave is 9 m wide; particles after 1.5 s
        //   frost     fx_fenring_icenova: the Cultist's ice nova; shockwave 15 m wide; after 1.2 s; three pulses in the
        //             game, one here
        //   lightning fx_himminafl_aoe: Himminafl's spin, bolts after 0.5 s; carries its own sound. No ring of its own;
        //             the game uses it for an attack that reaches 3 m (its bolts land within 2.6 m): its own size at 3 m
        //   smoke     vfx_wraith_death: the Wraith's black smoke. A death puff: no ring and no reach in the game's files,
        //             so it is shown at the game's own size at 3 m, and Measure (TEST ONLY) logs how far it spreads
        //   spirit    vfx_ghost_death without its black smoke (so it doesn't look like smoke's): pale puff, sparks and
        //             light turned from the Ghost's teal to spirit's violet (a death puff: as smoke)
        //   poison    vfx_blob_attack: the Blob's poison cloud, 4 m in radius
        // reach, since test-c10: measured, one rule for all six. Measure (below) ran each of the game's bursts at its
        // own size in test-c9 (2026-11-12 20:50) and logged the radius that holds 95% of what it draws: fire 4.2 m (its
        // shockwave is 4.5), frost 7.0 (7.5), lightning 2.9, smoke 4.8, spirit 1.6, poison 5.1. Each is scaled so that
        // radius is the burst's reach, which makes the six the same size.
        private sealed class BurstLook
        {
            internal string prefab, sound;
            internal float lead, reach, lift;
            internal string[] off = new string[0];
            internal bool once, rehue;
        }

        private static readonly BurstLook[] BurstLooks =
        {
            null,
            new BurstLook { prefab = "fx_fireskeleton_nova", sound = "sfx_imp_fireball_explode", lead = 1.5f, reach = 4.2f, lift = 0.33f },
            new BurstLook { prefab = "fx_fenring_icenova", lead = 1.2f, reach = 7.0f, lift = 0.4f, off = new[] { "sfx_2", "sfx_3" }, once = true },
            new BurstLook { prefab = "fx_himminafl_aoe", lead = 0.5f, reach = 2.9f },
            new BurstLook { prefab = "vfx_wraith_death", sound = "sfx_wraith_death", reach = 4.8f },
            new BurstLook { prefab = "vfx_ghost_death", sound = "sfx_ghost_death", reach = 1.6f, off = new[] { "smoke_expl" }, rehue = true },
            new BurstLook { prefab = "vfx_blob_attack", sound = "sfx_blob_attack", reach = 5.1f },
        };

        private static readonly Dictionary<string, GameObject> burstTemplates = new Dictionary<string, GameObject>();
        private static GameObject burstHolder;

        // A local copy of one of the game's effects without its network parts (so it is never sent to anyone and removes
        // itself: TimedDestruction destroys a plain object when there is no ZNetView) and without its camera shake (the
        // burst shakes once itself).
        private static GameObject BurstTemplate(string name, BurstLook look)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (burstTemplates.TryGetValue(name, out var made)) return made;
            burstTemplates[name] = null;
            var prefab = ZNetScene.instance ? ZNetScene.instance.GetPrefab(name) : null;
            if (!prefab)
            {
                Plugin.Log.LogWarning($"[Champion] the game's {name} wasn't found; that burst goes without it.");
                return null;
            }
            if (!burstHolder)
            {
                burstHolder = new GameObject("PotatoFighter_ChampionBursts");
                burstHolder.SetActive(false);
                Object.DontDestroyOnLoad(burstHolder);
            }
            var copy = Object.Instantiate(prefab, burstHolder.transform);   // inactive: no Awake runs
            copy.name = "PotatoFighter_" + name;
            foreach (var sync in copy.GetComponentsInChildren<ZSyncTransform>(true)) Object.DestroyImmediate(sync);
            foreach (var view in copy.GetComponentsInChildren<ZNetView>(true)) Object.DestroyImmediate(view);
            foreach (var shake in copy.GetComponentsInChildren<CamShaker>(true)) Object.DestroyImmediate(shake);
            int left = 0, pulses = 0;
            if (look != null)
            {
                foreach (var t in copy.GetComponentsInChildren<Transform>(true))
                    if (t && t != copy.transform && System.Array.IndexOf(look.off, t.name) >= 0) { Object.DestroyImmediate(t.gameObject); left++; }
                if (look.once)
                    foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        var emission = ps.emission;
                        var bursts = new ParticleSystem.Burst[emission.burstCount];
                        emission.GetBursts(bursts);
                        for (int i = 0; i < bursts.Length; i++)
                            if (bursts[i].cycleCount != 1) { bursts[i].cycleCount = 1; pulses++; }
                        emission.SetBursts(bursts);
                    }
            }
            // A system that scales only its shape (the Blob's cloud) would keep its puffs at full size when the burst is
            // made smaller; it is set to scale whole, like the rest (no change at the game's own size).
            foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                if (main.scalingMode == ParticleSystemScalingMode.Shape) main.scalingMode = ParticleSystemScalingMode.Local;
            }
            string recoloured = look != null && look.rehue ? ", " + Champions.Rehue(copy, ChampionBody.HueOf(Champions.Element.Spirit)) : "";
            burstTemplates[name] = copy;
            if (Creatures.Diagnostics && look != null) Plugin.Log.LogInfo($"[Champion] burst {name} measured at x{BurstReach(0f) / look.reach:0.00} (a 4 m burst): {Measure(copy, BurstReach(0f) / look.reach)}");
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] burst part from the game's {name}: {copy.GetComponentsInChildren<ParticleSystem>(true).Length} particle systems, {copy.GetComponentsInChildren<Light>(true).Length} lights, {copy.GetComponentsInChildren<ZSFX>(true).Length} sounds, {left} parts left out, {pulses} repeats set to one{recoloured}");
            return copy;
        }

        internal static float BurstReach(float size) => Mathf.Max(4f, 2.3f + 2f * size);

        // TEST ONLY: how far one of the game's bursts really spreads, so all six can be set to the same size from
        // numbers instead of by eye. A hidden copy (nothing drawn, no light, no sound) is run through 6 s in steps of
        // 0.1 s; every particle still visible (alpha 0.2 or more) counts at its distance from the centre along the
        // ground plus half its size, weighted by its area. Logged: the distance that holds half, 80% and 95% of what
        // is drawn over the whole run, the farthest, and the busiest moment.
        private static string Measure(GameObject template, float k)
        {
            GameObject probe = null;
            try
            {
                probe = Object.Instantiate(template, burstHolder.transform);
                foreach (var c in probe.GetComponentsInChildren<ZSFX>(true)) Object.DestroyImmediate(c);
                foreach (var c in probe.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(c);
                foreach (var c in probe.GetComponentsInChildren<TimedDestruction>(true)) Object.DestroyImmediate(c);
                foreach (var c in probe.GetComponentsInChildren<LightFlicker>(true)) Object.DestroyImmediate(c);
                foreach (var c in probe.GetComponentsInChildren<LightLod>(true)) Object.DestroyImmediate(c);
                foreach (var c in probe.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(c);
                foreach (var r in probe.GetComponentsInChildren<ParticleSystemRenderer>(true)) r.enabled = false;
                Scale(probe, k);
                probe.transform.SetParent(null, false);
                var centre = new Vector3(0f, -2000f, 0f);
                probe.transform.position = centre;
                var systems = probe.GetComponentsInChildren<ParticleSystem>(false);
                var samples = new List<KeyValuePair<float, float>>();
                var buffer = new ParticleSystem.Particle[2048];
                float total = 0f, farthest = 0f, busiest = 0f, busiestAt = 0f;
                for (int step = 0; step < 60; step++)
                {
                    float weightNow = 0f;
                    foreach (var ps in systems)
                    {
                        ps.Simulate(0.1f, false, step == 0, true);
                        int n = ps.GetParticles(buffer);
                        var main = ps.main;
                        bool local = main.simulationSpace == ParticleSystemSimulationSpace.Local;
                        float scale = main.scalingMode == ParticleSystemScalingMode.Shape ? 1f : main.scalingMode == ParticleSystemScalingMode.Local ? ps.transform.localScale.x : ps.transform.lossyScale.x;
                        for (int i = 0; i < n; i++)
                        {
                            Color32 colour = buffer[i].GetCurrentColor(ps);
                            if (colour.a < 51) continue;
                            // a system that scales by its own transform only is drawn that way: not through its parents' scale
                            var at = !local ? buffer[i].position : main.scalingMode == ParticleSystemScalingMode.Local
                                ? ps.transform.position + ps.transform.rotation * Vector3.Scale(ps.transform.localScale, buffer[i].position)
                                : ps.transform.TransformPoint(buffer[i].position);
                            float size = buffer[i].GetCurrentSize(ps) * scale;
                            float reach = new Vector2(at.x - centre.x, at.z - centre.z).magnitude + size * 0.5f;
                            float weight = size * size * (colour.a / 255f);
                            samples.Add(new KeyValuePair<float, float>(reach, weight));
                            total += weight;
                            weightNow += weight;
                            if (reach > farthest) farthest = reach;
                        }
                    }
                    if (weightNow > busiest) { busiest = weightNow; busiestAt = (step + 1) * 0.1f; }
                }
                if (samples.Count == 0 || total <= 0f) return $"nothing to measure ({systems.Length} particle systems)";
                samples.Sort((x, y) => x.Key.CompareTo(y.Key));
                float half = 0f, most = 0f, nearlyAll = 0f, run = 0f;
                foreach (var sample in samples)
                {
                    run += sample.Value;
                    if (half == 0f && run >= total * 0.5f) half = sample.Key;
                    if (most == 0f && run >= total * 0.8f) most = sample.Key;
                    if (nearlyAll == 0f && run >= total * 0.95f) { nearlyAll = sample.Key; break; }
                }
                return $"half of it within {half:0.0} m, 80% within {most:0.0} m, 95% within {nearlyAll:0.0} m, farthest {farthest:0.0} m, busiest at {busiestAt:0.0} s ({systems.Length} particle systems, {samples.Count} samples)";
            }
            catch (System.Exception e) { return "failed: " + e.Message; }
            finally { if (probe) Object.Destroy(probe); }
        }

        // The game's particle systems scale by their own transform (scaling mode Local in the game's files, or set to
        // it in BurstTemplate), so each is scaled, and each light's range.
        private static int Scale(GameObject burst, float k)
        {
            int scaled = 0;
            foreach (var ps in burst.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.main.scalingMode == ParticleSystemScalingMode.Hierarchy) continue;
                ps.transform.localScale *= k;
                scaled++;
            }
            foreach (var light in burst.GetComponentsInChildren<Light>(true)) light.range *= k;
            return scaled;
        }

        [HarmonyPatch(typeof(Game), "Start")]
        internal static class BurstRegister
        {
            private static void Postfix() => ZRoutedRpc.instance?.Register<ZPackage>(BurstRpc, OnBurst);
        }

        internal static void SendBurst(Character c, Champions.Element element)
        {
            if (ZRoutedRpc.instance == null) return;
            float hit = 0f;
            if (c is Humanoid h)
            {
                var weapon = h.GetCurrentWeapon();
                if (weapon == null && h.m_defaultItems != null)
                    foreach (var item in h.m_defaultItems)
                    {
                        var drop = item ? item.GetComponent<ItemDrop>() : null;
                        if (drop && drop.m_itemData.m_shared.m_damages.GetTotalDamage() > 0f) { weapon = drop.m_itemData; break; }
                    }
                if (weapon != null) hit = weapon.m_shared.m_damages.GetTotalDamage();
            }
            // The level's damage, as PotatoFighter sets it (Creatures.Damage3Up): 1 + 0.5 a star up to 2, then 0.25 a star.
            int stars = c.GetLevel() - 1;
            float level = stars <= 2 ? 1f + 0.5f * stars : 2f + 0.25f * (stars - 2);
            float damage = Mathf.Max(5f, hit * level * Champions.ElementShare);
            var pkg = new ZPackage();
            pkg.Write(c.GetCenterPoint());
            pkg.Write((int)element);
            pkg.Write(c.GetRadius());
            pkg.Write(damage);
            pkg.Write(c.transform.position);   // its feet: the game's bursts are made for the ground
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, BurstRpc, pkg);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {Champions.NameOf(c)} bursts: {Champions.ElementNames[(int)element]} {damage:0.#} (a hit of {hit:0.#} x{level:0.##} x{Champions.ElementShare}) within {BurstReach(c.GetRadius()):0.#} m in {BurstDelay} s");
        }

        private static void OnBurst(long sender, ZPackage pkg)
        {
            if (!Creatures.On || Headless) return;
            var go = new GameObject("PotatoFighter_ChampionBurst");
            go.transform.position = pkg.ReadVector3();
            var burst = go.AddComponent<Burst>();
            burst.element = (Champions.Element)pkg.ReadInt();
            burst.size = pkg.ReadSingle();
            burst.damage = pkg.ReadSingle();
            burst.ground = pkg.ReadVector3();
        }

        // TEST ONLY (pf_burst): a burst 8 m in front of you, the size of the Greydwarf champion's, that hurts nobody.
        internal static string TestBurst(Champions.Element element)
        {
            var player = Player.m_localPlayer;
            if (!player) return "no player";
            var forward = player.transform.forward; forward.y = 0f;
            var feet = player.transform.position + forward.normalized * 8f;
            if (ZoneSystem.instance && ZoneSystem.instance.GetSolidHeight(feet, out float height)) feet.y = height;
            var go = new GameObject("PotatoFighter_ChampionBurst");
            go.transform.position = feet + Vector3.up * 1.1f;
            var burst = go.AddComponent<Burst>();
            burst.element = element;
            burst.size = 0.866f;
            burst.damage = 0f;
            burst.ground = feet;
            return $"{Champions.ElementNames[(int)element]} burst 8 m in front of you, reach {BurstReach(burst.size):0.#} m, in {BurstDelay} s (hurts nobody)";
        }

        internal class Burst : MonoBehaviour
        {
            internal Champions.Element element;
            internal float size, damage;
            internal Vector3 ground;
            private float time;
            private bool blown, novaMade;
            private GameObject gather;
            private BurstLook look;

            private float Radius => BurstReach(size);

            private void Start()
            {
                look = BurstLooks[(int)element];
                var template = Champions.Template(element);
                if (template)
                {
                    gather = Instantiate(template, transform.position, Quaternion.identity, transform);
                    SetGather(0f);
                }
                if (look != null && look.lead >= BurstDelay) Nova();
            }

            private void SetGather(float t)
            {
                if (!gather) return;
                float s = size * 2f * Mathf.Lerp(GatherFrom, GatherTo, t);
                gather.transform.localScale = new Vector3(s, s, s);
            }

            // The game's burst for this element, on the ground, scaled so its own picture covers this burst's radius
            // (BurstLook.reach). Its particle systems scale by their own transform (scaling mode Local or Shape in the
            // game's files), so each of those is scaled, and each light's range.
            private void Nova()
            {
                novaMade = true;
                var template = look != null ? BurstTemplate(look.prefab, look) : null;
                if (!template) return;
                float k = Radius / look.reach;
                var nova = Instantiate(template, ground + Vector3.up * look.lift * k, Quaternion.identity, transform);
                int scaled = Scale(nova, k);
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] burst ({Champions.ElementNames[(int)element]}): {look.prefab} made {BurstDelay - time:0.00} s before the burst, x{k:0.00} (reach {Radius:0.0} m; 95% of it lies within {look.reach:0.#} m at the game's size), {scaled} particle systems scaled");
            }

            private void Update()
            {
                time += Time.deltaTime;
                if (!blown)
                {
                    SetGather(Mathf.Clamp01(time / BurstDelay));
                    if (!novaMade && look != null && time >= BurstDelay - look.lead) Nova();
                    if (time >= BurstDelay) Blow();
                }
                else if (time > BurstDelay + 12f) Destroy(gameObject);
            }

            private void Blow()
            {
                blown = true;
                if (!novaMade) Nova();
                // What gathered goes out: its flames live out their half second or so; the glow that never dies by
                // itself (vfx_Burning's flare) is removed, and its light.
                if (gather)
                {
                    foreach (var ps in gather.GetComponentsInChildren<ParticleSystem>())
                    {
                        float life = ps.main.startLifetime.constantMax;
                        ps.Stop(false, float.IsInfinity(life) || life > 30f ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
                    }
                    foreach (var light in gather.GetComponentsInChildren<Light>()) light.enabled = false;
                    Destroy(gather, 6f);
                }
                var sound = look != null ? BurstTemplate(look.sound, null) : null;
                if (sound) Instantiate(sound, transform.position, Quaternion.identity, transform);
                float radius = Radius;
                GameCamera.instance?.AddShake(transform.position, radius * 3f, 1.5f, false);
                if (damage <= 0f)
                {
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] burst ({Champions.ElementNames[(int)element]}) at {radius:0.#} m: a test burst, nobody hurt");
                    return;
                }
                var player = Player.m_localPlayer;
                if (!player || player.IsDead() || Vector3.Distance(player.GetCenterPoint(), transform.position) > radius)
                {
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] burst ({Champions.ElementNames[(int)element]}) at {radius:0.#} m: you were outside it");
                    return;
                }
                if (element == Champions.Element.Smoke)
                    player.GetSEMan().AddStatusEffect("Smoked".GetStableHashCode(), true);
                else
                {
                    var hit = new HitData();
                    hit.m_point = player.GetCenterPoint();
                    hit.m_dir = (player.GetCenterPoint() - transform.position).normalized;
                    hit.m_hitType = HitData.HitType.EnemyHit;
                    switch (element)
                    {
                        case Champions.Element.Fire: hit.m_damage.m_fire = damage; break;
                        case Champions.Element.Frost: hit.m_damage.m_frost = damage; break;
                        case Champions.Element.Lightning: hit.m_damage.m_lightning = damage; break;
                        case Champions.Element.Spirit: hit.m_damage.m_spirit = damage; break;
                        case Champions.Element.Poison: hit.m_damage.m_poison = damage; break;
                    }
                    player.Damage(hit);
                }
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] burst ({Champions.ElementNames[(int)element]}) hit you: {(element == Champions.Element.Smoke ? "Smoked" : damage.ToString("0.#"))}");
            }
        }
    }
}
