// PotatoFighter - champions, round 2 (Valheim; the user's picks, 2026-11-09): the boss health bar, the roar and "NAME has
// noticed you", element skins on the body and the corpse, enrage below 30% health (attacks come sooner) and a burst of
// its element when it dies. Champions.Look (on every player's game) drives the skin, the roar and the enrage.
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
        // A dedicated server draws nothing: no skins, sounds or effects there.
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

        // ------------------------------------------------------------------ death: the corpse's skin and the burst
        // Character.OnDeath makes the corpse (Ragdoll.Setup) while it runs, on the owner: the champion's element is kept
        // for that moment and written into the corpse's ZDO, so every player's game skins the corpse when it loads it.
        internal static readonly int CorpseKey = "PotatoFighter_ChampionCorpse".GetStableHashCode();
        internal static Champions.Element Dying;

        [HarmonyPatch(typeof(Ragdoll), nameof(Ragdoll.Setup))]
        internal static class CorpseMade
        {
            private static void Postfix(Ragdoll __instance)
            {
                if (Dying == Champions.Element.None) return;
                var view = __instance.GetComponent<ZNetView>();
                if (view && view.IsValid()) view.GetZDO().Set(CorpseKey, (int)Dying);
                Skins.Apply(__instance.GetComponentsInChildren<SkinnedMeshRenderer>(true), Dying);
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] corpse {Utils.GetPrefabName(__instance.gameObject)} skinned ({Champions.ElementNames[(int)Dying]})");
            }
        }

        [HarmonyPatch(typeof(Ragdoll), "Awake")]
        internal static class CorpseLoaded
        {
            private static void Postfix(Ragdoll __instance)
            {
                if (!Creatures.On) return;
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid() || view.IsOwner()) return;   // the owner skins it in Setup
                var element = (Champions.Element)view.GetZDO().GetInt(CorpseKey);
                if (element != Champions.Element.None) Skins.Apply(__instance.GetComponentsInChildren<SkinnedMeshRenderer>(true), element);
            }
        }

        // The burst: when a champion dies its element gathers for 1.5 s where it fell, then bursts. Any player within
        // 3 m + twice its size takes 30% of one of its hits as that element (the game then adds its own burning, frost,
        // shock, poison or spirit effect); smoke has no damage type, so its burst gives the game's own "Smoked" status
        // instead. The owner sends one message to everybody; each player's game shows it and hurts only its own player,
        // so the damage is always applied where that player is simulated. Tamed champions don't burst.
        internal const float BurstDelay = 1.5f;
        private const string BurstRpc = "PotatoFighter_ChampionBurst";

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
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, BurstRpc, pkg);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {Champions.NameOf(c)} bursts: {Champions.ElementNames[(int)element]} {damage:0.#} (a hit of {hit:0.#} x{level:0.##} x{Champions.ElementShare}) within {3f + 2f * c.GetRadius():0.#} m in {BurstDelay} s");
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
        }

        internal class Burst : MonoBehaviour
        {
            internal Champions.Element element;
            internal float size, damage;
            private float time;
            private bool blown;
            private GameObject effect;

            private void Start()
            {
                var template = Champions.Template(element);
                if (!template) return;
                effect = Instantiate(template, transform.position, Quaternion.identity, transform);
                SetScale(size * 2f);
            }

            private void SetScale(float s)
            {
                if (effect) effect.transform.localScale = new Vector3(s, s, s);
            }

            private void Update()
            {
                time += Time.deltaTime;
                if (!blown)
                {
                    // The element gathers: grows from the champion's size to half again over the delay.
                    SetScale(size * 2f * (1f + 0.5f * Mathf.Clamp01(time / BurstDelay)));
                    if (time >= BurstDelay) Blow();
                }
                else if (time > BurstDelay + 3f) Destroy(gameObject);
            }

            private void Blow()
            {
                blown = true;
                SetScale(size * 4.5f);
                if (effect)
                    foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                float radius = 3f + 2f * size;
                GameCamera.instance?.AddShake(transform.position, radius * 3f, 1.5f, false);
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

        // ------------------------------------------------------------------ skins
        // Each element gets a new texture made from the creature's own (Custom/Creature material, 128-256 px), once per
        // texture and element, then reused by every champion and corpse that uses it:
        // fire charred and dark with glowing ember cracks; frost pale and blue with white rime; lightning storm-dark with
        // faint pale veins; smoke sooty grey; spirit ghostly pale blue with a faint glow; poison sickly green.
        // Cracks and veins come from the texture's own dark creases (darker than the pixels around them), rime from its
        // raised bits, so they follow each creature's shape. The level's colour shift is left off a champion's skin, so the
        // element shows true.
        internal static class Skins
        {
            private static readonly Dictionary<long, Material> made = new Dictionary<long, Material>();
            private static readonly HashSet<Material> ours = new HashSet<Material>();
            private static readonly Dictionary<long, Texture2D[]> textures = new Dictionary<long, Texture2D[]>();
            private static readonly Dictionary<int, Color32[]> sources = new Dictionary<int, Color32[]>();

            private static readonly Color[] GlowColors =
            {
                Color.black, new Color(2.2f, 0.85f, 0.12f), Color.black, new Color(0.55f, 0.7f, 1.4f),
                Color.black, new Color(0.12f, 0.25f, 0.6f), Color.black,
            };

            internal static void Apply(IList<SkinnedMeshRenderer> renderers, Champions.Element element)
            {
                if (Headless || element == Champions.Element.None || renderers == null) return;
                foreach (var r in renderers)
                {
                    if (!r) continue;
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (!m || ours.Contains(m)) continue;
                        var skin = SkinOf(m, element);
                        if (skin) { mats[i] = skin; changed = true; }
                    }
                    if (changed) r.sharedMaterials = mats;
                }
            }

            // Cached by the material's name and texture, not the material itself: each corpse gets its own copy of the
            // creature's material from the game, and one skin serves them all.
            private static Material SkinOf(Material m, Champions.Element element)
            {
                var tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") as Texture2D : null;
                long key = ((long)(m.name.Replace(" (Instance)", "").GetStableHashCode() ^ (tex ? tex.GetInstanceID() : 0)) << 3) | (long)element;
                if (made.TryGetValue(key, out var skin)) return skin;
                made[key] = null;
                if (!tex || !m.shader || m.shader.name != "Custom/Creature") return null;
                var tx = TexturesOf(tex, element);
                if (tx == null) return null;
                skin = new Material(m) { name = m.name + " (PotatoFighter " + Champions.ElementNames[(int)element] + ")" };
                skin.SetTexture("_MainTex", tx[0]);
                if (skin.HasProperty("_Hue")) skin.SetFloat("_Hue", 0f);
                if (skin.HasProperty("_Saturation")) skin.SetFloat("_Saturation", 0f);
                if (skin.HasProperty("_Value")) skin.SetFloat("_Value", 0f);
                if (tx[1] && skin.HasProperty("_EmissionMap"))
                {
                    skin.SetTexture("_EmissionMap", tx[1]);
                    skin.SetColor("_EmissionColor", GlowColors[(int)element]);
                }
                made[key] = skin;
                ours.Add(skin);
                return skin;
            }

            private static Texture2D[] TexturesOf(Texture2D tex, Champions.Element element)
            {
                long key = ((long)tex.GetInstanceID() << 3) | (long)element;
                if (textures.TryGetValue(key, out var made)) return made;
                textures[key] = null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Color32[] src;
                try { src = Source(tex); }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning($"[Champion] couldn't read {tex.name} for a skin: {e.Message}");
                    return null;
                }
                int w = tex.width, h = tex.height;
                if (src == null || src.Length != w * h) return null;
                var result = Recolour(src, w, h, element, out var glow);
                var albedo = Texture(tex, result, "albedo", element);
                var glowTex = glow != null ? Texture(tex, glow, "glow", element) : null;
                made = new[] { albedo, glowTex };
                textures[key] = made;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {Champions.ElementNames[(int)element]} skin from {tex.name} ({w}x{h}) in {watch.ElapsedMilliseconds} ms");
                return made;
            }

            private static Texture2D Texture(Texture2D like, Color32[] px, string part, Champions.Element element)
            {
                var t = new Texture2D(like.width, like.height, TextureFormat.RGBA32, true, false)
                {
                    name = $"{like.name} PotatoFighter {Champions.ElementNames[(int)element]} {part}",
                    filterMode = like.filterMode, wrapMode = like.wrapMode, anisoLevel = like.anisoLevel,
                };
                t.SetPixels32(px);
                t.Apply(true, true);   // mipmaps; the pixels leave memory once on the graphics card
                return t;
            }

            // The game's creature textures can't be read directly: a copy is drawn into a temporary render target and
            // read back (sRGB target, so the colours come back as stored). TEST ONLY: the average colour is logged, to
            // check against the same texture read from the game files.
            private static Color32[] Source(Texture2D tex)
            {
                int id = tex.GetInstanceID();
                if (sources.TryGetValue(id, out var px)) return px;
                int w = tex.width, h = tex.height;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var active = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                copy.Apply(false);
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
                px = copy.GetPixels32();
                Object.Destroy(copy);
                sources[id] = px;
                if (Creatures.Diagnostics)
                {
                    double r = 0, g = 0, b = 0, a = 0, rb = 0, gb = 0, bb = 0;
                    int half = w * (h / 2);
                    for (int i = 0; i < px.Length; i++)
                    {
                        r += px[i].r; g += px[i].g; b += px[i].b; a += px[i].a;
                        if (i < half) { rb += px[i].r; gb += px[i].g; bb += px[i].b; }
                    }
                    int n = px.Length;
                    Plugin.Log.LogInfo($"[Champion] read {tex.name} {w}x{h} (readable {tex.isReadable}): average RGBA {r / n:0.0} {g / n:0.0} {b / n:0.0} {a / n:0.0}; bottom half RGB {rb / half:0.0} {gb / half:0.0} {bb / half:0.0}");
                }
                return px;
            }

            private static Color32[] Recolour(Color32[] src, int w, int h, Champions.Element element, out Color32[] glow)
            {
                int n = w * h;
                var lum = new float[n];
                double sum = 0; int count = 0;
                for (int i = 0; i < n; i++)
                {
                    var c = src[i];
                    lum[i] = (0.3f * c.r + 0.59f * c.g + 0.11f * c.b) / 255f;
                    if (c.a > 127) { sum += lum[i]; count++; }
                }
                float average = Mathf.Max(0.02f, count > 0 ? (float)(sum / count) : 0.5f);
                var local = Blur(lum, w, h, Mathf.Max(1, w / 64));
                var outPx = new Color32[n];
                bool glows = element == Champions.Element.Fire || element == Champions.Element.Lightning || element == Champions.Element.Spirit;
                glow = glows ? new Color32[n] : null;
                for (int i = 0; i < n; i++)
                {
                    var s = src[i];
                    var orig = new Color(s.r / 255f, s.g / 255f, s.b / 255f);
                    float l = lum[i], m = Mathf.Max(local[i], 0.02f);
                    float ln = Mathf.Clamp01(l / (2f * average));   // the texture's own average brightness becomes 0.5
                    float crease = Mathf.Clamp01((m - l) / m * 2.5f), ridge = Mathf.Clamp01((l - m) / m * 2.5f);
                    float vein = crease * Mathf.Sqrt(crease);
                    Color c; float g = 0f;
                    switch (element)
                    {
                        case Champions.Element.Fire:
                            c = Color.Lerp(new Color(0.20f, 0.13f, 0.10f) * (0.35f + 0.9f * ln), new Color(1f, 0.42f, 0.10f), vein * 0.85f);
                            g = vein;
                            break;
                        case Champions.Element.Frost:
                            c = Color.Lerp(orig, new Color(0.72f, 0.86f, 1f) * (0.45f + 0.7f * ln), 0.8f);
                            c = Color.Lerp(c, new Color(0.94f, 0.97f, 1f), ridge * 0.75f);
                            break;
                        case Champions.Element.Lightning:
                            c = Color.Lerp(new Color(0.28f, 0.30f, 0.40f) * (0.35f + 0.8f * ln), new Color(0.80f, 0.88f, 1f), vein * 0.6f);
                            g = vein * 0.6f;
                            break;
                        case Champions.Element.Smoke:
                            c = new Color(0.34f, 0.33f, 0.32f) * (0.3f + 0.9f * ln) * (1f - 0.45f * crease);
                            break;
                        case Champions.Element.Spirit:
                            c = Color.Lerp(new Color(l, l, l), new Color(0.62f, 0.78f, 1f) * (0.5f + 0.65f * ln), 0.85f);
                            g = 0.35f * ln + 0.4f * vein;
                            break;
                        default:   // poison
                            c = Color.Lerp(orig, new Color(0.46f, 0.66f, 0.18f) * (0.4f + 0.75f * ln), 0.8f);
                            c = Color.Lerp(c, new Color(0.20f, 0.26f, 0.06f), crease * 0.6f);
                            break;
                    }
                    outPx[i] = new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), s.a);
                    if (glows) { byte v = (byte)(Mathf.Clamp01(g) * 255f); glow[i] = new Color32(v, v, v, 255); }
                }
                return outPx;
            }

            // Average of the pixels within `radius` (a box, edges clamped), in two passes.
            private static float[] Blur(float[] v, int w, int h, int radius)
            {
                var tmp = new float[v.Length];
                var res = new float[v.Length];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float s = 0f; int k = 0;
                        for (int d = -radius; d <= radius; d++) { int xx = Mathf.Clamp(x + d, 0, w - 1); s += v[y * w + xx]; k++; }
                        tmp[y * w + x] = s / k;
                    }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float s = 0f; int k = 0;
                        for (int d = -radius; d <= radius; d++) { int yy = Mathf.Clamp(y + d, 0, h - 1); s += tmp[yy * w + x]; k++; }
                        res[y * w + x] = s / k;
                    }
                return res;
            }
        }
    }
}
