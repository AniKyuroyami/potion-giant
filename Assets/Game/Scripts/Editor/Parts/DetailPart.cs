using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 110. Ground dressing: grass tufts, reeds, flowers and pebbles, baked into ONE mesh per region (three
    /// sub-meshes) so the whole lot is five renderers and a few thousand triangles.
    /// </summary>
    public class DetailPart : IScenePart
    {
        public int Order { get { return 110; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string ModelsDir = SceneContext.Root + "/Models";

        class Builder
        {
            public readonly List<Vector3> verts = new List<Vector3>();
            public readonly List<Vector3> normals = new List<Vector3>();
            public readonly List<int>[] tris = { new List<int>(), new List<int>(), new List<int>() };   // 0 grass, 1 flower, 2 rock

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                normals.Add(n); normals.Add(n); normals.Add(n);
                tris[sub].Add(i); tris[sub].Add(i + 1); tris[sub].Add(i + 2);
            }
        }

        struct Recipe
        {
            public int tufts, flowers, rocks;
            public float bladeMin, bladeMax;
            public Color grass, flower;
            public bool reeds;
        }

        static Recipe For(Region r)
        {
            switch (r)
            {
                case Region.Village: return new Recipe { tufts = 300, flowers = 110, rocks = 30, bladeMin = 0.30f, bladeMax = 0.55f, grass = new Color(0.56f, 0.66f, 0.28f), flower = new Color(1f, 0.92f, 0.45f) };
                case Region.Forest: return new Recipe { tufts = 520, flowers = 90, rocks = 40, bladeMin = 0.40f, bladeMax = 0.85f, grass = new Color(0.22f, 0.55f, 0.20f), flower = new Color(0.95f, 0.55f, 0.75f) };
                case Region.Swamp: return new Recipe { tufts = 420, flowers = 40, rocks = 20, bladeMin = 0.9f, bladeMax = 1.9f, grass = new Color(0.30f, 0.44f, 0.24f), flower = new Color(0.85f, 0.80f, 0.95f), reeds = true };
                case Region.Ruins: return new Recipe { tufts = 260, flowers = 30, rocks = 110, bladeMin = 0.30f, bladeMax = 0.60f, grass = new Color(0.62f, 0.56f, 0.30f), flower = new Color(0.95f, 0.45f, 0.30f) };
                default: return new Recipe { tufts = 150, flowers = 20, rocks = 150, bladeMin = 0.25f, bladeMax = 0.45f, grass = new Color(0.50f, 0.56f, 0.42f), flower = new Color(0.75f, 0.85f, 1f) };
            }
        }

        public void Build(SceneContext ctx)
        {
            if (ctx.island == null) return;
            SceneContext.EnsureFolder(ModelsDir);
            MapObject[] objects = ctx.island.GetComponentsInChildren<MapObject>(true);
            Material rockMat = SceneContext.Mat("DetailRock", new Color(0.52f, 0.53f, 0.56f), SceneContext.MatKind.Lit, false, 0.05f);
            Transform group = ctx.Group(ctx.island.transform, "Ground Detail");

            for (int ri = 0; ri < RegionMap.RegionCount; ri++)
            {
                var region = (Region)ri;
                Recipe rec = For(region);
                var rng = new System.Random(9100 + ri * 17);
                var b = new Builder();

                for (int i = 0; i < rec.tufts; i++)
                {
                    Vector3 p;
                    if (!Place(region, rng, objects, rec.reeds ? -0.45f : 0.2f, rec.reeds ? 1.2f : 30f, out p)) continue;
                    Tuft(b, rng, p, rec.bladeMin, rec.bladeMax, rec.reeds);
                }
                for (int i = 0; i < rec.flowers; i++)
                {
                    Vector3 p;
                    if (!Place(region, rng, objects, 0.25f, 30f, out p)) continue;
                    Flower(b, rng, p);
                }
                for (int i = 0; i < rec.rocks; i++)
                {
                    Vector3 p;
                    if (!Place(region, rng, objects, -0.3f, 30f, out p)) continue;
                    Rock(b, rng, p);
                }

                string name = "Detail_" + region;
                string path = ModelsDir + "/" + name + ".asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool isNew = mesh == null;
                if (isNew) mesh = new Mesh { name = name };
                mesh.Clear();
                mesh.indexFormat = b.verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(b.verts);
                mesh.SetNormals(b.normals);
                mesh.subMeshCount = 3;
                for (int s = 0; s < 3; s++) mesh.SetTriangles(b.tris[s], s);
                mesh.RecalculateBounds();
                if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);

                Material grassMat = SceneContext.Mat("DetailGrass_" + region, rec.grass, SceneContext.MatKind.Lit, false, 0.02f, default(Color), false, true);
                Material flowerMat = SceneContext.Mat("DetailFlower_" + region, rec.flower, SceneContext.MatKind.Lit, false, 0.05f, rec.flower * 0.15f, false, true);

                GameObject go = ctx.Create(name.Replace('_', ' '), group);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { grassMat, flowerMat, rockMat };
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
        }

        static bool Place(Region region, System.Random rng, MapObject[] objects, float minY, float maxY, out Vector3 p)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                p = RegionMap.RandomPoint(region, rng, 33f, 151f, 35.5f);
                if (p.y < minY || p.y > maxY) continue;
                // Skip steep ground (cliff ramp edges, pit rim, shore) where a tuft would float or sink.
                float hx = RegionMap.GroundHeight(p.x + 0.8f, p.z) - p.y, hz = RegionMap.GroundHeight(p.x, p.z + 0.8f) - p.y;
                if (Mathf.Abs(hx) > 0.55f || Mathf.Abs(hz) > 0.55f) continue;
                bool blocked = false;
                for (int i = 0; i < objects.Length; i++)
                {
                    MapObject o = objects[i];
                    switch (o.kind)
                    {
                        case MapObjectKind.Terrain: case MapObjectKind.Sea: case MapObjectKind.PotionPool:
                        case MapObjectKind.Giant: case MapObjectKind.LilyPad: case MapObjectKind.Boardwalk:
                            continue;
                    }
                    float pad = o.IsTreeLike ? 0.6f : o.footprintRadius + 0.4f;
                    Vector3 c = o.transform.position;
                    float dx = c.x - p.x, dz = c.z - p.z;
                    if (dx * dx + dz * dz < pad * pad) { blocked = true; break; }
                }
                if (!blocked) return true;
            }
            p = default(Vector3);
            return false;
        }

        static float R(System.Random rng, float a, float b) { return Mathf.Lerp(a, b, (float)rng.NextDouble()); }

        static void Tuft(Builder b, System.Random rng, Vector3 p, float hMin, float hMax, bool reeds)
        {
            int blades = reeds ? 4 : 3;
            float yaw0 = R(rng, 0f, 360f);
            for (int i = 0; i < blades; i++)
            {
                float yaw = (yaw0 + i * (360f / blades) + R(rng, -25f, 25f)) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                var side = new Vector3(-dir.z, 0f, dir.x);
                float h = R(rng, hMin, hMax);
                float w = reeds ? R(rng, 0.05f, 0.09f) : R(rng, 0.09f, 0.16f);
                Vector3 root = p + dir * R(rng, 0.02f, reeds ? 0.22f : 0.12f) - Vector3.up * 0.04f;
                Vector3 tip = root + Vector3.up * h + dir * h * (reeds ? R(rng, 0.05f, 0.2f) : R(rng, 0.25f, 0.5f));
                // Normal mostly up so blades take the same light as the ground and read as one soft mass.
                Vector3 n = (Vector3.up * 0.85f + dir * 0.35f).normalized;
                b.Tri(0, root - side * w, root + side * w, tip, n);
            }
        }

        static void Flower(Builder b, System.Random rng, Vector3 p)
        {
            float h = R(rng, 0.28f, 0.5f);
            float yaw = R(rng, 0f, Mathf.PI * 2f);
            var dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            var side = new Vector3(-dir.z, 0f, dir.x);
            Vector3 top = p + Vector3.up * h;
            b.Tri(0, p - side * 0.03f, p + side * 0.03f, top, Vector3.up);
            float s = R(rng, 0.09f, 0.14f);
            Vector3 n = (Vector3.up * 0.9f + dir * 0.2f).normalized;
            b.Tri(1, top - side * s, top + side * s, top + dir * s + Vector3.up * 0.03f, n);
            b.Tri(1, top + side * s, top - side * s, top - dir * s + Vector3.up * 0.03f, n);
        }

        static void Rock(Builder b, System.Random rng, Vector3 p)
        {
            float s = R(rng, 0.15f, 0.42f);
            float yaw = R(rng, 0f, Mathf.PI * 2f);
            var ring = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = yaw + i * Mathf.PI * 0.5f + R(rng, -0.3f, 0.3f);
                float rr = s * R(rng, 0.75f, 1.2f);
                ring[i] = p + new Vector3(Mathf.Cos(a) * rr, -0.05f, Mathf.Sin(a) * rr);
            }
            Vector3 apex = p + new Vector3(R(rng, -0.3f, 0.3f) * s, s * R(rng, 0.55f, 0.95f), R(rng, -0.3f, 0.3f) * s);
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = ring[i], c = ring[(i + 1) % 4];
                Vector3 n = Vector3.Cross(apex - a, c - a).normalized;
                // Unity front faces: normal = Cross(v1 - v0, v2 - v0).
                if (n.y < 0f) { n = -n; b.Tri(2, a, c, apex, n); }
                else b.Tri(2, a, apex, c, n);
            }
        }
    }
}
