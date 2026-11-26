// Rage of Hanaq: a fire spear of black stone with embers in its cracks (the user's model and name, 2026-11-20). Built from
// the game's Ancient Bark Spear, so it pokes and throws with the spear's own animations. Middle mouse throws it point
// first; with the hand empty, middle mouse calls it back and it flies back to the hand (Recall.cs, like the Kraken Axe:
// the user, "it can be called, like the kraken axe"). Shift + middle mouse is a jet of flame from its tip: the Swamp fire
// hole's own flame (the location where Surtlings spawn; the user: "the surtling spawn flame jet"), laid on its side.
// Starts in the Swamp (Forge level 2, the iron tier's battle idol); level 4 needs Ashlands flametal (the user: "Start in
// the swamp, but requies ashlands materials for lvl 4").
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace PotatoFighter
{
    internal static class RageOfHanaq
    {
        internal const string PrefabName = "potato_rage_of_hanaq";              // never rename: worlds save items by it
        private const string ProjectileName = "potato_rage_of_hanaq_projectile";
        private const string JetName = "potato_rage_of_hanaq_jet";
        private const string Model = "rage_of_hanaq";
        private const string BaseSpear = "SpearElderbark";                       // the Ancient Bark Spear (Swamp)
        private static readonly Color FireColor = new Color(1f, 0.42f, 0.1f);
        // test-c32 (the user: "increase the glow from all the cracks on the bottom spike and top blade"): 2.4 (was 1.6), with
        // more of the head's cracks in the glow map (tools\part_paint.py, ember mask sat 0.3 / val 0.12).
        private const float GlowStrength = 2.4f;
        private const float LightIntensity = 0.7f, LightRange = 3f;
        // The game's spears hold the head toward -Z (the user, 2026-11-20, after test-c27: "It needs to be rotated 180 degrees
        // (spears stab with a downward strike)"): tools/orient.py flip, grip 1.24 m from the butt, so the tip is 1.06 m from
        // the hand like the Ancient Bark Spear's.
        private const float HeadZ = -0.8f;            // the blades' middle, metres from the hand along the haft
        private const float TipZ = -1.06f, TrailBaseZ = -0.55f;
        // The jet: a short burst of flame out of the tip, hurting what it reaches a few times while it burns.
        // A continuous stream while Shift + middle mouse is held (the user, 2026-11-20, after test-c28: "When the flame jet is
        // shooting, cancel the attack animation. It's a continuous jet.").
        // test-c35 (the user, after test-c34: "Fire spray attack works well- increase the range by a few meters"): 8 m, was
        // 5. The flames' lifetime follows (Flame.Lay), so the look and the hurt reach the same distance.
        internal const float JetTick = 0.25f, JetReach = 8f, JetRadius = 0.7f, JetFade = 1.5f;
        // test-c36 (the user, 2026-11-21: "As the rage of hanaq is leveled to 4, increase the flamer range by another 4
        // meters"; chose "a bit each level"): 8, 9.3, 10.7 and 12 m at levels 1 to 4.
        private const float JetReachAtMax = 12f;
        internal static float ReachFor(ItemDrop.ItemData weapon)
        {
            int max = Mathf.Max(weapon?.m_shared.m_maxQuality ?? 4, 2);
            float t = Mathf.Clamp01(((weapon?.m_quality ?? 1) - 1f) / (max - 1f));
            return Mathf.Lerp(JetReach, JetReachAtMax, t);
        }
        // You turn at JetTurn of your normal turning speed while it burns.
        private const float JetTurn = 0.6f;
        // The pose. test-c30: the poke's arm dropped back, flame from the hip. test-c31: the poke held at full reach bent the
        // body with the tip at the waist. test-c32/33: the throw's wind-up held at 0.35 s stood the spear upright with the arm
        // far back (the user, after test-c33: "Flame attack still has the spear in the air, and the arm far back").
        // test-c34: the Staff of Frost's spray (state staff_rapidfire: clip "Beam Staff Attack", 0.47 s, then its loop
        // "Beam Staff Attack Loop" until the game's attack_abort trigger). It is on the upper-body layer, so the legs keep
        // walking, and it loops by itself: no freeze frame. The flame starts LoopAt seconds in (the clip's own Hit, 0.35 s).
        private const float LoopAt = 0.35f;
        // The staff's crystal is at +Z of the hand, the spear's head at -Z (both read from the game's and our meshes), so
        // the spear was turned end for end in the hand while jetting, over FlipSeconds. test-c66: instead it's turned to point
        // along the aim (SpearAim), so the spear, the flame and the damage are one line.
        internal static bool FlipForJet = true;
        private const float FlipSeconds = 0.25f;
        private const float JetFire = 12f, JetFirePerLevel = 2f;
        // Holding the buttons keeps jetting (the user, 2026-11-20: "needs to cost 10 stamina per click, and be able to be held
        // down"). test-c37 (the user, 2026-11-21: "The flame attack should use etir and the throw stamina. A small amout of
        // etir"; chose 3 + 3 every 0.9 s, about an eighth of the Staff of Frost's 5 every 0.2 s; "With mods- eitr is used
        // starting early", so eitr only, no stamina fallback): 3 eitr to start and 3 every JetDrainSeconds, less with the
        // Spears skill as the game lowers attack eitr (up to a third at skill 100). With no eitr pool the game says
        // "$hud_eitrrequired". The throw and the poke keep their stamina.
        private const float JetEitr = 3f, JetDrainSeconds = 0.9f, ThrowStamina = 12f, PokeStamina = 10f;
        // The thrown spear rolls on its long axis (the user, after test-c28: "The throw has some uncanny valley, have the spear
        // rotate on it's axis"): two turns a second, also on its way back.
        // test-c30, "tightening" the throw: one turn a second (two looked busy), the arm 1.49x (the Kraken Axe's snappier
        // throw), no spread (it goes where the crosshair is).
        // test-c34 (the user, after test-c33: "The rotation needs to be much faster", meaning this roll): five turns a second,
        // 30 degrees a frame at 60 fps, so it doesn't strobe.
        private const float RollPerSecond = 1800f, ThrowAnimSpeed = 1.49f;
        // The throw: faster, with less drop (the user, after test-c27: "needs less drop when thrown- not zero, but much faster.
        // Also needs to travel faster"). The Kraken Axe's: 32 m/s, gravity 1.5.
        // test-c30: straighter still, 40 m/s and gravity 1.25 (test-c28/29: 32 and 2).
        private const float ThrowSpeed = 40f, ThrowGravity = 1.25f;

        private static Mesh mesh;
        private static Material material;
        private static Attack throwAttack, jetAttack;
        private static GameObject jet;

        internal static void Register()
        {
            var loc = LocalizationManager.Instance.GetLocalization();
            loc.AddTranslation("English", new Dictionary<string, string>
            {
                { "item_potato_rage_of_hanaq", "Rage of Hanaq" },
                { "item_potato_rage_of_hanaq_description", "Black stone with Hanaq's fire still burning in its cracks. It flies true, answers when called, and breathes flame on all who stand before it." },
            });
            PrefabManager.OnVanillaPrefabsAvailable += Create;
            var driver = new GameObject("potato_hanaq_spear_aim");
            Object.DontDestroyOnLoad(driver);
            driver.AddComponent<SpearAim>();
        }

        private static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;
            try
            {
                mesh = Assets.LoadMesh(Model);
                if (!mesh) return;
                var config = new ItemConfig
                {
                    Name = "$item_potato_rage_of_hanaq",
                    Description = "$item_potato_rage_of_hanaq_description",
                    CraftingStation = CraftingStations.Forge,
                    MinStationLevel = 2,                     // the iron tier, like the game's iron weapons
                };
                config.AddRequirement(new RequirementConfig("Iron", 15, 5));
                config.AddRequirement(new RequirementConfig("ElderBark", 10, 5));
                config.AddRequirement(new RequirementConfig("SurtlingCore", 3, 1));
                config.AddRequirement(new RequirementConfig("TrollHide", 2, 1));
                var item = new CustomItem(PrefabName, BaseSpear, config);
                var projectile = MakeProjectile(item.ItemPrefab);
                jet = MakeJet();
                Setup(item.ItemPrefab, projectile);
                ItemManager.Instance.AddItem(item);
                // The catch: the Kraken Axe's, the hand reaching out (the user, after test-c33: "Catching hand is not good, let's
                // try the same catching hand as the Kraken Axe"). test-c31-33 played the throw's wind-up instead; the game
                // counts that as an attack, so the spear couldn't be put in the hand until the arm swung back, and it flipped.
                // The reach isn't an attack, so the spear goes straight into the hand. It still turns into the hand's grip
                // over its last moments (AlignToHand), so it arrives lying as held.
                Returning.Register(new Returning { Prefab = PrefabName, MaxFlightSeconds = 0f, SpinPerSecond = 0f, RollPerSecond = RollPerSecond, Model = FlyingModel,
                    AlignToHand = true, PointFirst = true });
                EpicLootThrowable.ThrowingWeapons.Add("$item_potato_rage_of_hanaq");
                EpicLootThrowable.NoThrowableRoll.Exclude();
                LevelRequirements.FromLevel(PrefabName, "FlametalNew", 4, 10);
                LevelRequirements.AddIdol(PrefabName, "Upgrader2Weapon", BaseSpear);
                Glow.Changed += ApplyGlow;
            }
            catch (System.Exception e) { Plugin.Log.LogError($"Rage of Hanaq couldn't be made: {e}"); }
        }

        private static Material Material()
        {
            if (material) return material;
            var template = PrefabManager.Cache.GetPrefab<GameObject>(BaseSpear)?.transform.Find("attach")?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
            material = template ? new Material(template) : new Material(Shader.Find("Standard"));
            material.name = "potato_rage_of_hanaq";
            Set("_MainTex", Assets.LoadTexture(Model + "_d.png", false));
            Set("_BumpMap", Assets.LoadTexture(Model + "_n.png", true));
            Set("_MetallicGlossMap", Assets.LoadTexture(Model + "_m.png", true));
            Set("_EmissionMap", Assets.LoadTexture(Model + "_e.png", false));
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            material.EnableKeyword("_EMISSION");
            ApplyGlow(Glow.Factor);
            return material;
        }

        private static void Set(string property, Texture2D texture)
        {
            if (texture && material.HasProperty(property)) material.SetTexture(property, texture);
        }

        // The embers' glow follows Potato Tweaks' glow settings, like the Kraken Axe's frost.
        private static void ApplyGlow(float factor)
        {
            if (material && material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", FireColor * GlowStrength * factor);
        }

        // The item: the Ancient Bark Spear's prefab with our model, Swamp-tier numbers, and two middle-mouse attacks.
        private static void Setup(GameObject prefab, GameObject projectile)
        {
            var shared = prefab.GetComponent<ItemDrop>().m_itemData.m_shared;
            // The Ancient Bark Spear: pierce 55 (+6 a level). Here part of it is fire.
            shared.m_damages = new HitData.DamageTypes { m_pierce = 45f, m_fire = 20f };
            shared.m_damagesPerLevel = new HitData.DamageTypes { m_pierce = 5f, m_fire = 3f };
            shared.m_maxQuality = 4;
            shared.m_attack.m_attackStamina = PokeStamina;
            SetIcon(shared);
            throwAttack = shared.m_secondaryAttack.Clone();
            throwAttack.m_attackProjectile = projectile;
            throwAttack.m_attackStamina = ThrowStamina;
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] the bark spear's throw: {throwAttack.m_projectileVelMin:0.#}-{throwAttack.m_projectileVel:0.#} m/s, accuracy {throwAttack.m_projectileAccuracy:0.#}; now {ThrowSpeed} m/s");
            throwAttack.m_projectileVel = ThrowSpeed;
            throwAttack.m_projectileVelMin = ThrowSpeed;
            throwAttack.m_projectileAccuracy = 0f;
            throwAttack.m_projectileAccuracyMin = 0f;
            // The jet starts with one thrust (the poke), which turns you toward your aim; the stream then carries on with no
            // further animation while the buttons are held (the user, after test-c29: "Flame attack does need the initial
            // attack so it faces the correct direction").
            jetAttack = shared.m_attack.Clone();
            // Eitr, not stamina. The game prices attack eitr from the weapon's first attack (Attack.GetAttackEitr reads
            // m_shared.m_attack, the poke), so m_attackEitr here would do nothing: Stream and Attacks charge it instead.
            jetAttack.m_attackStamina = 0f;
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] the poke's movement {jetAttack.m_speedFactor:0.##}, turning {jetAttack.m_speedFactorRotation:0.##}; jetting turns at {JetTurn}");
            jetAttack.m_speedFactorRotation = JetTurn;
            // The Staff of Frost's spray animation, looping while the buttons are held (the game aborts a looping attack as
            // soon as the hold is let go). No hit of its own: the flame does the damage, and the clip's Hit event does nothing.
            jetAttack.m_attackAnimation = "staff_rapidfire";
            jetAttack.m_loopingAttack = true;
            jetAttack.m_attackType = Attack.AttackType.None;
            jetAttack.m_attackChainLevels = 0;
            jetAttack.m_attackRandomAnimations = 0;
            shared.m_secondaryAttack = throwAttack;

            var attach = prefab.transform.Find("attach");
            MeshFilter model = null;
            foreach (var f in attach.GetComponentsInChildren<MeshFilter>(true))
                if (!f.GetComponentInParent<ParticleSystem>() && f.transform.name != "UpgraderGlow") { model = f; break; }
            if (model)
            {
                model.name = "rage_of_hanaq";
                model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity; model.transform.localScale = Vector3.one;
                model.sharedMesh = mesh;
                var r = model.GetComponent<MeshRenderer>();
                if (r) r.sharedMaterial = Material();
            }
            else Plugin.Log.LogWarning("Rage of Hanaq: the Ancient Bark Spear has no model to replace");
            var upgrade = attach.Find("UpgraderGlow");
            if (upgrade)
            {
                foreach (var ps in upgrade.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var shape = ps.shape;
                    if (shape.shapeType == ParticleSystemShapeType.Mesh) shape.mesh = mesh;
                    ps.transform.localPosition = Vector3.zero; ps.transform.localRotation = Quaternion.identity; ps.transform.localScale = Vector3.one;
                }
                foreach (var light in upgrade.GetComponentsInChildren<Light>(true)) light.transform.localPosition = new Vector3(0f, 0f, HeadZ);
            }
            var box = attach.Find("collider")?.GetComponent<BoxCollider>();
            if (box)
            {
                box.transform.localPosition = Vector3.zero; box.transform.localRotation = Quaternion.identity; box.transform.localScale = Vector3.one;
                box.center = mesh.bounds.center; box.size = mesh.bounds.size;
            }
            var trail = attach.Find("equiped/trail");
            if (trail)
            {
                var b = trail.Find("base"); var t = trail.Find("tip");
                if (b) b.localPosition = new Vector3(0f, 0f, TrailBaseZ);
                if (t) t.localPosition = new Vector3(0f, 0f, TipZ);
            }
            AddFireLight(attach, HeadZ);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] made: model {(model ? "replaced" : "missing")}, upgrade glow {(upgrade ? "moved" : "none")}, collider {(box ? "sized" : "none")}, trail {(trail ? "moved" : "none")}, mesh bounds {mesh.bounds}");
        }

        private static void AddFireLight(Transform parent, float z)
        {
            var go = new GameObject("fire light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point; light.color = new Color(1f, 0.55f, 0.25f); light.range = LightRange; light.intensity = LightIntensity;
            light.shadows = LightShadows.None;
            go.AddComponent<Glow.Lamp>().Base = LightIntensity;
        }

        // The spear's own projectile with our model in place of the bark spear's; it keeps the game's flight (point first,
        // the item dropped where it lands, so Recall.cs can call it back).
        private static GameObject MakeProjectile(GameObject itemPrefab)
        {
            var original = itemPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_secondaryAttack.m_attackProjectile;
            var go = PrefabManager.Instance.CreateClonedPrefab(ProjectileName, original);
            var projectile = go.GetComponent<Projectile>();
            projectile.m_rotateVisual = 0f; projectile.m_rotateVisualY = 0f; projectile.m_rotateVisualZ = RollPerSecond;
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] the bark spear's projectile gravity {projectile.m_gravity:0.##}; now {ThrowGravity}");
            projectile.m_gravity = ThrowGravity;
            var visual = projectile.m_visual;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && !(r is TrailRenderer)) r.enabled = false;
            var parent = visual && visual.transform.parent ? visual.transform.parent : go.transform;
            var holder = FlyingModel(parent, "hanaq_visual");
            if (visual)
            {
                holder.transform.localPosition = visual.transform.localPosition;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] projectile {original.name}: its visual '{visual.name}' at {visual.transform.localPosition}, rotation {visual.transform.localEulerAngles}");
                Object.DestroyImmediate(visual);
            }
            projectile.m_visual = holder;
            PrefabManager.Instance.AddPrefab(go);
            return go;
        }

        // The spear in the weapon frame (haft +Z, head at +Z) under a holder: in flight, on its way back, as the projectile.
        internal static GameObject FlyingModel(Transform parent, string name)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            var model = new GameObject("rage_of_hanaq");
            model.transform.SetParent(holder.transform, false);
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // the model's head is at -Z (as held); in flight it leads
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = Material();
            AddFireLight(holder.transform, -HeadZ);
            return holder;
        }

        internal static bool Is(ItemDrop.ItemData item) => item?.m_dropPrefab && item.m_dropPrefab.name == PrefabName;

        private static void SetIcon(ItemDrop.ItemData.SharedData shared)
        {
            var texture = Assets.LoadTexture(Model + "_icon.png", false);
            if (!texture) return;
            texture.filterMode = FilterMode.Bilinear;
            shared.m_icons = new[] { Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f)) };
        }

        // ------------------------------------------------------------------ the flame jet
        // A networked object (so every player sees the flame) holding the fire hole's flame turned on its side. It follows
        // the spear's tip and your aim while the buttons are held (synced position and turn), then fades. The jetting
        // player's game does the damage and takes the stamina.
        private static GameObject MakeJet()
        {
            var go = PrefabManager.Instance.CreateEmptyPrefab(JetName, true);
            // Not saved with the world: test-c37's log began with a jet left over from the last session (quit while
            // jetting), loaded with no owner and stopped at once.
            var net = go.GetComponent<ZNetView>();
            if (net) net.m_persistent = false;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) Object.DestroyImmediate(r);
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(f);
            var sync = go.AddComponent<ZSyncTransform>();
            sync.m_syncPosition = true; sync.m_syncRotation = true;
            go.AddComponent<Jet>();
            PrefabManager.Instance.AddPrefab(go);
            return go;
        }

        internal sealed class Jet : MonoBehaviour
        {
            internal Player Owner;
            internal ItemDrop.ItemData Weapon;
            private ZNetView view;
            private float started, nextTick, stoppedAt;
            private bool stopped;
            private int ticks, hits;
            private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
            private static int mask;
            private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
            // This jet's reach (by the spear's level, ReachFor). The flames' look is laid for JetReach (Flame.Lay), so they
            // live reach/JetReach as long. Written to the jet's ZDO so other players' copies stretch the same.
            private float reach = JetReach;
            private bool reachSet;
            private static readonly int ReachKey = "PotatoFighter_JetReach".GetStableHashCode();

            internal void SetReach(float value)
            {
                if (view && view.IsValid() && view.IsOwner()) view.GetZDO().Set(ReachKey, value);
                ApplyReach(value);
            }

            private void ApplyReach(float value)
            {
                if (reachSet) return;
                reachSet = true;
                reach = value;
                foreach (var ps in systems)
                {
                    if (!ps || !InFlames(ps.transform)) continue;
                    var main = ps.main;
                    main.startLifetimeMultiplier *= value / JetReach;
                }
            }

            // Every particle system Flame.Lay laid as "flames": the copied part named so, and anything under it.
            private bool InFlames(Transform t)
            {
                for (; t && t != transform; t = t.parent) if (t.name == "flames") return true;
                return false;
            }

            private void Awake()
            {
                view = GetComponent<ZNetView>();
                started = Time.time;
                nextTick = Time.time;
                var look = Flame.Copy(transform);
                if (look) systems.AddRange(look.GetComponentsInChildren<ParticleSystem>(true));
                if (mask == 0) mask = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv");
            }

            // Where the flame comes from and goes: the spear's tip (the spear in the hand: VisEquipment's right item),
            // toward what the crosshair is on, kept within 20 degrees of level. test-c66: the direction is taken from the
            // grip (the item's origin, which the spear turns about), so it doesn't change as the spear turns to it; the start
            // is the tip where it is now (along the aim once SpearAim has turned it).
            internal static bool Aim(Player owner, out Vector3 from, out Quaternion turn)
            {
                var vis = owner.GetComponent<VisEquipment>();
                var held = vis ? RightItem(vis) : null;
                from = held ? held.transform.TransformPoint(new Vector3(0f, 0f, TipZ)) : owner.transform.position + Vector3.up * 1.35f + owner.transform.forward * 1.2f;
                var dir = AimDir(owner, held ? held.transform.position : from);
                turn = Quaternion.LookRotation(dir);
                return held;
            }

            internal static Vector3 AimDir(Player owner, Vector3 from)
            {
                var dir = Crosshair(owner, from);
                dir.y = Mathf.Clamp(dir.y, -0.35f, 0.35f);
                return dir.normalized;
            }

            // test-c66: placed at the tip in SpearAim's LateUpdate (after the animation and the spear's turn), not in Update.
            internal void Place()
            {
                if (stopped || !Owner || !view || !view.IsValid() || !view.IsOwner()) return;
                Aim(Owner, out var from, out var turn);
                transform.SetPositionAndRotation(from, turn);
            }

            // test-c31: the camera sits behind and above, so its line runs downward; a flame parallel to it from the tip went
            // into the grass. Instead the flame goes from the tip to the first thing the camera's line meets past the player
            // (within 50 m), or to 50 m out along it.
            private static int aimMask;
            private static Vector3 Crosshair(Player owner, Vector3 from)
            {
                var cam = GameCamera.instance ? GameCamera.instance.transform : null;
                if (!cam || owner != Player.m_localPlayer) return owner.GetLookDir();
                if (aimMask == 0) aimMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle", "character", "character_net", "character_ghost", "hitbox", "character_noenv");
                const float far = 50f;
                float skip = Vector3.Distance(cam.position, owner.transform.position), best = far;
                var point = cam.position + cam.forward * far;
                foreach (var h in Physics.RaycastAll(cam.position, cam.forward, far, aimMask, QueryTriggerInteraction.Ignore))
                {
                    if (h.distance < skip || h.distance >= best || !h.collider || h.collider.GetComponentInParent<Character>() == owner) continue;
                    best = h.distance; point = h.point;
                }
                var d = point - from;
                // Something right at the tip or behind it: along the camera's line instead.
                return Vector3.Dot(d, cam.forward) > 1f ? d.normalized : cam.forward;
            }

            internal void Stop(string why)
            {
                if (stopped) return;
                stopped = true;
                stoppedAt = Time.time;
                foreach (var ps in systems) if (ps) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                foreach (var l in GetComponentsInChildren<Light>(true)) l.enabled = false;
                foreach (var a in GetComponentsInChildren<AudioSource>(true)) a.Stop();
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] jet stopped after {Time.time - started:0.00} s: {ticks} ticks, {hits} hits ({why})");
            }

            private void Update()
            {
                bool owner = view && view.IsValid() && view.IsOwner();
                if (!owner)
                {
                    float r = view && view.IsValid() ? view.GetZDO().GetFloat(ReachKey, 0f) : 0f;
                    if (r > 0f) ApplyReach(r);
                    return;
                }
                if (!stopped && (!Owner || Owner.IsDead())) Stop(Owner ? "you died" : "no owner: left from earlier");
                if (!stopped)
                {
                    if (Time.time >= nextTick)
                    {
                        nextTick += JetTick;
                        Burn();
                    }
                }
                else if (Time.time - stoppedAt > JetFade) ZNetScene.instance.Destroy(gameObject);
            }

            // Everything the game counts as an enemy along the flame takes a hit of fire (the game adds its burning).
            private void Burn()
            {
                var dir = transform.forward;
                int level = Weapon?.m_quality ?? 1;
                var hit = new HashSet<Character>();
                foreach (var h in Physics.SphereCastAll(transform.position, JetRadius, dir, reach, mask, QueryTriggerInteraction.Ignore))
                {
                    var c = h.collider ? h.collider.GetComponentInParent<Character>() : null;
                    if (!c || c == Owner || c.IsDead() || hit.Contains(c) || !BaseAI.IsEnemy(Owner, c)) continue;
                    hit.Add(c);
                    var data = new HitData();
                    data.m_damage.m_fire = (JetFire + JetFirePerLevel * (level - 1)) * LevelDamage.Factor(Weapon, level) * Owner.GetRandomSkillFactor(Skills.SkillType.Spears);   // rc4: the level factor
                    data.m_point = h.point == Vector3.zero ? c.GetCenterPoint() : h.point;
                    data.m_dir = dir;
                    data.m_skill = Skills.SkillType.Spears;
                    data.m_hitType = HitData.HitType.PlayerHit;
                    data.m_ranged = true;
                    data.SetAttacker(Owner);
                    c.Damage(data);
                }
                ticks++;
                hits += hit.Count;
                if (hit.Count > 0)
                {
                    Owner.RaiseSkill(Skills.SkillType.Spears, 0.5f);
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] jet tick at {Time.time - started:0.00} s: {hit.Count} hit ({string.Join(", ", hit.Select(x => Utils.GetPrefabName(x.gameObject)))})");
                }
            }
        }

        // The look: the Swamp fire hole's flame (location FireHole, gas_flame: flames, smoke, light, sound), copied once from
        // the game's location the first time a jet is shown, without its warmth and burn areas. If that location can't be
        // found, the Cultist's flamethrower look instead.
        internal static class Flame
        {
            private static GameObject template;
            private static bool tried;

            internal static GameObject Copy(Transform parent)
            {
                if (!tried) { tried = true; template = Load(); }
                if (!template) return null;
                var go = Object.Instantiate(template, parent, false);
                go.name = "flame";
                go.SetActive(true);
                return go;
            }

            // test-c27 (the user: "The flame jet shoots straight upwards"): the fire hole's flame rises by itself (gravity
            // -1) at 3 m/s for 2 s, in particles 6 m across, a column, not a jet. Measured in test-c27's log: flames speed
            // 2-3, life 1.5-2, size 6, local space, a cone of angle 0, gravity -1; smoke speed 0-2, life 5-10, size 10.
            // Laid on its side here: no rising, faster and shorter so it reaches JetReach, smaller, and denser to match.
            private const float FlameSpeed = 10f, SmokeSpeed = 3f, SmokeLife = 1.6f;
            // test-c31 ("Couldn't even see the fire jet"): the fire hole's flames start at 1% of their size and grow (to 72% at
            // the end), and drag (1.83) slowed them; at a quarter size they were a small ball at the tip. Read from the game's
            // files (tools/ps_dump.py): flames start size 3-6, size over life 0.01 -> 0.72, drag 1.83, rate 25.
            // Now: no drag (so it reaches JetReach), 0.4 of the size (about 0.5 m across halfway, up to 1.7 m at the end),
            // 150 a second, spreading 5 degrees.
            private const float FlameSize = 0.4f, FlameRate = 150f, FlameSpread = 5f;
            private const float FlameStart = 0.2f;   // test-c66: the smallest share of their size the flames have, at the tip
            // test-c67 (the user: "too bright at night"): the light, and the flames' colour (additive, about 120 overlapping).
            private const float JetLightIntensity = 0.8f, JetLightRange = 8f, FlameBrightness = 0.5f;

            private static void Lay(ParticleSystem ps, string part)
            {
                var main = ps.main;
                var force = ps.forceOverLifetime; var velocity = ps.velocityOverLifetime;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] fire hole {part} ({ps.name}): force over life {force.enabled} ({force.space}), velocity over life {velocity.enabled} ({velocity.space}), shape radius {ps.shape.radius:0.##}, rate {ps.emission.rateOverTimeMultiplier:0.#}");
                main.gravityModifierMultiplier = 0f;
                // test-c65: in the jet's own space, so the stream is a straight line from the tip along the aim, the same
                // line the damage uses (Jet.Burn). It was world space until test-c64 (a sweep left a trail), which bent the
                // stream away from the tip and the damage line whenever the arm swayed, you walked or you turned; the user:
                // "The flame jet is clearly affected by the wind. The flame jet needs to be direct and useful."
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                force.enabled = false;
                velocity.enabled = false;
                float speed = Mathf.Max(main.startSpeed.constantMax, 0.1f), life = Mathf.Max(main.startLifetime.constantMax, 0.05f);
                var shape = ps.shape;
                if (part == "flames")
                {
                    float wantLife = JetReach / FlameSpeed;
                    main.startSpeedMultiplier *= FlameSpeed / speed;
                    main.startLifetimeMultiplier *= wantLife / life;
                    main.startSizeMultiplier *= FlameSize;
                    var limit = ps.limitVelocityOverLifetime;
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] fire hole flames: limit velocity {limit.enabled}, drag {limit.dragMultiplier:0.##}; now off");
                    limit.enabled = false;
                    var emission = ps.emission;
                    emission.rateOverTimeMultiplier = FlameRate;
                    shape.radius *= 0.25f;
                    shape.angle = FlameSpread;
                    // test-c66: the fire hole's flames start at 1% of their size and grow (to 72%), so the fire began about a
                    // metre past the tip. Each point of the size curve is held to at least FlameStart, so it touches the tip.
                    var sizeOver = ps.sizeOverLifetime;
                    if (sizeOver.enabled && sizeOver.size.mode == ParticleSystemCurveMode.Curve && sizeOver.size.curve != null)
                    {
                        var curve = sizeOver.size.curve;
                        var keys = curve.keys;
                        for (int i = 0; i < keys.Length; i++) keys[i].value = Mathf.Max(keys[i].value, FlameStart);
                        var raised = new AnimationCurve(keys);
                        sizeOver.size = new ParticleSystem.MinMaxCurve(sizeOver.size.curveMultiplier, raised);
                        if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] flames start at {keys[0].value:0.##} of their size");
                    }
                    // test-c67: the start colour's brightness halved (its alpha kept).
                    var start = main.startColor;
                    if (start.mode == ParticleSystemGradientMode.Color)
                    {
                        var c = start.color;
                        main.startColor = new Color(c.r * FlameBrightness, c.g * FlameBrightness, c.b * FlameBrightness, c.a);
                    }
                    else if (start.mode == ParticleSystemGradientMode.TwoColors)
                    {
                        Color a = start.colorMin, b = start.colorMax;
                        main.startColor = new ParticleSystem.MinMaxGradient(new Color(a.r * FlameBrightness, a.g * FlameBrightness, a.b * FlameBrightness, a.a),
                            new Color(b.r * FlameBrightness, b.g * FlameBrightness, b.b * FlameBrightness, b.a));
                    }
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] flames' start colour ({start.mode}) at x{FlameBrightness}");
                }
                else if (part == "smoke")
                {
                    main.startSpeedMultiplier *= SmokeSpeed / speed;
                    main.startLifetimeMultiplier *= SmokeLife / life;
                    main.startSizeMultiplier *= 0.25f;
                    shape.radius *= 0.25f;
                }
            }

            private static GameObject Load()
            {
                try
                {
                    var holder = new GameObject("potato_hanaq_flame");
                    holder.SetActive(false);
                    Object.DontDestroyOnLoad(holder);
                    var zs = ZoneSystem.instance;
                    var loc = zs ? zs.m_locations.Find(l => l != null && l.m_prefabName == "FireHole") : null;
                    if (loc != null)
                    {
                        loc.m_prefab.Load();
                        var src = loc.m_prefab.IsValid ? loc.m_prefab.Asset : null;
                        var gas = src ? src.transform.Find("gas_flame") : null;
                        if (gas)
                        {
                            foreach (var part in new[] { "flames", "smoke", "Point light", "SFX" })
                            {
                                var p = gas.Find(part);
                                if (!p) continue;
                                var copy = Object.Instantiate(p.gameObject, holder.transform, false);
                                copy.name = part;
                                // On its side: the fire hole's flame rises along its own Z (turned up by -90 deg about X).
                                copy.transform.localRotation = Quaternion.identity;
                                copy.transform.localPosition = part == "Point light" ? new Vector3(0f, 0f, 1.5f) : part == "smoke" ? new Vector3(0f, 0f, 2.5f) : Vector3.zero;
                                // test-c67 (the user: "too bright at night"): the fire hole's light is intensity 2, 15 m, with
                                // shadows (read from the game's files); the jet's is dimmer and shorter, without shadows.
                                foreach (var l in copy.GetComponentsInChildren<Light>(true))
                                {
                                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] fire hole light: intensity {l.intensity:0.##}, range {l.range:0.#} m, shadows {l.shadows}; now {JetLightIntensity}, {JetLightRange} m, none");
                                    l.intensity = JetLightIntensity; l.range = JetLightRange; l.shadows = LightShadows.None;
                                }
                                foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true))
                                {
                                    var main = ps.main;
                                    if (Creatures.Diagnostics)
                                        Plugin.Log.LogInfo($"[Hanaq] fire hole {part}: speed {main.startSpeed.constant:0.##} ({main.startSpeed.constantMin:0.##}-{main.startSpeed.constantMax:0.##}), life {main.startLifetime.constant:0.##} ({main.startLifetime.constantMin:0.##}-{main.startLifetime.constantMax:0.##}), size {main.startSize.constant:0.##}, space {main.simulationSpace}, shape {ps.shape.shapeType} angle {ps.shape.angle:0.#}, gravity {main.gravityModifier.constant:0.##}");
                                    main.loop = true;
                                    Lay(ps, part);
                                }
                            }
                            loc.m_prefab.Release();
                            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] flame from the fire hole: {holder.transform.childCount} parts");
                            return holder.transform.childCount > 0 ? holder : null;
                        }
                        loc.m_prefab.Release();
                    }
                    var cultist = PrefabManager.Cache.GetPrefab<GameObject>("fx_fenring_flames");
                    if (cultist)
                    {
                        var copy = Object.Instantiate(cultist, holder.transform, false);
                        copy.name = "flames";
                        foreach (var t in copy.GetComponentsInChildren<TimedDestruction>(true)) Object.DestroyImmediate(t);
                        Plugin.Log.LogWarning("Rage of Hanaq: the fire hole wasn't found; the jet uses the Cultist's flame.");
                        return holder;
                    }
                    Plugin.Log.LogWarning("Rage of Hanaq: no flame look found; the jet still burns.");
                }
                catch (System.Exception e) { Plugin.Log.LogWarning($"Rage of Hanaq: the flame look couldn't be made: {e.Message}"); }
                return null;
            }
        }

        // Middle mouse throws; Shift (the run key) + middle mouse is the flame jet: the Staff of Frost's spray (10 stamina),
        // with a stream from the tip that follows your aim while the buttons are held (10 stamina every 0.9 s). Let go, run
        // out of stamina, swim or die, and it stops and the arm comes down. Runs before Recall.cs's own button handling.
        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        [HarmonyPriority(Priority.First)]
        internal static class Stream
        {
            internal static Jet Current;
            internal static Attack Holding;     // the spray the flame streams from
            internal static float NextDrain;
            private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
            private static readonly AccessTools.FieldRef<Attack, float> AttackTime = AccessTools.FieldRefAccess<Attack, float>("m_time");
            private static float flip;          // 0 the spear as held, 1 turned end for end

            private static void Prefix(Player __instance, ref bool secondaryAttack, ref bool secondaryAttackHold)
            {
                if (__instance != Player.m_localPlayer || !jet || jetAttack == null) return;
                bool pressed = secondaryAttack || secondaryAttackHold;
                bool pressDown = secondaryAttack;   // the frame the button went down
                bool shift = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
                bool ours = Is(__instance.GetCurrentWeapon());
                bool want = pressed && shift && ours && !__instance.IsDead() && !__instance.IsSwimming();
                var started = Attacks.Started;
                bool spraying = Current || (started != null && !started.IsDone() && CurrentAttack(__instance) == started);
                Turn(__instance, want && spraying && FlipForJet);
                if (!want)
                {
                    // Why it stopped goes to the log in test builds (test-c37's log had several jets stopping after 0.3 s).
                    End(__instance, !pressed ? "button let go" : !shift ? "Shift let go" : !ours ? "weapon changed" : __instance.IsDead() ? "dead" : "swimming");
                    return;
                }
                // The game stops a looping attack the moment its button isn't held, so the hold stays pressed while it runs.
                if (Current)
                {
                    secondaryAttack = false; secondaryAttackHold = true;
                    // If the game ended the spray (a stagger, say), the flame stops too.
                    if (Holding == null || Holding.IsDone() || !__instance.InAttack() || CurrentAttack(__instance) != Holding)
                    {
                        End(__instance, Holding == null ? "no attack" : Holding.IsDone() ? "the game ended the spray" : !__instance.InAttack() ? "no longer attacking" : "another attack");
                        return;
                    }
                    if (Time.time >= NextDrain)
                    {
                        float eitr = JetCost(__instance);
                        if (!__instance.TryUseEitr(eitr)) { End(__instance, $"out of eitr ({__instance.GetEitr():0.#} left, {eitr:0.##} needed)"); return; }   // flashes the eitr bar, as the game does
                        __instance.UseEitr(eitr);
                        NextDrain += JetDrainSeconds;
                    }
                    return;
                }
                // The spray under way: the flame starts LoopAt seconds in, as the arm comes up.
                if (started != null && !started.IsDone() && CurrentAttack(__instance) == started)
                {
                    secondaryAttack = false; secondaryAttackHold = true;
                    if (AttackTime(started) >= LoopAt)
                    {
                        Attacks.Started = null;
                        Begin(__instance, started.GetWeapon(), started);
                    }
                    return;
                }
                Attacks.Started = null;
                // Start the spray if there's the eitr for it (Attacks charges it once the game has started it; the game
                // checks whether an attack can start now). Not enough: the eitr bar flashes, or "eitr required" with none.
                // Checked quietly every frame the buttons are held; the game's message or flash only on the press itself.
                float cost = JetCost(__instance);
                if (__instance.GetMaxEitr() <= 0f || !__instance.HaveEitr(cost + 0.1f))
                {
                    if (pressDown) __instance.TryUseEitr(cost);
                    secondaryAttack = false; secondaryAttackHold = false;
                    return;
                }
                secondaryAttack = true; secondaryAttackHold = true;
            }

            // A jet's eitr, as the game prices attack eitr (Attack.GetAttackEitr): up to a third less with the Spears skill.
            internal static float JetCost(Player player) => JetEitr * (1f - 0.33f * player.GetSkillFactor(Skills.SkillType.Spears));

            // How far the spear is turned toward the aim (0 as held, 1 along the aim), moved over FlipSeconds while spraying
            // and back afterwards. test-c66: the turn itself is made in SpearAim.LateUpdate, after the animation has posed
            // the arm (until test-c65 this turned it end for end here, before the animation).
            internal static float Flip => flip;
            private static void Turn(Player player, bool flipped)
            {
                flip = Mathf.MoveTowards(flip, flipped ? 1f : 0f, Time.deltaTime / FlipSeconds);
            }
            private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");

            // Stops the flame; a spray still going is stopped (the game's attack_abort ends its loop, and the arm comes down).
            internal static void End(Player player, string why)
            {
                if (Current) Current.Stop(why);
                Current = null;
                var thrust = Holding ?? Attacks.Started;
                Holding = null;
                Attacks.Started = null;
                if (thrust == null || thrust.IsDone() || !player || CurrentAttack(player) != thrust) return;
                thrust.Stop();
                AttackCancel.MarkCancelled(thrust);
            }

            internal static void Begin(Player owner, ItemDrop.ItemData weapon, Attack thrust)
            {
                if (Current) return;
                Holding = thrust;
                Jet.Aim(owner, out var from, out var turn);
                var go = Object.Instantiate(jet, from, turn);
                Current = go.GetComponent<Jet>();
                float reach = ReachFor(weapon);
                if (Current) { Current.Owner = owner; Current.Weapon = weapon; Current.SetReach(reach); }
                NextDrain = Time.time + JetDrainSeconds;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Hanaq] jet starts at {from}, aim {turn * Vector3.forward}, level {weapon?.m_quality ?? 0}, reach {reach:0.0} m");
            }
        }

        // test-c66: every frame after the animation (LateUpdate), on your own game: the spear in your hand turned toward
        // the aim by Stream.Flip, about the grip, then the flame placed at its tip. The turn is the shortest one from the
        // way the animation holds the spear's head to the aim, so the blade keeps its roll. Other players see the flame
        // where you are, from the jet's synced position; the turn of the spear itself is only on your own screen, as the
        // end-for-end flip was.
        internal sealed class SpearAim : MonoBehaviour
        {
            private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
            private static readonly AccessTools.FieldRef<Character, Animator> PlayerAnimator = AccessTools.FieldRefAccess<Character, Animator>("m_animator");
            // test-c67: where the left palm holds the shaft, metres in front of the right hand toward the head.
            private const float LeftHandAlong = 0.4f;
            // test-c68 (the user: "lowered by a few inches", chose "Down, under the shaft"): the palm point this far below the
            // shaft's centre line, so the shaft rests in the hand instead of running through its middle.
            private const float LeftHandBelow = 0.07f;
            private bool turned;

            private void LateUpdate()
            {
                var player = Player.m_localPlayer;
                if (!player) return;
                var vis = player.GetComponent<VisEquipment>();
                var held = vis ? RightItem(vis) : null;
                float t = Stream.Flip;
                if (held && (t > 0f || turned))
                {
                    held.transform.localRotation = Quaternion.identity;   // as the animation holds it this frame
                    if (t > 0f)
                    {
                        var head = held.transform.rotation * Vector3.back;   // the head is toward -Z
                        var aim = Jet.AimDir(player, held.transform.position);
                        float k = t * t * (3f - 2f * t);
                        var along = Quaternion.FromToRotation(head, aim) * held.transform.rotation;
                        held.transform.rotation = Quaternion.Slerp(held.transform.rotation, along, k);
                        LeftHandOnShaft(player, vis, held.transform, k);
                    }
                    turned = t > 0f;
                }
                var jet = Stream.Current;
                if (!jet) return;
                jet.Place();
            }

            // test-c67: the left palm (LeftHand_Attach) moved onto the shaft, LeftHandAlong in front of the right hand, by a
            // two-bone IK of the left arm on top of the animated pose, weight k. The elbow keeps the plane the animation bends
            // it in; the hand keeps the animation's turn. Out of reach, the arm stretches as far as it goes toward it.
            private static void LeftHandOnShaft(Player player, VisEquipment vis, Transform spear, float k)
            {
                var animator = PlayerAnimator(player);
                if (!animator || !animator.isHuman || !vis || !vis.m_leftHand) return;
                var upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                var lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (!upper || !lower || !hand) return;
                var handTurn = hand.rotation;
                var palmOffset = vis.m_leftHand.position - hand.position;   // stays put: the hand keeps its turn
                var along = spear.rotation * Vector3.back;
                var down = Vector3.ProjectOnPlane(Vector3.down, along);   // straight down, as seen across the shaft
                if (down.sqrMagnitude < 1e-6f) down = Vector3.ProjectOnPlane(-player.transform.up, along);
                var onShaft = spear.position + along * LeftHandAlong + down.normalized * LeftHandBelow;
                var wrist = Vector3.Lerp(hand.position, onShaft - palmOffset, k);
                Vector3 s = upper.position, e = lower.position, h = hand.position;
                float a = Vector3.Distance(s, e), b = Vector3.Distance(e, h);
                if (a < 1e-4f || b < 1e-4f) return;
                float d = Mathf.Clamp(Vector3.Distance(s, wrist), Mathf.Abs(a - b) + 1e-3f, a + b - 1e-3f);
                // The elbow: from its angle now to the one that puts the wrist d from the shoulder (law of cosines), turned in
                // the plane the animation bends it in.
                float now = Vector3.Angle(s - e, h - e);
                float want = Mathf.Acos(Mathf.Clamp((a * a + b * b - d * d) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
                var bend = Vector3.Cross(e - s, h - e);
                if (bend.sqrMagnitude < 1e-8f) bend = upper.rotation * Vector3.right;   // a straight arm: any plane
                lower.rotation = Quaternion.AngleAxis(now - want, bend.normalized) * lower.rotation;
                // The shoulder: the wrist swung onto the line to its target.
                upper.rotation = Quaternion.FromToRotation(hand.position - s, wrist - s) * upper.rotation;
                hand.rotation = handTurn;
            }
        }

        // Shift + middle mouse picks the thrust instead of the throw, just before the game starts it; the thrust it started
        // is remembered for its trigger.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        internal static class Attacks
        {
            private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
            internal static Attack Started;

            private static void Prefix(Humanoid __instance, bool secondaryAttack, out bool __state)
            {
                __state = false;
                if (!secondaryAttack || __instance != Player.m_localPlayer || throwAttack == null) return;
                var weapon = __instance.GetCurrentWeapon();
                if (!Is(weapon)) return;
                __state = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
                weapon.m_shared.m_secondaryAttack = __state ? jetAttack : throwAttack;
            }

            private static void Postfix(Humanoid __instance, bool __result, bool __state)
            {
                if (!__state || !__result) return;
                Started = CurrentAttack(__instance);
                if (__instance is Player p) p.UseEitr(Stream.JetCost(p));   // the jet's start cost (Stream checked it)
            }
        }

        // While the stream burns you keep facing where you aim, as during an attack or a bow draw.
        [HarmonyPatch(typeof(Player), "AlwaysRotateCamera")]
        private static class FaceAim
        {
            private static void Postfix(Player __instance, ref bool __result)
            {
                if (!__result && Stream.Current && __instance == Player.m_localPlayer) __result = true;
            }
        }

        // The throw's arm swing, played faster (as the Kraken Axe's). The owner's animator speed is synced to others
        // (ZSyncAnimation writes it to the ZDO); it goes back to normal as soon as the throw ends. Only a throw still
        // under way.
        [HarmonyPatch(typeof(Player), "Update")]
        private static class ThrowAnimation
        {
            private static readonly AccessTools.FieldRef<Character, ZSyncAnimation> Anim = AccessTools.FieldRefAccess<Character, ZSyncAnimation>("m_zanim");
            private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
            private static float current = 1f;

            private static void Postfix(Player __instance)
            {
                if (__instance != Player.m_localPlayer || throwAttack == null) return;
                var attack = CurrentAttack(__instance);
                float speed = attack != null && !attack.IsDone() && __instance.InAttack() && Is(attack.GetWeapon()) && attack.m_attackAnimation == throwAttack.m_attackAnimation &&
                    attack.m_attackProjectile == throwAttack.m_attackProjectile ? ThrowAnimSpeed : 1f;
                if (Mathf.Approximately(speed, current)) return;
                current = speed;
                Anim(__instance)?.SetSpeed(speed);
            }
        }

        // test-c63: the throw clip sets the speed itself (Speed events: 1 at 0 s, 1.5 at 0.499 s, 1 at 0.797 s), and each event
        // overwrote ThrowAnimation's one-time 1.49 (measured on the Kraken Axe and Thrym's Pair in test-c61: the release 0.660 s
        // in, as with no speed-up at all). Each of the clip's own speeds is scaled instead, as theirs are since test-c62.
        [HarmonyPatch(typeof(CharacterAnimEvent), nameof(CharacterAnimEvent.Speed))]
        private static class ThrowClipSpeed
        {
            private static readonly AccessTools.FieldRef<CharacterAnimEvent, Character> Owner = AccessTools.FieldRefAccess<CharacterAnimEvent, Character>("m_character");
            private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");

            private static void Prefix(CharacterAnimEvent __instance, ref float speedScale)
            {
                if (throwAttack == null || !(Owner(__instance) is Player player) || player != Player.m_localPlayer) return;
                var attack = CurrentAttack(player);
                if (attack == null || attack.IsDone() || !Is(attack.GetWeapon()) || attack.m_attackAnimation != throwAttack.m_attackAnimation ||
                    attack.m_attackProjectile != throwAttack.m_attackProjectile) return;
                speedScale *= ThrowAnimSpeed;
            }
        }
    }
}
