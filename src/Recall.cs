// Weapon recall: a thrown weapon (the game's spears, and modded javelins and throwing axes, which all use the same
// "drop the item where the projectile lands" path) can be called back to the hotbar slot it came from with the throw
// button (middle mouse), while the hand it was thrown from is empty. Release builds only do this for PotatoFighter's
// own returning weapons (Plugin.OwnWeapons); test builds for every thrown weapon.
// Each throw is followed from the projectile to the item it drops; the drop's network id is kept (also in the
// character's save), so a weapon left behind can be recalled after a relog or a trip away, once you're near it again.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    internal sealed class Recall : MonoBehaviour
    {
        private const string SaveKey = "PotatoFighter.Thrown";
        private const float GiveUpAfter = 5f;       // seconds to wait for another player's game to hand a weapon over
        private const float CheckGoneWithin = 40f;  // a weapon this close that no longer exists was picked up or destroyed

        private enum Hand { Right, Left, Both }

        private sealed class Thrown
        {
            public Hand Hand;
            public Skills.SkillType Skill = Skills.SkillType.Spears;
            public string Name;
            public string Prefab;
            public Vector2i Slot;
            public Projectile Flying;             // still in the air
            public ItemDrop.ItemData FlyingItem;  // the item the projectile will drop
            public ZDOID Drop = ZDOID.None;       // the item lying in the world
            public Vector3 Where;
            public bool Called;
            public float CalledAt;
            public float ThrownAt;
            public Minimap.PinData Pin;
            public GameObject Beam;
        }

        private static readonly List<Thrown> thrown = new List<Thrown>();
        // Test builds: one log line per recall decision ([Recall] ...), to see which path a weapon took.
        private static void Trace(string text) { if (Plugin.TestBuild) Plugin.Log.LogInfo("[Recall] " + text); }
        // After a weapon comes back, the throw button does nothing until it's let go and a moment has passed, so the
        // press (or hold) that called it back doesn't throw it again straight away.
        private const float ThrowPause = 0.4f;
        private static bool waitForRelease;
        private static ItemDrop.ItemData pendingEquip;
        private static Hand pendingHand;
        private static float pendingUntil;
        private static float pauseUntil;
        private static Projectile landing;   // the projectile whose item is being dropped right now
        private static Player loadedFor;
        private static Material beamMaterial;
        // How far the arm rises catching an AlignToHand weapon (ReturnFlight.SmallReach).
        // 0.55: tried 0.15 to 1 in game with a test command (test-c41), the user: ".55 was a nice spot".
        internal static float ReachWeight = 0.55f;

        private void Update()
        {
            var player = Player.m_localPlayer;
            if (!player || !ZNetScene.instance || !ZNet.instance)
            {
                if (!player) loadedFor = null;
                return;
            }
            try
            {
                if (loadedFor != player) Load(player);
                Tick(player);
                EquipPending(player);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Weapon recall is disabled: {e}");
                Plugin.RecallEnabled.Value = false;
            }
        }

        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenRight = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenRightItem");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenLeft = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenLeftItem");

        internal static bool Recallable(ItemDrop.ItemData item) =>
            Plugin.TestBuild || (item?.m_dropPrefab && Plugin.OwnWeapons.Contains(item.m_dropPrefab.name));

        // The hand(s) a weapon is held in, as Humanoid.EquipItem places it: bows and shields left, two-handed weapons both.
        private static Hand HandOf(ItemDrop.ItemData.ItemType type)
        {
            switch (type)
            {
                case ItemDrop.ItemData.ItemType.Bow:
                case ItemDrop.ItemData.ItemType.Shield: return Hand.Left;
                case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
                case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft: return Hand.Both;
                default: return Hand.Right;
            }
        }

        private static Skills.SkillType SkillOf(string prefab)
        {
            var go = string.IsNullOrEmpty(prefab) || !ObjectDB.instance ? null : ObjectDB.instance.GetItemPrefab(prefab);
            var drop = go ? go.GetComponent<ItemDrop>() : null;
            return drop?.m_itemData?.m_shared != null ? drop.m_itemData.m_shared.m_skillType : Skills.SkillType.Spears;
        }

        private static Hand HandOf(string prefab)
        {
            var go = string.IsNullOrEmpty(prefab) || !ObjectDB.instance ? null : ObjectDB.instance.GetItemPrefab(prefab);
            var drop = go ? go.GetComponent<ItemDrop>() : null;
            return drop?.m_itemData?.m_shared != null ? HandOf(drop.m_itemData.m_shared.m_itemType) : Hand.Right;
        }

        // A hand holding nothing, sheathed weapons included (pressing the throw button then just draws them as usual). A bow
        // or other two-handed weapon fills both hands, as the game treats it: equipping one empties the other hand, and its
        // throw button belongs to it (Better Archery's kick with a bow, a battleaxe's own secondary).
        private static bool HandEmpty(Player player, Hand hand)
        {
            var rightItem = player.RightItem ?? HiddenRight(player);
            var leftItem = player.LeftItem ?? HiddenLeft(player);
            bool bothTaken = Fills(rightItem) || Fills(leftItem);
            bool right = rightItem == null && !bothTaken;
            bool left = leftItem == null && !bothTaken;
            return hand == Hand.Right ? right : hand == Hand.Left ? left : right && left;
        }

        private static bool Fills(ItemDrop.ItemData item) => item?.m_shared != null && HandOf(item.m_shared.m_itemType) == Hand.Both ||
            item?.m_shared?.m_itemType == ItemDrop.ItemData.ItemType.Bow;

        private static bool CanCall(Player player, Thrown t) => !t.Called && HandEmpty(player, t.Hand);

        private static void CallAll(Player player)
        {
            int called = 0;
            foreach (var t in thrown)
            {
                if (!CanCall(player, t)) continue;
                float cost = Plugin.RecallStamina.Value ? Plugin.RecallStaminaCost * (1f - Mathf.Clamp01(player.GetSkillLevel(t.Skill) / 100f)) : 0f;
                if (cost > 0f && !player.HaveStamina(cost))
                {
                    if (called == 0) Hud.instance?.StaminaBarEmptyFlash();
                    break;
                }
                if (cost > 0f) player.UseStamina(cost);
                t.Called = true;
                t.CalledAt = Time.time;
                called++;
            }
        }

        private static void Tick(Player player)
        {
            bool changed = false;
            for (int i = thrown.Count - 1; i >= 0; i--)
            {
                var t = thrown[i];
                GameObject go = t.Drop.IsNone() ? null : ZNetScene.instance.FindInstance(t.Drop);
                if (go) t.Where = go.transform.position;

                // In the air: wait for it to land (the drop is caught as it happens). A magical weapon turns round in the air
                // when called; the Kraken Axe also on its own once it has flown its range without hitting anything.
                if (t.FlyingItem != null && t.Drop.IsNone())
                {
                    if (t.Flying) t.Where = t.Flying.transform.position;
                    var magic = Returning.Get(t.Prefab);
                    if (t.Flying && magic != null && (t.Called || (magic.MaxFlightSeconds > 0f && Time.time - t.ThrownAt > magic.MaxFlightSeconds)))
                    {
                        Trace($"{t.Name}: turns round in the air ({(t.Called ? "called" : "out of range")}) at {Vector3.Distance(player.transform.position, t.Flying.transform.position):0.#} m");
                        var from = t.Flying.transform.position;
                        var item = t.FlyingItem;
                        var slot = new Thrown { Name = t.Name, Prefab = t.Prefab, Slot = t.Slot, Hand = t.Hand };
                        var view = t.Flying.GetComponent<ZNetView>();
                        if (view && view.IsValid() && view.IsOwner()) ZNetScene.instance.Destroy(t.Flying.gameObject);
                        else Destroy(t.Flying.gameObject);
                        Forget(i);
                        changed = true;
                        ReturnFlight.Begin(player, item, slot, from);
                        continue;
                    }
                    if (t.Flying) continue;
                    // The projectile is gone without dropping anything (lost in lava, or it timed out). The weapon no
                    // longer exists anywhere, so a recall this session can still bring it back; a magical axe flies back
                    // from where it was last seen.
                    if (t.Called && magic != null)
                    {
                        Trace($"{t.Name}: vanished in flight, flies back from where it was last seen");
                        var slot = new Thrown { Name = t.Name, Prefab = t.Prefab, Slot = t.Slot, Hand = t.Hand };
                        var item = t.FlyingItem;
                        var from = t.Where;
                        Forget(i);
                        changed = true;
                        ReturnFlight.Begin(player, item, slot, from);
                        continue;
                    }
                    if (t.Called)
                    {
                        Trace($"{t.Name}: vanished in flight, handed back");
                        if (GiveBack(player, t.FlyingItem.Clone(), t)) Forget(i);
                    }
                    continue;
                }

                // Lying in the world but not here: picked up by someone, or just not loaded.
                if (!go)
                {
                    bool near = Vector3.Distance(player.transform.position, t.Where) < CheckGoneWithin;
                    if (near && ZDOMan.instance.GetZDO(t.Drop) == null) { Forget(i); changed = true; continue; }
                    if (t.Called)
                    {
                        player.Message(MessageHud.MessageType.Center, Localization.instance.Localize(t.Name) + " is too far away to call back");
                        t.Called = false;
                    }
                    ShowMarkers(t, null);
                    continue;
                }

                ShowMarkers(t, go);
                if (!t.Called) continue;
                var drop = go.GetComponent<ItemDrop>();
                if (!drop) { Forget(i); changed = true; continue; }
                if (!drop.CanPickup(false))
                {
                    // Another player's game owns it: ask for it, and keep trying for a few seconds.
                    if (Time.time - t.CalledAt < GiveUpAfter) drop.RequestOwn();
                    else t.Called = false;
                    continue;
                }
                drop.Load();
                if (Returning.Get(t.Prefab) != null)
                {
                    Trace($"{t.Name}: flies back from the ground, {Vector3.Distance(player.transform.position, go.transform.position):0.#} m away");
                    // A magical axe flies back to the hand: take the item now (nobody else can pick it up on the way)
                    // and hand it over when the flight arrives.
                    var item = drop.m_itemData;
                    var from = go.transform.position;
                    ZNetScene.instance.Destroy(go);
                    var slot = new Thrown { Name = t.Name, Prefab = t.Prefab, Slot = t.Slot, Hand = t.Hand };
                    Forget(i);
                    changed = true;
                    ReturnFlight.Begin(player, item, slot, from);
                    continue;
                }
                if (GiveBack(player, drop.m_itemData, t))
                {
                    ZNetScene.instance.Destroy(go);
                    Forget(i);
                    changed = true;
                }
            }
            if (changed) Save(player);
        }

        private static void EquipPending(Player player)
        {
            if (pendingEquip == null) return;
            if (Time.time > pendingUntil || !player.GetInventory().ContainsItem(pendingEquip) || player.IsItemEquiped(pendingEquip) || !HandEmpty(player, pendingHand))
            {
                pendingEquip = null;
                return;
            }
            if (player.InAttack()) return;
            if (player.EquipItem(pendingEquip)) Trace($"{pendingEquip.m_shared.m_name}: equipped after the attack ended");
            pendingEquip = null;
        }

        // Into the slot it was thrown from if that's free, otherwise anywhere; in hand if the hands are empty.
        private static bool GiveBack(Player player, ItemDrop.ItemData item, Thrown t)
        {
            var inventory = player.GetInventory();
            bool slotFree = t.Slot.x >= 0 && t.Slot.y >= 0 && t.Slot.x < inventory.GetWidth() && t.Slot.y < inventory.GetHeight() &&
                inventory.GetItemAt(t.Slot.x, t.Slot.y) == null;
            bool added = slotFree ? inventory.AddItem(item, t.Slot) : inventory.AddItem(item);
            if (!added)
            {
                player.Message(MessageHud.MessageType.Center, "$msg_noroom");
                t.Called = false;
                return false;
            }
            var held = inventory.GetAllItems().FirstOrDefault(x => x == item) ?? inventory.GetItemAt(t.Slot.x, t.Slot.y);
            string result = "in the inventory (hand not empty)";
            if (held != null && held.IsWeapon() && HandEmpty(player, t.Hand))
            {
                // The game won't equip during an attack (a kick, a swing): then equip it as soon as the hand is free.
                if (!player.InAttack() && player.EquipItem(held)) result = "in hand";
                else { pendingEquip = held; pendingHand = t.Hand; pendingUntil = Time.time + 3f; result = "in hand once the current attack ends"; }
            }
            Trace($"{t.Name}: back {result}, slot {(slotFree ? "its own" : "another")}");
            player.m_pickupEffects.Create(player.transform.position, Quaternion.identity);
            waitForRelease = true;
            pauseUntil = Time.time + ThrowPause;
            return true;
        }

        // The thrown axe's way back: a spinning copy flies from where it lay to the right hand (about 25 m a second, at
        // least a third of a second), then the item goes into its slot. Only drawn on this player's screen.
        private sealed class ReturnFlight : MonoBehaviour
        {
            private const float Speed = 25f, MinTime = 0.35f, MaxTime = 1.2f, Spin = 792f; // same tumble as the throw
            private Player player;
            private ItemDrop.ItemData item;
            private Thrown slot;
            private Vector3 from;
            private float time, duration;
            private Transform pivot;
            private float spin, roll;
            private string catchState;
            private float lead;
            private bool align;
            // PointFirst: it starts pointing away (as thrown) and turns round to point at the hand over TurnSeconds, while
            // the eased flight has barely started to move.
            private bool pointFirst;
            private Vector3 away;
            private const float TurnSeconds = 0.25f;
            private Quaternion baseLocal = Quaternion.identity, modelOffset = Quaternion.identity;
            private float rollAngle;
            private bool delivered, reached;
            // test-c39 (the user, after test-c38: "The catch still has some uncanny valley happening. It twirls too much";
            // the video's catch at 20.7 s: the flying spear followed the reaching hand's turn and swung over the head, was
            // gone for one frame at the handover, then the reach carried it point down and back up). Now, for AlignToHand
            // weapons: the hand's grip relative to the body is taken just before the reach (how it's carried), the spear
            // turns into THAT over its last moments, the flying copy stays until the real one is in the hand, and the real
            // one is held in that carry grip while the reach plays, easing into the hand's own grip as the arm comes down.
            private Quaternion carryRel = Quaternion.identity;
            private bool carrySet;
            private float handedAt = -1f;
            private const float LockHold = 0.12f, LockEase = 0.3f, HandoverWait = 0.25f;
            private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
            internal static int Active;
            private bool counted;
            // The catch: the game's own interact reach (the hand going out, as at a chest), started a moment before the
            // axe arrives so the hand is out as it lands. Synced, like any animation trigger.
            private const float ReachLead = 0.3f;
            private static readonly AccessTools.FieldRef<Character, ZSyncAnimation> Anim = AccessTools.FieldRefAccess<Character, ZSyncAnimation>("m_zanim");
            private Vector3 last;
            private readonly HashSet<Character> struck = new HashSet<Character>();
            private const float ReturnDamage = 0.75f, HitRadius = 0.45f;
            private static int characterMask;

            internal static void Begin(Player player, ItemDrop.ItemData item, Thrown slot, Vector3 from)
            {
                var go = new GameObject("PotatoFighter return");
                go.transform.position = from;
                var flight = go.AddComponent<ReturnFlight>();
                flight.player = player; flight.item = item; flight.slot = slot; flight.from = from;
                flight.duration = Mathf.Clamp(Vector3.Distance(from, Hand(player)) / Speed, MinTime, MaxTime);
                var magic = Returning.Get(slot.Prefab);
                flight.spin = magic?.SpinPerSecond ?? Spin;
                flight.roll = magic?.RollPerSecond ?? 0f;
                flight.catchState = magic?.CatchState;
                flight.lead = flight.catchState != null ? magic.CatchPeak : ReachLead;
                var model = magic?.Model ?? new Func<Transform, string, GameObject>(KrakenAxe.SpinningModel);
                flight.pivot = model(go.transform, "spin").transform;
                // One that doesn't tumble comes back butt first, head trailing, so the hand closes on the haft.
                flight.pointFirst = magic != null && magic.PointFirst;
                if (flight.spin <= 0f && !flight.pointFirst) flight.pivot.localRotation = Quaternion.Euler(0f, 180f, 0f) * flight.pivot.localRotation;
                flight.away = from - Hand(player);
                flight.align = magic != null && magic.AlignToHand;
                flight.baseLocal = flight.pivot.localRotation;
                var mesh = flight.pivot.GetComponentInChildren<MeshFilter>();
                if (mesh) flight.modelOffset = Quaternion.Inverse(flight.pivot.rotation) * mesh.transform.rotation;
                flight.counted = true;
                Active++;
                flight.last = from;
                if (characterMask == 0) characterMask = LayerMask.GetMask("character", "character_net", "character_ghost", "hitbox", "character_noenv");
            }

            // test-c41 (the user, after test-c40: "Still uncanny valley somewhat. it's because it lands in the body side of the
            // arm. Raising the arm to catch it looks odd as it clips through the body. Maybe don't raise the arm very
            // much?"): the reach (the game's Interact state, on the upper-body layer 1, an override layer at weight 1) is
            // played at ReachWeight of that layer, so the arm rises only part of the way from the carry pose. Held for the
            // reach (the clip is 0.33 s at speed 1.5, plus its 0.25 s blend out), then back to 1. Only on this player's
            // game: other players see the full reach.
            private const float ReachHold = 0.6f, ReachBack = 0.2f;
            private static readonly AccessTools.FieldRef<Character, Animator> CharacterAnimator = AccessTools.FieldRefAccess<Character, Animator>("m_animator");

            private static System.Collections.IEnumerator SmallReach(Player p)
            {
                var a = p ? CharacterAnimator(p) : null;
                if (!a || a.layerCount < 2) yield break;
                for (float t = 0f; t < ReachHold; t += Time.deltaTime)
                {
                    if (!a) yield break;
                    a.SetLayerWeight(1, ReachWeight);
                    yield return null;
                }
                for (float t = 0f; t < ReachBack; t += Time.deltaTime)
                {
                    if (!a) yield break;
                    a.SetLayerWeight(1, Mathf.Lerp(ReachWeight, 1f, t / ReachBack));
                    yield return null;
                }
                if (a) a.SetLayerWeight(1, 1f);
            }

            private static Transform HandJoint(Player p)
            {
                var vis = p ? p.GetComponent<VisEquipment>() : null;
                return vis ? vis.m_rightHand : null;
            }

            private static Vector3 Hand(Player p)
            {
                var vis = p ? p.GetComponent<VisEquipment>() : null;
                return vis && vis.m_rightHand ? vis.m_rightHand.position : (p ? p.transform.position + Vector3.up * 1.2f : Vector3.zero);
            }

            private void Update()
            {
                if (!player) { Destroy(gameObject); return; }
                time += Time.deltaTime;
                float k = Mathf.Clamp01(time / duration);
                float eased = k * k * (3f - 2f * k);
                var to = Hand(player);
                var pos = Vector3.Lerp(from, to, eased) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.6f;
                var dir = to - pos;
                if (dir.sqrMagnitude > 1e-4f)
                {
                    var toHand = Quaternion.LookRotation(dir);
                    if (pointFirst && time < TurnSeconds && away.sqrMagnitude > 1e-4f)
                    {
                        float u = time / TurnSeconds; u = u * u * (3f - 2f * u);
                        transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(away), toHand, u);
                    }
                    else transform.rotation = toHand;
                }
                transform.position = pos;
                Strike(last, pos);
                last = pos;
                if (!reached && duration - time <= lead)
                {
                    reached = true;
                    // The carry grip, before the reach moves the hand (this frame's pose is still the walking one).
                    var j = HandJoint(player);
                    if (j) { carryRel = Quaternion.Inverse(player.transform.rotation) * j.rotation; carrySet = true; }
                    if (!player.InAttack() && !player.InEmote() && !player.IsDead())
                    {
                        float left = Mathf.Max(0f, duration - time);
                        if (catchState != null) Catch.Send(player, catchState, Mathf.Max(0f, lead - left), left + Catch.Hold);
                        else
                        {
                            Anim(player)?.SetTrigger("interact");
                            if (align) player.StartCoroutine(SmallReach(player));
                        }
                    }
                }
                if (pivot && spin > 0f) pivot.Rotate(spin * Time.deltaTime, 0f, 0f, Space.Self);
                if (pivot && align)
                {
                    // test-c31: aimed at the rising hand, the spear swung upright beside it and then snapped into the grip.
                    // Over the last `lead` seconds it now turns from its flight (rolling less and less) into the hand's own
                    // grip: the game holds an item at the hand joint's turn (VisEquipment.AttachItem).
                    float w = lead > 0f ? Mathf.Clamp01(1f - (duration - time) / lead) : 1f;
                    w = w * w * (3f - 2f * w);
                    rollAngle += roll * Time.deltaTime * (1f - w);
                    var free = transform.rotation * baseLocal * Quaternion.Euler(0f, 0f, rollAngle);
                    var joint = HandJoint(player);
                    var grip = carrySet ? player.transform.rotation * carryRel : joint ? joint.rotation : (Quaternion?)null;
                    pivot.rotation = grip.HasValue ? Quaternion.Slerp(free, grip.Value * Quaternion.Inverse(modelOffset), w) : free;
                }
                else if (pivot && roll != 0f) pivot.Rotate(0f, 0f, roll * Time.deltaTime, Space.Self);
                if (k >= 1f && !delivered)
                {
                    Deliver();
                    if (!align)
                    {
                        if (pivot) pivot.gameObject.SetActive(false);
                        Destroy(gameObject);
                    }
                    else handedAt = Time.time;   // LateUpdate hands over and holds the carry grip
                }
            }

            // AlignToHand weapons after delivery: the flying copy stays at the hand, in the carry grip, until the real spear
            // is in the hand (it was gone for a frame in test-c38); then the real one is kept in the carry grip for
            // LockHold and eased into the hand's own grip over LockEase, while the reach plays out. After the animation
            // (LateUpdate), so it wins over the reach's turn of the hand.
            private void LateUpdate()
            {
                if (handedAt < 0f) return;
                var vis = player ? player.GetComponent<VisEquipment>() : null;
                var held = vis ? RightItem(vis) : null;
                var joint = HandJoint(player);
                if (!player || !joint) { Destroy(gameObject); return; }
                var carry = player.transform.rotation * carryRel;
                if (pivot && pivot.gameObject.activeSelf)
                {
                    if (!held && Time.time - handedAt < HandoverWait)
                    {
                        pivot.position = joint.position;
                        pivot.rotation = (carrySet ? carry : joint.rotation) * Quaternion.Inverse(modelOffset);
                        return;
                    }
                    pivot.gameObject.SetActive(false);
                    handedAt = Time.time;   // the hold starts when the real spear shows
                }
                if (!held || !carrySet) { Destroy(gameObject); return; }
                float t = Time.time - handedAt;
                float e = Mathf.Clamp01((t - LockHold) / LockEase);
                e = e * e * (3f - 2f * e);
                held.transform.localRotation = Quaternion.Slerp(Quaternion.Inverse(joint.rotation) * carry, Quaternion.identity, e);
                if (e >= 1f) Destroy(gameObject);
            }

            private void OnDestroy() => Deliver();



            // Enemies the axe passes through on its way back take a hit (once each, 75% of a swing's damage), like the
            // throw; tamed animals, other players and anything the game doesn't count as an enemy are left alone.
            private void Strike(Vector3 a, Vector3 b)
            {
                var dir = b - a;
                float dist = dir.magnitude;
                if (dist < 1e-4f || item?.m_shared == null) return;
                foreach (var hit in Physics.SphereCastAll(a, HitRadius, dir / dist, dist, characterMask, QueryTriggerInteraction.Ignore))
                {
                    var c = hit.collider ? hit.collider.GetComponentInParent<Character>() : null;
                    if (!c || c == player || c.IsDead() || struck.Contains(c) || !BaseAI.IsEnemy(player, c)) continue;
                    struck.Add(c);
                    var data = new HitData();
                    data.m_damage = item.GetDamage();
                    data.m_damage.Modify(ReturnDamage * player.GetRandomSkillFactor(item.m_shared.m_skillType));
                    data.m_point = hit.point == Vector3.zero ? c.GetCenterPoint() : hit.point;
                    data.m_dir = dir / dist;
                    data.m_pushForce = item.m_shared.m_attackForce * 0.5f;
                    data.m_skill = item.m_shared.m_skillType;
                    data.m_toolTier = (short)item.m_shared.m_toolTier;
                    data.m_hitType = HitData.HitType.PlayerHit;
                    data.m_ranged = true;
                    data.SetAttacker(player);
                    c.Damage(data);
                    item.m_shared.m_hitEffect.Create(data.m_point, Quaternion.identity);
                    player.RaiseSkill(item.m_shared.m_skillType, 1f);
                }
            }

            private void Deliver()
            {
                if (counted) { counted = false; Active = Mathf.Max(0, Active - 1); }
                if (delivered) return;
                delivered = true;
                var p = player ? player : Player.m_localPlayer;
                if (p && !GiveBack(p, item, slot))
                    ItemDrop.DropItem(item, item.m_stack, p.transform.position + p.transform.forward + Vector3.up, Quaternion.identity);
            }
        }

        // A catch played from an animation's start (Returning.CatchState): blended in so its pose CatchPeak seconds in meets
        // the weapon, held a moment, then blended back to walking before the rest of the animation (for the spear throw: the
        // swing forward, from 0.5 s) shows. Played on every player's game, as attack cancel does (AttackCancel.cs), since
        // the game's own triggers can't stop an animation part way.
        [HarmonyPatch(typeof(Player), "Awake")]
        internal static class Catch
        {
            // test-c32: held 0.1 s (was 0.05) so the caught spear is seen in the raised hand; back by 0.5 s of the throw, as its
            // forward swing starts. Also used with no way back (back < 0) to end Rage of Hanaq's held wind-up: "Movement".
            internal const float Hold = 0.1f;
            private const float BlendIn = 0.1f, BlendBack = 0.15f;
            private const string Rpc = "PotatoFighter_Catch";
            private static readonly int Movement = Animator.StringToHash("Base Layer.Movement");
            private static readonly AccessTools.FieldRef<Character, Animator> CharacterAnimator = AccessTools.FieldRefAccess<Character, Animator>("m_animator");

            internal static void Send(Player player, string state, float offset, float back)
            {
                var view = player ? player.GetComponent<ZNetView>() : null;
                if (view && view.IsValid()) view.InvokeRPC(ZNetView.Everybody, Rpc, state, offset, back);
            }

            private static void Play(Player player, string state, float offset, float back)
            {
                var animator = player ? CharacterAnimator(player) : null;
                if (!animator || player.IsDead()) return;
                int hash = Animator.StringToHash("Base Layer." + state);
                if (!animator.HasState(0, hash)) { Trace($"catch: no state {state}"); return; }
                animator.CrossFadeInFixedTime(hash, BlendIn, 0, offset);
                if (back >= 0f) player.StartCoroutine(Back(player, animator, hash, back));
            }

            private static System.Collections.IEnumerator Back(Player player, Animator animator, int hash, float back)
            {
                yield return new WaitForSeconds(back);
                if (!player || !animator) yield break;
                // Only if the catch is still what's playing (a dodge or a stagger in the meantime has its own way out).
                bool ours = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).fullPathHash == hash : animator.GetCurrentAnimatorStateInfo(0).fullPathHash == hash;
                if (ours) animator.CrossFadeInFixedTime(Movement, BlendBack, 0);
            }

            // Every player's game listens for the catch (a patch on Player.Awake: this class is itself the patch, because
            // Plugin patches only the classes directly inside Recall).
            private static void Postfix(Player __instance)
            {
                var view = __instance.GetComponent<ZNetView>();
                if (view != null) view.Register<string, float, float>(Rpc, (sender, state, offset, back) => Play(__instance, state, offset, back));
            }
        }

        private static void Forget(int index)
        {
            var t = thrown[index];
            if (t.Pin != null && Minimap.instance) Minimap.instance.RemovePin(t.Pin);
            if (t.Beam) Destroy(t.Beam);
            thrown.RemoveAt(index);
        }

        private static void ShowMarkers(Thrown t, GameObject go)
        {
            if (Minimap.instance)
            {
                if (Plugin.RecallPin.Value && t.Pin == null)
                    t.Pin = Minimap.instance.AddPin(t.Where, Minimap.PinType.Icon3, Localization.instance.Localize(t.Name), false, false);
                else if (!Plugin.RecallPin.Value && t.Pin != null) { Minimap.instance.RemovePin(t.Pin); t.Pin = null; }
                if (t.Pin != null) t.Pin.m_pos = t.Where;
            }
            if (!go || !Plugin.Beam.Value)
            {
                if (t.Beam) Destroy(t.Beam);
                return;
            }
            if (t.Beam && t.Beam.transform.parent == go.transform) return;
            if (t.Beam) Destroy(t.Beam);
            t.Beam = MakeBeam(go.transform);
        }

        // A thin column of warm light from the weapon up into the sky, only on this player's screen.
        private static GameObject MakeBeam(Transform parent)
        {
            if (!beamMaterial)
            {
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Legacy Shaders/Particles/Additive");
                if (!shader) return null;
                beamMaterial = new Material(shader) { name = "potato_recall_beam" };
            }
            var beam = new GameObject("PotatoRecallBeam");
            beam.transform.SetParent(parent, false);
            var line = beam.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, parent.position);
            line.SetPosition(1, parent.position + Vector3.up * 14f);
            line.startWidth = 0.07f;
            line.endWidth = 0.02f;
            var color = Plugin.BeamColor.Value;
            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, 0f);
            line.sharedMaterial = beamMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            beam.AddComponent<BeamFollow>();
            return beam;
        }

        private sealed class BeamFollow : MonoBehaviour
        {
            private LineRenderer line;
            private void Awake() => line = GetComponent<LineRenderer>();
            private void LateUpdate()
            {
                var c = Plugin.BeamColor.Value;
                line.startColor = c;
                line.endColor = new Color(c.r, c.g, c.b, 0f);
                var p = transform.parent ? transform.parent.position : transform.position;
                line.SetPosition(0, p);
                line.SetPosition(1, p + Vector3.up * 14f);
            }
        }

        // Kept in the character's save as "userID:id:x:y:posX:posY:posZ:name|...", so weapons left behind are remembered.
        private static void Save(Player player)
        {
            var parts = thrown.Where(t => !t.Drop.IsNone()).Select(t => string.Join(":", new[]
            {
                t.Drop.UserID.ToString(CultureInfo.InvariantCulture), t.Drop.ID.ToString(CultureInfo.InvariantCulture),
                t.Slot.x.ToString(CultureInfo.InvariantCulture), t.Slot.y.ToString(CultureInfo.InvariantCulture),
                t.Where.x.ToString("0.##", CultureInfo.InvariantCulture), t.Where.y.ToString("0.##", CultureInfo.InvariantCulture),
                t.Where.z.ToString("0.##", CultureInfo.InvariantCulture), t.Name.Replace(":", "").Replace("|", ""),
                (t.Prefab ?? "").Replace(":", "").Replace("|", ""),
            }));
            string text = string.Join("|", parts);
            if (text.Length == 0) player.m_customData.Remove(SaveKey);
            else player.m_customData[SaveKey] = text;
        }

        private static void Load(Player player)
        {
            for (int i = thrown.Count - 1; i >= 0; i--) Forget(i);
            loadedFor = player;
            if (!player.m_customData.TryGetValue(SaveKey, out var text) || string.IsNullOrEmpty(text)) return;
            foreach (var part in text.Split('|'))
            {
                var f = part.Split(':');
                if (f.Length < 8) continue;
                var inv = CultureInfo.InvariantCulture;
                if (!long.TryParse(f[0], NumberStyles.Integer, inv, out long user) || !uint.TryParse(f[1], NumberStyles.Integer, inv, out uint id) ||
                    !int.TryParse(f[2], NumberStyles.Integer, inv, out int x) || !int.TryParse(f[3], NumberStyles.Integer, inv, out int y) ||
                    !float.TryParse(f[4], NumberStyles.Float, inv, out float px) || !float.TryParse(f[5], NumberStyles.Float, inv, out float py) ||
                    !float.TryParse(f[6], NumberStyles.Float, inv, out float pz)) continue;
                string prefab = f.Length > 8 ? f[8] : null;
                thrown.Add(new Thrown { Drop = new ZDOID(user, id), Slot = new Vector2i(x, y), Where = new Vector3(px, py, pz), Name = f[7], Prefab = prefab, Hand = HandOf(prefab), Skill = SkillOf(prefab) });
            }
        }

        // A throw by this player whose projectile drops the weapon where it lands.
        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        private static class Throw
        {
            private static void Postfix(Projectile __instance, Character owner, ItemDrop.ItemData item)
            {
                if (!Plugin.RecallEnabled.Value || item?.m_shared == null || !__instance.m_respawnItemOnHit || owner == null || owner != Player.m_localPlayer || !Recallable(item)) return;
                thrown.Add(new Thrown { Hand = HandOf(item.m_shared.m_itemType), Skill = item.m_shared.m_skillType, Name = item.m_shared.m_name, Prefab = item.m_dropPrefab ? item.m_dropPrefab.name : null, Slot = item.m_gridPos, Flying = __instance, FlyingItem = item, Where = owner.transform.position, ThrownAt = Time.time });
            }
        }

        [HarmonyPatch(typeof(Projectile), "SpawnOnHit")]
        private static class Landing
        {
            private static void Prefix(Projectile __instance) => landing = __instance;
            private static void Finalizer() => landing = null;
        }

        // The weapon lands: follow the item it became.
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.DropItem))]
        private static class Landed
        {
            private static void Postfix(ItemDrop.ItemData item, ItemDrop __result)
            {
                if (!landing || !__result) return;
                var t = thrown.FirstOrDefault(x => x.Flying == landing && x.FlyingItem == item);
                var view = __result.GetComponent<ZNetView>();
                if (t == null || !view || view.GetZDO() == null) return;
                t.Drop = view.GetZDO().m_uid;
                t.Where = __result.transform.position;
                t.Flying = null;
                t.FlyingItem = null;
                if (Player.m_localPlayer) Save(Player.m_localPlayer);
            }
        }

        // The throw button calls back every thrown weapon whose hand is empty, instead of attacking. With nothing to call
        // back (a second spear in that hand, or a weapon already on its way), the button does what it always does.
        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class ThrowButton
        {
            private static void Prefix(Player __instance, ref bool secondaryAttack, ref bool secondaryAttackHold)
            {
                // While a weapon flies back, the button does nothing (no unarmed kick that would keep the hand busy).
                if (__instance == Player.m_localPlayer && ReturnFlight.Active > 0)
                {
                    if (secondaryAttack || secondaryAttackHold) waitForRelease = true;
                    secondaryAttack = false;
                    secondaryAttackHold = false;
                    return;
                }
                if (__instance == Player.m_localPlayer && (waitForRelease || Time.time < pauseUntil))
                {
                    if (!secondaryAttack && !secondaryAttackHold) waitForRelease = false;
                    if (waitForRelease || Time.time < pauseUntil)
                    {
                        secondaryAttack = false;
                        secondaryAttackHold = false;
                        return;
                    }
                }
                if (!secondaryAttack || __instance != Player.m_localPlayer || !Plugin.RecallEnabled.Value || __instance.IsDead()) return;
                if (!thrown.Any(t => CanCall(__instance, t))) return;
                CallAll(__instance);
                waitForRelease = true;
                secondaryAttack = false;
                secondaryAttackHold = false;
            }
        }

        // Picked up the normal way: nothing left to recall.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Pickup))]
        private static class PickedUp
        {
            private static void Prefix(Humanoid __instance, GameObject go, out ZDOID __state)
            {
                __state = ZDOID.None;
                var view = go ? go.GetComponent<ZNetView>() : null;
                if (__instance == Player.m_localPlayer && view && view.GetZDO() != null) __state = view.GetZDO().m_uid;
            }

            private static void Postfix(Humanoid __instance, bool __result, ZDOID __state)
            {
                if (!__result || __state.IsNone()) return;
                int i = thrown.FindIndex(x => x.Drop == __state);
                if (i < 0) return;
                var t = thrown[i];
                Forget(i);
                Trace($"{t.Name}: picked up by walking over it or E");
                var player = Player.m_localPlayer;
                if (!player) return;
                Save(player);
                // A thrown magical weapon (Kraken Axe, Rage of Hanaq) picked up by hand goes back into the empty hand, as a
                // recall would put it.
                if (Returning.Get(t.Prefab) == null || !HandEmpty(player, t.Hand)) return;
                var item = player.GetInventory().GetAllItems().FirstOrDefault(x => x.m_dropPrefab && x.m_dropPrefab.name == t.Prefab && !player.IsItemEquiped(x));
                if (item != null) player.EquipItem(item);
            }
        }
    }
}
