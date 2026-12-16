using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 110. Ground cover: grass, flowers, ferns, reeds, dune grass, moss, pebbles and mushrooms, placed from the terrain
    /// splat maps and the region map and baked into chunk meshes of 18 m. Every chunk is a normal object under
    /// Island/Ground Detail/(region); GrassField on "Ground Detail" hides and thins them by distance.
    /// All plants share one material (DetailGrass) and one atlas packed here from the single card textures.
    /// The placement itself is in GroundDetailBaker below. It is deterministic, and the bake is skipped when nothing it
    /// depends on has changed, so both scenes share the same mesh assets.
    /// </summary>
    public class DetailPart : IScenePart
    {
        public int Order { get { return 110; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string MeshDir = SceneContext.Root + "/Models/GroundDetail";
        const string TextureDir = SceneContext.TexturesDir + "/Detail";
        const string AtlasPath = TextureDir + "/ground_detail_atlas.png";
        const string GroundMapPath = TextureDir + "/ground_colour.png";
        const string SurfaceDir = SceneContext.TexturesDir + "/Surface";
        const string SplatAPath = SceneContext.TexturesDir + "/Terrain/splat_a.png";
        const string SplatBPath = SceneContext.TexturesDir + "/Terrain/splat_b.png";
        const string ShaderPath = SceneContext.Root + "/Shaders/PG_Grass.shader";

        // Same order as the channels of splat_a (RGBA) followed by splat_b (RGBA).
        static readonly string[] SurfaceNames = { "grass", "forest_floor", "dirt", "mud", "cliff_rock", "heath", "sand", "cobble" };
        // Same order as GroundDetailBaker.Cell; the last cell is plain white for modelled things (pebbles, mushrooms).
        static readonly string[] CardNames = { "grass_tuft", "flower_white", "flower_yellow", "flower_violet", "fern", "reed", "leaf_cluster" };

        public void Build(SceneContext ctx)
        {
            if (ctx.island == null) return;
            SceneContext.EnsureFolder(MeshDir);
            SceneContext.EnsureFolder(TextureDir);
            RemoveOldOutput();

            var input = new GroundDetailBaker.Input();
            input.cells = BuildAtlas();
            LoadSplats(input);
            input.surface = SurfaceColours();
            BuildGroundMap(input);
            input.blockers = CollectBlockers(ctx.island);
            input.ground = GroundSampler(ctx.island);

            Material material = BuildMaterial();
            string hash = InputHash(input);
            GrassMeshSet[] sets = LoadSets(hash);
            if (sets == null)
            {
                sets = SaveSets(GroundDetailBaker.Bake(input), hash);
            }
            Place(ctx, sets, material);
        }

        // ------------------------------------------------ scene objects ------------------------------------------------

        static void Place(SceneContext ctx, GrassMeshSet[] sets, Material material)
        {
            Transform group = ctx.Group(ctx.island.transform, "Ground Detail");
            var renderers = new List<MeshRenderer>();
            var centres = new List<Vector3>();
            var radii = new List<float>();
            var mats = new[] { material, material, material };
            long vertices = 0;
            for (int s = 0; s < sets.Length; s++)
            {
                Transform folder = ctx.Group(group, RegionMap.DisplayName((Region)s) + " Plants");
                for (int i = 0; i < sets[s].meshes.Length; i++)
                {
                    Mesh mesh = sets[s].meshes[i];
                    GameObject go = ctx.Create(mesh.name, folder);
                    go.transform.position = sets[s].centres[i];
                    go.transform.localScale = Vector3.one * sets[s].scales[i];   // the mesh is stored in a -1..1 box
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = true;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                    renderers.Add(r);
                    centres.Add(sets[s].centres[i]);
                    radii.Add(sets[s].radii[i]);
                    vertices += mesh.vertexCount;
                }
            }
            var field = group.GetComponent<GrassField>();
            if (field == null) field = group.gameObject.AddComponent<GrassField>();
            field.material = material;
            field.chunks = renderers.ToArray();
            field.centres = centres.ToArray();
            field.radii = radii.ToArray();
            Debug.Log("[PG] Ground detail: " + renderers.Count + " chunks, " + vertices + " vertices (" + ctx.kind + ").");
        }

        static Material BuildMaterial()
        {
            string path = SceneContext.MaterialsDir + "/DetailGrass.mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) throw new FileNotFoundException("PG/Grass shader not found at " + ShaderPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath));
            mat.SetTexture("_GroundMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GroundMapPath));
            mat.SetVector("_GroundRect", new Vector4(-GroundDetailBaker.MapHalf, -GroundDetailBaker.MapHalf, 0.5f / GroundDetailBaker.MapHalf, 0f));
            mat.SetColor("_BaseColor", Color.white);
            mat.enableInstancing = true;
            // Drawing the whole field a second time for depth effects is not worth it (see the shader).
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.SetShaderPassEnabled("DepthNormals", false);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------ mesh assets ------------------------------------------------

        static string SetPath(int region) { return MeshDir + "/GroundDetail_" + (Region)region + ".asset"; }

        /// <summary>The saved meshes, or null when they are missing or were baked from something else.</summary>
        static GrassMeshSet[] LoadSets(string hash)
        {
            var sets = new GrassMeshSet[RegionMap.RegionCount];
            for (int i = 0; i < sets.Length; i++)
            {
                sets[i] = AssetDatabase.LoadAssetAtPath<GrassMeshSet>(SetPath(i));
                if (sets[i] == null || sets[i].inputHash != hash || sets[i].meshes == null || sets[i].meshes.Length == 0) return null;
                for (int m = 0; m < sets[i].meshes.Length; m++) if (sets[i].meshes[m] == null) return null;
            }
            return sets;
        }

        static GrassMeshSet[] SaveSets(List<GroundDetailBaker.Chunk> chunks, string hash)
        {
            // The meshes are binary data in .asset files, which the project's .gitattributes treats as text (line ending
            // conversion would corrupt them). This file switches that off for this folder only.
            string attributes = MeshDir + "/.gitattributes";
            if (!File.Exists(attributes)) File.WriteAllText(attributes, "*.asset binary\n");

            var sets = new GrassMeshSet[RegionMap.RegionCount];
            for (int region = 0; region < sets.Length; region++)
            {
                string path = SetPath(region);
                var set = SceneContext.LoadOrCreate<GrassMeshSet>(path);
                // Reuse the mesh objects that are already in the file, so scenes that point at them stay connected.
                var old = new Dictionary<string, Mesh>();
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    var m = o as Mesh;
                    if (m != null) old[m.name] = m;
                }
                var meshes = new List<Mesh>();
                var centres = new List<Vector3>();
                var scales = new List<float>();
                var radii = new List<float>();
                foreach (GroundDetailBaker.Chunk c in chunks)
                {
                    if ((int)c.region != region) continue;
                    Mesh fresh = ToMesh(c);
                    Mesh saved;
                    if (old.TryGetValue(c.name, out saved))
                    {
                        EditorUtility.CopySerialized(fresh, saved);
                        saved.name = c.name;
                        Object.DestroyImmediate(fresh);
                        old.Remove(c.name);
                    }
                    else
                    {
                        saved = fresh;
                        AssetDatabase.AddObjectToAsset(saved, set);
                    }
                    EditorUtility.SetDirty(saved);
                    meshes.Add(saved);
                    centres.Add(c.centre);
                    scales.Add(c.scale);
                    radii.Add(c.radius);
                }
                foreach (Mesh unused in old.Values) Object.DestroyImmediate(unused, true);
                set.meshes = meshes.ToArray();
                set.centres = centres.ToArray();
                set.scales = scales.ToArray();
                set.radii = radii.ToArray();
                set.inputHash = hash;
                EditorUtility.SetDirty(set);
                sets[region] = set;
            }
            AssetDatabase.SaveAssets();
            return sets;
        }

        static Mesh ToMesh(GroundDetailBaker.Chunk c)
        {
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds;
            var mesh = new Mesh { name = c.name };
            mesh.SetVertexBufferParams(c.vertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2));
            mesh.SetVertexBufferData(c.vertices, 0, 0, c.vertices.Length, 0, quiet);

            int total = 0;
            for (int i = 0; i < c.indices.Length; i++) total += c.indices[i].Length;
            mesh.SetIndexBufferParams(total, IndexFormat.UInt16);
            mesh.subMeshCount = c.indices.Length;
            var bounds = new Bounds(Vector3.zero, c.halfSize * 2f);
            int start = 0;
            for (int i = 0; i < c.indices.Length; i++)
            {
                mesh.SetIndexBufferData(c.indices[i], 0, start, c.indices[i].Length, quiet);
                mesh.SetSubMesh(i, new SubMeshDescriptor(start, c.indices[i].Length) { bounds = bounds, firstVertex = 0, vertexCount = c.vertices.Length }, quiet);
                start += c.indices[i].Length;
            }
            mesh.bounds = bounds;

            // Nothing reads the vertices back, so do not keep a second copy in main memory at runtime.
            var so = new SerializedObject(mesh);
            SerializedProperty readable = so.FindProperty("m_IsReadable");
            if (readable != null) { readable.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            return mesh;
        }

        /// <summary>Meshes and materials made by the first version of this part.</summary>
        static void RemoveOldOutput()
        {
            for (int i = 0; i < RegionMap.RegionCount; i++)
            {
                string region = ((Region)i).ToString();
                AssetDatabase.DeleteAsset(SceneContext.Root + "/Models/Detail_" + region + ".asset");
                AssetDatabase.DeleteAsset(SceneContext.MaterialsDir + "/DetailGrass_" + region + ".mat");
                AssetDatabase.DeleteAsset(SceneContext.MaterialsDir + "/DetailFlower_" + region + ".mat");
            }
            AssetDatabase.DeleteAsset(SceneContext.MaterialsDir + "/DetailRock.mat");
        }

        // ------------------------------------------------ bake input ------------------------------------------------

        static string InputHash(GroundDetailBaker.Input input)
        {
            var h = new Hash128();
            h.Append(GroundDetailBaker.Version);
            h.Append(Marshal.SizeOf(typeof(GroundDetailBaker.Vertex)));
            foreach (GroundDetailBaker.Blocker b in input.blockers)
            {
                h.Append(b.x); h.Append(b.z); h.Append(b.dirX); h.Append(b.dirZ); h.Append(b.halfA); h.Append(b.halfB); h.Append(b.round ? 1 : 0);
            }
            foreach (GroundDetailBaker.CellInfo c in input.cells)
            {
                h.Append(c.available ? 1 : 0); h.Append(c.u0); h.Append(c.v0); h.Append(c.u1); h.Append(c.v1); h.Append(c.average.x); h.Append(c.average.y); h.Append(c.average.z);
            }
            foreach (Vector3 s in input.surface) { h.Append(s.x); h.Append(s.y); h.Append(s.z); }
            if (input.splat != null) for (int i = 0; i < input.splat.Length; i += 97) h.Append((int)input.splat[i]);
            // The terrain itself: a coarse grid of heights is enough to notice any change worth re-planting for.
            for (float x = -156f; x <= 156f; x += 6f)
                for (float z = -156f; z <= 156f; z += 6f)
                {
                    Vector3 n;
                    h.Append(Mathf.Round(input.ground(x, z, out n) * 100f));
                }
            return h.ToString();
        }

        /// <summary>Exact height and slope from the terrain collider, with the height field as a fallback.</summary>
        static GroundDetailBaker.GroundFunc GroundSampler(GameObject island)
        {
            Collider terrain = null;
            foreach (MapObject o in island.GetComponentsInChildren<MapObject>(true))
                if (o.kind == MapObjectKind.Terrain) terrain = o.GetComponent<Collider>();
            return delegate (float x, float z, out Vector3 normal)
            {
                RaycastHit hit;
                if (terrain != null && terrain.Raycast(new Ray(new Vector3(x, 200f, z), Vector3.down), out hit, 400f))
                {
                    normal = hit.normal;
                    return hit.point.y;
                }
                const float e = 0.7f;
                float y = RegionMap.GroundHeight(x, z);
                normal = new Vector3(RegionMap.GroundHeight(x - e, z) - RegionMap.GroundHeight(x + e, z), 2f * e,
                    RegionMap.GroundHeight(x, z - e) - RegionMap.GroundHeight(x, z + e)).normalized;
                return y;
            };
        }

        /// <summary>Footprints of everything that stands on the island.</summary>
        static GroundDetailBaker.Blocker[] CollectBlockers(GameObject island)
        {
            var list = new List<GroundDetailBaker.Blocker>();
            foreach (MeshRenderer r in island.GetComponentsInChildren<MeshRenderer>(true))
            {
                var o = r.GetComponentInParent<MapObject>(true);
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                if (o != null && o.gameObject != r.gameObject && o.GetComponent<MeshRenderer>() != null) continue;   // beacon beams and other extras
                Vector3 size = r.bounds.size;
                if (o == null)
                {
                    // Decoration without a tag (bushes, fences, crates ...): keep the middle of its footprint clear.
                    if (size.x > 40f || size.z > 40f) continue;
                    list.Add(GroundDetailBaker.Blocker.Circle(r.bounds.center.x, r.bounds.center.z, Mathf.Min(size.x, size.z) * 0.3f));
                    continue;
                }
                Vector3 p = o.transform.position;
                switch (o.kind)
                {
                    case MapObjectKind.Terrain: case MapObjectKind.Sea: case MapObjectKind.PotionPool:
                    case MapObjectKind.Giant: case MapObjectKind.LilyPad:
                        continue;
                    case MapObjectKind.Tree: case MapObjectKind.Pine: case MapObjectKind.DeadTree:
                        list.Add(GroundDetailBaker.Blocker.Circle(p.x, p.z, 0.42f * Mathf.Max(0.5f, o.transform.lossyScale.x)));
                        continue;
                    case MapObjectKind.Boulder:
                        list.Add(GroundDetailBaker.Blocker.Circle(r.bounds.center.x, r.bounds.center.z, Mathf.Min(size.x, size.z) * 0.42f));
                        continue;
                    case MapObjectKind.StoneCircle:
                        list.Add(GroundDetailBaker.Blocker.Circle(r.bounds.center.x, r.bounds.center.z, Mathf.Max(size.x, size.z) * 0.5f + 0.1f));
                        continue;
                    default:
                        list.Add(BoxBlocker(r.transform, filter.sharedMesh.bounds, 0.12f));
                        continue;
                }
            }
            return list.ToArray();
        }

        /// <summary>The mesh bounds seen from above, as a rectangle turned with the object.</summary>
        static GroundDetailBaker.Blocker BoxBlocker(Transform t, Bounds b, float pad)
        {
            // Whichever local axis lies flattest gives the direction of the rectangle (imports may have turned axes).
            Vector3 right = t.right, forward = t.forward;
            Vector3 axis = Mathf.Abs(right.y) <= Mathf.Abs(forward.y) ? right : forward;
            var dir = new Vector2(axis.x, axis.z).normalized;
            float aMin = float.MaxValue, aMax = float.MinValue, bMin = float.MaxValue, bMax = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                float a = corner.x * dir.x + corner.z * dir.y, c = -corner.x * dir.y + corner.z * dir.x;
                aMin = Mathf.Min(aMin, a); aMax = Mathf.Max(aMax, a);
                bMin = Mathf.Min(bMin, c); bMax = Mathf.Max(bMax, c);
            }
            float ma = (aMin + aMax) * 0.5f, mb = (bMin + bMax) * 0.5f;
            return new GroundDetailBaker.Blocker
            {
                x = ma * dir.x - mb * dir.y, z = ma * dir.y + mb * dir.x, dirX = dir.x, dirZ = dir.y,
                halfA = (aMax - aMin) * 0.5f + pad, halfB = (bMax - bMin) * 0.5f + pad,
            };
        }

        static void LoadSplats(GroundDetailBaker.Input input)
        {
            int na, nb;
            Color32[] a = ReadPng(SplatAPath, out na, out _), b = ReadPng(SplatBPath, out nb, out _);
            if (a == null || b == null || na != nb)
            {
                Debug.LogWarning("[PG] Ground detail: splat maps missing, placing plants by region only.");
                return;
            }
            var all = new byte[a.Length * 8];
            for (int i = 0; i < a.Length; i++)
            {
                int k = i * 8;
                all[k] = a[i].r; all[k + 1] = a[i].g; all[k + 2] = a[i].b; all[k + 3] = a[i].a;
                all[k + 4] = b[i].r; all[k + 5] = b[i].g; all[k + 6] = b[i].b; all[k + 7] = b[i].a;
            }
            input.splat = all;
            input.splatSize = na;
        }

        /// <summary>Average linear colour of each terrain surface texture.</summary>
        static Vector3[] SurfaceColours()
        {
            var result = new Vector3[SurfaceNames.Length];
            for (int i = 0; i < result.Length; i++)
            {
                Color32[] px = ReadPng(SurfaceDir + "/" + SurfaceNames[i] + "_albedo.png", out _, out _);
                if (px == null) { result[i] = GroundDetailBaker.FallbackSurface[i]; continue; }
                Vector3 sum = Vector3.zero;
                int count = 0;
                for (int p = 0; p < px.Length; p += 61) { sum += Linear(px[p]); count++; }
                result[i] = sum / count;
            }
            return result;
        }

        static Vector3 Linear(Color32 c)
        {
            return new Vector3(GroundDetailBaker.ToLinear(c.r / 255f), GroundDetailBaker.ToLinear(c.g / 255f), GroundDetailBaker.ToLinear(c.b / 255f));
        }

        /// <summary>Pixels of a PNG read straight from disk (import settings do not matter), bottom row first. Null if missing.</summary>
        static Color32[] ReadPng(string path, out int width, out int height)
        {
            width = height = 0;
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path))) return null;
                width = tex.width;
                height = tex.height;
                return tex.GetPixels32();
            }
            finally { Object.DestroyImmediate(tex); }
        }

        // ------------------------------------------------ textures ------------------------------------------------

        /// <summary>
        /// Packs the plant cards into one 4 x 2 atlas (the eighth cell is plain white) and measures where the painted part of
        /// each card is and its average colour.
        /// </summary>
        static GroundDetailBaker.CellInfo[] BuildAtlas()
        {
            const int cell = 512, columns = 4, rows = 2, border = 6;
            int w = cell * columns, h = cell * rows;
            var atlas = new Color32[w * h];
            for (int i = 0; i < atlas.Length; i++) atlas[i] = new Color32(90, 110, 50, 0);
            var info = new GroundDetailBaker.CellInfo[columns * rows];

            for (int c = 0; c < info.Length; c++)
            {
                int ox = (c % columns) * cell, oy = (c / columns) * cell;
                if (c >= CardNames.Length)
                {
                    for (int y = 0; y < cell; y++)
                        for (int x = 0; x < cell; x++) atlas[(oy + y) * w + ox + x] = new Color32(255, 255, 255, 255);
                    info[c] = new GroundDetailBaker.CellInfo
                    {
                        available = true, average = Vector3.one, aspect = 1f,
                        u0 = (ox + cell * 0.4f) / w, u1 = (ox + cell * 0.6f) / w, v0 = (oy + cell * 0.4f) / h, v1 = (oy + cell * 0.6f) / h,
                    };
                    continue;
                }
                int sw, sh;
                Color32[] src = ReadPng(SurfaceDir + "/" + CardNames[c] + ".png", out sw, out sh);
                if (src == null) continue;

                // Box filter down to the cell, leaving a clear border so mip levels do not bleed into the neighbours.
                int inner = cell - border * 2;
                int minX = cell, minY = cell, maxX = -1, maxY = -1;
                Vector3 sum = Vector3.zero;
                float weight = 0f;
                for (int y = 0; y < cell; y++)
                    for (int x = 0; x < cell; x++)
                    {
                        Color32 p = Box(src, sw, sh, (x - border) / (float)inner, (y - border) / (float)inner, 1f / inner);
                        if (x < border || y < border || x >= cell - border || y >= cell - border) p.a = 0;
                        atlas[(oy + y) * w + ox + x] = p;
                        if (p.a < 100) continue;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                        sum += Linear(p);
                        weight += 1f;
                    }
                if (weight < 50f) continue;
                info[c] = new GroundDetailBaker.CellInfo
                {
                    available = true, average = sum / weight, aspect = (maxX - minX + 1f) / (maxY - minY + 1f),
                    u0 = (ox + minX) / (float)w, u1 = (ox + maxX + 1f) / w, v0 = (oy + minY) / (float)h, v1 = (oy + maxY + 1f) / h,
                };
            }
            WritePng(AtlasPath, atlas, w, h, true);
            return info;
        }

        static Color32 Box(Color32[] src, int sw, int sh, float u, float v, float step)
        {
            int x0 = Mathf.Clamp((int)(u * sw), 0, sw - 1), x1 = Mathf.Clamp((int)((u + step) * sw) - 1, x0, sw - 1);
            int y0 = Mathf.Clamp((int)(v * sh), 0, sh - 1), y1 = Mathf.Clamp((int)((v + step) * sh) - 1, y0, sh - 1);
            int r = 0, g = 0, b = 0, a = 0, n = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Color32 p = src[y * sw + x];
                    r += p.r; g += p.g; b += p.b; a += p.a; n++;
                }
            return new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
        }

        /// <summary>Top-down map of the average terrain colour. The grass shader fades the foot of every plant into it.</summary>
        static void BuildGroundMap(GroundDetailBaker.Input input)
        {
            const int n = 512;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float wx = ((x + 0.5f) / n * 2f - 1f) * GroundDetailBaker.MapHalf, wz = ((y + 0.5f) / n * 2f - 1f) * GroundDetailBaker.MapHalf;
                    Vector3 c = GroundDetailBaker.GroundColour(input, wx, wz);
                    px[y * n + x] = new Color32(Byte(GroundDetailBaker.ToGamma(c.x)), Byte(GroundDetailBaker.ToGamma(c.y)), Byte(GroundDetailBaker.ToGamma(c.z)), 255);
                }
            WritePng(GroundMapPath, px, n, n, false);
        }

        static byte Byte(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }

        static void WritePng(string path, Color32[] pixels, int w, int h, bool mips)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            bool same = false;
            if (File.Exists(path))
            {
                byte[] before = File.ReadAllBytes(path);
                same = before.Length == png.Length && before.AsSpan().SequenceEqual(png);
            }
            if (!same) File.WriteAllBytes(path, png);
            if (!same || AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti.mipmapEnabled == mips && ti.wrapMode == TextureWrapMode.Clamp && ti.sRGBTexture && ti.maxTextureSize == 2048) return;
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = mips;
            ti.mipMapsPreserveCoverage = mips;
            ti.alphaTestReferenceValue = 0.4f;
            ti.alphaIsTransparency = false;         // the colours under the clear parts are already filled in
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.anisoLevel = mips ? 2 : 0;
            ti.maxTextureSize = 2048;
            ti.textureCompression = mips ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }
    }
}

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Decides where every plant of the ground cover goes and builds the chunk meshes as plain arrays. No editor or scene
    /// access in here: everything it needs comes in through Input, and the same input always gives the same result.
    /// </summary>
    public static class GroundDetailBaker
    {
        /// <summary>Part of the bake fingerprint: raise it when the placement rules change.</summary>
        public const int Version = 1;
        public const float MapHalf = 170f;          // the splat maps cover -170..170
        public const float ChunkSize = 18f;
        const float HeightRange = 4f;               // the shader multiplies the stored height by this

        public enum Cell { Grass, FlowerWhite, FlowerYellow, FlowerViolet, Fern, Reed, Leaves, Solid }

        /// <summary>Matches the vertex layout in DetailPart.ToMesh and the Attributes struct of PG_Grass (20 bytes).</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct Vertex
        {
            public short px, py, pz, height;
            public sbyte nx, ny, nz, tip;
            public byte r, g, b, order;
            public ushort u, v;
        }

        /// <summary>Height and normal of the terrain at a position.</summary>
        public delegate float GroundFunc(float x, float z, out Vector3 normal);

        public struct CellInfo
        {
            public bool available;
            public float u0, v0, u1, v1;        // painted part of the card in the atlas
            public float aspect;                // its width / height
            public Vector3 average;             // linear colour
        }

        public struct Blocker
        {
            public float x, z, dirX, dirZ, halfA, halfB;
            public bool round;                  // halfA = radius

            public static Blocker Circle(float x, float z, float radius) { return new Blocker { x = x, z = z, halfA = radius, halfB = radius, dirX = 1f, round = true }; }

            /// <summary>Distance outside the footprint, negative inside.</summary>
            public float Distance(float px, float pz)
            {
                float dx = px - x, dz = pz - z;
                if (round) return Mathf.Sqrt(dx * dx + dz * dz) - halfA;
                float a = Mathf.Abs(dx * dirX + dz * dirZ) - halfA, b = Mathf.Abs(-dx * dirZ + dz * dirX) - halfB;
                if (a <= 0f || b <= 0f) return Mathf.Max(a, b);
                return Mathf.Sqrt(a * a + b * b);
            }
        }

        public class Input
        {
            public GroundFunc ground;
            public byte[] splat;                // 8 weights per pixel, bottom row first; null = regions only
            public int splatSize;
            public Vector3[] surface;           // linear colour of the eight terrain surfaces
            public CellInfo[] cells;
            public Blocker[] blockers;
        }

        public class Chunk
        {
            public string name;
            public Region region;
            public Vector3 centre;
            public float scale, radius;
            public Vector3 halfSize;            // in mesh units (-1..1), with room for the wind
            public Vertex[] vertices;
            public ushort[][] indices;          // one array per thinning third
        }

        // Splat channel numbers.
        const int Grass = 0, ForestFloor = 1, Dirt = 2, Mud = 3, Rock = 4, Heath = 5, Sand = 6, Cobble = 7;

        public static readonly Vector3[] FallbackSurface =
        {
            new Vector3(0.17f, 0.30f, 0.06f), new Vector3(0.16f, 0.12f, 0.045f), new Vector3(0.35f, 0.24f, 0.11f), new Vector3(0.13f, 0.09f, 0.05f),
            new Vector3(0.28f, 0.23f, 0.17f), new Vector3(0.25f, 0.26f, 0.07f), new Vector3(0.64f, 0.50f, 0.27f), new Vector3(0.29f, 0.25f, 0.17f),
        };

        public static float ToLinear(float c) { return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f); }
        public static float ToGamma(float c) { return c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f; }
        static Vector3 Rgb(int r, int g, int b) { return new Vector3(ToLinear(r / 255f), ToLinear(g / 255f), ToLinear(b / 255f)); }

        // ------------------------------------------------ palette ------------------------------------------------
        // Colours of the upper half of the grass, two per region (RegionMap order) so each field drifts between them.
        static readonly Vector3[] TipA = { Rgb(142, 178, 62), Rgb(168, 172, 84), Rgb(122, 140, 62), Rgb(206, 178, 98), Rgb(96, 144, 56) };
        static readonly Vector3[] TipB = { Rgb(104, 160, 66), Rgb(132, 152, 84), Rgb(98, 128, 72), Rgb(174, 168, 88), Rgb(70, 122, 58) };
        static readonly Vector3 DuneTip = Rgb(186, 186, 108);
        static readonly Vector3[] Stones = { Rgb(150, 144, 132), Rgb(128, 122, 118), Rgb(166, 150, 124), Rgb(120, 126, 134) };
        static readonly Vector3 Moss = Rgb(112, 142, 54);

        // ------------------------------------------------ deterministic noise ------------------------------------------------

        struct Rng
        {
            uint s;
            public Rng(int x, int z, int salt)
            {
                unchecked
                {
                    uint h = (uint)x * 374761393u + (uint)z * 668265263u + (uint)salt * 2246822519u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    s = (h ^ (h >> 16)) | 1u;
                }
                Next(); Next();
            }
            public float Next()
            {
                unchecked { s ^= s << 13; s ^= s >> 17; s ^= s << 5; }
                return (s >> 8) * (1f / 16777216f);
            }
            public float Range(float a, float b) { return a + (b - a) * Next(); }
            public bool Chance(float p) { return Next() < p; }
        }

        static float Lattice(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)z * 668265263u + (uint)salt * 3266489917u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffffu) * (1f / 16777215f);
            }
        }

        /// <summary>Smooth noise 0..1 with features of the given size in metres.</summary>
        static float Noise(float x, float z, float size, int salt)
        {
            x = x / size + 1000f; z = z / size + 1000f;
            int ix = (int)x, iz = (int)z;
            float fx = x - ix, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Mathf.Lerp(Lattice(ix, iz, salt), Lattice(ix + 1, iz, salt), fx);
            float b = Mathf.Lerp(Lattice(ix, iz + 1, salt), Lattice(ix + 1, iz + 1, salt), fx);
            return Mathf.Lerp(a, b, fz);
        }

        static float Step01(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------ the ground ------------------------------------------------

        static readonly float[] regionScratch = new float[RegionMap.RegionCount];

        static void Splat(Input input, float x, float z, float[] w)
        {
            if (input.splat != null)
            {
                int n = input.splatSize;
                float fx = Mathf.Clamp((x + MapHalf) / (2f * MapHalf) * n - 0.5f, 0f, n - 1.001f);
                float fz = Mathf.Clamp((z + MapHalf) / (2f * MapHalf) * n - 0.5f, 0f, n - 1.001f);
                int ix = (int)fx, iz = (int)fz;
                float tx = fx - ix, tz = fz - iz;
                int i = (iz * n + ix) * 8, j = i + n * 8;
                for (int c = 0; c < 8; c++)
                    w[c] = Mathf.Lerp(Mathf.Lerp(input.splat[i + c], input.splat[i + 8 + c], tx), Mathf.Lerp(input.splat[j + c], input.splat[j + 8 + c], tx), tz) / 255f;
                return;
            }
            RegionMap.Weights(x, z, regionScratch);
            float r = RegionMap.Radius(x, z);
            float beach = Step01(148f, 152f, r), road = 1f - Step01(30f, 32f, r);
            float land = (1f - beach) * (1f - road);
            for (int c = 0; c < 8; c++) w[c] = 0f;
            w[Grass] = regionScratch[(int)Region.Village] * land;
            w[ForestFloor] = regionScratch[(int)Region.Forest] * land;
            w[Dirt] = regionScratch[(int)Region.Ruins] * land;
            w[Mud] = regionScratch[(int)Region.Swamp] * land;
            w[Heath] = regionScratch[(int)Region.Cliffs] * land;
            w[Sand] = beach;
            w[Cobble] = road;
        }

        static readonly float[] colourScratch = new float[8];

        /// <summary>Average linear colour of the terrain at a position.</summary>
        public static Vector3 GroundColour(Input input, float x, float z)
        {
            Splat(input, x, z, colourScratch);
            Vector3 c = Vector3.zero;
            for (int i = 0; i < 8; i++) c += input.surface[i] * colourScratch[i];
            return c;
        }

        /// <summary>What can grow at one spot. Every number is a share 0..1 of the fullest growth.</summary>
        struct Site
        {
            public Vector3 p, n;
            public float radius, flat;          // flat: 1 = level ground, 0 = too steep to grow on
            public float meadow;                // grass texture outside the ruins
            public float forest, heath, dry, marsh, dune;
            public float path;                  // dirt or cobble that somebody walks on
            public float clear;                 // 0 next to a building, 1 from half a metre away
            public float village, cliffs, swamp, ruins, woods;      // region weights
            public Vector3 tip;                 // linear colour of the grass tips here
        }

        class Worker
        {
            readonly Input input;
            readonly float[] w = new float[8], rw = new float[RegionMap.RegionCount];
            readonly List<Blocker> near = new List<Blocker>();

            public readonly List<Vector3> pos = new List<Vector3>(16384);
            public readonly List<Vertex> vert = new List<Vertex>(16384);       // everything but the position
            public readonly List<ushort>[] tris = { new List<ushort>(16384), new List<ushort>(16384), new List<ushort>(16384) };

            public Worker(Input input) { this.input = input; }

            public void Begin(float x0, float z0)
            {
                pos.Clear(); vert.Clear();
                for (int i = 0; i < tris.Length; i++) tris[i].Clear();
                near.Clear();
                float cx = x0 + ChunkSize * 0.5f, cz = z0 + ChunkSize * 0.5f;
                for (int i = 0; i < input.blockers.Length; i++)
                    if (input.blockers[i].Distance(cx, cz) < ChunkSize * 0.75f + 1.5f) near.Add(input.blockers[i]);
            }

            /// <summary>Reads the ground at a spot. False when nothing at all can grow there.</summary>
            public bool Look(float x, float z, out Site s)
            {
                s = default(Site);
                s.radius = RegionMap.Radius(x, z);
                if (s.radius < RegionMap.RoadOuter - 0.3f || s.radius > 159f) return false;
                s.clear = 1f;
                for (int i = 0; i < near.Count; i++)
                {
                    float d = near[i].Distance(x, z);
                    if (d <= 0f) return false;
                    if (d < 0.5f) s.clear = Mathf.Min(s.clear, 0.35f + d * 1.3f);
                }

                Splat(input, x, z, w);
                RegionMap.Weights(x, z, rw);
                s.village = rw[0]; s.cliffs = rw[1]; s.swamp = rw[2]; s.ruins = rw[3]; s.woods = rw[4];
                float beach = Step01(146f, 151f, s.radius);
                s.meadow = w[Grass];
                s.forest = w[ForestFloor];
                s.heath = w[Heath];
                s.dry = w[Dirt] * s.ruins;
                s.path = w[Cobble] + w[Dirt] * (1f - s.ruins);
                s.marsh = (w[Mud] + w[Sand] * (1f - beach)) * Mathf.Max(s.swamp, w[Mud]);
                s.dune = w[Sand] * beach;
                if (s.meadow + s.forest + s.heath + s.dry + s.marsh + s.dune + s.path < 0.15f) return false;

                Vector3 n;
                float y = input.ground(x, z, out n);
                if (y < -0.75f) return false;
                s.p = new Vector3(x, y, z);
                s.n = n;
                s.flat = Step01(0.74f, 0.90f, n.y);
                if (s.flat <= 0.02f) return false;

                // Two greens per region drifting into each other over 12 m, mixed over the region borders.
                float drift = Noise(x, z, 12f, 5) * 0.7f + Noise(x, z, 4f, 6) * 0.3f;
                drift = Step01(0.25f, 0.75f, drift);
                Vector3 tip = Vector3.zero;
                for (int i = 0; i < rw.Length; i++) tip += Vector3.Lerp(TipA[i], TipB[i], drift) * rw[i];
                // The ruins have greener spots where the splat map has grass.
                tip = Vector3.Lerp(tip, Vector3.Lerp(TipA[0], TipA[3], 0.45f), s.ruins * s.meadow * 0.8f);
                tip = Vector3.Lerp(tip, DuneTip, s.dune);
                Vector3 ground = Vector3.zero;
                for (int i = 0; i < 8; i++) ground += input.surface[i] * w[i];
                s.tip = Vector3.Lerp(tip, ground * 1.25f, 0.18f);
                return true;
            }

            // ------------------------------------------------ geometry ------------------------------------------------

            void Add(Vector3 p, float height, Vector3 n, float tip, Vector3 tint, float order, float u, float v)
            {
                pos.Add(p);
                vert.Add(new Vertex
                {
                    height = S16(height / HeightRange),
                    nx = S8(n.x), ny = S8(n.y), nz = S8(n.z), tip = S8(tip),
                    r = U8(ToGamma(Mathf.Clamp01(tint.x * 0.5f))), g = U8(ToGamma(Mathf.Clamp01(tint.y * 0.5f))), b = U8(ToGamma(Mathf.Clamp01(tint.z * 0.5f))),
                    order = U8(order),
                    u = U16(u), v = U16(v),
                });
            }

            List<ushort> Triangles(float order) { return tris[order < GrassField.FirstThird ? 0 : order < GrassField.SecondThird ? 1 : 2]; }

            /// <summary>One textured card standing on the ground, leaning by tilt (radians) and curling over by bend.</summary>
            void Card(ref Rng rng, ref Site s, Vector3 root, float yaw, float tilt, float bend, float width, float height, Cell cell,
                Vector3 colour, float order, float sink = 0.04f, int rows = 1)
            {
                CellInfo ci = input.cells[(int)cell];
                var right = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var lean = new Vector3(-right.z, 0f, right.x);
                bool mirror = rng.Chance(0.5f);
                float ua = mirror ? ci.u1 : ci.u0, ub = mirror ? ci.u0 : ci.u1;
                Vector3 tint = Divide(colour, ci.average);
                // Mostly the ground normal, tipped a little per card: the field shades with the land but is not one flat tone.
                Vector3 n = (s.n + lean * (0.28f * Mathf.Sin(tilt) + rng.Range(-0.12f, 0.12f)) + right * rng.Range(-0.14f, 0.14f)).normalized;

                List<ushort> list = Triangles(order);
                int first = pos.Count;
                for (int row = 0; row <= rows; row++)
                {
                    float t = row / (float)rows;
                    float a = tilt + bend * t;
                    Vector3 along = Vector3.up * (Mathf.Cos(a) * height * t) + lean * (Mathf.Sin(a) * height * t);
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 p = root + right * ((side - 0.5f) * width) + along;
                        // The foot follows the slope.
                        float groundY = SlopeY(ref s, p.x, p.z);
                        p.y = Mathf.Lerp(groundY, s.p.y + (groundY - s.p.y) * 0.6f, t) + along.y - sink * (1f - t);
                        Add(p, Mathf.Max(0f, p.y - groundY), n, t, tint, order, side == 0 ? ua : ub, Mathf.Lerp(ci.v0, ci.v1, t));
                    }
                }
                for (int row = 0; row < rows; row++)
                {
                    int i = first + row * 2;
                    Triangle(list, i, i + 2, i + 1);
                    Triangle(list, i + 1, i + 2, i + 3);
                }
            }

            static float SlopeY(ref Site s, float x, float z) { return s.p.y - (s.n.x * (x - s.p.x) + s.n.z * (z - s.p.z)) / Mathf.Max(0.5f, s.n.y); }

            static void Triangle(List<ushort> list, int a, int b, int c) { list.Add((ushort)a); list.Add((ushort)b); list.Add((ushort)c); }

            /// <summary>One modelled blade: five vertices, curved, pointed.</summary>
            void Blade(ref Site s, Vector3 root, float yaw, float width, float height, float bend, Vector3 colour, float order)
            {
                float u, v;
                White(out u, out v);
                var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var side = new Vector3(-dir.z, 0f, dir.x);
                root.y = SlopeY(ref s, root.x, root.z) - 0.03f;
                Vector3 mid = root + Vector3.up * (height * 0.55f) + dir * (height * bend * 0.28f);
                Vector3 top = root + Vector3.up * (height * (1f - bend * 0.22f)) + dir * (height * bend);
                Vector3 n = (s.n + dir * 0.35f).normalized;
                int i = pos.Count;
                Add(root - side * (width * 0.5f), 0f, n, 0f, colour, order, u, v);
                Add(root + side * (width * 0.5f), 0f, n, 0f, colour, order, u, v);
                Add(mid - side * (width * 0.42f), mid.y - root.y, n, 0.55f, colour, order, u, v);
                Add(mid + side * (width * 0.42f), mid.y - root.y, n, 0.55f, colour, order, u, v);
                Add(top, top.y - root.y, n, 1f, colour * 1.12f, order, u, v);
                List<ushort> list = Triangles(order);
                Triangle(list, i, i + 2, i + 1);
                Triangle(list, i + 1, i + 2, i + 3);
                Triangle(list, i + 2, i + 4, i + 3);
            }

            /// <summary>Atlas position of plain white, for modelled things.</summary>
            void White(out float u, out float v)
            {
                CellInfo ci = input.cells[(int)Cell.Solid];
                u = (ci.u0 + ci.u1) * 0.5f;
                v = (ci.v0 + ci.v1) * 0.5f;
            }

            /// <summary>Rounded lump (pebble, moss cushion): a dome of rings with smooth normals, slightly irregular.</summary>
            void Lump(ref Rng rng, ref Site s, Vector3 c, float radius, float height, Vector3 low, Vector3 high, float order, int sides, float rough)
            {
                float u, v;
                White(out u, out v);
                float yaw = rng.Range(0f, 6.283f), stretch = rng.Range(0.72f, 1f);
                float ca = Mathf.Cos(yaw), sa = Mathf.Sin(yaw);
                c.y = SlopeY(ref s, c.x, c.z);
                int first = pos.Count;
                for (int ring = 0; ring < 2; ring++)
                {
                    float up = ring == 0 ? -0.12f : 0.62f, rr = ring == 0 ? 1f : 0.74f;
                    for (int k = 0; k < sides; k++)
                    {
                        float a = (k + ring * 0.5f) * 6.2832f / sides;
                        float wobble = 1f + rng.Range(-rough, rough);
                        float lx = Mathf.Cos(a) * rr * wobble, lz = Mathf.Sin(a) * rr * wobble * stretch;
                        var offset = new Vector3((lx * ca - lz * sa) * radius, 0f, (lx * sa + lz * ca) * radius);
                        Vector3 n = new Vector3(offset.x / radius, ring == 0 ? 0.25f : 0.85f, offset.z / radius).normalized;
                        Vector3 p = c + offset;
                        p.y = SlopeY(ref s, p.x, p.z) + up * height;
                        // tip 0.62 = the shader blends no ground colour in; the low ring takes some.
                        Add(p, Mathf.Max(0f, up * height), n, ring == 0 ? 0.3f : 0.62f, ring == 0 ? low : high, order, u, v);
                    }
                }
                int top = pos.Count;
                Add(c + Vector3.up * height, height, Vector3.up, 0.62f, high * 1.06f, order, u, v);
                List<ushort> list = Triangles(order);
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    int a0 = first + k, a1 = first + k1, b0 = first + sides + k, b1 = first + sides + k1;
                    Triangle(list, a0, b0, a1);
                    Triangle(list, a1, b0, b1);
                    Triangle(list, b0, top, b1);
                }
            }

            // Rings of a mushroom: stem foot, stem top, cap underside, cap rim, cap shoulder.
            static readonly float[] ShroomRadius = { 0.30f, 0.22f, 0.30f, 1f, 0.72f };
            static readonly float[] ShroomHeight = { -0.08f, 0.62f, 0.64f, 0.58f, 0.90f };
            static readonly float[] ShroomNormal = { 0f, 0f, -0.9f, 0.1f, 0.75f };

            /// <summary>Small round-capped mushroom.</summary>
            void Mushroom(ref Rng rng, ref Site s, Vector3 c, float height, float capRadius, Vector3 capColour, Vector3 stemColour, float order)
            {
                float u, v;
                White(out u, out v);
                const int sides = 7;
                c.y = SlopeY(ref s, c.x, c.z);
                Vector3 lean = new Vector3(rng.Range(-0.18f, 0.18f), 0f, rng.Range(-0.18f, 0.18f)) * height;
                int first = pos.Count;
                for (int ring = 0; ring < 5; ring++)
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * 6.2832f / sides;
                        var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        Vector3 p = c + d * (ShroomRadius[ring] * capRadius) + Vector3.up * (ShroomHeight[ring] * height) + lean * Mathf.Max(0f, ShroomHeight[ring]);
                        Vector3 n = (d + Vector3.up * (ShroomNormal[ring] * 1.6f)).normalized;
                        Vector3 colour = ring < 2 ? stemColour : ring == 2 ? stemColour * 0.7f : capColour * (ring == 3 ? 0.82f : 1f);
                        Add(p, Mathf.Max(0f, ShroomHeight[ring] * height), n, 0.62f, colour, order, u, v);
                    }
                int top = pos.Count;
                Add(c + Vector3.up * height + lean, height, Vector3.up, 0.62f, capColour * 1.08f, order, u, v);
                List<ushort> list = Triangles(order);
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    for (int ring = 0; ring < 4; ring++)
                    {
                        int a0 = first + ring * sides + k, a1 = first + ring * sides + k1;
                        Triangle(list, a0, a0 + sides, a1);
                        Triangle(list, a1, a0 + sides, a1 + sides);
                    }
                    Triangle(list, first + 4 * sides + k, top, first + 4 * sides + k1);
                }
            }

            // ------------------------------------------------ plants ------------------------------------------------

            static Vector3 Vary(ref Rng rng, Vector3 c, float amount)
            {
                float light = rng.Range(1f - amount, 1f + amount), warm = rng.Range(-amount, amount) * 0.6f;
                return new Vector3(c.x * light * (1f + warm), c.y * light, c.z * light * (1f - warm));
            }

            static Vector3 Near(ref Rng rng, Vector3 p, float reach) { return p + new Vector3(rng.Range(-reach, reach), 0f, rng.Range(-reach, reach)); }

            bool Has(Cell c) { return input.cells[(int)c].available; }

            /// <summary>Grass of every kind: the base layer, tried on a 0.6 m grid.</summary>
            public void GrassClump(ref Rng rng, ref Site s)
            {
                float patch = Noise(s.p.x, s.p.z, 7f, 1), tuft = Noise(s.p.x, s.p.z, 1.7f, 2);
                float marshDry = Step01(-0.12f, 0.25f, s.p.y);
                // How likely a clump stands here, and how tall it is.
                float density = s.meadow * Mathf.Lerp(1f, 0.72f, s.ruins) * Mathf.Lerp(0.86f, 1f, patch)
                    + s.forest * (0.16f + 0.62f * Step01(0.45f, 0.72f, patch * 0.7f + tuft * 0.3f))
                    + s.heath * Mathf.Lerp(0.55f, 0.95f, patch)
                    + s.dry * (0.05f + 0.55f * Step01(0.58f, 0.80f, patch * 0.6f + tuft * 0.4f))
                    + s.marsh * marshDry * Mathf.Lerp(0.5f, 0.95f, patch)
                    + s.dune * Step01(0.35f, 1.2f, s.p.y) * 0.5f * Step01(0.5f, 0.75f, patch * 0.5f + tuft * 0.5f);
                density *= s.flat * Mathf.Lerp(0.55f, 1f, s.clear) * (1f - Mathf.Clamp01(s.path * 1.6f - 0.15f));
                if (!rng.Chance(density)) return;

                float total = Mathf.Max(0.05f, s.meadow + s.forest + s.heath + s.dry + s.marsh + s.dune);
                float height = (s.meadow * Mathf.Lerp(0.34f, 0.60f, patch * 0.6f + tuft * 0.4f) * Mathf.Lerp(1f, 1.25f, s.woods)
                    + s.forest * Mathf.Lerp(0.34f, 0.66f, tuft)
                    + s.heath * Mathf.Lerp(0.20f, 0.36f, tuft)
                    + s.dry * Mathf.Lerp(0.24f, 0.46f, tuft)
                    + s.marsh * Mathf.Lerp(0.34f, 0.62f, tuft)
                    + s.dune * Mathf.Lerp(0.40f, 0.66f, tuft)) / total;
                height *= Mathf.Lerp(0.55f, 1f, s.clear) * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(s.path * 2f)) * rng.Range(0.82f, 1.2f);

                int cards = 2 + (rng.Chance(density * 0.75f - 0.1f) ? 1 : 0);
                float yaw = rng.Range(0f, 6.283f), firstOrder = rng.Next();
                float wide = Mathf.Clamp(input.cells[(int)Cell.Grass].aspect, 0.7f, 2f);
                for (int k = 0; k < cards; k++)
                {
                    // One card of every clump survives even at the lowest density, so thinning never opens bald spots.
                    float order = Mathf.Min(0.999f, (k + firstOrder) / 3f);
                    float a = yaw + k * 2.094f + rng.Range(-0.4f, 0.4f);
                    Vector3 root = Near(ref rng, s.p, 0.24f);
                    float h = height * rng.Range(0.85f, 1.15f);
                    Vector3 colour = Vary(ref rng, s.tip, 0.13f);
                    if (Has(Cell.Grass))
                        Card(ref rng, ref s, root, a, rng.Range(-0.12f, 0.42f), 0f, h * wide * 1.15f, h * 1.1f, Cell.Grass, colour, order);
                    else
                        for (int b = 0; b < 2; b++)
                            Blade(ref s, Near(ref rng, root, 0.1f), a + b * 2.1f, rng.Range(0.035f, 0.06f), h, rng.Range(0.2f, 0.6f), colour, order);
                }
            }

            /// <summary>Single tall modelled blades that break up the card look close to the eye.</summary>
            public void AccentBlades(ref Rng rng, ref Site s)
            {
                float density = (s.meadow * 0.75f + s.forest * 0.25f + s.heath * 0.35f + s.dry * 0.12f + s.marsh * 0.5f * Step01(0f, 0.3f, s.p.y) + s.dune * 0.12f)
                    * s.flat * s.clear * (1f - Mathf.Clamp01(s.path * 2f));
                if (!rng.Chance(density)) return;
                float tall = (0.5f + 0.25f * Noise(s.p.x, s.p.z, 7f, 1)) * (s.heath > 0.5f ? 0.62f : 1f);
                int blades = 2 + (rng.Chance(0.5f) ? 1 : 0);
                for (int k = 0; k < blades; k++)
                    Blade(ref s, Near(ref rng, s.p, 0.12f), rng.Range(0f, 6.283f), rng.Range(0.016f, 0.028f), tall * rng.Range(0.75f, 1.2f), rng.Range(0.15f, 0.6f),
                        Vary(ref rng, s.tip * 1.05f, 0.15f), rng.Range(0.36f, 0.999f));
            }

            /// <summary>Flowers grow in drifts of one colour.</summary>
            public void Flower(ref Rng rng, ref Site s)
            {
                float drift = Noise(s.p.x, s.p.z, 5.5f, 11);
                float density = s.meadow * s.village * (0.06f + 0.75f * Step01(0.52f, 0.78f, drift))
                    + s.meadow * s.woods * 0.35f * Step01(0.55f, 0.8f, drift)
                    + s.heath * (0.05f + 0.8f * Step01(0.50f, 0.74f, drift))
                    + s.meadow * s.ruins * 0.3f * Step01(0.5f, 0.75f, drift)
                    + s.marsh * 0.22f * Step01(0.55f, 0.8f, drift) * Step01(0.1f, 0.4f, s.p.y);
                density *= s.flat * s.clear * (1f - Mathf.Clamp01(s.path * 2.5f));
                if (!rng.Chance(density)) return;
                float kind = Noise(s.p.x, s.p.z, 13f, 12) + rng.Range(-0.12f, 0.12f);
                Cell cell;
                if (s.cliffs > 0.5f) cell = kind < 0.74f ? Cell.FlowerViolet : Cell.FlowerWhite;
                else if (s.swamp > 0.5f) cell = kind < 0.5f ? Cell.FlowerWhite : Cell.FlowerViolet;
                else if (s.ruins > 0.5f) cell = kind < 0.6f ? Cell.FlowerYellow : Cell.FlowerWhite;
                else if (s.woods > 0.5f) cell = kind < 0.6f ? Cell.FlowerWhite : Cell.FlowerViolet;
                else cell = kind < 0.42f ? Cell.FlowerYellow : kind < 0.6f ? Cell.FlowerWhite : Cell.FlowerViolet;
                if (!Has(cell)) return;
                CellInfo ci = input.cells[(int)cell];
                float h = s.heath > 0.5f ? rng.Range(0.26f, 0.42f) : rng.Range(0.42f, 0.68f);
                float w = h * Mathf.Clamp(ci.aspect, 0.4f, 1.6f);
                float yaw = rng.Range(0f, 6.283f), order = rng.Range(0.05f, 0.85f);
                // The painted colours are right as they are: a colour equal to the card average means a tint of 1.
                Vector3 colour = Vary(ref rng, ci.average, 0.07f);
                Card(ref rng, ref s, s.p, yaw, rng.Range(-0.1f, 0.2f), 0f, w, h, cell, colour, order);
                Card(ref rng, ref s, s.p, yaw + 1.57f + rng.Range(-0.3f, 0.3f), rng.Range(-0.2f, 0.1f), 0f, w, h, cell, colour, order);
            }

            /// <summary>Fern rosettes on the forest floor, a few in the swamp.</summary>
            public void Fern(ref Rng rng, ref Site s)
            {
                if (!Has(Cell.Fern)) return;
                float patch = Noise(s.p.x, s.p.z, 8f, 21);
                float density = ((s.forest * 0.75f + s.meadow * s.woods * 0.4f) * (0.18f + 0.82f * Step01(0.4f, 0.65f, patch)) + s.marsh * 0.06f * Step01(0.2f, 0.5f, s.p.y))
                    * s.flat * s.clear * (1f - Mathf.Clamp01(s.path * 2.5f));
                if (!rng.Chance(density)) return;
                CellInfo ci = input.cells[(int)Cell.Fern];
                float size = rng.Range(0.6f, 1.15f), yaw = rng.Range(0f, 6.283f), order = rng.Range(0f, 0.8f);
                int fronds = ci.aspect < 0.75f ? 5 : 3;         // narrow card = one frond, wide card = a whole plant
                Vector3 colour = Vary(ref rng, Vector3.Lerp(Rgb(88, 148, 56), s.tip, 0.35f), 0.14f);
                for (int k = 0; k < fronds; k++)
                {
                    float a = yaw + k * 6.2832f / fronds + rng.Range(-0.25f, 0.25f);
                    float h = size * rng.Range(0.8f, 1.1f);
                    float tilt = fronds == 5 ? rng.Range(0.45f, 0.75f) : rng.Range(0.15f, 0.4f);
                    Card(ref rng, ref s, s.p, a, tilt, fronds == 5 ? 0.45f : 0.25f, h * Mathf.Clamp(ci.aspect, 0.3f, 1.6f), h, Cell.Fern, Vary(ref rng, colour, 0.06f), order, 0.03f, 2);
                }
            }

            /// <summary>Low broad-leaved undergrowth.</summary>
            public void Undergrowth(ref Rng rng, ref Site s)
            {
                if (!Has(Cell.Leaves)) return;
                float patch = Noise(s.p.x, s.p.z, 4.5f, 31);
                float density = (s.forest * 0.5f * Step01(0.5f, 0.7f, patch) + s.meadow * (s.woods * 0.35f + s.village * 0.12f) * Step01(0.6f, 0.8f, patch)
                    + s.marsh * 0.16f * Step01(0.55f, 0.8f, patch) * Step01(0.15f, 0.45f, s.p.y)) * s.flat * s.clear * (1f - Mathf.Clamp01(s.path * 2.5f));
                if (!rng.Chance(density)) return;
                float size = rng.Range(0.34f, 0.6f), yaw = rng.Range(0f, 6.283f), order = rng.Range(0.1f, 0.95f);
                Vector3 colour = Vary(ref rng, Vector3.Lerp(Rgb(80, 132, 52), s.tip, 0.4f), 0.14f);
                for (int k = 0; k < 3; k++)
                    Card(ref rng, ref s, s.p, yaw + k * 2.094f + rng.Range(-0.3f, 0.3f), rng.Range(0.5f, 0.95f), 0f, size * 1.2f, size, Cell.Leaves, Vary(ref rng, colour, 0.06f), order, 0.08f);
            }

            /// <summary>Reed beds along the water line of the swamp.</summary>
            public void Reed(ref Rng rng, ref Site s)
            {
                if (s.swamp < 0.3f) return;
                float edge = Step01(-0.7f, -0.35f, s.p.y) * (1f - Step01(0.18f, 0.5f, s.p.y));
                float bed = Step01(0.38f, 0.62f, Noise(s.p.x, s.p.z, 6f, 41));
                if (!rng.Chance(s.marsh * edge * (0.05f + 0.75f * bed) * s.flat * s.clear)) return;
                float h = rng.Range(0.95f, 1.75f) * Mathf.Lerp(0.8f, 1.1f, bed), yaw = rng.Range(0f, 6.283f), order = rng.Range(0f, 0.7f);
                Vector3 colour = Vary(ref rng, Rgb(128, 146, 70), 0.14f);
                if (Has(Cell.Reed))
                {
                    float w = h * Mathf.Clamp(input.cells[(int)Cell.Reed].aspect, 0.25f, 1.1f);
                    Card(ref rng, ref s, s.p, yaw, rng.Range(-0.08f, 0.1f), 0f, w, h, Cell.Reed, colour, order, 0.1f);
                    Card(ref rng, ref s, s.p, yaw + 1.57f + rng.Range(-0.4f, 0.4f), rng.Range(-0.1f, 0.08f), 0f, w, h * 0.94f, Cell.Reed, colour, Mathf.Min(0.95f, order + 0.3f), 0.1f);
                }
                else
                    for (int k = 0; k < 4; k++)
                        Blade(ref s, Near(ref rng, s.p, 0.2f), yaw + k * 1.6f, 0.05f, h, rng.Range(0.05f, 0.25f), colour, order);
            }

            /// <summary>Pebbles in the ruins, on the cliffs, along the paths and the shore.</summary>
            public void Pebbles(ref Rng rng, ref Site s)
            {
                float edge = s.path * (1f - s.path) * 4f;
                float patch = Noise(s.p.x, s.p.z, 5f, 51);
                float density = s.dry * (0.10f + 0.35f * Step01(0.5f, 0.8f, patch)) + s.heath * 0.16f * Step01(0.45f, 0.8f, patch) + edge * 0.28f + s.dune * 0.12f + s.forest * 0.05f + s.marsh * 0.06f;
                if (s.path > 0.75f || !rng.Chance(density * Mathf.Max(0.3f, s.flat))) return;
                int count = 1 + (int)(rng.Next() * 2.6f);
                Vector3 stone = Stones[(int)(rng.Next() * 3.99f)];
                float order = rng.Range(0.15f, 0.95f), big = rng.Chance(0.12f) ? 1.9f : 1f;
                for (int k = 0; k < count; k++)
                {
                    float r = rng.Range(0.05f, 0.14f) * (k == 0 ? big : 0.8f);
                    Vector3 colour = Vary(ref rng, stone, 0.12f);
                    Lump(ref rng, ref s, k == 0 ? s.p : Near(ref rng, s.p, 0.3f), r, r * rng.Range(0.6f, 0.95f), colour * 0.6f, colour, order, 6, 0.16f);
                }
            }

            /// <summary>Moss cushions on wet ground and between the trees.</summary>
            public void MossCushion(ref Rng rng, ref Site s)
            {
                float patch = Noise(s.p.x, s.p.z, 4f, 61);
                float density = (s.marsh * 0.42f * Step01(0.02f, 0.2f, s.p.y) + s.forest * 0.16f) * Step01(0.48f, 0.75f, patch) * s.flat * s.clear;
                if (!rng.Chance(density)) return;
                int count = 1 + (int)(rng.Next() * 2.5f);
                float order = rng.Range(0.2f, 0.9f);
                for (int k = 0; k < count; k++)
                {
                    float r = rng.Range(0.12f, 0.34f);
                    Vector3 colour = Vary(ref rng, Moss, 0.14f);
                    Lump(ref rng, ref s, k == 0 ? s.p : Near(ref rng, s.p, 0.35f), r, r * rng.Range(0.35f, 0.55f), colour * 0.5f, colour, order, 8, 0.08f);
                }
            }

            /// <summary>Little families of mushrooms on the forest floor.</summary>
            public void Mushrooms(ref Rng rng, ref Site s)
            {
                float density = (s.forest * 0.22f + s.meadow * s.woods * 0.08f + s.marsh * 0.04f * Step01(0.2f, 0.5f, s.p.y)) * s.flat * s.clear * (1f - Mathf.Clamp01(s.path * 2f));
                if (!rng.Chance(density)) return;
                int count = 2 + (int)(rng.Next() * 3f);
                float order = rng.Range(0.1f, 0.6f), kind = rng.Next();
                Vector3 cap = kind < 0.45f ? Rgb(196, 62, 40) : kind < 0.8f ? Rgb(176, 120, 66) : Rgb(150, 116, 190);
                for (int k = 0; k < count; k++)
                {
                    float h = rng.Range(0.12f, 0.26f) * (k == 0 ? 1.25f : 0.8f);
                    Mushroom(ref rng, ref s, k == 0 ? s.p : Near(ref rng, s.p, 0.26f), h, h * rng.Range(0.42f, 0.6f), Vary(ref rng, cap, 0.1f), Rgb(228, 214, 186), order);
                }
            }
        }

        // ------------------------------------------------ bake ------------------------------------------------

        delegate void Planter(ref Rng rng, ref Site s);

        struct Layer
        {
            public readonly float spacing; public readonly int salt; public readonly Planter plant;
            public Layer(float spacing, int salt, Planter plant) { this.spacing = spacing; this.salt = salt; this.plant = plant; }
        }

        public static List<Chunk> Bake(Input input)
        {
            var worker = new Worker(input);
            // Each kind of plant is tried on its own jittered grid. The spacings divide the chunk size evenly, so a grid
            // point belongs to exactly one chunk and the result does not depend on the order the chunks are made in.
            var layers = new[]
            {
                new Layer(0.6f, 101, worker.GrassClump), new Layer(1.0f, 202, worker.AccentBlades), new Layer(0.75f, 303, worker.Flower),
                new Layer(1.2f, 404, worker.Fern), new Layer(0.9f, 505, worker.Undergrowth), new Layer(0.6f, 606, worker.Reed),
                new Layer(1.5f, 707, worker.Pebbles), new Layer(1.2f, 808, worker.MossCushion), new Layer(3.0f, 909, worker.Mushrooms),
            };
            var chunks = new List<Chunk>();
            for (int cz = -9; cz < 9; cz++)
                for (int cx = -9; cx < 9; cx++)
                {
                    float x0 = cx * ChunkSize, z0 = cz * ChunkSize;
                    // Skip chunks that lie wholly in the pit, on the road or out at sea.
                    float farX = Mathf.Max(Mathf.Abs(x0), Mathf.Abs(x0 + ChunkSize)), farZ = Mathf.Max(Mathf.Abs(z0), Mathf.Abs(z0 + ChunkSize));
                    float nearX = cx >= 0 ? x0 : -(x0 + ChunkSize), nearZ = cz >= 0 ? z0 : -(z0 + ChunkSize);
                    if (farX * farX + farZ * farZ < 30f * 30f || nearX * nearX + nearZ * nearZ > 159f * 159f) continue;

                    worker.Begin(x0, z0);
                    for (int l = 0; l < layers.Length; l++)
                    {
                        Layer layer = layers[l];
                        int cells = Mathf.RoundToInt(ChunkSize / layer.spacing);
                        for (int j = 0; j < cells; j++)
                            for (int i = 0; i < cells; i++)
                            {
                                var rng = new Rng(cx * cells + i, cz * cells + j, layer.salt);
                                float x = x0 + (i + rng.Next()) * layer.spacing, z = z0 + (j + rng.Next()) * layer.spacing;
                                Site s;
                                if (worker.Look(x, z, out s)) layer.plant(ref rng, ref s);
                                if (worker.pos.Count > 64000) throw new InvalidOperationException("grass chunk too dense for 16-bit indices");
                            }
                    }
                    Chunk c = Finish(worker, x0, z0, cx, cz);
                    if (c != null) chunks.Add(c);
                }
            return chunks;
        }

        static Chunk Finish(Worker w, float x0, float z0, int cx, int cz)
        {
            int n = w.pos.Count;
            if (n < 12) return null;
            float yMin = float.MaxValue, yMax = float.MinValue;
            for (int i = 0; i < n; i++) { yMin = Mathf.Min(yMin, w.pos[i].y); yMax = Mathf.Max(yMax, w.pos[i].y); }
            var centre = new Vector3(x0 + ChunkSize * 0.5f, (yMin + yMax) * 0.5f, z0 + ChunkSize * 0.5f);
            Vector3 half = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = w.pos[i] - centre;
                half.x = Mathf.Max(half.x, Mathf.Abs(d.x)); half.y = Mathf.Max(half.y, Mathf.Abs(d.y)); half.z = Mathf.Max(half.z, Mathf.Abs(d.z));
            }
            float scale = Mathf.Max(half.x, Mathf.Max(half.y, half.z)) + 0.01f;
            var c = new Chunk
            {
                name = "Plants " + (cx + 9).ToString("00") + "-" + (cz + 9).ToString("00"),
                region = RegionMap.RegionAt(centre.x, centre.z),
                centre = centre, scale = scale, radius = half.magnitude,
                halfSize = (half + Vector3.one * 0.8f) / scale,
                vertices = w.vert.ToArray(),
                indices = new[] { w.tris[0].ToArray(), w.tris[1].ToArray(), w.tris[2].ToArray() },
            };
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (w.pos[i] - centre) / scale;
                c.vertices[i].px = S16(d.x); c.vertices[i].py = S16(d.y); c.vertices[i].pz = S16(d.z);
            }
            return c;
        }

        static Vector3 Divide(Vector3 a, Vector3 b) { return new Vector3(a.x / Mathf.Max(0.02f, b.x), a.y / Mathf.Max(0.02f, b.y), a.z / Mathf.Max(0.02f, b.z)); }
        static short S16(float v) { return (short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32767, 32767); }
        static sbyte S8(float v) { return (sbyte)Mathf.Clamp(Mathf.RoundToInt(v * 127f), -127, 127); }
        static byte U8(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }
        static ushort U16(float v) { return (ushort)Mathf.Clamp(Mathf.RoundToInt(v * 65535f), 0, 65535); }
    }
}
