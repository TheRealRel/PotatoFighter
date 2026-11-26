// PotatoFighter - champion bodies (Valheim; the user's pivot to new champion models, 2026-11-10). A champion of a
// creature that has a body file gets that body instead of its own: a Meshy model reduced to the game's look (3,000
// triangles, a 256 px point-filtered texture), skinned to the creature's own bones, so the game's animations, attacks,
// hit areas and AI are unchanged. The game's own renderers are switched off and the new one joins the creature's LOD
// group (the game hides creatures with no owner through it). Its cracks are carved into the bark (a one-texel glowing
// core in darkened groove walls, with a normal map) and glow in the champion's element colour; smoke champions get dark
// cracks and no glow. Its eyes are shapes like the game's own (two small glowing almonds in dark sockets, the game's eye
// material), in the element's colour. The corpse gets the same body (without the eye glow) on the ragdoll's own bones.
// Made offline (potatofighter-champion-models.md, potatofighter-test-c4.md): assets/champion_<creature>.body, PFB2.
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotatoFighter
{
    internal static class ChampionBody
    {
        // Prefab name -> body file. Size of a champion with a new body: the user, 2026-11-10 22:04, after seeing 1.75 in
        // game: "Reduce the size down to 1.25 or so" (the same 25% as other champions).
        // The Troll (the user, 2026-11-14: design "Sun-struck", its left side turned to stone, a stone maul instead of the
        // log): body and corpse share one file, as the game's troll_ragdoll uses the live Troll's own meshes and bones.
        private static readonly Dictionary<string, string> Files = new Dictionary<string, string> { { "Greydwarf", "champion_greydwarf" }, { "Troll", "champion_troll" } };
        private static readonly Dictionary<string, string> Corpses = new Dictionary<string, string> { { "Greydwarf_ragdoll", "champion_greydwarf" }, { "Troll_ragdoll", "champion_troll" } };
        internal const float Growth = 1.25f;

        internal static bool Has(Character c) => c && Files.ContainsKey(Utils.GetPrefabName(c.gameObject));

        // What differs per body file.
        // - straw: the file's second part is the game's own straw cards (drawn with a copy of the creature's own material,
        //   on the corpse too), not eye shapes (the Greydwarf's, drawn with the eye material, not on the corpse).
        // - Palm: the element look sits in a big hand (the user, 2026-11-11 01:14, after test-c5: the game's whole-body
        //   burning and poison looks "looked very generic", and by day the body was lost in them: "concentrate the fire,
        //   and centralize it on its larger palm"). Palm = that hand bone plus an offset in the bone's own space: 60% of
        //   the way from the bone to the centre of its fingers or claws (from the model's own vertices). The look there
        //   is the same game look, smaller: PalmShare x the size the whole-body look had (radius x 2). The Troll's is
        //   The Troll has none: its palm look was dropped with its rock throw (the user, 2026-11-14, after test-c12: the
        //   palm fire "doesn't make sense if he doesn't throw stones"; after test-c13 the mirrored stone-hand throw was
        //   rejected as uncanny and useless, and the user chose "remove both").
        // - club: the weapon model shown instead of the game's own (its files in assets\: .mesh, _d.png, _e.png), on
        //   the items named in clubItems; logSet: the item set a champion always gets (the club's attacks).
        // - clubEnd: the point in the club's file frame where the element look sits (the user: "it needs to have the
        //   element on the end - but subtle"): inside the blunt end of the stone (Tools\troll_throw\club_end.py).
        //   With a club the element look is only there: no whole-body look either (LookOnClubOnly).
        internal class Kind
        {
            internal bool straw;
            internal string palmBone;
            internal Vector3 palmOffset;
            internal string club, logSet;
            internal string[] clubItems;
            internal Vector3 clubEnd;
        }

        private static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>
        {
            { "champion_greydwarf", new Kind { palmBone = "r_hand", palmOffset = new Vector3(0.004071f, 0.002596f, -0.000981f) } },
            { "champion_troll", new Kind { straw = true,
                club = "champion_troll_club", logSet = "Log", clubItems = new[] { "troll_log_swing_v", "troll_log_swing_h" },
                clubEnd = new Vector3(4.14f, 1.478f, -0.653f) } },
        };

        internal const float PalmShare = 0.22f;
        // The look on the club's end: half the palm's size (the Greydwarf's PalmShare), so it stays subtle.
        internal const float ClubEndShare = 0.11f;

        // A champion with a club shows its element look only on the club's end (Kind, clubEnd).
        internal static bool LookOnClubOnly(Character c) =>
            c && Files.TryGetValue(Utils.GetPrefabName(c.gameObject), out var file) && Kinds.TryGetValue(file, out var kind) && kind.club != null;

        internal static Transform ClubEnd(Character c)
        {
            var worn = c ? c.GetComponent<Worn>() : null;
            return worn ? worn.clubEnd : null;
        }
        // The stone it throws carries the look too (the user: "add a fire effect to the thrown rock"), at this size.
        internal const float ThrownLook = 0.25f;

        internal static Transform Palm(Character c)
        {
            var worn = c ? c.GetComponent<Worn>() : null;
            return worn ? worn.palm : null;
        }

        internal class Data
        {
            internal Kind kind;
            internal string[] bones, corpseBones;
            internal Matrix4x4[] bind, corpseBind;
            internal Mesh mesh, corpseMesh;
            internal Color32[] colour;
            internal byte[] mask;                  // glow: 255 the crack's core, 64 its walls, 0 elsewhere
            internal Texture2D normalMap;
            internal int size;
            internal float grow;
            internal Texture2D glowMap;
            internal readonly Dictionary<Champions.Element, Material> materials = new Dictionary<Champions.Element, Material>();
            internal readonly Dictionary<Champions.Element, Material> eyes = new Dictionary<Champions.Element, Material>();
            internal Material straw;               // the game's straw material without the star colour (StrawMaterial)
        }

        private static readonly Dictionary<string, Data> loaded = new Dictionary<string, Data>();

        private static Data Load(string file)
        { return LoadNow(file); }
        private static Data LoadNow(string file)
        {
            if (loaded.TryGetValue(file, out var data)) return data;
            loaded[file] = null;
            string path = Path.Combine(Assets.Dir, file + ".body");
            if (!File.Exists(path)) { Plugin.Log.LogWarning("[Champion] missing " + path + "; those champions keep their own body."); return null; }
            try
            {
                using (var r = new BinaryReader(File.OpenRead(path)))
                {
                    if (new string(r.ReadChars(4)) != "PFB2") { Plugin.Log.LogWarning("[Champion] " + path + " isn't a body file of this version."); return null; }
                    data = new Data { kind = Kinds.TryGetValue(file, out var kind) ? kind : new Kind() };
                    int vertices = r.ReadInt32(), indices = r.ReadInt32(), eyeIndices = r.ReadInt32(), bones = r.ReadInt32();
                    data.grow = r.ReadSingle();
                    data.bones = new string[bones];
                    for (int i = 0; i < bones; i++) data.bones[i] = r.ReadString();
                    data.bind = ReadMatrices(r, bones);
                    var positions = ReadVectors(r, vertices);
                    var normals = ReadVectors(r, vertices);
                    var uvs = new Vector2[vertices];
                    for (int i = 0; i < vertices; i++) uvs[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    var triangles = new int[indices];
                    for (int i = 0; i < indices; i++) triangles[i] = r.ReadInt32();
                    var eyeTriangles = new int[eyeIndices];
                    for (int i = 0; i < eyeIndices; i++) eyeTriangles[i] = r.ReadInt32();
                    var weights = ReadWeights(r, vertices);
                    data.mesh = MakeMesh(file, positions, normals, uvs, triangles, eyeTriangles, weights, data.bind);
                    int corpseBones = r.ReadInt32();
                    data.corpseBones = new string[corpseBones];
                    for (int i = 0; i < corpseBones; i++) data.corpseBones[i] = r.ReadString();
                    data.corpseBind = ReadMatrices(r, corpseBones);
                    var corpsePositions = ReadVectors(r, vertices);
                    var corpseWeights = ReadWeights(r, vertices);
                    // The corpse draws straw too (the game's troll_ragdoll does), but not eye shapes (the game's corpses have none).
                    data.corpseMesh = MakeMesh(file + "_corpse", corpsePositions, normals, uvs, triangles, data.kind.straw ? eyeTriangles : null, corpseWeights, data.corpseBind);
                    int w = r.ReadInt32(), h = r.ReadInt32();
                    data.size = w;
                    var bytes = r.ReadBytes(w * h * 4);
                    data.colour = new Color32[w * h];
                    for (int i = 0; i < w * h; i++) data.colour[i] = new Color32(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]);
                    data.mask = r.ReadBytes(w * h);
                    var nbytes = r.ReadBytes(w * h * 4);
                    var npixels = new Color32[w * h];
                    for (int i = 0; i < w * h; i++) npixels[i] = new Color32(nbytes[i * 4], nbytes[i * 4 + 1], nbytes[i * 4 + 2], nbytes[i * 4 + 3]);
                    data.normalMap = Texture(file + "_normal", w, npixels, true);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"[Champion] couldn't read {path}: {e.Message}");
                return null;
            }
            var glowPixels = new Color32[data.mask.Length];
            for (int i = 0; i < glowPixels.Length; i++) { byte v = data.mask[i]; glowPixels[i] = new Color32(v, v, v, 255); }
            data.glowMap = Texture(file + "_glow", data.size, glowPixels);
            loaded[file] = data;
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] body {file}: {data.mesh.vertexCount} vertices, {data.mesh.GetTriangles(0).Length / 3} triangles, {(data.kind.straw ? "straw" : "eyes")} {data.mesh.GetTriangles(1).Length / 3} triangles, corpse submeshes {data.corpseMesh.subMeshCount}, {data.bones.Length} bones, corpse {data.corpseBones.Length} bones, texture {data.size} px with a normal map");
            return data;
        }

        private static Matrix4x4[] ReadMatrices(BinaryReader r, int n)
        {
            var m = new Matrix4x4[n];
            for (int i = 0; i < n; i++)
                for (int row = 0; row < 4; row++)
                    for (int col = 0; col < 4; col++) m[i][row, col] = r.ReadSingle();
            return m;
        }

        private static Vector3[] ReadVectors(BinaryReader r, int n)
        {
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            return v;
        }

        private static BoneWeight[] ReadWeights(BinaryReader r, int n)
        {
            var index = new int[n * 4];
            for (int i = 0; i < index.Length; i++) index[i] = r.ReadInt32();
            var w = new BoneWeight[n];
            for (int i = 0; i < n; i++)
                w[i] = new BoneWeight
                {
                    boneIndex0 = index[i * 4], boneIndex1 = index[i * 4 + 1], boneIndex2 = index[i * 4 + 2], boneIndex3 = index[i * 4 + 3],
                    weight0 = r.ReadSingle(), weight1 = r.ReadSingle(), weight2 = r.ReadSingle(), weight3 = r.ReadSingle(),
                };
            return w;
        }

        // The body is submesh 0; the eyes (when given) submesh 1. Tangents for the normal map are Unity's own.
        private static Mesh MakeMesh(string name, Vector3[] positions, Vector3[] normals, Vector2[] uvs, int[] triangles, int[] eyeTriangles, BoneWeight[] weights, Matrix4x4[] bind)
        {
            var mesh = new Mesh { name = "PotatoFighter_" + name };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.subMeshCount = eyeTriangles != null ? 2 : 1;
            mesh.SetTriangles(triangles, 0);
            if (eyeTriangles != null) mesh.SetTriangles(eyeTriangles, 1);
            mesh.boneWeights = weights;
            mesh.bindposes = bind;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Sharp, unblended pixels like the game's creature textures. Rows are stored bottom to top, as Unity reads them.
        // The normal map is linear, X in alpha and Y in green with red at full (reads right whether the shader unpacks RG
        // or AG, like the Kraken Axe's).
        private static Texture2D Texture(string name, int size, Color32[] pixels, bool linear = false)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = "PotatoFighter_" + name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(pixels);
            t.Apply(true, true);
            return t;
        }

        // ------------------------------------------------------------------ the element's colour
        // The glow colours from the approved previews (champion-models doc, 2026-11-10): each made from the game's own
        // element effect colours, pushed apart so no two match; spirit is the Draugr Elite's violet. In the texture the
        // cracks and eyes are painted the colour x 110 (of 255); the glow is the colour at full brightness times how strong
        // that hue may glow before it washes out to white on screen, measured in game for PotatoPainter's etched runes
        // (its GlowCap: night limits per hue, with and without bloom, 15% margin).
        private static readonly Color[] Hues =
        {
            Color.black, new Color(1f, 0.32f, 0.02f), new Color(0.70f, 0.88f, 1f), new Color(0.10f, 0.60f, 1f),
            Color.black, new Color(0.40f, 0.02f, 1f), new Color(0.30f, 1f, 0.08f),
        };
        private const float CrackPaint = 110f / 255f, SmokeCrack = 0.25f;

        // The element's hue, 0 to 1 (for effects recoloured to match the cracks: Champions.Rehue).
        internal static float HueOf(Champions.Element element)
        {
            Color.RGBToHSV(Hues[(int)element], out float hue, out _, out _);
            return hue;
        }

        private static readonly float[] CapHue = { 0f, 0.0445f, 0.0833f, 0.1667f, 0.3333f, 0.5f, 0.6667f, 0.75f, 0.8333f };
        private static readonly float[] WithBloom = { 0.76f, 0.74f, 0.77f, 0.80f, 0.88f, 0.83f, 0.77f, 0.77f, 0.71f };
        private static readonly float[] WithoutBloom = { 0.90f, 0.84f, 0.91f, 0.92f, 1.08f, 0.97f, 0.93f, 0.94f, 0.78f };
        private static readonly float[] HalfWithBloom = { 0.83f, 0.84f, 0.82f, 0.76f, 0.83f, 0.83f, 1.01f, 0.99f, 0.76f };
        private static readonly float[] HalfWithoutBloom = { 0.95f, 1.00f, 0.94f, 0.87f, 0.99f, 1.01f, 1.22f, 1.30f, 0.84f };
        private const float CapMargin = 0.85f;

        private static float Cap(Color c, bool bloom)
        {
            Color.RGBToHSV(c, out float h, out float s, out _);
            float full = AtHue(bloom ? WithBloom : WithoutBloom, h), half = AtHue(bloom ? HalfWithBloom : HalfWithoutBloom, h);
            return CapMargin * (s >= 0.5f ? Mathf.Lerp(half, full, (s - 0.5f) * 2f) : Mathf.Lerp(1f, half, s * 2f));
        }

        private static float AtHue(float[] caps, float h)
        {
            int n = CapHue.Length;
            if (h >= CapHue[n - 1]) return Mathf.Lerp(caps[n - 1], caps[0], (h - CapHue[n - 1]) / (1f - CapHue[n - 1]));
            int i = 0;
            while (i < n - 2 && h >= CapHue[i + 1]) i++;
            return Mathf.Lerp(caps[i], caps[i + 1], (h - CapHue[i]) / (CapHue[i + 1] - CapHue[i]));
        }

        // The bloom setting of whoever is looking (the main camera's post-processing profile), read at most once a frame.
        private static bool bloom;
        private static int bloomFrame = -1;

        private static bool Bloom()
        {
            if (bloomFrame == Time.frameCount) return bloom;
            bloomFrame = Time.frameCount;
            try
            {
                var cam = Utils.GetMainCamera();
                var pp = cam ? cam.GetComponent<UnityEngine.PostProcessing.PostProcessingBehaviour>() : null;
                bloom = pp && pp.enabled && pp.profile && pp.profile.bloom.enabled;
            }
            catch { bloom = false; }
            return bloom;
        }

        private static Color Glow(Champions.Element element, bool withBloom)
        {
            var hue = Hues[(int)element];
            if (element == Champions.Element.Smoke || element == Champions.Element.None) return Color.black;
            float cap = Cap(hue, withBloom);
            return new Color(hue.r * cap, hue.g * cap, hue.b * cap, 1f);
        }

        // No star colour on a champion's body (the user, 2026-11-15, after test-c16: "Keep it blue"). The game colours a
        // starred creature through its material's _Hue, _Saturation and _Value (LevelEffects: the Troll's 2-star look is
        // hue +0.44, saturation +0.2), which turns every colour in the texture: on the champion Troll the stone went
        // navy, the moss blue, the teeth and straw cyan (test-c16). The body's material sets them to 0 (MaterialFor), and
        // the game's straw cards get a copy of the creature's material with them at 0 too, so skin and straw match.
        private static Material StrawMaterial(Data data, Material source)
        {
            if (data.straw) return data.straw;
            var m = new Material(source) { name = "PotatoFighter_straw" };
            foreach (var p in new[] { "_Hue", "_Saturation", "_Value" }) if (m.HasProperty(p)) m.SetFloat(p, 0f);
            data.straw = m;
            return m;
        }

        // One material per body and element, a copy of the creature's own (Custom/Creature) so it is lit like the game's.
        private static Material MaterialFor(Data data, Material source, Champions.Element element, string file)
        {
            if (data.materials.TryGetValue(element, out var made) && made) return made;
            var pixels = (Color32[])data.colour.Clone();
            var hue = Hues[(int)element];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (data.mask[i] != 255) continue;   // the crack's core; its walls are already darkened in the texture
                var p = pixels[i];
                pixels[i] = element == Champions.Element.Smoke
                    ? new Color32((byte)(p.r * SmokeCrack), (byte)(p.g * SmokeCrack), (byte)(p.b * SmokeCrack), 255)
                    : new Color32((byte)Mathf.Round(hue.r * CrackPaint * 255f), (byte)Mathf.Round(hue.g * CrackPaint * 255f), (byte)Mathf.Round(hue.b * CrackPaint * 255f), 255);
            }
            var m = new Material(source) { name = $"PotatoFighter_{file}_{Champions.ElementNames[(int)element]}" };
            m.SetTexture("_MainTex", Texture($"{file}_{Champions.ElementNames[(int)element]}", data.size, pixels));
            m.mainTextureScale = Vector2.one;
            m.mainTextureOffset = Vector2.zero;
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", data.normalMap);
            // Full strength: the Troll's stone relief is baked from the full model (test-c15); at the game Troll's 0.5
            // it looked too weak in the previews (the user: "Yes, export it", strength 1.0). Flat maps don't care.
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null);
            foreach (var p in new[] { "_Hue", "_Saturation", "_Value" }) if (m.HasProperty(p)) m.SetFloat(p, 0f);
            m.SetTexture("_EmissionMap", data.glowMap);
            m.SetColor("_EmissionColor", Glow(element, Bloom()));
            data.materials[element] = m;
            return m;
        }

        // The eyes: a copy of the game's own eye material (the Greydwarf's eye_blue: Standard with emission), coloured the
        // way the game colours its eyes: colour = hue x 0.875, glow = hue x 2.96 (eye_blue, eye_red, eye_yellow and
        // eye_shaman are all built that way). Smoke: dim ash (no game eye of that kind; our choice). Spirit: x 1.5 (the
        // user, 2026-11-12: "The violet eyes may need some tightening"): violet x 2.96 is (1.18, 0.06, 2.96), red past
        // full as well as blue, so on screen the eye went toward pink and its glow spread wider than the other hues';
        // at 1.5 it is (0.60, 0.03, 1.5): only blue is past full, the eye stays violet and its glow sits closer.
        private static readonly Color SmokeEye = new Color(0.62f, 0.56f, 0.50f);

        private static Material EyeMaterialFor(Data data, Material source, Material body, Champions.Element element, string file)
        {
            if (data.eyes.TryGetValue(element, out var made) && made) return made;
            bool smoke = element == Champions.Element.Smoke;
            var hue = smoke ? SmokeEye : Hues[(int)element];
            float strength = smoke ? 1.2f : element == Champions.Element.Spirit ? 1.5f : 2.96f;
            Material m;
            if (source && source.HasProperty("_EmissionColor"))
            {
                m = new Material(source);
                m.EnableKeyword("_EMISSION");
            }
            else
            {
                // no game eye to copy: the body's material, plain white, glowing
                m = new Material(body);
                m.SetTexture("_MainTex", Texture2D.whiteTexture);
                m.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
            }
            m.name = $"PotatoFighter_{file}_eyes_{Champions.ElementNames[(int)element]}";
            m.SetColor("_Color", new Color(hue.r * 0.875f, hue.g * 0.875f, hue.b * 0.875f, 1f));
            m.SetColor("_EmissionColor", new Color(hue.r * strength, hue.g * strength, hue.b * strength, 1f));
            data.eyes[element] = m;
            return m;
        }

        // The glow follows the bloom setting (checked by Champions.Look every half second).
        private static bool lastBloom;

        internal static void Refresh()
        {
            bool now = Bloom();
            if (now == lastBloom) return;
            lastBloom = now;
            foreach (var data in loaded.Values)
            {
                if (data == null) continue;
                foreach (var pair in data.materials)
                    if (pair.Value) pair.Value.SetColor("_EmissionColor", Glow(pair.Key, now));
            }
            foreach (var club in clubs.Values)
            {
                if (club == null) continue;
                foreach (var pair in club.materials)
                    if (pair.Value) pair.Value.SetColor("_EmissionColor", Glow(pair.Key, now));
            }
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] bloom {(now ? "on" : "off")}: body glow set to its caps");
        }

        // ------------------------------------------------------------------ putting a body on
        // The body this mod added to a creature or corpse, and what it switched off (put back when it's taken off).
        internal class Worn : MonoBehaviour
        {
            internal SkinnedMeshRenderer body;
            internal List<Renderer> hidden = new List<Renderer>();
            internal LODGroup lod;
            internal Champions.Element element;
            internal Animator animator;
            internal AnimatorCullingMode culling;
            internal Transform palm;
            internal Data data;
            internal string file;
            internal Material source;                                // the creature's own body material (the club's copies start from it)
            internal GameObject club;                                // the club, inside the game's item in the right hand
            internal List<Renderer> log = new List<Renderer>();     // the game's log model, switched off under the club
            internal Transform clubEnd;                              // on the club: where its element look sits
            internal int clubLayer = -1;
        }

        // Finds the game's skinned body among the object's renderers (the one whose bones carry every name the file
        // needs), switches off every renderer in its LOD group, and adds the new body on the same bones and in the group.
        private static Worn Dress(GameObject owner, Data data, string file, Champions.Element element, bool corpse)
        { return DressNow(owner, data, file, element, corpse); }
        private static Worn DressNow(GameObject owner, Data data, string file, Champions.Element element, bool corpse)
        {
            if (ChampionFx.Headless || data == null) return null;
            var existing = owner.GetComponent<Worn>();
            if (existing) return existing;
            string[] names = corpse ? data.corpseBones : data.bones;
            // Of the renderers carrying every bone, the one with the biggest mesh: the Troll's Hair (its straw cards) has
            // the same 57 bones as its Body, and the Body's bounds and material are the ones to copy.
            SkinnedMeshRenderer game = null;
            Transform[] bones = null;
            foreach (var smr in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr || smr.bones == null) continue;
                if (game && (!smr.sharedMesh || (game.sharedMesh && smr.sharedMesh.vertexCount <= game.sharedMesh.vertexCount))) continue;
                var byName = new Dictionary<string, Transform>();
                foreach (var b in smr.bones) if (b) byName[b.name] = b;
                var found = new Transform[names.Length];
                bool all = true;
                for (int i = 0; i < names.Length && all; i++) all = byName.TryGetValue(names[i], out found[i]);
                if (all) { game = smr; bones = found; }
            }
            if (!game)
            {
                Plugin.Log.LogWarning($"[Champion] {Utils.GetPrefabName(owner)}: no renderer with the body's {names.Length} bones; it keeps its own body.");
                return null;
            }
            var worn = owner.AddComponent<Worn>();
            worn.element = element;
            worn.data = data;
            worn.file = file;
            worn.lod = game.GetComponentInParent<LODGroup>();
            var go = new GameObject("PotatoFighter_ChampionBody") { layer = game.gameObject.layer };
            go.transform.SetParent(game.transform.parent, false);
            go.transform.localPosition = game.transform.localPosition;
            go.transform.localRotation = game.transform.localRotation;
            go.transform.localScale = game.transform.localScale;
            var body = go.AddComponent<SkinnedMeshRenderer>();
            body.sharedMesh = corpse ? data.corpseMesh : data.mesh;
            body.bones = bones;
            body.rootBone = game.rootBone;
            body.quality = game.quality;
            body.updateWhenOffscreen = false;
            var b0 = game.localBounds;
            body.localBounds = new Bounds(b0.center, b0.size * data.grow);
            body.shadowCastingMode = game.shadowCastingMode;
            body.receiveShadows = game.receiveShadows;
            var bodyMaterial = MaterialFor(data, game.sharedMaterial, element, file);
            // Straw: the game's own straw cards with a copy of the creature's own material (the Troll's Body and Hair
            // both use 'troll': Custom/Creature, cutout 0.29, both sides drawn), without the star colour, alive and dead.
            if (data.kind.straw) body.sharedMaterials = new[] { bodyMaterial, StrawMaterial(data, game.sharedMaterial) };
            else if (corpse) body.sharedMaterial = bodyMaterial;
            else
            {
                Material eyeSource = null;   // the game's eye planes (Plane, Plane.001) carry eye_blue
                foreach (var r in owner.GetComponentsInChildren<Renderer>(true))
                    if (r && r != game && r.name.StartsWith("Plane") && r.sharedMaterial) { eyeSource = r.sharedMaterial; break; }
                body.sharedMaterials = new[] { bodyMaterial, EyeMaterialFor(data, eyeSource, bodyMaterial, element, file) };
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] eyes from {(eyeSource ? eyeSource.name + " (" + eyeSource.shader.name + ")" : "no game eye: the body material")}");
            }
            worn.body = body;
            worn.source = game.sharedMaterial;
            // The game's renderers in the same LOD group (the Greydwarf: body, back stone, both eyes; its corpse: body and
            // stone) are switched off; the new body takes their place in the group.
            var hide = new List<Renderer>();
            if (worn.lod)
            {
                var lods = worn.lod.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var keep = new List<Renderer>();
                    bool had = false;
                    foreach (var r in lods[i].renderers)
                    {
                        if (!r) continue;
                        if (r == body) continue;
                        if (r is SkinnedMeshRenderer || r is MeshRenderer) { if (!hide.Contains(r)) hide.Add(r); had = true; }
                        else keep.Add(r);
                    }
                    if (had) keep.Add(body);
                    lods[i].renderers = keep.ToArray();
                }
                worn.lod.SetLODs(lods);
            }
            else
            {
                // No LOD group: every skinned renderer of the creature (the Troll's Body and Hair alike); not mesh
                // renderers, which include the weapon in its hand.
                foreach (var r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r && r != body && !hide.Contains(r)) hide.Add(r);
            }
            // With straw of our own, the game's straw goes too even if it isn't in the LOD group (no double straw).
            if (data.kind.straw)
                foreach (var r in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r && r != body && !hide.Contains(r)) hide.Add(r);
            foreach (var r in hide) if (r.enabled) { r.enabled = false; worn.hidden.Add(r); }
            // The creature's Animator (the Greydwarf's: Cull Update Transforms) stops moving the bones while it thinks
            // its renderers can't be seen, and it only knows the game's own, now switched off: the body stood frozen in
            // its first pose and slid along the ground, with no attacks (test-c3, the user's recording). It animates
            // always while it wears a new body (champions are rare), and gets its own setting back when it's taken off.
            if (!corpse)
            {
                for (int i = 0; i < names.Length; i++)
                    if (names[i] == data.kind.palmBone)
                    {
                        var palm = new GameObject("PotatoFighter_Palm").transform;
                        palm.SetParent(bones[i], false);
                        palm.localPosition = data.kind.palmOffset;
                        palm.localRotation = Quaternion.identity;
                        worn.palm = palm;
                    }
                worn.animator = game.GetComponentInParent<Animator>();
                if (worn.animator)
                {
                    worn.culling = worn.animator.cullingMode;
                    worn.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            }
            if (!corpse) ArmClub(worn);   // the game's item may already be in its hand (a champion is made after Start)
            return worn;
        }

        internal static void Undress(GameObject owner)
        {
            var worn = owner ? owner.GetComponent<Worn>() : null;
            if (!worn) return;
            foreach (var r in worn.hidden) if (r) r.enabled = true;
            if (worn.animator) worn.animator.cullingMode = worn.culling;
            if (worn.lod)
            {
                var lods = worn.lod.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var list = new List<Renderer>();
                    bool had = false;
                    foreach (var r in lods[i].renderers) { if (r == worn.body) { had = true; continue; } if (r) list.Add(r); }
                    if (had) foreach (var r in worn.hidden) if (r && !list.Contains(r)) list.Add(r);
                    lods[i].renderers = list.ToArray();
                }
                worn.lod.SetLODs(lods);
            }
            if (worn.body) Object.Destroy(worn.body.gameObject);
            if (worn.palm) Object.Destroy(worn.palm.gameObject);
            if (worn.club) Object.Destroy(worn.club);
            foreach (var r in worn.log) if (r) r.enabled = true;
            Object.Destroy(worn);
        }

        // On every player's game, from Champions.Look.
        internal static void Wear(Character c, Champions.Element element)
        {
            if (!c || !Files.TryGetValue(Utils.GetPrefabName(c.gameObject), out var file)) return;
            Dress(c.gameObject, Load(file), file, element, false);
        }

        // ------------------------------------------------------------------ the corpse
        // Character.OnDeath makes the corpse (Ragdoll.Setup) while it runs, on the owner (Champions.Death keeps the
        // element for that moment): the element and the corpse's size go in its ZDO, so every player's game, and this
        // one when the corpse is loaded again, gives it the body when it loads. The corpse is grown like the champion.
        internal static readonly int CorpseKey = "PotatoFighter_ChampionCorpse".GetStableHashCode();
        private static readonly int CorpseScaleKey = "PotatoFighter_ChampionCorpseScale".GetStableHashCode();
        internal static Champions.Element Dying;

        [HarmonyPatch(typeof(Ragdoll), nameof(Ragdoll.Setup))]
        internal static class CorpseMade
        {
            private static void Postfix(Ragdoll __instance)
            {
                if (Dying == Champions.Element.None || !Corpses.TryGetValue(Utils.GetPrefabName(__instance.gameObject), out var file)) return;
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) return;
                var scale = __instance.transform.localScale * Growth;
                view.SetLocalScale(scale);                        // also the game's own scale key, when the corpse syncs one
                __instance.transform.localScale = scale;
                view.GetZDO().Set(CorpseKey, (int)Dying);
                view.GetZDO().Set(CorpseScaleKey, scale);
                Dress(__instance.gameObject, Load(file), file, Dying, true);
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] corpse {Utils.GetPrefabName(__instance.gameObject)} ({Champions.ElementNames[(int)Dying]}) grown to {scale.x:0.###}");
            }
        }

        [HarmonyPatch(typeof(Ragdoll), "Awake")]
        internal static class CorpseLoaded
        {
            private static void Postfix(Ragdoll __instance)
            {
                if (!Creatures.On || !Corpses.TryGetValue(Utils.GetPrefabName(__instance.gameObject), out var file)) return;
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) return;
                var element = (Champions.Element)view.GetZDO().GetInt(CorpseKey);
                if (element == Champions.Element.None) return;   // a new corpse on its owner: CorpseMade does it
                var scale = view.GetZDO().GetVec3(CorpseScaleKey, Vector3.zero);
                if (scale != Vector3.zero) __instance.transform.localScale = scale;
                Dress(__instance.gameObject, Load(file), file, element, true);
            }
        }
    
        // ------------------------------------------------------------------ the club
        // The Troll champion's stone maul (the user, 2026-11-14; champion-models doc, "The club"), shown instead of the
        // game's log. The game puts an item in the hand by instantiating its 'attach' and parenting it to the hand bone
        // keeping its world size (VisEquipment.AttachItem: SetParent(joint)), again whenever the AI swaps between the
        // log's two swings. The club goes inside that instance at the log's place (the club's file is made in the
        // attach's own frame) and the log's model is switched off; the swing trail stays. Hits are the game's attack,
        // as with the log.
        private class ClubData
        {
            internal Mesh mesh;
            internal Color32[] colour;
            internal byte[] mask;   // 255: crack core (glows, element colour)
            internal int size;
            internal Texture2D glowMap;
            internal readonly Dictionary<Champions.Element, Material> materials = new Dictionary<Champions.Element, Material>();
        }

        private static readonly Dictionary<string, ClubData> clubs = new Dictionary<string, ClubData>();
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, int> RightItemHash = AccessTools.FieldRefAccess<VisEquipment, int>("m_currentRightItemHash");

        private static ClubData LoadClub(string name)
        {
            if (clubs.TryGetValue(name, out var club)) return club;
            clubs[name] = null;
            try
            {
                var mesh = Assets.LoadMesh(name);
                Color32[] Pixels(string file)
                {
                    // Readable (Assets.LoadTexture marks its textures unreadable), point-filtered like the body's.
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(t, File.ReadAllBytes(Path.Combine(Assets.Dir, file)), false)) throw new IOException("couldn't read " + file);
                    var p = t.GetPixels32(); Object.Destroy(t); return p;
                }
                var colour = Pixels(name + "_d.png"); var glow = Pixels(name + "_e.png");
                int size = Mathf.RoundToInt(Mathf.Sqrt(colour.Length));
                if (!mesh || size * size != colour.Length || glow.Length != colour.Length) throw new IOException("mesh or textures missing or not square");
                club = new ClubData { mesh = mesh, colour = colour, size = size, mask = new byte[glow.Length] };
                var glowPixels = new Color32[glow.Length];
                for (int i = 0; i < glow.Length; i++) { byte v = glow[i].r >= 128 ? (byte)255 : (byte)0; club.mask[i] = v; glowPixels[i] = new Color32(v, v, v, 255); }
                club.glowMap = Texture(name + "_glow", size, glowPixels);
                clubs[name] = club;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] club {name}: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, texture {size} px");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Champion] couldn't load the club {name}: {e.Message}; the game's own weapon stays."); }
            return club;
        }

        // Like the body's material: a copy of the creature's own, the crack cores painted and glowing in the element colour.
        private static Material ClubMaterial(ClubData club, Material source, Champions.Element element, string name)
        {
            if (club.materials.TryGetValue(element, out var made) && made) return made;
            var pixels = (Color32[])club.colour.Clone();
            var hue = Hues[(int)element];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (club.mask[i] != 255) continue;
                var p = pixels[i];
                pixels[i] = element == Champions.Element.Smoke
                    ? new Color32((byte)(p.r * SmokeCrack), (byte)(p.g * SmokeCrack), (byte)(p.b * SmokeCrack), 255)
                    : new Color32((byte)Mathf.Round(hue.r * CrackPaint * 255f), (byte)Mathf.Round(hue.g * CrackPaint * 255f), (byte)Mathf.Round(hue.b * CrackPaint * 255f), 255);
            }
            var m = new Material(source) { name = $"PotatoFighter_{name}_{Champions.ElementNames[(int)element]}" };
            m.SetTexture("_MainTex", Texture($"{name}_{Champions.ElementNames[(int)element]}", club.size, pixels));
            m.mainTextureScale = Vector2.one;
            m.mainTextureOffset = Vector2.zero;
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null);
            foreach (var p in new[] { "_Hue", "_Saturation", "_Value" }) if (m.HasProperty(p)) m.SetFloat(p, 0f);
            m.SetTexture("_EmissionMap", club.glowMap);
            m.SetColor("_EmissionColor", Glow(element, Bloom()));
            club.materials[element] = m;
            return m;
        }

        // Puts the club into the item in the right hand when that item is one of the club's (the log's two swings), and
        // keeps it at the champion's size: the item keeps world size 1 when attached, so its size depends on whether it
        // was attached before or after the champion grew; the club takes the creature's scale against its prefab's.
        // Between the two swings' items the club is moved, not made again, so its end look stays on it.
        private static void ArmClub(Worn worn)
        {
            if (!worn || worn.data == null || worn.data.kind.club == null || ChampionFx.Headless) return;
            var vis = worn.GetComponent<VisEquipment>();
            if (!vis) return;
            var item = RightItem(vis);
            var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(RightItemHash(vis)) : null;
            Transform parent = null;
            if (item && prefab && System.Array.IndexOf(worn.data.kind.clubItems, prefab.name) >= 0) parent = item.transform;
            worn.log.RemoveAll(r => !r);
            if (!parent)
            {
                if (worn.club) { Object.Destroy(worn.club); worn.club = null; }
                return;
            }
            bool moved = false;
            if (worn.club && worn.club.transform.parent != parent)
            {
                worn.club.transform.SetParent(parent, false);
                worn.club.transform.localPosition = Vector3.zero;
                worn.club.transform.localRotation = Quaternion.identity;
                moved = true;
            }
            if (!worn.club)
            {
                var club = LoadClub(worn.data.kind.club);
                if (club == null || !worn.source) return;
                var go = new GameObject("PotatoFighter_Club");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.AddComponent<MeshFilter>().sharedMesh = club.mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ClubMaterial(club, worn.source, worn.element, worn.data.kind.club);
                mr.shadowCastingMode = ShadowCastingMode.On;
                var end = new GameObject("PotatoFighter_ClubEnd").transform;
                end.SetParent(go.transform, false);
                end.localPosition = worn.data.kind.clubEnd;
                end.localRotation = Quaternion.identity;
                worn.clubEnd = end;
                worn.club = go;
                moved = true;
            }
            if (moved)
            {
                // The log's model goes off in each new item instance; the club takes the log's layer (the body's when
                // the hand holds no item, before any log was seen).
                if (item)
                    foreach (var r in item.GetComponentsInChildren<MeshRenderer>(true))
                        if (r && r.name == "log") { worn.clubLayer = r.gameObject.layer; if (r.enabled) { r.enabled = false; worn.log.Add(r); } }
                int layer = worn.clubLayer >= 0 ? worn.clubLayer : (worn.body ? worn.body.gameObject.layer : parent.gameObject.layer);
                worn.club.layer = layer;
                if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] club in the hand of {Utils.GetPrefabName(worn.gameObject)} ({(prefab ? prefab.name : "?")}): the log's model switched off ({worn.log.Count} renderer(s)), holder world scale {parent.lossyScale.x:0.###}");
            }
            // How much bigger the hand is than in the prefab: the champion's growth and anything else that scales the model.
            var own = ZNetScene.instance ? ZNetScene.instance.GetPrefab(Utils.GetPrefabName(worn.gameObject)) : null;
            var ownVis = own ? own.GetComponent<VisEquipment>() : null;
            float baseHand = ownVis && ownVis.m_rightHand ? ownVis.m_rightHand.lossyScale.x : 0f;
            float want = baseHand > 0f && vis.m_rightHand ? vis.m_rightHand.lossyScale.x / baseHand : 1f;
            float parentScale = worn.club.transform.parent.lossyScale.x;
            if (parentScale > 0f)
            {
                var scale = Vector3.one * (want / parentScale);
                if ((worn.club.transform.localScale - scale).sqrMagnitude > 1e-8f)
                {
                    worn.club.transform.localScale = scale;
                    if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] club of {Utils.GetPrefabName(worn.gameObject)} sized to x{want:0.###} of the log (its item at world scale {parentScale:0.###})");
                }
            }
        }

        // From Champions.Look every half second: the club's size follows the champion's growth.
        internal static void KeepClub(Character c)
        {
            var worn = c ? c.GetComponent<Worn>() : null;
            if (worn) ArmClub(worn);
        }

        [HarmonyPatch(typeof(VisEquipment), "SetRightHandEquipped")]
        internal static class ClubInHand
        {
            private static void Postfix(VisEquipment __instance, bool __result)
            {
                if (!__result) return;
                var worn = __instance.GetComponent<Worn>();
                if (worn) ArmClub(worn);
            }
        }

        // ------------------------------------------------------------------ always the club's attacks
        // A Troll picks one of its item sets (Unarmed, Unarmed, Log) by its ZDO seed in Humanoid.GiveDefaultItems, which
        // Humanoid.Start runs on every player's game. A champion Troll always gets the Log set (the club's swings): a
        // champion loaded again gets it in GiveDefaultItems; one made after Start (a few frames after spawning) has its
        // items taken off and given again, on every game where its look goes on (Champions.Look), so whichever game
        // owns it later has the set too. It never punches or throws (test-c13's rock throw was removed, see Kind).
        private static readonly Dictionary<string, Humanoid.ItemSet> clubSets = new Dictionary<string, Humanoid.ItemSet>();

        private static Humanoid.ItemSet ClubSet(Humanoid h)
        {
            if (!h || !Champions.Is(h) || !Files.TryGetValue(Utils.GetPrefabName(h.gameObject), out var file)) return null;
            if (!Kinds.TryGetValue(file, out var kind) || kind.logSet == null || h.m_randomSets == null) return null;
            string key = Utils.GetPrefabName(h.gameObject);
            if (clubSets.TryGetValue(key, out var made) && made != null) return made;
            foreach (var set in h.m_randomSets)
                if (set != null && set.m_name == kind.logSet) { made = set; break; }
            if (made == null) return null;
            clubSets[key] = made;
            return made;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.GiveDefaultItems))]
        internal static class AlwaysClubSet
        {
            private static void Prefix(Humanoid __instance, out Humanoid.ItemSet[] __state)
            {
                __state = null;
                var set = ClubSet(__instance);
                if (set == null) return;
                __state = __instance.m_randomSets;
                __instance.m_randomSets = new[] { set };   // the game's own pick, with one set to pick from
            }

            private static void Finalizer(Humanoid __instance, Humanoid.ItemSet[] __state)
            {
                if (__state != null) __instance.m_randomSets = __state;
            }
        }

        internal static void EnsureClubSet(Character c)
        {
            var h = c as Humanoid;
            var set = ClubSet(h);
            if (set == null) return;
            var inventory = h.GetInventory();
            var items = inventory.GetAllItems();
            if (items.Count == 0) return;   // Start hasn't given its items yet: AlwaysClubSet picks the set then
            // Done when it holds every item of the set.
            bool all = true;
            foreach (var p in set.m_items)
                if (p && !items.Exists(i => i.m_dropPrefab && i.m_dropPrefab.name == p.name)) { all = false; break; }
            if (all) return;
            var before = string.Join(", ", items.ConvertAll(i => i.m_dropPrefab ? i.m_dropPrefab.name : i.m_shared.m_name));
            h.UnequipAllItems();
            foreach (var i in new List<ItemDrop.ItemData>(items)) inventory.RemoveItem(i);
            h.GiveDefaultItems();
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] {Utils.GetPrefabName(c.gameObject)} given the {set.m_name} set: {before} -> {string.Join(", ", inventory.GetAllItems().ConvertAll(i => i.m_dropPrefab ? i.m_dropPrefab.name : i.m_shared.m_name))}");
        }

        // ------------------------------------------------------------------ the thrown stone
        // A champion with a new body throws its stones with its element on them. The owner's Projectile.Setup marks the
        // projectile's ZDO; every other player's game sees the mark when the projectile loads (Awake).
        private static readonly int ProjectileKey = "PotatoFighter_ChampionProjectile".GetStableHashCode();

        private static void Carry(Projectile p, Champions.Element element)
        {
            if (ChampionFx.Headless || !Plugin.ChampionEffects.Value || p.transform.Find("PotatoFighter_ThrownLook")) return;
            var template = Champions.Template(element);
            if (!template) return;
            var look = Object.Instantiate(template, p.transform.position, p.transform.rotation);
            look.name = "PotatoFighter_ThrownLook";
            look.transform.localScale = Vector3.one * ThrownLook;
            look.transform.SetParent(p.transform, true);
            if (Creatures.Diagnostics) Plugin.Log.LogInfo($"[Champion] thrown {Utils.GetPrefabName(p.gameObject)} carries {Champions.ElementNames[(int)element]}");
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        internal static class Thrown
        {
            private static void Postfix(Projectile __instance, Character owner)
            {
                if (!Creatures.On || !owner || !Has(owner)) return;
                var element = Champions.Get(owner);
                if (element == Champions.Element.None) return;
                var view = __instance.GetComponent<ZNetView>();
                if (view && view.IsValid()) view.GetZDO().Set(ProjectileKey, (int)element);
                Carry(__instance, element);
            }
        }

        [HarmonyPatch(typeof(Projectile), "Awake")]
        internal static class ThrownLoaded
        {
            private static void Postfix(Projectile __instance)
            {
                if (!Creatures.On) return;
                var view = __instance.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) return;
                var element = (Champions.Element)view.GetZDO().GetInt(ProjectileKey);
                if (element != Champions.Element.None) Carry(__instance, element);   // a new one on its owner: Thrown does it
            }
        }
}
}
