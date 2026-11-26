// Thrym's Pair: a frost axe and a warhammer, one in each hand (the user's Meshy models; name approved 2026-11-23, "This
// works"). Built from the game's Berserkir Axes, so it is carried and swung with the game's own dual-axe stance and 4-swing
// chain (the lesson of Skaði's Reaper: the game's motions, not ours). Mountains tier: Forge level 3 and the silver tier's
// battle idol; far-north materials from level 3. Spec: docs/claude/potatofighter-weapons-spec.md, "The axe and warhammer
// pair" and "Three power attacks". test-c49 was step 2 (the item and its chain; the user: "looks amazing so far").
// test-c50 is step 3, three power attacks (keys chosen by the user 2026-11-23, "Alt+MMB lunge"):
//  - middle mouse throws the axe, with the game's spear throw (right hand);
//  - Shift + middle mouse throws the hammer, with a mirror of that throw made in Unity from the game's clip
//    (unity\reaper\Assets\Editor\ThrymThrow.cs; the user's pick (a), "Let's try this"), played on the axe_secondary
//    state, which only this pair's holder's animator has swapped;
//  - Alt + middle mouse is the Berserkir's own leap (the lunge): one hit with both weapons.
// A thrown weapon flies, and the moment it hits or its flight runs out it flies straight back to its hand. While it's
// away its hand is empty; the other can be thrown meanwhile. Swings and the lunge wait until both are back.
// test-c51 (the user, after test-c50: "Feels good"; approved "Yes, both"): the hammer turned half a turn about its haft,
// and a catch on both hands as Rage of Hanaq's: the game's interact reach at 0.55 for the axe, the same reach mirrored
// (ThrymThrow.cs) for the hammer.
// test-c52 (the user, after test-c51: "Maybe not enough "cold" effects on the weapon heads"; approved "Yes to both, but the
// forstner's mist is a little too much- reduce it since we'll have two"): Frostner's own head effects, its frost mist
// (reduced) and snowflakes, and the frost light the Kraken Axe and Skaði's Reaper have, on both heads, wherever the pair is
// and in flight.
// test-c53 (the user, after test-c52: "Frostner frost is too much- can we localize it around the heads of each weapon instead
// of trailing"): the cold simulates in the head's own space, so it stays around the head instead of trailing behind it,
// and the cloud is drawn in closer to the head.
// test-c54 (the user, after test-c53, having tried it live: "The mist is cool, and looks good on global. Puffs never really
// worked. Can we just have cold mist?"; the puffs were the snowflakes; "make the "stow" a better orientation. Either hip
// is preferred", chose each hip, cross-draw): only the mist, in world space again at the user's numbers; put away, the axe
// hangs at the left hip and the hammer at the right, head up through the belt.
// test-c55 (a timed swap at 0.65 s) was rejected and reverted (test-c56).
// test-c57 (the user, after test-c56: "It snaps to fast. Can we just copy a sheath animation that exists already?", chose
// "Hip draw, timed"): the game's own draw motion, which R plays for every item, begins with both hands at the hips; the
// pair now hangs same side, under its hands, and each weapon glides between hip and hand as its hand passes. Putting away
// also gets its motion back (our controller swap had been dropping it).
// test-c58 (the user: "It looks way better- snaps a little bit, so smoothing would make it perfect"): the glide takes 0.25 s,
// eased in and out, and follows the game's motion itself.
// test-c59 (the user: "When you start the animation- the feet swap places, and move back" / "it causes a snapping effect"):
// R no longer swaps the animator's controller; ours stays on while the pair is in hand or at the hips.
// test-c60 (c59's log: the draw still released it, the game showing the pair in neither slot for that moment): an R on this
// game keeps it for KeepAfterR whatever the slots show.
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace PotatoFighter
{
    internal static class ThrymsPair
    {
        internal const string PrefabName = "potato_thryms_pair";               // never rename: worlds save items by it
        private const string AxeModel = "thryms_axe", HammerModel = "thryms_hammer";
        private const string BaseItem = "AxeBerzerkr";                          // the Berserkir Axes: stance and chain
        private const string MaterialFrom = "Battleaxe";                        // the same material as Skaði's Reaper
        private const string IdolLike = "MaceSilver";                           // Frostner's recipe: the idol's amounts
        private static readonly Color FrostColor = new Color(0.35f, 0.75f, 1f); // the Kraken Axe's and the Reaper's frost
        private const float GlowStrength = 1.4f;

        // Where each weapon sits in its hand frame (RightHand_Attach / LeftHand_Attach): where the game's Berserkir Axes sit,
        // read from their skinned mesh's bind poses (_work-2026-11-20-weapons\tools\berzerkr_skin.py, 2026-11-23) and moved
        // so our pommel (0.17 m below our grip) is at their butt. The right one is nearly the game's usual axe hold (haft
        // along +Z, blade +X); the left one is that turned about the haft, as the dual-axe chain's left hand holds it.
        private static readonly Vector3 RightPos = new Vector3(0.0042f, -0.0066f, -0.0045f);
        private static readonly Quaternion RightRot = new Quaternion(0.0284f, 0.0715f, -0.0422f, 0.9961f);
        private static readonly Vector3 LeftPos = new Vector3(0.0092f, 0.0064f, -0.0222f);
        // test-c51: turned half a turn about the haft (the user, after test-c50: "Hammer needs to be rotated 180 degrees, it's
        // facing the wrong direction"): the measured left hold times Euler(0, 0, 180), (-0.04, -0.0276, -0.9981, 0.0389) before.
        private static readonly Quaternion LeftRot = new Quaternion(-0.0276f, 0.04f, 0.0389f, 0.9981f);
        // On the ground and on the back the hammer lies beside the axe.
        private static readonly Vector3 HammerBeside = new Vector3(-0.32f, 0f, 0f);
        // Head points (each model's own frame, metres): the trails and the upgrade glow's light.
        private static readonly Vector3 AxeHead = new Vector3(0.08f, 0f, 0.6f), HammerHead = new Vector3(0f, 0f, 0.62f);
        private static readonly Vector3 AxeTrailBase = new Vector3(0.05f, 0f, 0.48f), AxeTrailTip = new Vector3(0.28f, 0f, 0.68f);
        private static readonly Vector3 HammerTrailBase = new Vector3(0f, 0f, 0.47f), HammerTrailTip = new Vector3(0f, 0f, 0.78f);

        // Spec numbers (approved 2026-11-23): each hit about Frostner's total (blunt 35, frost 40, spirit 20); the Berserkir
        // Axes are a tier above (slash 140, chop 80). No chop: they don't fell trees.
        private static readonly HitData.DamageTypes AxeDamage = new HitData.DamageTypes { m_slash = 70f, m_frost = 25f };
        private static readonly HitData.DamageTypes AxePerLevel = new HitData.DamageTypes { m_slash = 5f, m_frost = 3f };
        private static readonly HitData.DamageTypes HammerDamage = new HitData.DamageTypes { m_blunt = 70f, m_frost = 25f };
        private static readonly HitData.DamageTypes HammerPerLevel = new HitData.DamageTypes { m_blunt = 5f, m_frost = 3f };
        // The lunge (proposed with the keys, 2026-11-23): half the axe's and half the hammer's, in one hit; the frost once.
        // The Berserkir's own multiplier for its leap stays on top.
        private static readonly HitData.DamageTypes LungeDamage = new HitData.DamageTypes { m_slash = 35f, m_blunt = 35f, m_frost = 25f };
        private static readonly HitData.DamageTypes LungePerLevel = new HitData.DamageTypes { m_slash = 2.5f, m_blunt = 2.5f, m_frost = 3f };
        // What the tooltip shows (1.2.0, the user: "I want the tooltip to show blunt, slash, and cold"): one swing's worth split
        // between slash and blunt, as the lunge's, plus the frost (rc3; rc2 added both weapons' 70s, which read as double damage).
        // Each hit still swaps in its own weapon's numbers (HitByHand).
        private static readonly HitData.DamageTypes ShownDamage = LungeDamage;
        private static readonly HitData.DamageTypes ShownPerLevel = LungePerLevel;
        private const float ThrowStamina = 18f, LungeStamina = 28f;   // the Kraken Axe's throw; the Berserkir's 32 scaled as 14/16

        // Which hand strikes at each hit event of the dual-axe chain (4 swings; swings 3 and 4 hit twice). Measured from the
        // game's clips (unity\reaper\Assets\Editor\HandTest.cs, 2026-11-23: the hand whose weapon head moves fastest and is
        // ahead at the hit): R, L, L+R, R+L.
        private static readonly bool[][] RightStrikes = { new[] { true }, new[] { false }, new[] { false, true }, new[] { true, false } };

        // The throws fly as the Kraken Axe's (KrakenAxe.cs): faster and flatter than a spear, tumbling end over end. Past
        // MaxFlight seconds without a hit the weapon turns back by itself (about 55 m).
        private const float ThrowSpeed = 32f, ThrowGravity = 1.5f, SpinPerSecond = 792f, MaxFlight = 1.7f;
        // test-c61 (the user: "Yes, match it"): the arm swing of both throws played as the Kraken Axe's (KrakenAxe.ThrowAnimSpeed).
        private const float ThrowAnimSpeed = 1.49f;
        private const float AxeBalance = 0.45f, HammerBalance = 0.5f;   // balance points along the haft, metres from the grip
        private const string AxeProjectileName = "potato_thryms_axe_projectile", HammerProjectileName = "potato_thryms_hammer_projectile";
        // The hammer's throw: the game's spear throw mirrored, on a state this pair doesn't otherwise use. The swap is made
        // on each holder's animator only while the pair is in hand (Hands).
        private const string BundleFile = "pf_thrym_anim", MirroredThrow = "pf_thrym_throw_left";
        private const string HammerThrowState = "axe_secondary", HammerThrowGameClip = "Axe Secondary Attack";
        // The catch: the axe's is the game's interact reach (upper-body layer); the hammer's is that reach mirrored, played on
        // the build hammer's swing state (same layer, speed and blend-in; the pair is always put away to build, and the swap
        // is only made while it's in hand). That layer's mask leaves out the root and the feet's goals (probed 2026-11-24).
        private const string MirroredCatch = "pf_thrym_catch_left", HammerCatchTrigger = "swing_hammer", HammerCatchGameClip = "hammer_Swing";
        private const float CatchLead = 0.3f;                       // as the Kraken Axe's: the hand is out as the weapon lands
        private const float ReachHold = 0.6f, ReachBack = 0.2f;     // as Rage of Hanaq's subtle reach (Recall.cs)
        private static readonly int HammerThrowHash = Animator.StringToHash(HammerThrowState), AxeThrowHash = Animator.StringToHash("spear_throw");

        // The cold on each head: Frostner's frost mist (MaceSilver: attach/effects/"soft cloud", read with tools\fx_props.py
        // 2026-11-24: white at 8 % opacity, 5 puffs a second, 1-2 m, from a 0.54 m sphere, in world space so it trails).
        // The user's own numbers, tried live: Frostner's puffs and size on each head in world space ("looks good on global",
        // test-c53), at 0.3 of its opacity (test-c54: 0.1 couldn't be seen; "Pretty sure I got it to a good spot with the
        // mist", the last live setting pf_thrym mist 1 0.3). Frostner's snowflakes were taken off in test-c54 (the user:
        // "Puffs never really worked"; they meant the white specks).
        private const string ColdFrom = "MaceSilver", MistName = "soft cloud";
        internal static float MistRate = 1f, MistOpacity = 0.3f, ColdSize = 1f;
        internal static bool ColdLocal = false;
        private static float frostnerMistRate = 5f, frostnerMistAlpha = 0.08f;
        private static Vector2 mistSize = new Vector2(1f, 2f);
        private static float mistRadius = 0.54f;

        // Put away (test-c57; the user chose "Hip draw, timed"): the axe at the right hip, the hammer at the left, under their
        // own hands, where the game's draw motion puts the hands (test-c54 had them cross-draw). Each head up through the
        // belt (as a belt axe is carried: the head rests on the belt), the haft down and back along the thigh (30 degrees from
        // upright), blade and flat face forward; the hammer 6 degrees steeper, 2 cm forward and 2 cm lower (not a mirror
        // copy). Placed in the Hips bone's frame (metres; scale-free), from unity\reaper\Assets\Editor\ThrymStow.cs: the
        // lowest leg, arm and body clipping over the game's empty-handed idle and run of 24 tries (log unity\thrymstow3.log).
        private const string HipsBone = "Hips";
        private static readonly Vector3 AxeOnHip = new Vector3(0.3461f, -0.3151f, -0.2742f), HammerOnHip = new Vector3(-0.3483f, -0.3598f, -0.2218f);
        private static readonly Quaternion AxeOnHipRot = new Quaternion(-0.2894f, -0.3511f, -0.5809f, 0.6749f), HammerOnHipRot = new Quaternion(-0.3840f, -0.3208f, -0.6538f, 0.5676f);
        // The draw (test-c57). R swaps the hand items at once and plays the game's draw motion (trigger equip_hip, clip
        // EquipMid, 1 s, both ways; the upper body blends into it over 0.3 s): both hands start at the hips, then swing out.
        // Simulated with that blend (ThrymStow.Sheath, log unity\thrymsheath.log): drawing, the right hand is nearest the
        // axe's grip at 0.23 s and the left the hammer's at 0.20; putting away, at 0.17 and 0.13. Each weapon glides between
        // hip and hand over GlideTime centred on that moment, so it goes with the hand instead of snapping. On this game only
        // (another player's sees the game's own swap); an attack cuts it short.
        // test-c58: GlideTime 0.1 -> 0.25 s, eased in and out (0.1 crossed in about 2 frames of the user's clip: "snaps a
        // little bit"). Timed by the game's motion when it started with R (it runs 0.04-0.08 s behind R), by the clock when
        // the motion playing is an earlier one still finishing (3 of 7 draws in test-c57).
        private const float DrawAxeAt = 0.23f, DrawHammerAt = 0.20f, PutAxeAt = 0.17f, PutHammerAt = 0.13f, GlideTime = 0.25f, PressWindow = 0.2f;
        private static readonly int EquipHipHash = Animator.StringToHash("equip_hip");
        // The frost light, as the Kraken Axe's and the Reaper's (soft blue, 0.6, 3 m; follows Tweaks' glow settings).
        private const float LightIntensity = 0.6f, LightRange = 3f;
        private static readonly Color LightColor = new Color(0.48f, 0.8f, 1f);
        private static Transform coldSource;

        private static Mesh axeMesh, hammerMesh;
        private static Material axeMaterial, hammerMaterial;
        private static Attack axeThrow, hammerThrow, lunge;
        private static AnimationClip mirroredClip, mirroredCatch;
        private static bool clipTried;

        internal static void Register()
        {
            var loc = LocalizationManager.Instance.GetLocalization();
            loc.AddTranslation("English", new Dictionary<string, string>
            {
                { "item_potato_thryms_pair", "Thrym's Pair" },
                { "item_potato_thryms_pair_description", "The frost-giant king's axe and hammer, one for each hand. The axe cuts, the hammer crushes, and both bite with cold." },
            });
            PrefabManager.OnVanillaPrefabsAvailable += Create;
        }

        private static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;
            try
            {
                axeMesh = Assets.LoadMesh(AxeModel); hammerMesh = Assets.LoadMesh(HammerModel);
                if (!axeMesh || !hammerMesh) return;
                axeMaterial = MakeMaterial(AxeModel); hammerMaterial = MakeMaterial(HammerModel); ApplyGlow(Glow.Factor);
                FindCold();
                var axeProjectile = MakeProjectile(AxeProjectileName, axeMesh, axeMaterial, AxeBalance, false);
                var hammerProjectile = MakeProjectile(HammerProjectileName, hammerMesh, hammerMaterial, HammerBalance, true);
                var config = new ItemConfig
                {
                    Name = "$item_potato_thryms_pair",
                    Description = "$item_potato_thryms_pair_description",
                    CraftingStation = CraftingStations.Forge,
                    MinStationLevel = 3,                     // the game's silver weapons
                };
                // As Skaði's Reaper: Mountains materials for the craft and every level; far-north Gold and Frostwood from level 3.
                config.AddRequirement(new RequirementConfig("Silver", 25, 10));
                config.AddRequirement(new RequirementConfig("FreezeGland", 8, 4));
                config.AddRequirement(new RequirementConfig("WolfPelt", 5, 2));
                var item = new CustomItem(PrefabName, BaseItem, config);
                Setup(item.ItemPrefab, axeProjectile, hammerProjectile);
                ItemManager.Instance.AddItem(item);
                LevelRequirements.FromLevel(PrefabName, "Gold", 3, 5);
                LevelRequirements.FromLevel(PrefabName, "Frostwood", 3, 10);
                LevelRequirements.AddIdol(PrefabName, "Upgrader3Weapon", IdolLike);
                Glow.Changed += ApplyGlow;
            }
            catch (System.Exception e) { Plugin.Log.LogError($"Thrym's Pair couldn't be made: {e}"); }
        }

        private static Material MakeMaterial(string model)
        {
            var template = PrefabManager.Cache.GetPrefab<GameObject>(MaterialFrom)?.transform.Find("attach")?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
            var m = template ? new Material(template) : new Material(Shader.Find("Standard"));
            m.name = "potato_" + model;
            void Set(string property, Texture2D texture) { if (texture && m.HasProperty(property)) m.SetTexture(property, texture); }
            Set("_MainTex", Assets.LoadTexture(model + "_d.png", false));
            Set("_BumpMap", Assets.LoadTexture(model + "_n.png", true));
            Set("_MetallicGlossMap", Assets.LoadTexture(model + "_m.png", true));
            Set("_EmissionMap", Assets.LoadTexture(model + "_e.png", false));
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            m.EnableKeyword("_EMISSION");
            return m;
        }

        // The ice's glow follows Potato Tweaks' glow settings, like the Kraken Axe's frost.
        private static void ApplyGlow(float factor)
        {
            foreach (var m in new[] { axeMaterial, hammerMaterial })
                if (m && m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", FrostColor * GlowStrength * factor);
        }

        // The item: the Berserkir Axes' prefab with our two models, Mountains-tier numbers and three middle-mouse attacks.
        private static void Setup(GameObject prefab, GameObject axeProjectile, GameObject hammerProjectile)
        {
            var shared = prefab.GetComponent<ItemDrop>().m_itemData.m_shared;
            shared.m_damages = ShownDamage; shared.m_damagesPerLevel = ShownPerLevel;   // shown in the tooltip; each hit sets its own
            shared.m_skillType = Skills.SkillType.Axes;
            // Held from the right hand (the Berserkir Axes are a left-hand item): the game draws weapon trails only for the
            // right-hand item (the player's m_useAllTrails is off), so the axe gets the game's own trail.
            shared.m_itemType = ItemDrop.ItemData.ItemType.TwoHandedWeapon;
            shared.m_maxQuality = 4;
            shared.m_maxDurability = 200f; shared.m_durabilityPerLevel = 50f;      // Frostner's
            shared.m_blockPower = 30f;                                            // Frostner's (the Berserkir: 57)
            shared.m_toolTier = 3;
            shared.m_attack.m_attackStamina = 14f;                                // the Blackmetal axe's 14; the Berserkir's 16
            SetIcon(shared);

            // The three power attacks. The lunge is the Berserkir's own leap; the throws are the spear's throw, keeping the
            // item (it isn't used up: the weapon comes back) with our flying weapon instead of the spear.
            lunge = shared.m_secondaryAttack.Clone();
            lunge.m_attackStamina = LungeStamina;
            var spear = PrefabManager.Cache.GetPrefab<GameObject>("SpearBronze").GetComponent<ItemDrop>().m_itemData.m_shared.m_secondaryAttack;
            axeThrow = Throw(spear, axeProjectile);
            hammerThrow = Throw(spear, hammerProjectile);
            // From the left hand: the mirrored throw's state, released from the left side.
            hammerThrow.m_attackAnimation = HammerThrowState;
            if (hammerThrow.m_attackOriginJoint != null && hammerThrow.m_attackOriginJoint.Contains("Right")) hammerThrow.m_attackOriginJoint = hammerThrow.m_attackOriginJoint.Replace("Right", "Left");
            hammerThrow.m_attackOffset = -hammerThrow.m_attackOffset;
            shared.m_secondaryAttack = axeThrow;

            // In the hand the game uses "attach_skin" (one skinned mesh bound to the body) before "attach"; without it,
            // "attach" (the model on the back and the ground) goes into the hand. Its trail comes from there first.
            var skin = prefab.transform.Find("attach_skin");
            var trailSource = skin ? skin.Find("berzerkr/equiped/trail") : null;
            var attach = prefab.transform.Find("attach");
            Transform axe = null, hammer = null;
            foreach (Transform child in attach) if (child.GetComponent<MeshFilter>()) { if (!axe) axe = child; else if (!hammer) hammer = child; }
            if (!axe || !hammer) { Plugin.Log.LogWarning($"Thrym's Pair: the {BaseItem} model isn't as expected; left as it is"); return; }
            Dress(axe, AxeModel, axeMesh, axeMaterial, RightPos, RightRot, AxeHead);
            Dress(hammer, HammerModel, hammerMesh, hammerMaterial, HammerBeside, Quaternion.identity, HammerHead);
            Cold(axe, AxeHead); Cold(hammer, HammerHead);
            var equiped = new GameObject("equiped"); equiped.SetActive(false);
            equiped.transform.SetParent(attach, false);
            if (trailSource)
            {
                Trail(Object.Instantiate(trailSource.gameObject, equiped.transform, false).transform, RightPos + RightRot * AxeTrailBase, RightPos + RightRot * AxeTrailTip);
                var hammerTrail = new GameObject("hammer trail"); hammerTrail.SetActive(false);
                hammerTrail.transform.SetParent(hammer, false);
                Trail(Object.Instantiate(trailSource.gameObject, hammerTrail.transform, false).transform, HammerTrailBase, HammerTrailTip);
            }
            bool trailsCopied = trailSource;   // read before the skin (the trail's source) is removed
            if (skin) Object.DestroyImmediate(skin.gameObject);
            attach.gameObject.AddComponent<Hands>();
            if (Creatures.Diagnostics)
                Plugin.Log.LogInfo($"[Thrym] made: axe {axeMesh.bounds.size}, hammer {hammerMesh.bounds.size}, trails {(trailsCopied ? "copied" : "none")}, item type {shared.m_itemType}, stance {shared.m_animationState}, chain '{shared.m_attack.m_attackAnimation}' x{shared.m_attack.m_attackChainLevels}; " +
                    $"axe throw '{axeThrow.m_attackAnimation}' from '{axeThrow.m_attackOriginJoint}' offset {axeThrow.m_attackOffset:0.00} x{axeThrow.m_damageMultiplier:0.00}, hammer throw '{hammerThrow.m_attackAnimation}' from '{hammerThrow.m_attackOriginJoint}' offset {hammerThrow.m_attackOffset:0.00}, " +
                    $"lunge '{lunge.m_attackAnimation}' x{lunge.m_damageMultiplier:0.00} {lunge.m_attackStamina:0} stamina");
        }

        private static Attack Throw(Attack spear, GameObject projectile)
        {
            var a = spear.Clone();
            a.m_attackProjectile = projectile;
            a.m_projectileVel = ThrowSpeed; a.m_projectileVelMin = ThrowSpeed;
            a.m_attackStamina = ThrowStamina;
            a.m_consumeItem = false;
            return a;
        }

        // The spear's projectile with one of our weapons tumbling in place of the spear. It drops nothing where it lands
        // (the item stays in the inventory) and doesn't stay stuck: it ends at the first hit, and the return begins.
        private static GameObject MakeProjectile(string name, Mesh mesh, Material material, float balance, bool hammer)
        {
            var go = PrefabManager.Instance.CreateClonedPrefab(name, "bronzespear_projectile");
            var p = go.GetComponent<Projectile>();
            p.m_gravity = ThrowGravity; p.m_ttl = MaxFlight;
            p.m_respawnItemOnHit = false; p.m_stayAfterHitStatic = false; p.m_stayAfterHitDynamic = false;
            p.m_rotateVisual = SpinPerSecond; p.m_rotateVisualY = 0f; p.m_rotateVisualZ = 0f;
            if (p.m_visual) Object.DestroyImmediate(p.m_visual);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && !(r is TrailRenderer)) r.enabled = false;
            p.m_visual = Spinning(go.transform, "thrym_visual", mesh, material, balance, hammer ? HammerHead : AxeHead);
            go.AddComponent<Flight>().Hammer = hammer;
            PrefabManager.Instance.AddPrefab(go);
            return go;
        }

        // A spinning pivot at the balance point holding the weapon with its head upright in the flight plane (as the
        // Kraken Axe's KrakenAxe.SpinningModel). Also used for the flight back.
        private static GameObject Spinning(Transform parent, string name, Mesh mesh, Material material, float balance, Vector3 head)
        {
            var pivot = new GameObject(name);
            pivot.transform.SetParent(parent, false);
            var model = new GameObject("model");
            model.transform.SetParent(pivot.transform, false);
            model.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            model.transform.localPosition = new Vector3(0f, 0f, -balance);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = material;
            Cold(model.transform, head);
            pivot.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // head up when it leaves the hand
            return pivot;
        }

        private static void FindCold()
        {
            coldSource = PrefabManager.Cache.GetPrefab<GameObject>(ColdFrom)?.transform.Find("attach/effects");
            var mist = coldSource ? coldSource.Find(MistName)?.GetComponent<ParticleSystem>() : null;
            if (mist)
            {
                frostnerMistRate = mist.emission.rateOverTime.constant;
                frostnerMistAlpha = mist.main.startColor.color.a;
                mistSize = Range(mist.main.startSize); mistRadius = mist.shape.radius;
            }
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Thrym] cold from {ColdFrom}: {(coldSource ? $"{coldSource.childCount} effects" : "NOT found")}; its mist {frostnerMistRate:0.##} a second at {frostnerMistAlpha:0.###} opacity, size {mistSize.x:0.##}-{mistSize.y:0.##}, radius {mistRadius:0.##}, {(mist ? mist.main.simulationSpace.ToString() : "?")} space; ours each x{MistRate:0.##} puffs, x{MistOpacity:0.##} opacity, x{ColdSize:0.##} size, {(ColdLocal ? "Local" : "World")} space");
        }

        private static Vector2 Range(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.TwoConstants ? new Vector2(c.constantMin, c.constantMax) : new Vector2(c.constant, c.constant);

        // Frostner's mist and our frost light at a head (the model's own frame).
        private static void Cold(Transform model, Vector3 head)
        {
            var src = coldSource ? coldSource.Find(MistName) : null;
            if (src)
            {
                var fx = Object.Instantiate(src.gameObject, model, false);
                fx.name = "thrym mist";
                fx.transform.localPosition = head; fx.transform.localRotation = src.localRotation; fx.transform.localScale = src.localScale;
                Tune(fx.GetComponent<ParticleSystem>());
            }
            else if (coldSource) Plugin.Log.LogWarning($"Thrym's Pair: {ColdFrom} has no '{MistName}'");
            var go = new GameObject("frost light");
            go.transform.SetParent(model, false);
            go.transform.localPosition = head;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point; light.color = LightColor; light.range = LightRange; light.intensity = LightIntensity;
            light.shadows = LightShadows.None;
            go.AddComponent<Glow.Lamp>().Base = LightIntensity;
        }

        // Our settings on a head's mist. A change of space clears what's already out, as those particles were placed in the
        // other space.
        internal static void Tune(ParticleSystem ps)
        {
            if (!ps) return;
            var main = ps.main; var shape = ps.shape;
            var space = ColdLocal ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            if (main.simulationSpace != space) { main.simulationSpace = space; ps.Clear(); }
            var em = ps.emission; em.rateOverTime = frostnerMistRate * MistRate;
            var c = main.startColor.color; c.a = frostnerMistAlpha * MistOpacity; main.startColor = c;
            main.startSize = new ParticleSystem.MinMaxCurve(mistSize.x * ColdSize, mistSize.y * ColdSize);
            shape.radius = mistRadius * ColdSize;
        }

        private static void Dress(Transform t, string model, Mesh mesh, Material material, Vector3 pos, Quaternion rot, Vector3 head)
        {
            t.name = model;
            t.localPosition = pos; t.localRotation = rot; t.localScale = Vector3.one;
            t.GetComponent<MeshFilter>().sharedMesh = mesh;
            t.GetComponent<MeshRenderer>().sharedMaterials = new[] { material };
            var box = t.GetComponent<BoxCollider>();
            if (box) { box.center = mesh.bounds.center; box.size = mesh.bounds.size; }
            // The game's upgrade glow rides on each Berserkir axe: point its particles at our mesh, its light at our head.
            foreach (var ps in t.GetComponentsInChildren<ParticleSystem>(true))
            {
                var shape = ps.shape;
                if (shape.shapeType == ParticleSystemShapeType.Mesh) shape.mesh = mesh;
            }
            foreach (var light in t.GetComponentsInChildren<Light>(true)) light.transform.position = t.TransformPoint(head);
        }

        private static void Trail(Transform trail, Vector3 b, Vector3 tip)
        {
            trail.name = "trail"; trail.localPosition = Vector3.zero; trail.localRotation = Quaternion.identity;
            var tb = trail.Find("base"); var tt = trail.Find("tip");
            if (tb) tb.localPosition = b;
            if (tt) tt.localPosition = tip;
        }

        internal static bool Is(ItemDrop.ItemData item) => item?.m_dropPrefab && item.m_dropPrefab.name == PrefabName;

        // The inventory icon: rendered from our models beforehand (tools/icon.py, the two side by side; the user's pick 2).
        private static void SetIcon(ItemDrop.ItemData.SharedData shared)
        {
            var texture = Assets.LoadTexture("thryms_pair_icon.png", false);
            if (!texture) return;
            texture.filterMode = FilterMode.Bilinear;
            shared.m_icons = new[] { Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f)) };
        }

        // The mirrored throw (made in Unity 6000.0.59f2 by ThrymThrow.cs, checked bone by bone and goal by goal against
        // Unity's own humanoid mirror).
        private static AnimationClip MirroredClip()
        {
            if (clipTried) return mirroredClip;
            clipTried = true;
            string path = Path.Combine(Assets.Dir, BundleFile);
            if (!File.Exists(path)) { Plugin.Log.LogError("Missing " + path + ": the hammer is thrown with the axe's arm"); return null; }
            var bundle = AssetBundle.LoadFromFile(path);
            mirroredClip = bundle ? bundle.LoadAsset<AnimationClip>(MirroredThrow) : null;
            mirroredCatch = bundle ? bundle.LoadAsset<AnimationClip>(MirroredCatch) : null;
            if (!mirroredClip) Plugin.Log.LogError($"{MirroredThrow} isn't in {path}");
            if (!mirroredCatch) Plugin.Log.LogError($"{MirroredCatch} isn't in {path}: the hammer is caught without a reach");
            if (Creatures.Diagnostics && mirroredClip && mirroredCatch) Plugin.Log.LogInfo($"[Thrym] mirrored clips loaded: throw {mirroredClip.length:0.00} s (human {mirroredClip.humanMotion}, events {mirroredClip.events.Length}), catch {mirroredCatch.length:0.00} s (human {mirroredCatch.humanMotion})");
            return mirroredClip;
        }

        // ---- Which weapon is away: bit 1 the axe, bit 2 the hammer, kept on the thrower's player object so every
        // player's game hides the same one. Only the thrower's game writes it.
        private const string OutKey = "potato_thrym_out";
        private const int AxeBit = 1, HammerBit = 2;
        private const float GiveUpAfter = 5f;        // a weapon away longer than this is put back (a lost flight)
        private static readonly float[] awaySince = new float[3];

        internal static int Out(Character c)
        {
            var view = c ? c.GetComponent<ZNetView>() : null;
            return view && view.IsValid() ? view.GetZDO().GetInt(OutKey) : 0;
        }

        private static void SetOut(Character c, int bits)
        {
            var view = c ? c.GetComponent<ZNetView>() : null;
            if (view && view.IsValid() && view.IsOwner()) view.GetZDO().Set(OutKey, bits);
        }

        // On our projectile: which weapon it is, and, on the thrower's game, the return when it ends (a hit or its time).
        internal sealed class Flight : MonoBehaviour
        {
            public bool Hammer;
            internal Player Thrower;

            private void OnDestroy()
            {
                var p = Thrower;
                if (!p || p != Player.m_localPlayer || !ZNetScene.instance) return;
                var view = p.GetComponent<ZNetView>();
                if (view && view.IsValid()) view.InvokeRPC(ZNetView.Everybody, Back.Rpc, Hammer ? HammerBit : AxeBit, transform.position);
            }
        }

        // The flight back to the hand, played on every player's game from where the throw ended. On the thrower's game the
        // weapon is back in the hand when it arrives.
        internal sealed class Back : MonoBehaviour
        {
            internal const string Rpc = "PotatoFighter_ThrymBack";
            private const float Speed = 25f, MinTime = 0.35f, MaxTime = 1.2f;   // as the Kraken Axe's return
            private Player player;
            private int bit;
            private Vector3 from;
            private float time, duration;
            private Transform pivot;
            private bool reached;
            private static readonly AccessTools.FieldRef<Character, ZSyncAnimation> Anim = AccessTools.FieldRefAccess<Character, ZSyncAnimation>("m_zanim");
            private static readonly AccessTools.FieldRef<Character, Animator> AnimatorOf = AccessTools.FieldRefAccess<Character, Animator>("m_animator");

            internal static void Begin(Player player, int bit, Vector3 from)
            {
                if (!player) return;
                var go = new GameObject("PotatoFighter Thrym return");
                go.transform.position = from;
                var b = go.AddComponent<Back>();
                b.player = player; b.bit = bit; b.from = from;
                b.duration = Mathf.Clamp(Vector3.Distance(from, b.Hand()) / Speed, MinTime, MaxTime);
                bool hammer = bit == HammerBit;
                b.pivot = Spinning(go.transform, "spin", hammer ? hammerMesh : axeMesh, hammer ? hammerMaterial : axeMaterial, hammer ? HammerBalance : AxeBalance, hammer ? HammerHead : AxeHead).transform;
                if (Creatures.Diagnostics && player == Player.m_localPlayer)
                    Plugin.Log.LogInfo($"[Thrym] {(hammer ? "hammer" : "axe")} turns back {Vector3.Distance(from, player.transform.position):0.0} m out; back in {b.duration:0.00} s");
            }

            // The thrower's game starts the reach (the trigger is synced, so every player sees the hand go out) and holds the
            // upper-body layer at Rage of Hanaq's 0.55 for it, so the arm only rises part of the way. Not during an attack.
            private void Catch()
            {
                if (player != Player.m_localPlayer || player.InAttack() || player.InEmote() || player.IsDead()) return;
                Anim(player)?.SetTrigger(bit == HammerBit ? HammerCatchTrigger : "interact");
                player.StartCoroutine(SmallReach(player));
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Thrym] {(bit == HammerBit ? "left" : "right")} hand reaches for the {(bit == HammerBit ? "hammer" : "axe")}, {CatchLead:0.0} s before it lands");
            }

            private static System.Collections.IEnumerator SmallReach(Player p)
            {
                var a = p ? AnimatorOf(p) : null;
                if (!a || a.layerCount < 2) yield break;
                for (float t = 0f; t < ReachHold; t += Time.deltaTime) { if (!a) yield break; a.SetLayerWeight(1, Recall.ReachWeight); yield return null; }
                for (float t = 0f; t < ReachBack; t += Time.deltaTime) { if (!a) yield break; a.SetLayerWeight(1, Mathf.Lerp(Recall.ReachWeight, 1f, t / ReachBack)); yield return null; }
                if (a) a.SetLayerWeight(1, 1f);
            }

            private Vector3 Hand()
            {
                var vis = player ? player.GetComponent<VisEquipment>() : null;
                var hand = vis ? (bit == HammerBit ? vis.m_leftHand : vis.m_rightHand) : null;
                return hand ? hand.position : (player ? player.transform.position + Vector3.up * 1.2f : from);
            }

            private void Update()
            {
                if (!player) { Destroy(gameObject); return; }
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / duration), eased = k * k * (3f - 2f * k);
                var to = Hand();
                var pos = Vector3.Lerp(from, to, eased) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.6f;
                if ((to - pos).sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(to - pos);
                transform.position = pos;
                if (pivot) pivot.Rotate(SpinPerSecond * Time.deltaTime, 0f, 0f, Space.Self);
                if (!reached && duration - time <= CatchLead) { reached = true; Catch(); }
                if (k < 1f) return;
                if (player == Player.m_localPlayer) SetOut(player, Out(player) & ~bit);
                Destroy(gameObject);
            }
        }

        // Every player's game listens for the return (registered on each player as it's made).
        [HarmonyPatch(typeof(Player), "Awake")]
        private static class ListenForReturn
        {
            private static void Postfix(Player __instance)
            {
                var view = __instance.GetComponent<ZNetView>();
                if (view != null) view.Register<int, Vector3>(Back.Rpc, (sender, bit, from) => Back.Begin(__instance, bit, from));
            }
        }

        // A throw leaves the hand: that weapon is away until it's back.
        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        private static class Away
        {
            private static void Postfix(Projectile __instance, Character owner)
            {
                var flight = __instance.GetComponent<Flight>();
                if (!flight || !(owner is Player p) || p != Player.m_localPlayer) return;
                flight.Thrower = p;
                int bit = flight.Hammer ? HammerBit : AxeBit;
                SetOut(p, Out(p) | bit);
                awaySince[bit] = Time.time;
            }
        }

        // On the item in a player's hands (or on their back): the hammer moves to the left hand, where the game's left
        // Berserkir axe is, with its own trail, and the mirrored throw is swapped into that player's animator; a weapon
        // that's away is hidden. All of it goes when the item goes. On the ground nothing moves.
        internal sealed class Hands : MonoBehaviour
        {
            internal static readonly Dictionary<VisEquipment, Hands> Held = new Dictionary<VisEquipment, Hands>();
            private static readonly AccessTools.FieldRef<Character, Animator> AnimatorOf = AccessTools.FieldRefAccess<Character, Animator>("m_animator");
            private VisEquipment vis;
            private Player player;
            private Transform axe, hammer;
            private MeleeWeaponTrail hammerTrail;
            private MeleeWeaponTrail[] axeTrails = new MeleeWeaponTrail[0];
            private bool inHand;
            private Animator animator;
            private RuntimeAnimatorController before;
            private AnimatorOverrideController ours;
            private bool catchSwapped;
            // The draw: when R was pressed on this game (DrawPressed), and the glide in progress.
            internal static readonly Dictionary<Humanoid, float> Drawn = new Dictionary<Humanoid, float>();
            private GameObject glideAxe, glideHammer;
            private float pressedAt = -1f;
            private bool motionChecked;
            // test-c59: our controller per player, kept while the pair is shown in hand or at the hips. Assigning any
            // controller restarts the legs' base motion from its default pose (the feet jumped and slid back on every R),
            // so R between hand and hips doesn't swap it; it goes back only when the pair isn't the weapon any more.
            private static readonly Dictionary<Player, (RuntimeAnimatorController before, AnimatorOverrideController ours)> Kept = new Dictionary<Player, (RuntimeAnimatorController, AnimatorOverrideController)>();
            private static readonly AccessTools.FieldRef<VisEquipment, int> ShownRight = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentRightItemHash");
            private static readonly AccessTools.FieldRef<VisEquipment, int> ShownRightBack = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentRightBackItemHash");
            private static readonly int PairHash = PrefabName.GetStableHashCode();
            private bool controllerKept;
            private const float KeepAfterR = 0.5f;   // test-c60: an R on this game is a swap between hand and hips, never a release

            private void Start()
            {
                vis = GetComponentInParent<VisEquipment>();
                player = GetComponentInParent<Player>();
                axe = transform.Find(AxeModel); hammer = transform.Find(HammerModel);
                if (!vis || !player || !axe || !hammer) { enabled = false; return; }
                inHand = transform.parent == vis.m_rightHand && vis.m_leftHand;
                animator = AnimatorOf(player);
                if (!inHand) { OnHips(); BeginGlide(); return; }   // put away: at the hips, and the hiding below
                hammer.SetParent(vis.m_leftHand, false);
                hammer.localPosition = LeftPos; hammer.localRotation = LeftRot; hammer.localScale = Vector3.one;
                var holder = hammer.Find("hammer trail");
                if (holder) { holder.gameObject.SetActive(true); hammerTrail = holder.GetComponentInChildren<MeleeWeaponTrail>(true); }
                axeTrails = GetComponentsInChildren<MeleeWeaponTrail>(true);
                Held[vis] = this;
                SwapThrow();
                BeginGlide();
                if (Creatures.Diagnostics && player == Player.m_localPlayer)
                    Plugin.Log.LogInfo($"[Thrym] in hand: axe under '{transform.parent.name}', hammer under '{hammer.parent.name}' (scales {transform.lossyScale.x:0.000} / {hammer.lossyScale.x:0.000}), hammer trail {(hammerTrail ? "ready" : "none")}, axe trails {axeTrails.Length}, mirrored throw {(ours ? "swapped in" : "NOT swapped")}, mirrored catch {(catchSwapped ? "swapped in" : "NOT swapped")}{(controllerKept ? " (controller kept from before R: no reset)" : "")}");
            }

            // The game hangs a put-away two-handed weapon on the back joint; ours goes to the hips (see AxeOnHip).
            private Transform Hips(out Transform leftLeg, out Transform rightLeg)
            {
                Transform hips = null; leftLeg = null; rightLeg = null;
                if (vis.m_bodyModel)
                    foreach (var b in vis.m_bodyModel.bones)
                        if (b) { if (b.name == HipsBone) hips = b; else if (b.name == "LeftUpLeg") leftLeg = b; else if (b.name == "RightUpLeg") rightLeg = b; }
                return hips;
            }

            private void OnHips()
            {
                var hips = Hips(out var leftLeg, out var rightLeg);
                if (!hips) { Plugin.Log.LogWarning("[Thrym] no Hips bone on this body; the pair stays on the back"); return; }
                Hang(axe, hips, AxeOnHip, AxeOnHipRot);
                Hang(hammer, hips, HammerOnHip, HammerOnHipRot);
            }

            private static void Hang(Transform t, Transform hips, Vector3 offset, Quaternion rot)
            {
                t.SetParent(hips, false);
                t.SetPositionAndRotation(hips.position + hips.rotation * offset, hips.rotation * rot);
                var s = hips.lossyScale.x; t.localScale = s > 0f ? Vector3.one / s : Vector3.one;
            }

            // R was just pressed on this game: copies of the weapons go between hip and hand while the real ones (already in
            // their new place) stay hidden.
            private void BeginGlide()
            {
                if (player != Player.m_localPlayer || !Drawn.TryGetValue(player, out float at) || Time.time - at > PressWindow) return;
                pressedAt = at;
                int away = Out(player);
                if ((away & AxeBit) == 0) glideAxe = Copy(axe);
                if ((away & HammerBit) == 0) glideHammer = Copy(hammer);
                Show(axe, !glideAxe && (away & AxeBit) == 0); Show(hammer, !glideHammer && (away & HammerBit) == 0);
            }

            private static GameObject Copy(Transform model)
            {
                if (!model) return null;
                var g = Instantiate(model.gameObject);   // at the root; placed every LateUpdate
                g.name = model.name + " (drawing)";
                foreach (var trail in g.GetComponentsInChildren<MeleeWeaponTrail>(true)) Destroy(trail);
                g.SetActive(true);
                return g;
            }

            // After the bones have moved this frame: each copy where it is in the draw.
            private void LateUpdate()
            {
                if (pressedAt < 0f) return;
                float clock = Time.time - pressedAt, m = DrawTime();
                bool byMotion = m >= 0f && m <= clock + 0.05f;   // the motion R started, not an earlier one finishing
                float t = byMotion ? m : clock;
                bool cut = player.InAttack();
                if (Creatures.Diagnostics && !motionChecked && clock >= 0.1f)
                {
                    motionChecked = true;
                    Plugin.Log.LogInfo($"[Thrym] {(inHand ? "drawing" : "putting away")}: the game's draw motion {(m >= 0f ? $"is playing ({m:0.00} of it)" : "is NOT playing")} at {clock:0.00} s after R; timed by {(byMotion ? "the motion" : "the clock")}");
                }
                var hips = Hips(out _, out _);
                glideAxe = Glide(glideAxe, axe, AxeBit, t, cut, inHand ? DrawAxeAt : PutAxeAt, hips, AxeOnHip, AxeOnHipRot, vis.m_rightHand, RightPos, RightRot);
                glideHammer = Glide(glideHammer, hammer, HammerBit, t, cut, inHand ? DrawHammerAt : PutHammerAt, hips, HammerOnHip, HammerOnHipRot, vis.m_leftHand, LeftPos, LeftRot);
                if (!glideAxe && !glideHammer)
                {
                    pressedAt = -1f;
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Thrym] {(inHand ? "drawn" : "put away")}: both glided, done {clock:0.00} s after R{(cut ? " (cut short by an attack)" : "")}");
                }
            }

            // One weapon between hip and hand: at its old place until its hand is near (at - GlideTime / 2), then over
            // GlideTime to its new place (where the hidden real model already is), then the real one shows.
            private GameObject Glide(GameObject g, Transform real, int bit, float t, bool cut, float at, Transform hips, Vector3 hipPos, Quaternion hipRot, Transform hand, Vector3 handPos, Quaternion handRot)
            {
                if (!g) return null;
                float k = cut ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (at - GlideTime / 2f)) / GlideTime));   // eased in and out
                if (k >= 1f || !real || !hips || !hand)
                {
                    Destroy(g);
                    if (real) Show(real, (Out(player) & bit) == 0);
                    return null;
                }
                Vector3 fromPos, fromScale; Quaternion fromRot;
                if (inHand) { fromPos = hips.position + hips.rotation * hipPos; fromRot = hips.rotation * hipRot; fromScale = Vector3.one; }   // drawing: from the hip
                else { fromPos = hand.TransformPoint(handPos); fromRot = hand.rotation * handRot; fromScale = hand.lossyScale; }               // putting away: from the hand
                g.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, real.position, k), Quaternion.Slerp(fromRot, real.rotation, k));
                g.transform.localScale = Vector3.Lerp(fromScale, real.lossyScale, k);
                return g;
            }

            // Where the game's draw motion is on the upper-body or base layer (its normalized time), or -1.
            private float DrawTime()
            {
                if (!animator || !animator.isActiveAndEnabled) return -1f;
                for (int l = 0; l < animator.layerCount && l < 2; l++)
                {
                    if (animator.IsInTransition(l)) { var n = animator.GetNextAnimatorStateInfo(l); if (n.shortNameHash == EquipHipHash) return n.normalizedTime; }
                    var c = animator.GetCurrentAnimatorStateInfo(l);
                    if (c.shortNameHash == EquipHipHash) return c.normalizedTime;
                }
                return -1f;
            }

            private void SwapThrow()
            {
                animator = AnimatorOf(player);
                var clip = MirroredClip();
                if (!animator || !animator.runtimeAnimatorController || !clip) return;
                if (Kept.TryGetValue(player, out var kept) && kept.ours && animator.runtimeAnimatorController == kept.ours)
                {
                    // still on from before R: no new controller, no reset
                    before = kept.before; ours = kept.ours; catchSwapped = mirroredCatch != null; controllerKept = true;
                    return;
                }
                before = animator.runtimeAnimatorController;
                var o = new AnimatorOverrideController(before) { name = "PotatoFighter_Thrym" };
                var list = new List<KeyValuePair<AnimationClip, AnimationClip>>(o.overridesCount);
                o.GetOverrides(list);
                int swapped = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Key && list[i].Key.name == HammerThrowGameClip) { list[i] = new KeyValuePair<AnimationClip, AnimationClip>(list[i].Key, clip); swapped++; }
                    else if (list[i].Key && list[i].Key.name == HammerCatchGameClip && mirroredCatch) { list[i] = new KeyValuePair<AnimationClip, AnimationClip>(list[i].Key, mirroredCatch); catchSwapped = true; }
                }
                if (swapped == 0) { Plugin.Log.LogWarning($"Thrym's Pair: the game clip '{HammerThrowGameClip}' wasn't found; the hammer is thrown with the axe's arm"); return; }
                o.ApplyOverrides(list);
                ours = o;
                AssignKeeping(animator, ours);
                Kept[player] = (before, ours);
            }

            // The pair is this player's weapon while the game shows it in the right hand, or at the back slot (put away)
            // with nothing in the right hand.
            private bool PairShown() => vis && (ShownRight(vis) == PairHash || (ShownRight(vis) == 0 && ShownRightBack(vis) == PairHash));

            // The game's controller back, once the pair isn't the weapon any more.
            private void Release()
            {
                if (!player || !Kept.TryGetValue(player, out var k) || PairShown()) return;
                // R between hand and hips keeps the pair the weapon, even for the moment the game shows it in neither slot
                // (test-c59: every draw released it, the feet jumping as the draw began).
                if (Drawn.TryGetValue(player, out float pressed) && Time.time - pressed < KeepAfterR) return;
                int right = vis ? ShownRight(vis) : -1, back = vis ? ShownRightBack(vis) : -1;
                Kept.Remove(player);
                var a = AnimatorOf(player);
                if (!a || !k.ours) return;
                if (a.runtimeAnimatorController == k.ours)
                {
                    AssignKeeping(a, k.before);
                    if (Creatures.Diagnostics && player == Player.m_localPlayer) Plugin.Log.LogInfo($"[Thrym] the game's controller is back (the pair isn't the weapon now): right hand shows {right}, back {back}, the pair is {PairHash}");
                }
                else Plugin.Log.LogWarning($"[Thrym] the animator's controller was changed to '{a.runtimeAnimatorController?.name}' while the pair was the weapon; left as it is");
            }

            // Hide the weapon that's away (and stop its trail); put back one lost for too long.
            private void Update()
            {
                if (player && Kept.ContainsKey(player) && !PairShown()) Release();   // another item in hand while the pair is put away
                int away = Out(player);
                Show(axe, !glideAxe && (away & AxeBit) == 0);
                Show(hammer, !glideHammer && (away & HammerBit) == 0);
                if ((away & AxeBit) != 0) foreach (var t in axeTrails) if (t) t.Emit = false;
                if (away == 0 || player != Player.m_localPlayer) return;
                foreach (int bit in new[] { AxeBit, HammerBit })
                    if ((away & bit) != 0 && Time.time - awaySince[bit] > GiveUpAfter)
                    {
                        Plugin.Log.LogWarning($"[Thrym] the {(bit == HammerBit ? "hammer" : "axe")} was away over {GiveUpAfter:0} s; put back in the hand");
                        SetOut(player, Out(player) & ~bit);
                    }
            }

            private static void Show(Transform t, bool on) { if (t && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

            private bool Playing(int hash)
            {
                if (!animator) return false;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == hash) return true;
                return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == hash;
            }

            // The game lights the right-hand item's trail on its swing events. In a throw only the throwing arm's weapon
            // trails; in the chain and the lunge both do.
            internal void Trails(bool on)
            {
                bool hammerThrowing = Playing(HammerThrowHash), axeThrowing = Playing(AxeThrowHash);
                if (hammerTrail) hammerTrail.Emit = on && !axeThrowing;
                if (hammerThrowing) foreach (var t in axeTrails) if (t) t.Emit = false;
            }

            private void OnDestroy()
            {
                if (vis && Held.TryGetValue(vis, out var h) && h == this) Held.Remove(vis);
                if (hammer && hammer.parent != transform) Destroy(hammer.gameObject);
                if (axe && axe.parent != transform) Destroy(axe.gameObject);   // on the hips
                if (glideAxe) Destroy(glideAxe);
                if (glideHammer) Destroy(glideHammer);
                Release();   // only if the pair isn't the weapon any more; R between hand and hips keeps it
            }
        }

        // Assigning a controller resets the Animator's parameters, so carry them over (the game sets most only on change).
        // (Skadi's Reaper's ReaperAnim.Assign until 1.2.0's clean-up, which left the Reaper out of the build.)
        private static void AssignParams(Animator animator, RuntimeAnimatorController controller)
        {
            var saved = new List<(AnimatorControllerParameter p, float f, int i, bool b)>();
            foreach (var p in animator.parameters)
                if (p.type != AnimatorControllerParameterType.Trigger)
                    saved.Add((p, animator.GetFloat(p.nameHash), animator.GetInteger(p.nameHash), animator.GetBool(p.nameHash)));
            animator.runtimeAnimatorController = controller;
            foreach (var (p, f, i, b) in saved)
            {
                if (p.type == AnimatorControllerParameterType.Float) animator.SetFloat(p.nameHash, f);
                else if (p.type == AnimatorControllerParameterType.Int) animator.SetInteger(p.nameHash, i);
                else animator.SetBool(p.nameHash, b);
            }
        }

        // Assigning a controller resets the Animator, its states and its triggers too. AssignParams carries the other
        // parameters over; this also keeps what each layer is playing and any trigger already set (test-c57). Without it,
        // putting the pair away dropped R's draw motion (equip_hip, set just before), so it had no motion at all.
        private static void AssignKeeping(Animator animator, RuntimeAnimatorController controller)
        {
            int layers = animator.layerCount;
            var cur = new AnimatorStateInfo[layers]; var next = new AnimatorStateInfo[layers];
            var trans = new AnimatorTransitionInfo[layers]; var inTrans = new bool[layers];
            for (int l = 0; l < layers; l++)
            {
                cur[l] = animator.GetCurrentAnimatorStateInfo(l);
                inTrans[l] = animator.IsInTransition(l);
                if (inTrans[l]) { next[l] = animator.GetNextAnimatorStateInfo(l); trans[l] = animator.GetAnimatorTransitionInfo(l); }
            }
            var triggers = new List<int>();
            foreach (var p in animator.parameters)
                if (p.type == AnimatorControllerParameterType.Trigger && animator.GetBool(p.nameHash)) triggers.Add(p.nameHash);
            AssignParams(animator, controller);
            for (int l = 0; l < layers && l < animator.layerCount; l++)
            {
                if (inTrans[l])
                {
                    float dur = trans[l].durationUnit == DurationUnit.Fixed ? trans[l].duration : trans[l].duration * cur[l].length;
                    animator.CrossFadeInFixedTime(next[l].fullPathHash, dur, l, next[l].normalizedTime * next[l].length, trans[l].normalizedTime);
                }
                else animator.Play(cur[l].fullPathHash, l, cur[l].normalizedTime);
            }
            foreach (int h in triggers) animator.SetTrigger(h);
        }

        // R on this game: when the game put away or drew the hand items with its draw motion (test-c57), so the pair can go
        // with the hands. Eating hides them without the motion (animation false) and isn't counted.
        [HarmonyPatch]
        private static class DrawPressed
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Humanoid), nameof(Humanoid.HideHandItems));
                yield return AccessTools.Method(typeof(Humanoid), "ShowHandItems");
            }

            private static void Prefix(Humanoid __instance, bool animation)
            {
                if (animation && __instance is Player) Hands.Drawn[__instance] = Time.time;
            }
        }

        // The hammer's trail is in the left hand, outside the right-hand item the game lights trails on: follow the game.
        [HarmonyPatch(typeof(VisEquipment), nameof(VisEquipment.SetWeaponTrails))]
        private static class HammerTrail
        {
            private static void Postfix(VisEquipment __instance, bool enabled)
            {
                if (Hands.Held.TryGetValue(__instance, out var hands) && hands) hands.Trails(enabled);
            }
        }

        // Middle mouse picks the power attack, just before the game starts it, on the attacking player's game (as the
        // Kraken Axe does): Alt the lunge, Shift the hammer's throw, otherwise the axe's. A weapon that's away can't be
        // thrown again, and swings and the lunge wait until both are back.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class PickAttack
        {
            private static bool Prefix(Humanoid __instance, bool secondaryAttack, ref bool __result)
            {
                if (__instance != Player.m_localPlayer || axeThrow == null) return true;
                var weapon = __instance.GetCurrentWeapon();
                if (!Is(weapon)) return true;
                int away = Out(__instance);
                Attack pick = null; int needs = AxeBit | HammerBit;
                if (secondaryAttack)
                {
                    bool alt = UnityInput.Current.GetKey(KeyCode.LeftAlt) || UnityInput.Current.GetKey(KeyCode.RightAlt);
                    bool shift = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
                    if (alt) pick = lunge;
                    else if (shift) { pick = hammerThrow; needs = HammerBit; }
                    else { pick = axeThrow; needs = AxeBit; }
                }
                if ((away & needs) != 0) { __result = false; return false; }
                if (pick != null) weapon.m_shared.m_secondaryAttack = pick;
                return true;
            }
        }

        // Both throws' arm swing, played as the Kraken Axe's (its ThrowAnimation, copied): ZSyncAnimation's speed is synced,
        // so everyone sees the same throw, and it goes back to normal as soon as the throw ends (or is cancelled). The game's
        // clip sets the speed too (1.5 from 0.499 s, 1 from 0.797 s), overwriting ours, so as on the Kraken the 1.49 covers
        // the wind-up only.
        [HarmonyPatch(typeof(Player), "Update")]
        private static class ThrowArm
        {
            private static readonly AccessTools.FieldRef<Character, ZSyncAnimation> Anim = AccessTools.FieldRefAccess<Character, ZSyncAnimation>("m_zanim");
            private static readonly AccessTools.FieldRef<Humanoid, Attack> Current = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
            private static float current = 1f;

            private static void Postfix(Player __instance)
            {
                if (__instance != Player.m_localPlayer || axeThrow == null) return;
                var attack = Current(__instance);
                string anim = attack?.m_attackAnimation;
                float speed = attack != null && __instance.InAttack() && Is(attack.GetWeapon()) &&
                    (anim == axeThrow.m_attackAnimation || anim == hammerThrow.m_attackAnimation) ? ThrowAnimSpeed : 1f;
                if (Mathf.Approximately(speed, current)) return;
                current = speed;
                Anim(__instance)?.SetSpeed(speed);
            }
        }

        // test-c62: the throw clip sets the speed itself (Speed events: 1 at 0 s, 1.5 at 0.499 s, 1 at 0.797 s), and each event
        // overwrote ThrowArm's one-time 1.49 (test-c61 measured the release 0.660 s in, as with no speed-up at all; the Kraken
        // Axe's the same). Each of the clip's own speeds is scaled instead, so the whole throw plays ThrowAnimSpeed faster.
        [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.Speed))]
        private static class ThrowClipSpeed
        {
            private static readonly AccessTools.FieldRef<CharacterAnimEvent, Character> Owner = AccessTools.FieldRefAccess<CharacterAnimEvent, Character>("m_character");
            private static readonly AccessTools.FieldRef<Humanoid, Attack> Current = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");

            private static void Prefix(CharacterAnimEvent __instance, ref float speedScale)
            {
                if (axeThrow == null || !(Owner(__instance) is Player player) || player != Player.m_localPlayer) return;
                var attack = Current(player);
                if (attack == null || attack.IsDone() || !Is(attack.GetWeapon())) return;
                string anim = attack.m_attackAnimation;
                if (anim != axeThrow.m_attackAnimation && anim != hammerThrow.m_attackAnimation) return;
                speedScale *= ThrowAnimSpeed;
            }
        }

        // Each hit is the axe's (Axes skill, slash) or the hammer's (Clubs skill, blunt): in the chain by the hand that
        // strikes, in a throw by the weapon thrown. The lunge strikes with both: half of each, training both skills. Set just
        // before the hit (or the throw's projectile) is worked out, on the attacking player's game, and put back after so the
        // tooltip shows ShownDamage (slash, blunt and frost; 1.2.0 rc3).
        [HarmonyPatch(typeof(Attack), nameof(Attack.OnAttackTrigger))]
        private static class HitByHand
        {
            private static readonly AccessTools.FieldRef<Attack, int> ChainLevel = AccessTools.FieldRefAccess<Attack, int>("m_currentAttackCainLevel");
            private static Attack current;
            private static int hit;
            internal static bool InLunge;

            private static void Prefix(Attack __instance, out ItemDrop.ItemData.SharedData __state)
            {
                __state = null;
                var weapon = __instance.GetWeapon();
                if (!Is(weapon)) return;
                var shared = weapon.m_shared;
                string anim = __instance.m_attackAnimation, what;
                bool right;
                if (anim == shared.m_attack.m_attackAnimation)
                {
                    if (__instance != current) { current = __instance; hit = 0; }
                    int level = Mathf.Clamp(ChainLevel(__instance), 0, RightStrikes.Length - 1);
                    var hits = RightStrikes[level];
                    right = hits[Mathf.Min(hit, hits.Length - 1)];
                    what = $"swing {level + 1} hit {hit + 1}";
                    hit++;
                }
                else if (axeThrow != null && anim == axeThrow.m_attackAnimation) { right = true; what = "axe throw"; }
                else if (hammerThrow != null && anim == hammerThrow.m_attackAnimation) { right = false; what = "hammer throw"; }
                else if (lunge != null && anim == lunge.m_attackAnimation)
                {
                    shared.m_damages = LungeDamage; shared.m_damagesPerLevel = LungePerLevel; shared.m_skillType = Skills.SkillType.Axes;
                    __state = shared; InLunge = true;
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Thrym] lunge hit: slash {LungeDamage.m_slash:0} + blunt {LungeDamage.m_blunt:0} + frost {LungeDamage.m_frost:0} at level 1, x{__instance.m_damageMultiplier:0.00}; Axes and Clubs");
                    return;
                }
                else return;
                shared.m_damages = right ? AxeDamage : HammerDamage;
                shared.m_damagesPerLevel = right ? AxePerLevel : HammerPerLevel;
                shared.m_skillType = right ? Skills.SkillType.Axes : Skills.SkillType.Clubs;
                __state = shared;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Thrym] {what}: {(right ? "axe (Axes, slash)" : "hammer (Clubs, blunt)")}, x{__instance.m_damageMultiplier:0.00}");
            }

            private static void Postfix(ItemDrop.ItemData.SharedData __state)
            {
                InLunge = false;
                if (__state == null) return;
                __state.m_damages = ShownDamage; __state.m_damagesPerLevel = ShownPerLevel; __state.m_skillType = Skills.SkillType.Axes;
            }
        }

        // The lunge trains Clubs as much as Axes: whatever the hit raises Axes by, Clubs gets too.
        [HarmonyPatch(typeof(Player), nameof(Player.RaiseSkill))]
        private static class LungeSkills
        {
            private static void Postfix(Player __instance, Skills.SkillType skill, float value)
            {
                if (!HitByHand.InLunge || skill != Skills.SkillType.Axes) return;
                HitByHand.InLunge = false;   // once per hit, and no loop
                __instance.RaiseSkill(Skills.SkillType.Clubs, value);
            }
        }
    }
}
