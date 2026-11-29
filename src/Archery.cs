// PotatoFighter - archery that takes over from Better Archery: bow zoom with a quiet breath, cancelling a draw, faster
// and heavier arrows, picking arrows back up, wooden arrows made anywhere, a kick with a bow in hand, the arrow shown on
// the string while drawing, and drawing while crouched. Written for PotatoFighter to play the way Better Archery
// (ishid4) did on the server; none of its files are used. The breath in is "083571_inhale" from Pixabay (Freesound
// Community, Pixabay Content License), made mono and evened out; the breath out is made in code.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PotatoFighter
{
    internal static class Archery
    {
        private static readonly AccessTools.FieldRef<Humanoid, float> DrawTime = AccessTools.FieldRefAccess<Humanoid, float>("m_attackDrawTime");
        private static readonly AccessTools.FieldRef<Character, ZSyncAnimation> Zanim = AccessTools.FieldRefAccess<Character, ZSyncAnimation>("m_zanim");
        private static readonly AccessTools.FieldRef<Character, Animator> Anim = AccessTools.FieldRefAccess<Character, Animator>("m_animator");
        private static readonly AccessTools.FieldRef<Character, bool> AttackPressed = AccessTools.FieldRefAccess<Character, bool>("m_attack");
        private static readonly AccessTools.FieldRef<Character, bool> SecondaryPressed = AccessTools.FieldRefAccess<Character, bool>("m_secondaryAttack");
        private static readonly AccessTools.FieldRef<Character, bool> SecondaryHeld = AccessTools.FieldRefAccess<Character, bool>("m_secondaryAttackHold");
        private static readonly AccessTools.FieldRef<Humanoid, bool> CurrentIsSecondary = AccessTools.FieldRefAccess<Humanoid, bool>("m_currentAttackIsSecondary");
        private static readonly AccessTools.FieldRef<Humanoid, VisEquipment> Vis = AccessTools.FieldRefAccess<Humanoid, VisEquipment>("m_visEquipment");
        private static readonly AccessTools.FieldRef<Player, bool> CrouchToggled = AccessTools.FieldRefAccess<Player, bool>("m_crouchToggled");
        private static readonly AccessTools.FieldRef<Attack, Humanoid> AttackOwner = AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
        private static readonly AccessTools.FieldRef<Attack, ItemDrop.ItemData> AttackWeapon = AccessTools.FieldRefAccess<Attack, ItemDrop.ItemData>("m_weapon");
        private static readonly AccessTools.FieldRef<InventoryGui, Recipe> CraftRecipe = AccessTools.FieldRefAccess<InventoryGui, Recipe>("m_craftRecipe");
        private static readonly Func<Character, int> AnimHash = AccessTools.MethodDelegate<Func<Character, int>>(AccessTools.Method(typeof(Character), "GetNextOrCurrentAnimHash"));
        private static readonly Func<Character, bool> TakesInput = AccessTools.MethodDelegate<Func<Character, bool>>(AccessTools.Method(typeof(Character), "TakeInput"));
        private static readonly Func<Attack, Transform> AttackOrigin = AccessTools.MethodDelegate<Func<Attack, Transform>>(AccessTools.Method(typeof(Attack), "GetAttackOrigin"));
        private static readonly Func<Projectile, IDestructible, bool> ValidTarget = AccessTools.MethodDelegate<Func<Projectile, IDestructible, bool>>(AccessTools.Method(typeof(Projectile), "IsValidTarget"));
        private static readonly int Crouching = (int)AccessTools.Field(typeof(Player), "s_crouching").GetValue(null);
        private static readonly int CrouchTag = (int)AccessTools.Field(typeof(Player), "s_animatorTagCrouch").GetValue(null);

        internal const string WoodRecipe = "Recipe_PotatoArrowWoodAnywhere";
        private const float WoodCraftSeconds = 7f;

        private static bool IsBow(ItemDrop.ItemData item) => item != null && item.m_shared.m_skillType == Skills.SkillType.Bows;
        private static bool IsBowOrCrossbow(ItemDrop.ItemData item) => item != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Bow;
        private static bool Local(Character c) => c && c == Player.m_localPlayer;

        internal static void Register() => PrefabManager.OnVanillaPrefabsAvailable += AddRecipe;

        private static void AddRecipe()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= AddRecipe;
            try
            {
                var config = new RecipeConfig { Name = WoodRecipe, Item = "ArrowWood", Amount = 20 };
                config.AddRequirement(new RequirementConfig("Wood", 8));
                ItemManager.Instance.AddRecipe(new CustomRecipe(config));
            }
            catch (Exception e) { Plugin.Log.LogError($"Wooden arrows anywhere couldn't be added: {e.Message}"); }
        }

        // ------------------------------------------------------------------ zoom and breath
        // Holding the zoom key while drawing zooms in, as far as Bow zoom strength over the time a full draw takes; letting
        // go of the arrow with the key still held stays zoomed for up to 2 seconds, then it eases back out.
        private static class Zoom
        {
            internal static float Amount;      // 0: not zoomed, 1: fully zoomed
            internal static bool In;
            private static float inTimer, stayTimer, outTimer, outFrom;
            private const float StaySeconds = 2f, OutSeconds = 0.3f;

            internal static void Track(Player player, float draw)
            {
                float dt = Time.deltaTime;
                var weapon = player ? player.GetCurrentWeapon() : null;
                bool on = Plugin.BowZoom.Value && Local(player) && IsBow(weapon) && !player.IsDead();
                bool key = on && Input.GetKey(Plugin.BowZoomKey.Value) && TakesInput(player);
                float full = on ? Mathf.Max(0.1f, 2f * (1f - player.GetSkillFactor(weapon.m_shared.m_skillType))) : 1f;
                if (key && draw > 0.1f)
                {
                    if (!In)
                    {
                        In = true;
                        inTimer = Amount > 0f ? Mathf.Lerp(0.05f, full, Amount) : 0f;
                        Breath.Play(true);
                    }
                    stayTimer = 0f;
                    inTimer += dt;
                    Amount = Mathf.InverseLerp(0.05f, full, inTimer);
                }
                else if (In && key && (stayTimer += dt) <= StaySeconds) { }
                else if (In)
                {
                    In = false;
                    outFrom = Amount;
                    outTimer = 0f;
                    Breath.Play(false);
                }
                else if (Amount > 0f)
                {
                    outTimer += dt;
                    Amount = outTimer >= OutSeconds ? 0f : Mathf.Lerp(outFrom, 0f, outTimer / OutSeconds);
                }
            }
        }

        [HarmonyPatch(typeof(Hud), "UpdateCrosshair")]
        private static class ZoomTrack
        {
            private static void Postfix(Player player, float bowDrawPercentage)
            {
                try { Zoom.Track(player, bowDrawPercentage); }
                catch (Exception e) { Zoom.Amount = 0f; Zoom.In = false; Once("zoom", e); }
            }
        }

        // The camera uses its field of view at the start of its update; the zoom narrows it only for that, so the player's
        // own field of view (and any mod that sets it) is left as it was.
        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class ZoomCamera
        {
            private static void Prefix(GameCamera __instance, out float __state)
            {
                __state = __instance.m_fov;
                if (Zoom.Amount > 0f) __instance.m_fov = Mathf.Lerp(__state, __state / Mathf.Max(1f, Plugin.BowZoomStrength.Value), Zoom.Amount);
            }

            private static void Postfix(GameCamera __instance, float __state)
            {
                if (Zoom.Amount > 0f) __instance.m_fov = __state;
            }
        }

        // A quiet breath in when the zoom starts and out when it ends: soft noise shaped like a breath, made once in code.
        private static class Breath
        {
            private static AudioSource source;
            private static AudioClip inhale, exhale;

            internal static void Play(bool breathingIn)
            {
                if (!Plugin.BowZoomBreath.Value) return;
                try
                {
                    if (!source) Make();
                    source.Stop();
                    source.clip = breathingIn ? inhale : exhale;
                    source.volume = breathingIn ? 0.22f : 0.18f;
                    source.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
                    source.Play();
                }
                catch (Exception e) { Once("breath", e); }
            }

            private static void Make()
            {
                var go = new GameObject("PotatoFighter breath");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.outputAudioMixerGroup = SoundGroup();
                inhale = Wav("breath_in.wav") ?? Clip("potato_breath_in", 0.85f, true);
                exhale = Clip("potato_breath_out", 1.05f, false);
            }

            // A 16-bit PCM .wav from PotatoFighter's assets folder; null (with a warning) when it's missing or unreadable.
            private static AudioClip Wav(string file)
            {
                string path = System.IO.Path.Combine(Assets.Dir ?? "", file);
                try
                {
                    var bytes = System.IO.File.ReadAllBytes(path);
                    int channels = 0, rate = 0, bits = 0, at = 12;
                    while (at + 8 <= bytes.Length)
                    {
                        string id = System.Text.Encoding.ASCII.GetString(bytes, at, 4);
                        int size = BitConverter.ToInt32(bytes, at + 4);
                        if (id == "fmt ")
                        {
                            channels = BitConverter.ToInt16(bytes, at + 10);
                            rate = BitConverter.ToInt32(bytes, at + 12);
                            bits = BitConverter.ToInt16(bytes, at + 22);
                        }
                        else if (id == "data" && bits == 16 && channels > 0)
                        {
                            int count = Math.Min(size, bytes.Length - at - 8) / 2;
                            var data = new float[count];
                            for (int i = 0; i < count; i++) data[i] = BitConverter.ToInt16(bytes, at + 8 + i * 2) / 32768f;
                            var clip = AudioClip.Create(System.IO.Path.GetFileNameWithoutExtension(file), count / channels, channels, rate, false);
                            clip.SetData(data, 0);
                            return clip;
                        }
                        at += 8 + size + (size & 1);
                    }
                    Plugin.Log.LogWarning($"{file} isn't a 16-bit .wav; using the breath made in code.");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Couldn't read {file} ({e.Message}); using the breath made in code."); }
                return null;
            }

            // The game's sound-effects group, so the breath follows the sound-effects volume.
            private static UnityEngine.Audio.AudioMixerGroup SoundGroup()
            {
                var scene = ZNetScene.instance;
                if (scene)
                    foreach (var prefab in scene.m_prefabs)
                    {
                        if (!prefab || !prefab.name.StartsWith("sfx_")) continue;
                        var s = prefab.GetComponentInChildren<AudioSource>(true);
                        if (s && s.outputAudioMixerGroup) return s.outputAudioMixerGroup;
                    }
                return AudioMan.instance ? AudioMan.instance.m_ambientMixer : null;
            }

            // Noise between about 250 Hz and 3 kHz, its brightness rising through a breath in and falling through a breath
            // out, under a soft swell.
            internal static AudioClip Clip(string name, float seconds, bool breathingIn)
            {
                const int rate = 44100;
                int n = (int)(rate * seconds);
                var data = new float[n];
                var random = new System.Random(breathingIn ? 7 : 11);
                float low = 0f, lower = 0f, peak = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n;
                    float white = (float)(random.NextDouble() * 2.0 - 1.0);
                    float bright = breathingIn ? Mathf.Lerp(0.16f, 0.32f, t) : Mathf.Lerp(0.30f, 0.14f, t);
                    low += bright * (white - low);
                    lower += 0.035f * (low - lower);
                    float swell = breathingIn ? Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f)), 1.3f)
                                              : Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.45f)), 1.6f);
                    data[i] = (low - lower) * swell;
                    peak = Mathf.Max(peak, Mathf.Abs(data[i]));
                }
                if (peak > 0f) for (int i = 0; i < n; i++) data[i] *= 0.9f / peak;
                var clip = AudioClip.Create(name, n, 1, rate, false);
                clip.SetData(data, 0);
                return clip;
            }
        }

        // ------------------------------------------------------------------ draw cancel, and the zoom key over block
        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class Controls
        {
            private static void Prefix(Player __instance, bool attackHold, ref bool block, ref bool blockHold)
            {
                if (!Local(__instance)) return;
                var weapon = __instance.GetCurrentWeapon();
                if (!IsBow(weapon)) return;
                if (attackHold && Plugin.BowDrawCancel.Value && Input.GetKey(Plugin.BowDrawCancelKey.Value) && TakesInput(__instance))
                {
                    CancelDraw(__instance, weapon);
                    return;
                }
                // With the zoom key on block (right mouse), holding it while drawing zooms instead of raising the bow.
                if (Plugin.BowZoom.Value && (attackHold && Input.GetKey(Plugin.BowZoomKey.Value) || Zoom.In))
                {
                    block = false;
                    blockHold = false;
                }
            }
        }

        // The draw drops, no arrow is used, and the game waits for the attack button to be let go before drawing again.
        private static void CancelDraw(Player player, ItemDrop.ItemData weapon)
        {
            if (!weapon.m_shared.m_attack.m_bowDraw || DrawTime(player) <= 0f) return;
            DrawTime(player) = -1f;
            string state = weapon.m_shared.m_attack.m_drawAnimationState;
            if (!string.IsNullOrEmpty(state)) Zanim(player).SetBool(state, false);
        }

        // ------------------------------------------------------------------ arrow flight
        // The local player's bow arrows: Arrow speed at full draw, no spread, leaving from the bow hand, aimed a touch high.
        [HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
        private static class ArrowSpeed
        {
            private static void Prefix(Attack __instance)
            {
                if (Plugin.ArrowSpeed.Value <= 0 || !Local(AttackOwner(__instance)) || !IsBow(AttackWeapon(__instance))) return;
                __instance.m_projectileVel = Plugin.ArrowSpeed.Value;
                __instance.m_projectileAccuracy = 0f;
            }
        }

        [HarmonyPatch(typeof(Attack), "GetProjectileSpawnPoint")]
        private static class ArrowStart
        {
            private static void Postfix(Attack __instance, ref Vector3 spawnPoint, ref Vector3 aimDir)
            {
                if (Plugin.ArrowSpeed.Value <= 0) return;
                var owner = AttackOwner(__instance);
                if (!Local(owner) || !IsBow(AttackWeapon(__instance))) return;
                var hand = Vis(owner) ? Vis(owner).m_leftHand : null;
                if (!hand) return;
                var body = owner.transform;
                spawnPoint = hand.position;
                aimDir = owner.GetAimDir(spawnPoint);
                if (aimDir.y <= -0.8f)
                {
                    var origin = AttackOrigin(__instance);
                    spawnPoint = origin.position + body.up * __instance.m_attackHeight + body.forward * 0.7f + body.right * __instance.m_attackOffset;
                    aimDir = owner.GetAimDir(spawnPoint);
                }
                if (__instance.m_useCharacterFacing)
                {
                    var forward = Vector3.forward;
                    if (__instance.m_useCharacterFacingYAim) forward.y = aimDir.y;
                    aimDir = body.TransformDirection(forward);
                }
                aimDir += new Vector3(0f, 0.05f, 0f);
            }
        }

        // ------------------------------------------------------------------ arrow drop and pickup
        internal class ArrowReturn : MonoBehaviour { internal GameObject Item; }

        private struct Chance { internal float Odds; internal string Spawn; }
        private static string parsedList;
        private static Dictionary<string, Chance> chances = new Dictionary<string, Chance>();
        private static readonly HashSet<string> warned = new HashSet<string>();

        // "ArrowWood=0.2;ArrowPoison=0.7>ArrowObsidian": the arrow shot, its chance of coming back, and (after >) the arrow
        // that comes back instead.
        private static Dictionary<string, Chance> Chances()
        {
            string list = Plugin.ArrowPickupChances.Value ?? "";
            if (list == parsedList) return chances;
            parsedList = list;
            chances = new Dictionary<string, Chance>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in list.Split(';'))
            {
                var entry = part.Split('=');
                if (entry.Length != 2 || entry[0].Trim().Length == 0) continue;
                var value = entry[1].Split('>');
                if (!float.TryParse(value[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float odds))
                {
                    Plugin.Log.LogWarning($"Arrow pickup chances: \"{part}\" has no number after =; left out.");
                    continue;
                }
                string shot = entry[0].Trim();
                chances[shot] = new Chance { Odds = Mathf.Clamp01(odds), Spawn = value.Length > 1 && value[1].Trim().Length > 0 ? value[1].Trim() : shot };
            }
            return chances;
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        private static class ArrowSetup
        {
            private static void Prefix(Projectile __instance, Character owner, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
            {
                if (!__instance || !Local(owner) || !IsBowOrCrossbow(item)) return;
                if (IsBow(item) && Plugin.ArrowDrop.Value > 0 && __instance.name.Contains("bow_projectile")) __instance.m_gravity = Plugin.ArrowDrop.Value;
                if (!Plugin.ArrowPickup.Value) return;
                var used = ammo ?? ((Humanoid)owner).GetAmmoItem();
                string name = used != null && used.m_dropPrefab ? used.m_dropPrefab.name : null;
                if (name == null || !Chances().TryGetValue(name, out var chance)) return;
                if (UnityEngine.Random.value < chance.Odds)
                {
                    var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(chance.Spawn) : null;
                    if (!prefab)
                    {
                        if (warned.Add(chance.Spawn)) Plugin.Log.LogWarning($"Arrow pickup chances: the game has no item {chance.Spawn}.");
                        return;
                    }
                    __instance.gameObject.AddComponent<ArrowReturn>().Item = prefab;
                }
                else
                {
                    // An arrow that won't come back stays where it struck for a minute, darkened so it's told apart.
                    __instance.m_stayTTL = 60f;
                    var look = __instance.GetComponentInChildren<MeshRenderer>();
                    if (look) look.material.color = Color.black;
                }
            }
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
        private static class ArrowLands
        {
            private static void Prefix(Projectile __instance, Collider collider, Vector3 hitPoint, Vector3 normal)
            {
                var back = __instance.GetComponent<ArrowReturn>();
                if (!back || !back.Item) return;
                var hit = collider ? Projectile.FindHitObject(collider) : null;
                var target = hit ? hit.GetComponent<IDestructible>() : null;
                if (target != null && !ValidTarget(__instance, target)) return;
                var go = Object.Instantiate(back.Item, hitPoint + normal * 0.3f, Quaternion.Euler(0f, __instance.transform.eulerAngles.y, 0f));
                ItemDrop.OnCreateNew(go);
                back.Item = null;
                Object.Destroy(back);
                __instance.m_hideOnHit = __instance.gameObject;
                __instance.m_stayTTL = 0f;
            }
        }

        // ------------------------------------------------------------------ wooden arrows anywhere
        // 20 wooden arrows from 8 wood with no workbench, taking 7 seconds; not listed at a crafting station, where the
        // game's own recipe is.
        [HarmonyPatch(typeof(InventoryGui), "UpdateRecipeList")]
        private static class WoodList
        {
            private static void Prefix(List<Recipe> recipes)
            {
                var player = Player.m_localPlayer;
                if (recipes == null || !player) return;
                if (Plugin.WoodenArrowsAnywhere.Value && !player.GetCurrentCraftingStation()) return;
                recipes.RemoveAll(r => r && r.name == WoodRecipe);
            }
        }

        [HarmonyPatch(typeof(InventoryGui), "OnCraftPressed")]
        private static class WoodTime
        {
            private static float before;
            private static bool changed;

            private static void Prefix(InventoryGui __instance)
            {
                if (!changed) return;
                __instance.m_craftDuration = before;
                changed = false;
            }

            private static void Postfix(InventoryGui __instance)
            {
                var recipe = CraftRecipe(__instance);
                if (!recipe || recipe.name != WoodRecipe) return;
                before = __instance.m_craftDuration;
                __instance.m_craftDuration = WoodCraftSeconds;
                changed = true;
            }
        }

        // ------------------------------------------------------------------ the kick
        // The secondary attack button (middle mouse) with a bow out, while not drawing, kicks as you would unarmed.
        private static class Kick
        {
            internal static bool Unarmed;
            internal static float Started;

            internal static bool Should(Player player)
            {
                if (!Plugin.BowKick.Value || !Local(player)) return false;
                if (!SecondaryPressed(player) && !SecondaryHeld(player)) return false;
                if (AttackPressed(player) || Bows.AttackHold(player) || player.IsDrawingBow()) return false;
                var unarmed = player.m_unarmedWeapon;
                if (!unarmed || unarmed.m_itemData == null || !unarmed.m_itemData.HaveSecondaryAttack()) return false;
                var weapon = player.GetCurrentWeapon();
                return IsBowOrCrossbow(weapon) && !weapon.HaveSecondaryAttack();
            }

            internal static bool Kicking(Player player)
            {
                var attack = Bows.CurrentAttack(player);
                if (attack == null || !CurrentIsSecondary(player) || attack.IsDone() || Time.time - Started > 2f) return false;
                var unarmed = player.m_unarmedWeapon;
                return unarmed && attack.GetWeapon() == unarmed.m_itemData;
            }
        }

        [HarmonyPatch(typeof(Player), "PlayerAttackInput")]
        private static class KickInput
        {
            private static void Prefix(Player __instance)
            {
                Kick.Unarmed = Kick.Should(__instance);
                if (Kick.Unarmed) Kick.Started = Time.time;
            }

            private static void Finalizer() => Kick.Unarmed = false;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetCurrentWeapon))]
        private static class KickWeapon
        {
            private static void Postfix(Humanoid __instance, ref ItemDrop.ItemData __result)
            {
                if (Kick.Unarmed && __instance == Player.m_localPlayer && __instance.m_unarmedWeapon) __result = __instance.m_unarmedWeapon.m_itemData;
            }
        }

        [HarmonyPatch(typeof(Player), "UpdateAttackBowDraw")]
        private static class KickNoDraw
        {
            private static bool Prefix(Player __instance) => !Plugin.BowKick.Value || __instance != Player.m_localPlayer || !Kick.Kicking(__instance);
        }

        // ------------------------------------------------------------------ the nocked arrow and crouched drawing
        [HarmonyPatch(typeof(Player), "Update")]
        private static class LocalUpdate
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.m_localPlayer) return;
                try { Crouched.Update(__instance); } catch (Exception e) { Once("crouch draw", e); }
                try { Nocked.Update(__instance); } catch (Exception e) { Once("nocked arrow", e); }
            }
        }

        [HarmonyPatch(typeof(Player), "LateUpdate")]
        private static class LocalLateUpdate
        {
            private static void Postfix(Player __instance)
            {
                if (__instance != Player.m_localPlayer) return;
                try { Nocked.Place(__instance); } catch (Exception e) { Once("nocked arrow", e); }
            }
        }

        // The arrow being drawn, on the string between the hands. Only you see it; it's only looks.
        private static class Nocked
        {
            private static GameObject shown;
            private static ItemDrop.ItemData shownAmmo;

            internal static void Update(Player player)
            {
                var vis = Vis(player);
                var weapon = player.GetCurrentWeapon();
                var ammo = player.GetAmmoItem();
                if (!Plugin.NockedArrow.Value || !vis || !vis.m_leftHand || !vis.m_rightHand || !player.IsDrawingBow() || !IsBowOrCrossbow(weapon) || !weapon.m_shared.m_attack.m_bowDraw || ammo == null)
                {
                    Clear();
                    return;
                }
                if (shown && shownAmmo == ammo) return;
                Clear();
                shown = Build(ammo);
                if (!shown) return;
                shown.transform.SetParent(vis.m_rightHand, false);
                shownAmmo = ammo;
                Place(player);
            }

            internal static void Place(Player player)
            {
                if (!shown) return;
                var vis = Vis(player);
                if (!vis || !vis.m_leftHand || !vis.m_rightHand || !player.IsDrawingBow()) return;
                var along = vis.m_leftHand.position - vis.m_rightHand.position;
                if (along.sqrMagnitude < 0.0001f) return;
                var turn = Quaternion.LookRotation(along) * Quaternion.Euler(0f, 6f, 0f) * Quaternion.Euler(-1f, 0f, 0f);
                shown.transform.SetPositionAndRotation(vis.m_rightHand.position + turn * new Vector3(-0.01f, 0f, 0f), turn);
            }

            private static void Clear()
            {
                if (shown) Object.Destroy(shown);
                shown = null;
                shownAmmo = null;
            }

            // A copy of the arrow's flying look (or its item look), with everything but meshes, particles and lights taken
            // off, moved so its nock is at the string.
            private static GameObject Build(ItemDrop.ItemData ammo)
            {
                var source = ammo.m_shared.m_attack.m_attackProjectile ? ammo.m_shared.m_attack.m_attackProjectile : ammo.m_dropPrefab;
                if (!source) return null;
                var root = new GameObject("PotatoFighter nocked arrow");
                var holder = new GameObject("arrow");
                holder.transform.SetParent(root.transform, false);
                string name = ammo.m_dropPrefab ? ammo.m_dropPrefab.name : "";
                if (name == "ArrowCarapace" || name == "BoltCarapace") holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                foreach (Transform child in source.transform) LooksOnly(Object.Instantiate(child.gameObject, holder.transform, false));
                holder.transform.localPosition -= Nock(root);
                return root;
            }

            private static void LooksOnly(GameObject go)
            {
                go.SetActive(true);
                foreach (var part in go.GetComponentsInChildren<Component>(true))
                {
                    if (part is Transform || part is MeshFilter || part is MeshRenderer || part is SkinnedMeshRenderer || part is ParticleSystemRenderer || part is Light) continue;
                    if (part is ParticleSystem particles) { particles.Play(true); continue; }
                    if (part is Collider collider) { collider.enabled = false; Object.Destroy(collider); continue; }
                    if (part is Rigidbody body) { body.detectCollisions = false; body.isKinematic = true; Object.Destroy(body); continue; }
                    if (part is Behaviour behaviour) behaviour.enabled = false;
                    Object.Destroy(part);
                }
            }

            // The middle of the arrow across, at its back end.
            private static Vector3 Nock(GameObject root)
            {
                bool any = false;
                Vector3 min = Vector3.zero, max = Vector3.zero;
                var toRoot = root.transform.worldToLocalMatrix;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                    if (!mesh) continue;
                    var b = mesh.bounds;
                    var m = toRoot * r.transform.localToWorldMatrix;
                    for (int j = 0; j < 8; j++)
                    {
                        var p = m.MultiplyPoint3x4(new Vector3((j & 1) == 0 ? b.min.x : b.max.x, (j & 2) == 0 ? b.min.y : b.max.y, (j & 4) == 0 ? b.min.z : b.max.z));
                        if (!any) { min = max = p; any = true; }
                        else { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
                    }
                }
                if (!any) return Vector3.zero;
                var mid = (min + max) * 0.5f;
                return new Vector3(mid.x, mid.y, min.z);
            }
        }

        // Drawing while crouched keeps you crouched: the bow-aim pose plays over the upper body (on the slot the staff's
        // charge loop uses), and the shot plays the bow's recoil there instead of the standing shot.
        private static class Crouched
        {
            private enum Phase { Off, Drawing, Releasing }
            private const string SourceClip = "Charge Staff Loop", AimClipName = "Bow Aim Idle 01", RecoilClipName = "Bow Aim Recoil";
            private const float ReleaseSeconds = 0.6f, MinReleaseSeconds = 0.2f;
            private static readonly int CrouchState = Animator.StringToHash("Crouch");
            private static readonly int OverlayState = Animator.StringToHash("staff_charge_loop");
            private static readonly int NoneState = Animator.StringToHash("None");

            private static Player installed;
            private static AnimatorOverrideController overrides, owned;
            private static RuntimeAnimatorController original, scanned;
            private static bool ownsController, slotOverridden, pendingRestore, warnedClips;
            private static Phase phase;
            private static float releaseStart;
            private static AnimationClip source, aim, recoil;
            private static int layer;

            internal static bool ActiveFor(Player player) => phase != Phase.Off && installed && installed == player;

            internal static bool HoldingBow(Player player)
            {
                var weapon = player.GetCurrentWeapon();
                return IsBowOrCrossbow(weapon) && weapon.m_shared.m_attack.m_bowDraw;
            }

            internal static bool OnFire(ZSyncAnimation zanim, string name)
            {
                if (name != "bow_fire" || !Plugin.CrouchDraw.Value) return false;
                var player = Player.m_localPlayer;
                if (!player || Zanim(player) != zanim || !CrouchToggled(player) || !HoldingBow(player) || !overrides) return false;
                phase = Phase.Releasing;
                releaseStart = Time.time;
                PlayClip(player, recoil);
                return true;
            }

            internal static void Update(Player player)
            {
                var animator = Anim(player);
                if (!Plugin.CrouchDraw.Value || !animator)
                {
                    if (installed) Teardown();
                    return;
                }
                if (installed != player)
                {
                    if (installed) Teardown();
                    installed = player;
                }
                if (phase == Phase.Off && !pendingRestore && !CrouchToggled(player)) return;
                DetectSwap(animator);
                if (pendingRestore) TryRestore(animator);
                bool drawing = CrouchToggled(player) && player.IsDrawingBow() && HoldingBow(player);
                if (drawing) EnsureController(animator);
                if (phase == Phase.Releasing)
                {
                    if (!overrides) { phase = Phase.Off; return; }
                    float since = Time.time - releaseStart;
                    if (since < ReleaseSeconds)
                    {
                        if (drawing && since >= MinReleaseSeconds) StartAim(player);
                        else KeepCrouch(player);
                    }
                    else if (drawing) StartAim(player);
                    else Stop();
                }
                else if (!drawing) Stop();
                else if (overrides) StartAim(player);
            }

            private static void DetectSwap(Animator animator)
            {
                if (!overrides || animator.runtimeAnimatorController == overrides) return;
                // Something else replaced the animator's controller: let go of ours.
                RestoreSource();
                phase = Phase.Off;
                pendingRestore = false;
                overrides = null;
                original = null;
                ownsController = false;
            }

            private static void StartAim(Player player)
            {
                if (phase != Phase.Drawing)
                {
                    phase = Phase.Drawing;
                    PlayClip(player, aim);
                }
                KeepCrouch(player);
                Anim(player).SetLayerWeight(layer, Mathf.Clamp01(player.GetAttackDrawPercentage() * 1.5f));
            }

            private static void KeepCrouch(Player player)
            {
                if (AnimHash(player) != CrouchTag) Anim(player).CrossFadeInFixedTime(CrouchState, 0.15f, 0);
            }

            private static void PlayClip(Player player, AnimationClip clip)
            {
                pendingRestore = false;
                overrides[source.name] = clip;
                slotOverridden = true;
                var animator = Anim(player);
                animator.Play(OverlayState, layer, 0f);
                animator.SetLayerWeight(layer, 1f);
            }

            private static void TryRestore(Animator animator)
            {
                if (!overrides || !source) { pendingRestore = false; return; }
                if (animator.IsInTransition(layer) || animator.GetCurrentAnimatorStateInfo(layer).shortNameHash == OverlayState) return;
                RestoreSource();
                pendingRestore = false;
            }

            private static void RestoreSource()
            {
                if (!slotOverridden || !overrides || !source) return;
                try { overrides[source.name] = source; }
                catch (Exception e) { Plugin.Log.LogWarning($"Crouch draw couldn't put the staff pose back: {e.Message}"); }
                slotOverridden = false;
            }

            private static void Stop()
            {
                if (phase == Phase.Off) return;
                phase = Phase.Off;
                pendingRestore = true;
                var animator = installed ? Anim(installed) : null;
                if (animator && animator.runtimeAnimatorController == overrides)
                {
                    animator.CrossFadeInFixedTime(NoneState, 0.1f, layer);
                    animator.SetLayerWeight(layer, 1f);
                }
            }

            private static void Teardown()
            {
                Stop();
                if (overrides)
                {
                    RestoreSource();
                    var animator = installed ? Anim(installed) : null;
                    if (ownsController && animator && original && animator.runtimeAnimatorController == overrides) animator.runtimeAnimatorController = original;
                    overrides = null;
                    original = null;
                    ownsController = false;
                }
                installed = null;
                phase = Phase.Off;
                pendingRestore = false;
            }

            private static void EnsureController(Animator animator)
            {
                if (overrides) return;
                var controller = animator.runtimeAnimatorController;
                if (!controller || !Scan(controller, animator)) return;
                try
                {
                    if (controller is AnimatorOverrideController existing)
                    {
                        overrides = existing;
                        original = null;
                        ownsController = false;
                        return;
                    }
                    if (!owned || owned.runtimeAnimatorController != controller) owned = new AnimatorOverrideController(controller);
                    original = controller;
                    overrides = owned;
                    ownsController = true;
                    animator.runtimeAnimatorController = owned;
                }
                catch (Exception e)
                {
                    overrides = null;
                    original = null;
                    ownsController = false;
                    Once("crouch draw", e);
                }
            }

            private static bool Scan(RuntimeAnimatorController controller, Animator animator)
            {
                if (controller != scanned)
                {
                    scanned = controller;
                    source = aim = recoil = null;
                    layer = Mathf.Clamp(1, 0, animator.layerCount - 1);
                    foreach (var clip in controller.animationClips)
                    {
                        if (!clip) continue;
                        if (!source && clip.name == SourceClip) source = clip;
                        else if (!aim && clip.name == AimClipName) aim = clip;
                        else if (!recoil && clip.name == RecoilClipName) recoil = clip;
                    }
                }
                if (source && aim && recoil) return true;
                if (!warnedClips)
                {
                    Plugin.Log.LogWarning($"Crouch draw is off: the game has no animation named {SourceClip}, {AimClipName} or {RecoilClipName}.");
                    warnedClips = true;
                }
                return false;
            }
        }

        // The game stands you up to draw; while drawing crouched, stay crouched.
        [HarmonyPatch(typeof(Player), "UpdateCrouch")]
        private static class CrouchStays
        {
            private static void Postfix(Player __instance)
            {
                if (!Plugin.CrouchDraw.Value || __instance != Player.m_localPlayer || !CrouchToggled(__instance) || !Crouched.HoldingBow(__instance)) return;
                if (__instance.IsDrawingBow() || __instance.InAttack()) Zanim(__instance).SetBool(Crouching, true);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.InAttack))]
        private static class CrouchNotAttacking
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (__result && Crouched.ActiveFor(__instance) && __instance.IsDrawingBow()) __result = false;
            }
        }

        [HarmonyPatch(typeof(ZSyncAnimation), nameof(ZSyncAnimation.SetTrigger))]
        private static class CrouchShot
        {
            private static bool Prefix(ZSyncAnimation __instance, string name)
            {
                try { return !Crouched.OnFire(__instance, name); }
                catch (Exception e) { Once("crouch draw", e); return true; }
            }
        }

        private static readonly HashSet<string> failed = new HashSet<string>();

        private static void Once(string what, Exception e)
        {
            if (failed.Add(what)) Plugin.Log.LogError($"Archery: {what} failed (shown once per session): {e}");
        }
    }
}
