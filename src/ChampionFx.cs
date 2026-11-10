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
    }
}
