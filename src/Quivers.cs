// PotatoFighter - eight quivers, one per biome from the Meadows to the Far North (replacing Better Archery's one quiver).
// Each is its own item and recipe, worn in a quiver slot of Equipment and Quick Slots' panel, with 3 to 6 arrow slots
// beside it. Worn, it makes bow draws quicker and adds its biome's element to every arrow. Without Equipment and Quick
// Slots the best quiver carried anywhere in the inventory counts as worn, with no arrow slots.
// Models: Meshy, baked and converted by tools/convert.py (assets PotatoQuiver_<biome>.mesh and _d/_n/_m/_icon.png).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PotatoFighter
{
    internal static class Quivers
    {
        internal sealed class Tier
        {
            internal int Index;                      // 0 = Meadows .. 6 = Far North
            internal string Key, Name, Look, RefItem;
            internal float Draw;                     // fraction quicker (0.05 = 5% quicker)
            internal int Slots;                      // arrow slots beside the quiver
            internal HitData.DamageType Element;     // 0: none
            internal float Damage;                   // added to every arrow
            internal float HoldStaminaCut;           // fraction less stamina while holding a draw
            internal float CritChance;               // chance per arrow of the game's own x2 crit
            internal bool LongSlow;                  // a fixed frost slow on every hit
            internal string FallbackStation; internal int FallbackLevel;
            internal (string item, int amount)[] Cost;
            // The side of the model with its details (degrees around its axis, from the model's +z towards +x), turned to
            // face out when worn. Found from four-side renders of the converted models (2026-11-28).
            internal float Face;
            internal string Prefab => "PotatoQuiver_" + Key;
            internal Material Material;
            internal Mesh Mesh;
        }

        // The approved table (the user, 2026-11-26 23:00): draw steps 5 to 20%, slots 3,3,4,4,5,5,6. The added damage
        // (about a fifth of that tier's arrow pierce), the stamina cut, the slow and the recipes are test numbers.
        internal static readonly Tier[] Tiers =
        {
            new Tier { Index = 0, Key = "meadows", Name = "Hunter's Quiver", Look = "Pale deer hide, sewn by hand.", RefItem = "Bow", Face = 90f,   // the flap
                Draw = 0.05f, Slots = 3, FallbackStation = "piece_workbench", FallbackLevel = 1,
                Cost = new[] { ("DeerHide", 4), ("LeatherScraps", 4) } },
            new Tier { Index = 1, Key = "blackforest", Name = "Greywood Quiver", Look = "Dark leather over a birch-bark lining, bound in bronze, with a greydwarf eye set in the band.", RefItem = "BowFineWood", Face = 180f,   // the eye (measured on the model, 2026-11-29)
                Draw = 0.0625f, Slots = 3, FallbackStation = "piece_workbench", FallbackLevel = 2,
                Cost = new[] { ("LeatherScraps", 6), ("Bronze", 2), ("GreydwarfEye", 2) } },
            new Tier { Index = 2, Key = "swamp", Name = "Bog Quiver", Look = "Troll leather bound in iron, with a strip of the swamp's ancient bark.", RefItem = "BowHuntsman", Face = 0f,   // the bark plank
                Draw = 0.075f, Slots = 3, Element = HitData.DamageType.Poison, Damage = 8f, FallbackStation = "forge", FallbackLevel = 1,
                Cost = new[] { ("TrollHide", 4), ("Iron", 2), ("ElderBark", 4) } },
            new Tier { Index = 3, Key = "mountains", Name = "Fang Quiver", Look = "Wolf fur and carved silver, with a fang on a cord.", RefItem = "BowDraugrFang", Face = 90f,   // the fang
                Draw = 0.10f, Slots = 4, Element = HitData.DamageType.Frost, Damage = 10f, FallbackStation = "forge", FallbackLevel = 3,
                Cost = new[] { ("WolfPelt", 4), ("Silver", 4), ("WolfFang", 1) } },
            new Tier { Index = 4, Key = "plains", Name = "Lox Quiver", Look = "Lox hide under a flared black-metal collar, wrapped in linen cord.", RefItem = "ArmorPaddedCuirass",
                Draw = 0.125f, Slots = 4, Element = HitData.DamageType.Fire, Damage = 12f, FallbackStation = "forge", FallbackLevel = 4,
                Cost = new[] { ("LoxPelt", 4), ("BlackMetal", 4), ("LinenThread", 6) } },
            new Tier { Index = 5, Key = "mistlands", Name = "Carapace Quiver", Look = "Seeker carapace laid like pine-cone scales, rimmed with Yggdrasil wood and copper.", RefItem = "BowSpineSnap", Face = 90f,   // its strap (at -x) against the body
                Draw = 0.15f, Slots = 5, Element = HitData.DamageType.Lightning, Damage = 14f, HoldStaminaCut = 0.25f, FallbackStation = "blackforge", FallbackLevel = 1,
                Cost = new[] { ("Carapace", 8), ("YggdrasilWood", 4), ("Copper", 2) } },
            new Tier { Index = 6, Key = "ashlands", Name = "Charred Quiver", Look = "Asksvin hide caged in charred bone, the embers still alive in its cracks.", RefItem = "BowAshlands",
                Draw = 0.175f, Slots = 5, Element = HitData.DamageType.Fire, Damage = 16f, CritChance = 0.10f, FallbackStation = "blackforge", FallbackLevel = 2,
                Cost = new[] { ("AskHide", 4), ("CharredBone", 6), ("FlametalNew", 4) } },
            new Tier { Index = 7, Key = "farnorth", Name = "Frost Quiver", Look = "Moose hide and frostwood under a band of carved gold, ice still clinging to its base.", RefItem = "BowGold",
                Draw = 0.20f, Slots = 6, Element = HitData.DamageType.Frost, Damage = 20f, LongSlow = true, FallbackStation = "blackforge", FallbackLevel = 3,
                Cost = new[] { ("MooseHide", 4), ("Frostwood", 4), ("Gold", 2) } },
        };

        // TEST ONLY: [Quiver] lines in the log (materials, recipes, placement, arrow shapes, crits). False before release.
        internal const bool Diag = Plugin.TestBuild;
        internal const int MostSlots = 6;
        internal const float LongSlowSeconds = 2f;
        internal const string SlowEffect = "PotatoQuiverFrost";
        internal const float ModelHeight = 0.6f;   // the converted models' height (convert.py ... 0.6 165 size=up)
        private static readonly Dictionary<string, Tier> byPrefab = new Dictionary<string, Tier>();

        internal static void Register()
        {
            var english = new Dictionary<string, string>
            {
                { "potato_quiver_slot", "Quiver" },
                { "potato_quiver_arrows", "Arrows" },
            };
            foreach (var t in Tiers)
            {
                byPrefab[t.Prefab] = t;
                english["item_potato_quiver_" + t.Key] = t.Name;
                english["item_potato_quiver_" + t.Key + "_description"] = Describe(t);
            }
            LocalizationManager.Instance.GetLocalization().AddTranslation("English", english);
            PrefabManager.OnVanillaPrefabsAvailable += Create;
            Slots.Register();
        }

        private static string Describe(Tier t)
        {
            var s = t.Look + $" Worn: bow draws {t.Draw * 100f:0.#}% quicker";
            if (t.Element != 0) s += $", +{t.Damage:0} {ElementName(t.Element)} damage on every arrow";
            if (t.HoldStaminaCut > 0f) s += $", {t.HoldStaminaCut * 100f:0}% less stamina while holding a draw";
            if (t.CritChance > 0f) s += $", a {t.CritChance * 100f:0}% chance per arrow of a critical hit (double damage)";
            if (t.LongSlow) s += $", and every hit slows for {LongSlowSeconds:0} s";
            return s + $". Holds {t.Slots} stacks of arrows.";
        }

        private static string ElementName(HitData.DamageType type) => type == HitData.DamageType.Poison ? "poison" : type == HitData.DamageType.Frost ? "frost"
            : type == HitData.DamageType.Fire ? "fire" : type == HitData.DamageType.Lightning ? "lightning" : type.ToString().ToLowerInvariant();

        internal static Tier Of(ItemDrop.ItemData item) =>
            item?.m_dropPrefab && byPrefab.TryGetValue(item.m_dropPrefab.name, out var t) ? t : null;

        internal static bool IsArrow(ItemDrop.ItemData item) =>
            item != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Ammo && item.m_shared.m_ammoType == "$ammo_arrows";

        private static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;
            foreach (var t in Tiers)
            {
                try { CreateItem(t); }
                catch (Exception e) { Plugin.Log.LogError($"{t.Name} couldn't be made: {e}"); }
            }
            try { CreateSlowEffect(); }
            catch (Exception e) { Plugin.Log.LogError($"The Frost Quiver's slow couldn't be made: {e}"); }
        }

        private static void CreateItem(Tier t)
        {
            t.Mesh = Assets.LoadMesh(t.Prefab);
            if (!t.Mesh) return;
            // The crafting station and its level come from the game's own recipe for that biome's bow (or armor), so each
            // quiver is made where that tier's gear is made.
            string station = t.FallbackStation; int level = t.FallbackLevel;
            var recipe = PrefabManager.Cache.GetPrefab<Recipe>("Recipe_" + t.RefItem);
            if (recipe && recipe.m_craftingStation)
            {
                station = recipe.m_craftingStation.gameObject.name; level = Mathf.Max(1, recipe.m_minStationLevel);
            }
            else Plugin.Log.LogWarning($"{t.Name}: no game recipe for {t.RefItem}; made at {station} level {level}");
            var config = new ItemConfig
            {
                Name = "$item_potato_quiver_" + t.Key,
                Description = "$item_potato_quiver_" + t.Key + "_description",
                CraftingStation = station,
                MinStationLevel = level,
            };
            foreach (var (item, amount) in t.Cost)
            {
                if (PrefabManager.Cache.GetPrefab<GameObject>(item)) config.AddRequirement(new RequirementConfig(item, amount));
                else Plugin.Log.LogWarning($"{t.Name}: the game has no {item}; left out of its recipe");
            }
            var custom = new CustomItem(t.Prefab, "LeatherScraps", config);
            Setup(t, custom.ItemPrefab);
            ItemManager.Instance.AddItem(custom);
            if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] {t.Name}: {station} level {level}, mesh bounds {t.Mesh.bounds}");
        }

        // The leather scraps' item with its looks taken off and the quiver put in: a misc item, one per stack.
        private static void Setup(Tier t, GameObject prefab)
        {
            foreach (Transform child in prefab.transform.Cast<Transform>().ToList()) Object.DestroyImmediate(child.gameObject);
            foreach (var c in prefab.GetComponents<Collider>()) Object.DestroyImmediate(c);
            var attach = new GameObject("attach");
            attach.transform.SetParent(prefab.transform, false);
            var model = new GameObject("quiver");
            model.transform.SetParent(attach.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = t.Mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = Material(t);
            // Lying on the ground: on its side.
            attach.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var b = t.Mesh.bounds;
            var box = prefab.AddComponent<BoxCollider>();
            box.center = new Vector3(-b.center.y, b.center.x, b.center.z);
            box.size = new Vector3(b.size.y, b.size.x, b.size.z);
            var shared = prefab.GetComponent<ItemDrop>().m_itemData.m_shared;
            shared.m_name = "$item_potato_quiver_" + t.Key;
            shared.m_description = "$item_potato_quiver_" + t.Key + "_description";
            shared.m_itemType = ItemDrop.ItemData.ItemType.Misc;
            shared.m_maxStackSize = 1;
            shared.m_maxQuality = 1;
            shared.m_weight = 1f + 0.25f * t.Index;
            shared.m_value = 0;
            shared.m_teleportable = true;
            var icon = Assets.LoadTexture(t.Prefab + "_icon.png", false);
            if (icon)
            {
                icon.filterMode = FilterMode.Bilinear;
                shared.m_icons = new[] { Sprite.Create(icon, new Rect(0, 0, icon.width, icon.height), new Vector2(0.5f, 0.5f)) };
            }
        }

        internal static Material Material(Tier t)
        {
            if (t.Material) return t.Material;
            if (GUIManager.IsHeadless()) return null;
            var template = PrefabManager.Cache.GetPrefab<GameObject>("BowHuntsman")?.transform.Find("attach")?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
            t.Material = template ? new Material(template) : new Material(Shader.Find("Standard"));
            t.Material.name = "potato_quiver_" + t.Key;
            Set(t.Material, "_MainTex", Assets.LoadTexture(t.Prefab + "_d.png", false));
            Set(t.Material, "_BumpMap", Assets.LoadTexture(t.Prefab + "_n.png", true));
            Set(t.Material, "_MetallicGlossMap", Assets.LoadTexture(t.Prefab + "_m.png", true));
            if (t.Material.HasProperty("_Color")) t.Material.SetColor("_Color", Color.white);
            if (t.Material.HasProperty("_EmissionColor")) t.Material.SetColor("_EmissionColor", Color.black);
            t.Material.DisableKeyword("_EMISSION");
            if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] material from {(template ? template.name + " (" + template.shader.name + ")" : "Standard")}");
            return t.Material;
        }

        private static void Set(Material m, string property, Texture2D texture)
        {
            if (texture && m.HasProperty(property)) m.SetTexture(property, texture);
        }

        // The Frost Quiver's slow: the game's own frost slow (resisted by creatures that resist frost) for a fixed time.
        private static void CreateSlowEffect()
        {
            var frost = PrefabManager.Cache.GetPrefab<StatusEffect>("Frost");
            if (!frost) { Plugin.Log.LogWarning("The game's Frost effect wasn't found; the Frost Quiver doesn't slow"); return; }
            var se = Object.Instantiate(frost);
            se.name = SlowEffect;
            se.m_ttl = LongSlowSeconds;
            ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(se, false));
        }

        // ------------------------------------------------------------------ which quiver is worn
        private static int wornFrame = -1;
        private static Tier worn;

        // The local player's quiver: the one in the quiver slot (or, without the slot, the best one carried).
        internal static Tier Worn()
        {
            if (wornFrame == Time.frameCount) return worn;
            wornFrame = Time.frameCount;
            worn = null;
            var player = Player.m_localPlayer;
            if (!player) return null;
            if (Slots.Active) worn = Of(Slots.QuiverItem());
            else
                foreach (var item in player.GetInventory().GetAllItems())
                {
                    var t = Of(item);
                    if (t != null && (worn == null || t.Index > worn.Index)) worn = t;
                }
            return worn;
        }

        // ------------------------------------------------------------------ the bonuses
        // A quicker draw: the bow fills in (1 - Draw) of its time. Everything reading the draw (the shot, the crosshair) agrees.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GetAttackDrawPercentage))]
        internal static class QuickerDraw
        {
            private static void Postfix(Humanoid __instance, ref float __result)
            {
                if (__result <= 0f || __result >= 1f || __instance != Player.m_localPlayer) return;
                var t = Worn();
                if (t == null || __instance.GetCurrentWeapon()?.m_shared.m_skillType != Skills.SkillType.Bows) return;
                __result = Mathf.Clamp01(__result / (1f - t.Draw));
            }
        }

        // Less stamina while holding a drawn bow (the Carapace Quiver).
        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetDrawStaminaDrain))]
        internal static class HoldStamina
        {
            private static void Postfix(ItemDrop.ItemData __instance, ref float __result)
            {
                if (__result <= 0f || __instance.m_shared.m_skillType != Skills.SkillType.Bows) return;
                var t = Worn();
                if (t != null && t.HoldStaminaCut > 0f) __result *= 1f - t.HoldStaminaCut;
            }
        }

        // The arrows themselves: only hits made in a projectile burst (not the bow's kick) get the quiver's element.
        [HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
        internal static class Burst
        {
            internal static bool Firing;
            internal static bool PendingCrit;
            private static void Prefix() { Firing = true; PendingCrit = false; }
            private static void Finalizer() { Firing = false; PendingCrit = false; }
        }

        private static readonly AccessTools.FieldRef<SEMan, Character> SemanCharacter = AccessTools.FieldRefAccess<SEMan, Character>("m_character");

        [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyAttack))]
        internal static class ArrowBonus
        {
            private static void Postfix(SEMan __instance, Skills.SkillType skill, ref HitData hitData)
            {
                if (!Burst.Firing || skill != Skills.SkillType.Bows || hitData == null) return;
                if (SemanCharacter(__instance) != Player.m_localPlayer) return;
                var t = Worn();
                if (t == null) return;
                switch (t.Element)
                {
                    case HitData.DamageType.Poison: hitData.m_damage.m_poison += t.Damage; break;
                    case HitData.DamageType.Frost: hitData.m_damage.m_frost += t.Damage; break;
                    case HitData.DamageType.Fire: hitData.m_damage.m_fire += t.Damage; break;
                    case HitData.DamageType.Lightning: hitData.m_damage.m_lightning += t.Damage; break;
                }
                if (t.LongSlow && hitData.m_statusEffectHash == 0) hitData.m_statusEffectHash = SlowEffect.GetStableHashCode();
                if (t.CritChance > 0f && UnityEngine.Random.value < t.CritChance)
                {
                    hitData.m_damage.Modify(2f);
                    Burst.PendingCrit = true;
                }
            }
        }

        // A critical arrow carries a mark, and on hitting a creature shows that creature's own critical-hit effect.
        internal class CritMark : MonoBehaviour { }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        internal static class MarkCrit
        {
            private static void Postfix(Projectile __instance)
            {
                if (!Burst.PendingCrit) return;
                Burst.PendingCrit = false;
                __instance.gameObject.AddComponent<CritMark>();
            }
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
        internal static class ShowCrit
        {
            private static void Prefix(Projectile __instance, Collider collider, Vector3 hitPoint)
            {
                if (!collider || !__instance.GetComponent<CritMark>()) return;
                var target = collider.GetComponentInParent<Character>();
                if (!target || target.IsPlayer()) return;
                target.m_critHitEffects.Create(hitPoint, Quaternion.identity, target.transform);
                if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] critical arrow on {target.name}");
            }
        }

        // ------------------------------------------------------------------ the quiver and arrow slots
        // Equipment and Quick Slots (when installed) hosts them, found by name so PotatoFighter needs it neither to build nor
        // to load. Its slots are cells of the player's inventory, so arrows in them are found and shot like any others.
        internal static class Slots
        {
            internal const string QuiverId = "PotatoQuiver", ArrowId = "PotatoQuiverArrows";
            internal static bool Active;
            private static MethodInfo tryGet;
            private static readonly object[] args = new object[2];

            internal static void Register()
            {
                try
                {
                    var api = AccessTools.TypeByName("EquipmentAndQuickSlots.API");
                    var add = api == null ? null : AccessTools.Method(api, "AddSlot");
                    tryGet = api == null ? null : AccessTools.Method(api, "TryGetSlotItem");
                    if (add == null || tryGet == null)
                    {
                        Plugin.Log.LogInfo("Equipment and Quick Slots isn't installed: the best quiver you carry counts as worn, with no arrow slots.");
                        return;
                    }
                    info = AccessTools.Method(api, "GetSlotInfoJson");
                    Func<ItemDrop.ItemData, bool> isQuiver = item =>
                    {
                        bool ok = Of(item) != null;
                        if (Diag && item != null && asked.Add(item.m_shared.m_name + ok))
                            Plugin.Log.LogInfo($"[Quiver] TEST slot asked about {item.m_shared.m_name} (drop prefab {(item.m_dropPrefab ? item.m_dropPrefab.name : "none")}): {(ok ? "fits" : "doesn't fit")}");
                        return ok;
                    };
                    Func<bool> always = () => true;
                    if (!(bool)add.Invoke(null, new object[] { QuiverId, Plugin.Id, "$potato_quiver_slot", isQuiver, always }))
                    {
                        Plugin.Log.LogWarning("Equipment and Quick Slots had no free slot for the quiver: the best quiver you carry counts as worn, with no arrow slots.");
                        return;
                    }
                    Active = true;
                    int added = 0;
                    for (int i = 0; i < MostSlots; i++)
                    {
                        int n = i;
                        Func<ItemDrop.ItemData, bool> isArrow = IsArrow;
                        Func<bool> open = () => { var t = Of(QuiverItem()); return t != null && n < t.Slots; };
                        if ((bool)add.Invoke(null, new object[] { ArrowId + (i + 1), Plugin.Id, "$potato_quiver_arrows", isArrow, open })) added++;
                        else break;
                    }
                    if (added < MostSlots) Plugin.Log.LogWarning($"Equipment and Quick Slots had room for only {added} of the quiver's {MostSlots} arrow slots.");
                    Plugin.Log.LogInfo($"Quivers: the quiver slot and {added} arrow slots are in Equipment and Quick Slots' panel.");
                }
                catch (Exception e) { Active = false; Plugin.Log.LogWarning($"Couldn't add the quiver slots to Equipment and Quick Slots: {e.GetBaseException().Message}"); }
            }

            internal static ItemDrop.ItemData Item(string id)
            {
                if (tryGet == null) return null;
                try
                {
                    args[0] = id; args[1] = null;
                    return (bool)tryGet.Invoke(null, args) ? args[1] as ItemDrop.ItemData : null;
                }
                catch { return null; }
            }

            internal static ItemDrop.ItemData QuiverItem() => Item(QuiverId);
            private static MethodInfo info;
            private static readonly HashSet<string> asked = new HashSet<string>();

            // The quiver slot's cell in the player's inventory grid (Equipment and Quick Slots lays its slots out as cells).
            internal static bool QuiverCell(out Vector2i cell)
            {
                cell = new Vector2i(-1, -1);
                try
                {
                    var json = info?.Invoke(null, new object[] { QuiverId }) as string;
                    if (Diag) Plugin.Log.LogInfo($"[Quiver] TEST quiver slot: {json}");
                    if (string.IsNullOrEmpty(json)) return false;
                    cell = new Vector2i(Number(json, "gridX"), Number(json, "gridY"));
                    return cell.x >= 0 && cell.y >= 0;
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Couldn't find the quiver slot: {e.GetBaseException().Message}"); return false; }
            }

            private static int Number(string json, string key)
            {
                int at = json.IndexOf("\"" + key + "\":", StringComparison.Ordinal);
                if (at < 0) return -1;
                at += key.Length + 3;
                int end = at;
                while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-')) end++;
                return int.TryParse(json.Substring(at, end - at), out int n) ? n : -1;
            }

            // Arrows left in slots a quiver no longer opens (taken off, or swapped for one with fewer) go back to the
            // inventory, or to the ground when it's full, so none sit hidden.
            internal static void EmptyClosedSlots(Player player)
            {
                if (!Active) return;
                var t = Of(QuiverItem());
                int open = t?.Slots ?? 0;
                var inventory = player.GetInventory();
                for (int i = open; i < MostSlots; i++)
                {
                    var item = Item(ArrowId + (i + 1));
                    if (item == null) continue;
                    int stack = item.m_stack;
                    inventory.RemoveItem(item);
                    if (!inventory.AddItem(item))
                    {
                        var at = player.transform.position + player.transform.forward + Vector3.up;
                        ItemDrop.DropItem(item, stack, at, Quaternion.identity);
                        player.Message(MessageHud.MessageType.Center, "Inventory full: arrows from the quiver dropped");
                    }
                }
            }
        }

        // Right-click (use) on a quiver puts it on, swapping out the one worn; on the worn one, takes it off.
        private static readonly MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) });

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
        internal static class UseToWear
        {
            // Putting a quiver on or taking it off plays the game's own equip action: the "equipping" bar and animation,
            // the same as armor. Sprinting cancels it, as it does for armor; right-clicking again while it runs cancels too.
            private const float WearSeconds = 1f;
            private static readonly AccessTools.FieldRef<Player, List<Player.MinorActionData>> ActionQueue =
                AccessTools.FieldRefAccess<Player, List<Player.MinorActionData>>("m_actionQueue");
            internal static readonly HashSet<ItemDrop.ItemData> Pending = new HashSet<ItemDrop.ItemData>();

            private static bool Prefix(Humanoid __instance, Inventory inventory, ItemDrop.ItemData item)
            {
                var player = __instance as Player;
                if (player == null || player != Player.m_localPlayer || Of(item) == null || !Slots.Active) return true;
                var own = player.GetInventory();
                if (inventory != null && inventory != own) return true;
                if (!own.ContainsItem(item) || !Slots.QuiverCell(out var cell)) return true;
                if (player.IsEquipActionQueued(item)) { player.RemoveEquipAction(item); Pending.Remove(item); return false; }
                bool takeOff = item.m_gridPos == cell;
                var queue = ActionQueue(player);
                if (queue == null) { Finish(player, item); return false; }
                queue.Add(new Player.MinorActionData
                {
                    m_item = item,
                    m_type = takeOff ? Player.MinorActionData.ActionType.Unequip : Player.MinorActionData.ActionType.Equip,
                    m_duration = WearSeconds,
                    m_progressText = (takeOff ? "$hud_unequipping " : "$hud_equipping ") + item.m_shared.m_name,
                    m_animation = "equipping",
                    m_startEffect = takeOff ? null : player.m_equipStartEffects,
                });
                Pending.Add(item);
                if (Diag) Plugin.Log.LogInfo($"[Quiver] TEST {(takeOff ? "taking off" : "putting on")} {item.m_shared.m_name}, {WearSeconds:0.#} s");
                return false;
            }

            // When the bar fills, the game calls EquipItem or UnequipItem; for a quiver that moves it in or out of the slot.
            internal static void Finish(Player player, ItemDrop.ItemData item)
            {
                Pending.Remove(item);
                var own = player.GetInventory();
                if (!own.ContainsItem(item) || !Slots.QuiverCell(out var cell)) return;
                if (item.m_gridPos == cell)
                {
                    own.RemoveItem(item);
                    if (!own.AddItem(item)) { item.m_gridPos = cell; own.AddItem(item, cell); player.Message(MessageHud.MessageType.Center, "$inventory_full"); }
                    if (Diag) Plugin.Log.LogInfo($"[Quiver] TEST took off {item.m_shared.m_name}, now at {item.m_gridPos}");
                    return;
                }
                var worn = own.GetItemAt(cell.x, cell.y);
                if (worn != null && worn != item) worn.m_gridPos = item.m_gridPos;
                item.m_gridPos = cell;
                InventoryChanged?.Invoke(own, new object[] { false, false });
                if (Diag) Plugin.Log.LogInfo($"[Quiver] TEST put on {item.m_shared.m_name} at {cell}{(worn != null ? ", " + worn.m_shared.m_name + " back to the bag" : "")}");
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.EquipItem))]
        internal static class WearDone
        {
            private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item, ref bool __result)
            {
                if (item == null || !UseToWear.Pending.Contains(item) || !(__instance is Player player) || player != Player.m_localPlayer) return true;
                UseToWear.Finish(player, item);
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UnequipItem))]
        internal static class TakeOffDone
        {
            private static bool Prefix(Humanoid __instance, ItemDrop.ItemData item)
            {
                if (item == null || !UseToWear.Pending.Contains(item) || !(__instance is Player player) || player != Player.m_localPlayer) return true;
                UseToWear.Finish(player, item);
                return false;
            }
        }

        // ------------------------------------------------------------------ the quiver slot beside the armor
        // Equipment and Quick Slots puts custom slots in rows under the quick slots. The quiver slot goes in the armor block
        // instead: a third column, beside Shoulders (the column the extra utility slots use lower down). The arrow slots
        // stay in the custom rows. Found by name; without Equipment and Quick Slots these patches switch themselves off.
        private static readonly Type PanelType = AccessTools.TypeByName("EquipmentAndQuickSlots.EquipmentPanel");
        private static readonly Type SlotType = AccessTools.TypeByName("EquipmentAndQuickSlots.Slots+Slot");
        private static readonly PropertyInfo SlotId = SlotType == null ? null : AccessTools.Property(SlotType, "ID");
        private static readonly Vector2 QuiverOffset = new Vector2(160f, -40f);   // equipmentOffsets: Shoulders is (80, -40)

        private static bool IsQuiverSlot(object slot) => slot != null && SlotId?.GetValue(slot) as string == "Custom" + Slots.QuiverId;

        [HarmonyPatch]
        internal static class QuiverSlotPlace
        {
            private static readonly FieldInfo Origin = PanelType == null ? null : AccessTools.Field(PanelType, "equipmentOrigin");
            private static readonly PropertyInfo Base = PanelType == null ? null : AccessTools.Property(PanelType, "PanelBase");
            private static bool Prepare() => PanelType != null && SlotId != null && Origin != null && Base != null && AccessTools.Method(PanelType, "GetSlotPosition") != null;
            private static MethodBase TargetMethod() => AccessTools.Method(PanelType, "GetSlotPosition");
            private static void Postfix(object slot, ref Vector2 __result)
            {
                if (!IsQuiverSlot(slot)) return;
                __result = (Vector2)Base.GetValue(null) + (Vector2)Origin.GetValue(null) + QuiverOffset;
            }
        }

        // The armor block's background grows by the third column when the extra utility slots aren't already using it.
        [HarmonyPatch]
        internal static class QuiverColumn
        {
            private static bool Prepare() => PanelType != null && AccessTools.PropertyGetter(PanelType, "ExtraUtilityColumnWidth") != null;
            private static MethodBase TargetMethod() => AccessTools.PropertyGetter(PanelType, "ExtraUtilityColumnWidth");
            private static void Postfix(ref float __result) { if (Slots.Active && __result < 80f) __result = 80f; }
        }

        // ...and the custom rows leave the quiver slot out, so the arrow slots start at the row's first cell.
        [HarmonyPatch]
        internal static class QuiverNotInRows
        {
            private static bool Prepare() => PanelType != null && SlotId != null && AccessTools.PropertyGetter(PanelType, "ActiveCustomSlots") != null;
            private static MethodBase TargetMethod() => AccessTools.PropertyGetter(PanelType, "ActiveCustomSlots");
            // HarmonyX hands an object __result over boxed and casts it back to the getter's own Slot[].
            private static void Postfix(ref object __result)
            {
                if (!(__result is Array all)) return;
                int keep = 0;
                foreach (var slot in all) if (!IsQuiverSlot(slot)) keep++;
                if (keep == all.Length) return;
                var list = Array.CreateInstance(all.GetType().GetElementType(), keep);
                int i = 0;
                foreach (var slot in all) if (!IsQuiverSlot(slot)) list.SetValue(slot, i++);
                __result = list;
            }
        }

        // ------------------------------------------------------------------ hooks
        [HarmonyPatch(typeof(Player), "Awake")]
        internal static class AddView
        {
            private static void Postfix(Player __instance)
            {
                if (!GUIManager.IsHeadless() && !__instance.GetComponent<QuiverView>()) __instance.gameObject.AddComponent<QuiverView>();
            }
        }
    }
}
