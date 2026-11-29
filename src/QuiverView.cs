// PotatoFighter - the worn quiver on a player, with the arrows the player carries standing in it (heads down, fletchings
// out of the mouth), drawn from the game's own arrow models. The wearer's game writes what it wears and where to the
// player's networked data, so every player sees the same quiver in the same place.
using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PotatoFighter
{
    public enum QuiverPlace { Hip, Back, LowerBack = 3, Hidden = 2 }
    // Numbered in percent, so an older numeric setting of 50, 75 or 100 still reads as the same size.
    public enum QuiverSizeChoice { Half = 50, ThreeQuarters = 75, Whole = 100 }

    internal class QuiverView : MonoBehaviour
    {
        private static readonly int KeyTier = "potato_quiver".GetStableHashCode(), KeyArrow = "potato_quiver_arrow".GetStableHashCode(),
            KeyCount = "potato_quiver_count".GetStableHashCode(), KeyPlace = "potato_quiver_place".GetStableHashCode(),
            KeySize = "potato_quiver_size".GetStableHashCode();
        // Potato Dye's holster keys move and tilt the quiver. Dye keeps every holster place in one text on the player's
        // networked data ("Name=x,y,z,rx,ry,rz;..."); the quiver's entry is named after the quiver and its place (Name below,
        // also the worn model's object name, which is how Dye finds it). Only read here: without Potato Dye it's never set.
        private static readonly int DyeKey = "PotatoDye.Holster".GetStableHashCode();
        internal const string NamePrefix = "potato_quiver:";
        internal static string Name(Quivers.Tier t, QuiverPlace place) => NamePrefix + t.Prefab + "." + place;
        private const float Every = 0.25f;
        // Arrows in the quiver: the game's arrows are 1.37 m in flight; in the quiver they're shown at 1.3 times its height,
        // their fletchings standing this far out of the mouth (fractions of the quiver's height).
        private const float ArrowLength = 1.3f, StickOut = 0.35f;

        private Player player;
        private ZNetView nview;
        private float next;
        private GameObject shown;
        private string shownKey = "", shownDye = "";
        private Vector3 builtPos; private Quaternion builtTurn;

        private void Awake()
        {
            player = GetComponent<Player>();
            nview = GetComponent<ZNetView>();
        }

        private void OnDestroy()
        {
            if (shown) Destroy(shown);
        }

        private void Update()
        {
            if (!nview || !nview.IsValid()) return;
            // Your own quiver follows Potato Dye's keys at once; everything else is checked a few times a second.
            if (Time.time < next) { if (shown && player == Player.m_localPlayer) ApplyDye(nview.GetZDO()); return; }
            next = Time.time + Every;
            var zdo = nview.GetZDO();
            if (player == Player.m_localPlayer && nview.IsOwner()) Write(zdo);
            int tier = zdo.GetInt(KeyTier) - 1;
            var place = (QuiverPlace)zdo.GetInt(KeyPlace);
            int size = zdo.GetInt(KeySize, 100);
            int arrow = zdo.GetInt(KeyArrow), count = zdo.GetInt(KeyCount);
            var vis = GetComponent<VisEquipment>();
            string worn = vis ? $"{ChestHash(vis)}|{LegHash(vis)}|{BeltHash(vis)}" : "";   // armor changes refit it
            string key = tier < 0 || tier >= Quivers.Tiers.Length || place == QuiverPlace.Hidden ? "" : $"{tier}|{place}|{size}|{arrow}|{count}|{worn}";
            if (key != shownKey || (key != "" && !shown))
            {
                if (shown) Destroy(shown);
                shown = null;
                shownKey = key;
                shownDye = "";
                if (key != "") shown = Build(Quivers.Tiers[tier], place, size / 100f, arrow, count);
                if (key != "" && !shown) { shownKey = ""; return; }   // the body wasn't ready: try again next time
                if (shown) { builtPos = shown.transform.localPosition; builtTurn = shown.transform.localRotation; }
            }
            ApplyDye(zdo);
        }

        // Potato Dye's place for this quiver, on top of where it was built (the same sum Dye uses for weapons).
        private void ApplyDye(ZDO zdo)
        {
            if (!shown) return;
            string dye = DyeEntry(zdo.GetString(DyeKey), shown.name);
            if (dye == shownDye) return;
            shownDye = dye;
            DyePlace(dye, out var move, out var turn);
            shown.transform.localPosition = builtPos + move;
            shown.transform.localRotation = turn * builtTurn;
        }

        private void Write(ZDO zdo)
        {
            Quivers.Slots.EmptyClosedSlots(player);
            var t = Quivers.Worn();
            int tier = t == null ? 0 : t.Index + 1;
            // The arrows shown: the ones the bow would shoot (the equipped ammo, else the first arrows carried), at most 6.
            var ammo = player.GetAmmoItem();
            if (!Quivers.IsArrow(ammo)) ammo = null;
            int total = 0;
            foreach (var item in player.GetInventory().GetAllItems())
            {
                if (!Quivers.IsArrow(item)) continue;
                if (ammo == null) ammo = item;
                if (item.m_shared.m_name == ammo.m_shared.m_name) total += item.m_stack;
            }
            int arrow = ammo?.m_dropPrefab ? ammo.m_dropPrefab.name.GetStableHashCode() : 0;
            if (Quivers.Diag)
            {
                string seen = $"{tier}|{ammo?.m_shared.m_name}|{ammo?.m_dropPrefab?.name}|{total}";
                if (seen != arrowsSeen)
                {
                    arrowsSeen = seen;
                    var ammoKinds = string.Join(", ", player.GetInventory().GetAllItems().Where(i => i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Ammo)
                        .Select(i => $"{i.m_shared.m_name} x{i.m_stack} type {i.m_shared.m_ammoType} at {i.m_gridPos}"));
                    Plugin.Log.LogInfo($"[Quiver] TEST arrows: quiver tier {tier}, shown {ammo?.m_shared.m_name ?? "none"} ({ammo?.m_dropPrefab?.name ?? "no prefab"}) x{total}; equipped ammo {player.GetAmmoItem()?.m_shared.m_name ?? "none"}; ammo carried [{ammoKinds}]");
                }
            }
            Set(zdo, KeyTier, tier);
            Set(zdo, KeyPlace, (int)Plugin.QuiverPlacement.Value);
            Set(zdo, KeySize, Enum.IsDefined(typeof(QuiverSizeChoice), Plugin.QuiverSize.Value) ? (int)Plugin.QuiverSize.Value : 100);
            Set(zdo, KeyArrow, arrow);
            Set(zdo, KeyCount, Mathf.Min(total, 6));
        }

        private string arrowsSeen = "";

        private static string DyeEntry(string text, string name)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (var entry in text.Split(';'))
                if (entry.Length > name.Length && entry[name.Length] == '=' && entry.StartsWith(name, StringComparison.Ordinal)) return entry.Substring(name.Length + 1);
            return "";
        }

        private static void DyePlace(string entry, out Vector3 move, out Quaternion turn)
        {
            move = Vector3.zero; turn = Quaternion.identity;
            var parts = entry.Split(',');
            if (parts.Length != 6) return;
            var n = new float[6];
            for (int i = 0; i < 6; i++)
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n[i])) return;
            move = new Vector3(n[0], n[1], n[2]);
            turn = Quaternion.Euler(n[3], n[4], n[5]);
        }

        private static void Set(ZDO zdo, int key, int value)
        {
            if (zdo.GetInt(key) != value) zdo.Set(key, value);
        }

        // ------------------------------------------------------------------ placing it on the body
        // Placed from the body's bind pose (its rest shape), so it sits the same whatever the body is doing when it's made,
        // then parented to a bone so it moves with the hips or the back.
        private GameObject Build(Quivers.Tier t, QuiverPlace place, float size, int arrowHash, int count)
        {
            var vis = GetComponent<VisEquipment>();
            var body = vis ? vis.m_bodyModel : null;
            if (!body || !t.Mesh) return null;
            var bones = body.bones;
            var binds = body.sharedMesh ? body.sharedMesh.bindposes : null;
            if (bones == null || binds == null || binds.Length != bones.Length) return null;
            string boneName = place == QuiverPlace.Back ? "Spine2" : "Hips";
            string anchorName = place == QuiverPlace.Back ? "Spine2" : "RightUpLeg";
            int bone = Find(bones, boneName), anchor = Find(bones, anchorName);
            if (bone < 0 || anchor < 0)
            {
                Plugin.Log.LogWarning($"[Quiver] the body has no {boneName}/{anchorName} bone");
                return null;
            }
            // Rest-pose matrices in the player's own space (x right, y up, z forward, metres, origin at the feet).
            var rootInv = transform.worldToLocalMatrix;
            Matrix4x4 Rest(int i) => rootInv * body.transform.localToWorldMatrix * binds[i].inverse;
            var boneRest = Rest(bone);
            Vector3 anchorAt = Rest(anchor).MultiplyPoint3x4(Vector3.zero);

            // Where the mouth sits and how the quiver leans (top towards +y of the quiver).
            Vector3 mouth; Quaternion lean;
            if (place == QuiverPlace.Back)
            {
                // Worn the way archers wear one: the mouth just behind the right shoulder (the draw hand's side; the game
                // holds the bow in the left hand), beside the head without touching it, the body running diagonally down
                // the back towards the left hip. Spine2 rests at about 1.45 m; the shoulders at about 1.5 m.
                mouth = anchorAt + new Vector3(0.15f, 0.13f, -0.18f);
                lean = Quaternion.Euler(-8f, 0f, -32f);            // top a little back, and over to the right shoulder
            }
            else
            {
                // Hung from the belt at the side of the right hip, outside the thigh (RightUpLeg rests at x 0.10), the
                // mouth tipped forward to the draw hand and the bottom swinging back.
                mouth = anchorAt + new Vector3(0.18f, 0.08f, 0.04f);
                lean = Quaternion.Euler(24f, 0f, 0f);
            }
            // Turn the model on its own axis so its details face out: away from the back (-z), or out from the hip (+x).
            float outward = place == QuiverPlace.Back ? 180f : 90f;
            var spin = Quaternion.Euler(0f, outward - t.Face, 0f);
            float height = Quivers.ModelHeight * size;
            var b = t.Mesh.bounds;
            // The model's base is at y = 0; centre it on its own axis.
            Vector3 basePos = mouth - lean * Vector3.up * height;
            // Rest it on the wearer: measured against the body and the chest, leg and belt armor actually worn, it slides
            // out from (or in towards) the body until its inner side just clears them.
            Vector3 push = place == QuiverPlace.Back ? Vector3.back : Vector3.right;
            float radius = Mathf.Max(b.extents.x, b.extents.z) * size;
            // On the hip only the top (where it hangs from the belt) sets how far it slides; then the bottom swings out over
            // whatever flares lower down (an armor skirt), turning about the mouth, so it hangs against the waist.
            float hang = place == QuiverPlace.Hip ? 0.6f : 0f;
            float slide = Fit(vis, body, binds, rootInv, basePos, lean * Vector3.up, height, radius, hang, ref push, out float swing);
            basePos += push * slide; mouth += push * slide;
            if (swing > 0f)
            {
                var axis = lean * Vector3.up;
                var swung = (Mathf.Cos(swing * Mathf.Deg2Rad) * axis - Mathf.Sin(swing * Mathf.Deg2Rad) * push).normalized;
                lean = Quaternion.FromToRotation(axis, swung) * lean;
                basePos = mouth - swung * height;
            }
            var want = Matrix4x4.TRS(basePos, lean * spin, Vector3.one * size) * Matrix4x4.Translate(new Vector3(-b.center.x, 0f, -b.center.z));
            var local = boneRest.inverse * want;

            var root = new GameObject(Name(t, place));
            root.transform.SetParent(bones[bone], false);
            root.transform.localPosition = local.GetColumn(3);
            root.transform.localRotation = local.rotation;
            root.transform.localScale = local.lossyScale;
            if (place == QuiverPlace.LowerBack)
            {
                // Lower back: hung like the hip one, then laid across the small of the back, the mouth up at the right
                // hip and the bottom towards the left (Amar's own Potato Dye places, 2026-11-28: first set on the hip quiver,
                // then nudged once more on this place).
                root.transform.localPosition += new Vector3(-0.00433f - 0.00063f, 0.00330f - 0.00063f, -0.00195f + 0.00093f);
                root.transform.localRotation = Quaternion.Euler(357.68f, 17.53f, 4.15f) * Quaternion.Euler(39.62f, 23.14f, 330.0f) * root.transform.localRotation;
            }
            int layer = body.gameObject.layer;
            var model = new GameObject("quiver") { layer = layer };
            model.transform.SetParent(root.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = t.Mesh;
            var r = model.AddComponent<MeshRenderer>();
            r.sharedMaterial = Quivers.Material(t);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (count > 0 && arrowHash != 0) AddArrows(root.transform, b, arrowHash, count, layer);
            if (Quivers.Diag)
                Plugin.Log.LogInfo($"[Quiver] {t.Name} on {player?.GetPlayerName()} at {place}: bone {boneName}, anchor {anchorName} at {anchorAt}, mouth {mouth}, size {size:0.##}, local scale {local.lossyScale}, slid {slide * 100f:0.#} cm to rest on the body");
            return root;
        }

        // ------------------------------------------------------------------ resting it on the body and armor
        private const float Gap = 0.01f, MostOut = 0.06f, MostIn = 0.08f, MostSwing = 25f;
        private static readonly AccessTools.FieldRef<VisEquipment, List<GameObject>> ChestParts = AccessTools.FieldRefAccess<VisEquipment, List<GameObject>>("m_chestItemInstances");
        private static readonly AccessTools.FieldRef<VisEquipment, List<GameObject>> LegParts = AccessTools.FieldRefAccess<VisEquipment, List<GameObject>>("m_legItemInstances");
        private static readonly AccessTools.FieldRef<VisEquipment, List<GameObject>> BeltParts = AccessTools.FieldRefAccess<VisEquipment, List<GameObject>>("m_utilityItemInstances");
        internal static readonly AccessTools.FieldRef<VisEquipment, int> ChestHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentChestItemHash");
        internal static readonly AccessTools.FieldRef<VisEquipment, int> LegHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentLegItemHash");
        internal static readonly AccessTools.FieldRef<VisEquipment, int> BeltHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentUtilityItemHash");

        // How far to slide the quiver along push (made square to its axis) so the surface points inside its length sit
        // just inside its round side: every body or armor point within the quiver's width must lie at least Gap under it.
        // Points come from the rest pose (bind poses) when the mesh is readable, else from the pose of the moment.
        private float Fit(VisEquipment vis, SkinnedMeshRenderer body, Matrix4x4[] binds, Matrix4x4 rootInv, Vector3 basePos, Vector3 axis, float length, float radius, float hang, ref Vector3 push, out float swing)
        {
            swing = 0f;
            var below = new List<Vector2>();   // (t, needed slide) of points under the part that hangs free
            push = (push - Vector3.Dot(push, axis) * axis).normalized;
            var outward = push;
            var across = Vector3.Cross(axis, outward);
            var restBone = new Matrix4x4[binds.Length];
            for (int i = 0; i < binds.Length; i++) restBone[i] = rootInv * body.transform.localToWorldMatrix * binds[i].inverse;
            var renderers = new List<SkinnedMeshRenderer> { body };
            foreach (var parts in new[] { ChestParts(vis), LegParts(vis), BeltParts(vis) })
                if (parts != null) foreach (var part in parts) if (part) renderers.AddRange(part.GetComponentsInChildren<SkinnedMeshRenderer>());
            float need = float.NegativeInfinity; int used = 0; string why = "";
            // The arms and head are left out: in the rest pose the arms hang out to the sides (they swing while you move
            // anyway), and the head turns.
            var skip = new bool[body.bones.Length];
            for (int i = 0; i < skip.Length; i++)
            {
                string bn = body.bones[i] ? body.bones[i].name : "";
                skip[i] = bn.Contains("Arm") || bn.Contains("Hand") || bn.Contains("Head");
            }
            string source = "";
            var notes = Quivers.Diag ? new System.Text.StringBuilder() : null;
            void Take(Vector3 p, int bone)
            {
                if (bone >= 0 && bone < skip.Length && skip[bone]) return;
                var q = p - basePos;
                float t = Vector3.Dot(q, axis);
                if (t < 0f || t > length) return;
                float sideways = Vector3.Dot(q, across);
                if (Mathf.Abs(sideways) >= radius) return;
                float n = Vector3.Dot(q, outward) + Mathf.Sqrt(radius * radius - sideways * sideways) + Gap;
                if (t < hang * length) { below.Add(new Vector2(t, n)); used++; return; }
                if (n > need) { need = n; why = $"{source} on {(bone >= 0 && bone < skip.Length && body.bones[bone] ? body.bones[bone].name : "?")} at {p}"; }
                used++;
            }
            foreach (var r in renderers)
            {
                var mesh = r ? r.sharedMesh : null;
                if (!mesh) continue;
                source = r.name;
                try
                {
                    if (mesh.isReadable)
                    {
                        var v = mesh.vertices; var w = mesh.boneWeights; var bp = mesh.bindposes;
                        if (w.Length != v.Length || bp.Length == 0) continue;
                        var each = new Matrix4x4?[bp.Length];
                        for (int i = 0; i < v.Length; i++)
                        {
                            int j = w[i].boneIndex0;
                            if (j < 0 || j >= bp.Length || j >= restBone.Length) continue;
                            if (each[j] == null) each[j] = restBone[j] * bp[j];
                            Take(each[j].Value.MultiplyPoint3x4(v[i]), j);
                        }
                        notes?.Append($" {r.name} (rest, {v.Length})");
                    }
                    else
                    {
                        var weights = mesh.boneWeights;
                        var baked = new Mesh();
                        r.BakeMesh(baked, true);
                        var m = rootInv * r.transform.localToWorldMatrix;
                        var bv = baked.vertices;
                        for (int i = 0; i < bv.Length; i++) Take(m.MultiplyPoint3x4(bv[i]), i < weights.Length ? weights[i].boneIndex0 : -1);
                        notes?.Append($" {r.name} (pose, {baked.vertexCount})");
                        Destroy(baked);
                    }
                }
                catch (Exception e) { notes?.Append($" {r.name} (unread: {e.GetBaseException().Message})"); }
            }
            float slide = float.IsNegativeInfinity(need) ? 0f : Mathf.Clamp(need, -MostIn, MostOut);
            // The swing (degrees) that lifts the free part's points clear, turning about the mouth.
            float tan = 0f;
            foreach (var pt in below)
            {
                float over = pt.y - slide, arm = length - pt.x;
                if (over > 0f && arm > 0.01f) tan = Mathf.Max(tan, over / arm);
            }
            swing = Mathf.Min(Mathf.Atan(tan) * Mathf.Rad2Deg, MostSwing);
            if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] TEST fit: {used} surface points under the quiver, needs {(float.IsNegativeInfinity(need) ? "nothing" : (need * 100f).ToString("0.#") + " cm")}, slid {slide * 100f:0.#} cm, bottom swung out {swing:0.#} degrees; decided by {why}; read{notes}");
            return slide;
        }

        private static int Find(Transform[] bones, string name)
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] && bones[i].name == name) return i;
            return -1;
        }

        // ------------------------------------------------------------------ the arrows
        private struct ArrowShape { internal GameObject Source; internal Vector3 Axis, Center; internal float Length; internal bool HeadAtPlus; }
        private static readonly Dictionary<int, ArrowShape> shapes = new Dictionary<int, ArrowShape>();

        private static bool Shape(int hash, out ArrowShape shape)
        {
            if (shapes.TryGetValue(hash, out shape)) return shape.Source;
            var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(hash) : null;
            // The arrow's model: its "attach" child when it has one, else the dropped item's own model.
            var attach = prefab ? (prefab.transform.Find("attach") ?? prefab.transform) : null;
            shape = new ArrowShape();
            if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] TEST arrow model for {(prefab ? prefab.name : "hash " + hash)}: {(attach ? attach.name : "none")}, children [{(attach ? string.Join(", ", attach.Cast<Transform>().Select(c => c.name + (c.gameObject.activeSelf ? "" : " (off)"))) : "")}]");
            if (attach)
            {
                // The arrow's extent in the attach's own frame, from its meshes.
                var bounds = new Bounds(); bool any = false;
                var toAttach = attach.worldToLocalMatrix;
                foreach (var f in attach.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (!f.sharedMesh || f.GetComponentInParent<ParticleSystem>()) continue;
                    var m = toAttach * f.transform.localToWorldMatrix;
                    var mb = f.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var p = m.MultiplyPoint3x4(corner);
                        if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; } else bounds.Encapsulate(p);
                    }
                }
                if (any)
                {
                    var s = bounds.size;
                    var axis = s.x >= s.y && s.x >= s.z ? Vector3.right : s.y >= s.z ? Vector3.up : Vector3.forward;
                    // The head is taken to be at the far end from the attach point (the nock sits on the string).
                    float lo = Vector3.Dot(bounds.min, axis), hi = Vector3.Dot(bounds.max, axis);
                    shape = new ArrowShape { Source = attach.gameObject, Axis = axis, Center = bounds.center, Length = hi - lo, HeadAtPlus = Mathf.Abs(hi) > Mathf.Abs(lo) };
                    if (Quivers.Diag) Plugin.Log.LogInfo($"[Quiver] arrow {prefab.name}: bounds {bounds}, long axis {axis}, head at {(shape.HeadAtPlus ? "+" : "-")}");
                }
            }
            shapes[hash] = shape;
            return shape.Source;
        }

        private static void AddArrows(Transform root, Bounds quiver, int hash, int count, int layer)
        {
            if (!Shape(hash, out var shape) || shape.Length <= 0f) return;
            float h = Quivers.ModelHeight;
            float scale = ArrowLength * h / shape.Length;
            // Points in the quiver's mouth, around its axis, each arrow leaning a little outward.
            float radius = Mathf.Min(quiver.extents.x, quiver.extents.z) * 0.35f;
            var turnHeadDown = Quaternion.FromToRotation(shape.HeadAtPlus ? shape.Axis : -shape.Axis, Vector3.down);
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f;                                  // golden angle: an even spread for any count
                float rr = radius * Mathf.Sqrt((i + 0.5f) / count);
                var offset = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
                var tilt = Quaternion.AngleAxis(4f + 3f * (i % 3), Vector3.Cross(Vector3.up, offset.sqrMagnitude > 0f ? offset.normalized : Vector3.right))
                           * Quaternion.AngleAxis(i * 47f, Vector3.up);
                var rot = tilt * turnHeadDown;
                // The arrow's top (nock end) stands StickOut x height above the mouth.
                float centerY = h + StickOut * h - ArrowLength * h / 2f;
                var pos = new Vector3(quiver.center.x, 0f, quiver.center.z) + offset + Vector3.up * centerY - rot * (shape.Center * scale);
                var copy = new GameObject("arrow") { layer = layer };
                copy.transform.SetParent(root, false);
                copy.transform.localPosition = pos;
                copy.transform.localRotation = rot;
                copy.transform.localScale = Vector3.one * scale;
                CopyMeshes(shape.Source.transform, copy.transform, layer);
            }
        }

        // Only the meshes of the arrow's model (no colliders, lights, particles or scripts).
        private static void CopyMeshes(Transform from, Transform to, int layer)
        {
            var f = from.GetComponent<MeshFilter>(); var r = from.GetComponent<MeshRenderer>();
            if (f && r && f.sharedMesh && !from.GetComponent<ParticleSystem>())
            {
                to.gameObject.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var nr = to.gameObject.AddComponent<MeshRenderer>();
                nr.sharedMaterials = r.sharedMaterials;
                nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (Transform child in from)
            {
                if (!child.gameObject.activeSelf || child.GetComponent<ParticleSystem>()) continue;
                var c = new GameObject(child.name) { layer = layer };
                c.transform.SetParent(to, false);
                c.transform.localPosition = child.localPosition; c.transform.localRotation = child.localRotation; c.transform.localScale = child.localScale;
                CopyMeshes(child, c.transform, layer);
            }
        }
    }
}
