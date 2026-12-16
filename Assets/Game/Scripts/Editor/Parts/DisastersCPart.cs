using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 320, Game scene. Builds the Quake (purple potion) under Systems/Disasters/QuakeDisaster with every pool
    /// saved as visible Hierarchy objects:
    ///   Warning Rings - ground telegraphs (collapses and fissures)   prefab QuakeWarningRing
    ///   Fissures      - cracks that stay until the run resets        prefab QuakeFissure
    ///   Debris        - flying chunks on the Debris layer            prefab QuakeDebris
    ///   Rubble        - empty; QuakeFx puts one QuakeRubble heap per collapsible structure here when the scene starts
    ///   Dust          - the two toon cloud particle systems
    /// Generated assets: Assets/Game/Meshes/Quake*.asset, Assets/Game/Materials/Quake*.mat and the four prefabs above.
    /// Collapsible and RollingBoulder sit on the map objects themselves (added by EnvironmentPart).
    /// </summary>
    public class DisastersCPart : IScenePart
    {
        public const int RingPoolSize = 24;
        public const int CrackPoolSize = 24;
        public const int DebrisPoolSize = 40;

        const string MeshDir = SceneContext.Root + "/Meshes";
        const string ToonPuffPath = "Assets/EzTornado/Textures/toon_albedo.png";
        const int CrackQueue = (int)RenderQueue.Transparent - 100;  // under water, fog surfaces and puffs
        const int DustQueue = (int)RenderQueue.Transparent + 10;    // after the water, ice and fog surfaces
        const int RingQueue = (int)RenderQueue.Transparent + 100;   // last: dust must never hide a telegraph

        public int Order { get { return 320; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        public void Build(SceneContext ctx)
        {
            Transform disasters = ctx.Group(ctx.systems, "Disasters");
            GameObject root = ctx.Create("QuakeDisaster", disasters);
            QuakeFx fx = root.AddComponent<QuakeFx>();
            QuakeDisaster quake = root.AddComponent<QuakeDisaster>();
            quake.fx = fx;

            Material stone = SceneContext.Mat("QuakeStone", new Color(0.50f, 0.47f, 0.43f), SceneContext.MatKind.Lit, false, 0.05f);
            fx.stoneMaterial = stone;
            // The ring writes this into vertex colours, which the shader reads as linear values.
            fx.warningColor = new Color(1f, 0.16f, 0.10f).linear;

            BuildRings(ctx, root.transform, fx);
            BuildCracks(ctx, root.transform, fx);
            BuildDebris(ctx, root.transform, fx, stone);
            BuildRubble(ctx, root.transform, fx, stone);
            BuildDust(ctx, root.transform, fx);

            EditorUtility.SetDirty(fx);
            EditorUtility.SetDirty(quake);
            Debug.Log("[PG] DisastersCPart: quake built (" + RingPoolSize + " rings, " + CrackPoolSize + " cracks, " + DebrisPoolSize + " debris pieces).");
        }

        // =====================================================================================================
        //  Pools
        // =====================================================================================================

        static void BuildRings(SceneContext ctx, Transform root, QuakeFx fx)
        {
            Material mat = VertexColourMat("QuakeWarningRing", new Color(1.12f, 1.12f, 1.12f, 1f), RingQueue);
            Mesh mesh = LoadMesh("QuakeWarningRing");
            QuakeWarningRing.BuildMesh(mesh);
            EditorUtility.SetDirty(mesh);

            var temp = new GameObject("QuakeWarningRing");
            MeshRenderer r = AddMesh(temp, mesh, mat);
            Quiet(r);
            QuakeWarningRing ring = temp.AddComponent<QuakeWarningRing>();
            ring.filter = temp.GetComponent<MeshFilter>();
            ring.rend = r;
            GameObject prefab = SceneContext.SavePrefabAsset(temp, "QuakeWarningRing");

            Transform pool = ctx.Create("Warning Rings", root).transform;
            fx.rings = new QuakeWarningRing[RingPoolSize];
            for (int i = 0; i < RingPoolSize; i++)
            {
                GameObject go = Instance(prefab, pool, "Ring " + i.ToString("00"));
                fx.rings[i] = go.GetComponent<QuakeWarningRing>();
                Store(go);
            }
        }

        static void BuildCracks(SceneContext ctx, Transform root, QuakeFx fx)
        {
            Material mat = VertexColourMat("QuakeFissure", Color.white, CrackQueue);
            Mesh[] shapes = { CrackMesh("QuakeFissureA", 11), CrackMesh("QuakeFissureB", 29), CrackMesh("QuakeFissureC", 53) };

            var temp = new GameObject("QuakeFissure");
            MeshRenderer r = AddMesh(temp, shapes[0], mat);
            Quiet(r);
            FissureCrack crack = temp.AddComponent<FissureCrack>();
            crack.filter = temp.GetComponent<MeshFilter>();
            crack.rend = r;
            GameObject prefab = SceneContext.SavePrefabAsset(temp, "QuakeFissure");

            Transform pool = ctx.Create("Fissures", root).transform;
            fx.cracks = new FissureCrack[CrackPoolSize];
            for (int i = 0; i < CrackPoolSize; i++)
            {
                GameObject go = Instance(prefab, pool, "Crack " + i.ToString("00"));
                fx.cracks[i] = go.GetComponent<FissureCrack>();
                MeshFilter mf = fx.cracks[i].filter;
                mf.sharedMesh = shapes[i % shapes.Length];
                Store(mf);
                Store(go);
            }
        }

        static void BuildDebris(SceneContext ctx, Transform root, QuakeFx fx, Material stone)
        {
            int layer = SceneContext.Layer(GameLayers.Debris);
            Mesh[] shapes = { ChunkMesh("QuakeChunkA", 7), ChunkMesh("QuakeChunkB", 19), ChunkMesh("QuakeChunkC", 41) };

            var temp = new GameObject("QuakeDebris");
            temp.layer = layer;
            AddMesh(temp, shapes[0], stone);
            BoxCollider box = temp.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(0.9f, 0.9f, 0.9f);
            Rigidbody body = temp.AddComponent<Rigidbody>();
            body.mass = 2f;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            GameObject prefab = SceneContext.SavePrefabAsset(temp, "QuakeDebris");

            Transform pool = ctx.Create("Debris", root).transform;
            fx.debrisBodies = new Rigidbody[DebrisPoolSize];
            fx.debrisRenderers = new MeshRenderer[DebrisPoolSize];
            var rng = new System.Random(320);
            for (int i = 0; i < DebrisPoolSize; i++)
            {
                GameObject go = Instance(prefab, pool, "Debris " + i.ToString("00"));
                // Mostly fist-to-head-sized bits with a few big blocks and planks in between.
                float s = i % 5 == 0 ? R(rng, 0.60f, 0.85f) : R(rng, 0.28f, 0.52f);
                go.transform.localScale = i % 4 == 1
                    ? new Vector3(s * 0.5f, s * 0.35f, s * 2.4f)
                    : new Vector3(s * R(rng, 0.8f, 1.2f), s * R(rng, 0.6f, 1f), s * R(rng, 0.8f, 1.2f));
                MeshFilter mf = go.GetComponent<MeshFilter>();
                mf.sharedMesh = shapes[i % shapes.Length];
                fx.debrisBodies[i] = go.GetComponent<Rigidbody>();
                fx.debrisRenderers[i] = go.GetComponent<MeshRenderer>();
                Store(mf);
                Store(go);
            }
        }

        static void BuildRubble(SceneContext ctx, Transform root, QuakeFx fx, Material stone)
        {
            // Scenery only, no collider: the ground under a fallen structure stays walkable.
            var temp = new GameObject("QuakeRubble");
            MeshRenderer r = AddMesh(temp, RubbleMesh("QuakeRubble", 73), stone);
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            fx.rubblePrefab = SceneContext.SavePrefabAsset(temp, "QuakeRubble");
            fx.rubbleRoot = ctx.Create("Rubble", root).transform;
        }

        static void BuildDust(SceneContext ctx, Transform root, QuakeFx fx)
        {
            Transform group = ctx.Create("Dust", root).transform;
            Material mat = DustMaterial();

            // Position, velocity, size, lifetime and tint come from QuakeFx.Puff / Trickle; the look over life is here.
            ParticleSystem puffs = Particles(ctx, "Dust Puffs", group, mat, 300);
            {
                ParticleSystem.MainModule main = puffs.main;
                main.startLifetime = 2f;
                main.startSize = 2.5f;
                main.gravityModifier = -0.015f;                     // hangs and drifts up a little
                Drag(puffs, 1.1f);
                PuffLook(puffs, 0.10f, 0.55f, new[] { 0f, 0.35f, 0.22f, 1f, 0.75f, 1.2f, 1f, 0.55f });
            }

            ParticleSystem trickle = Particles(ctx, "Dust Trickle", group, mat, 96);
            {
                ParticleSystem.MainModule main = trickle.main;
                main.startLifetime = 1f;
                main.startSize = 0.7f;
                main.gravityModifier = 0.55f;                       // falls off the walls and eaves
                PuffLook(trickle, 0.08f, 0.5f, new[] { 0f, 0.5f, 0.2f, 1f, 1f, 0.35f });
            }

            fx.dustPuffs = puffs;
            fx.dustTrickle = trickle;
        }

        // =====================================================================================================
        //  Object helpers
        // =====================================================================================================

        /// <summary>An inactive pooled instance of a prefab.</summary>
        static GameObject Instance(GameObject prefab, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.SetActive(false);
            return go;
        }

        /// <summary>Makes sure changes made directly to a prefab instance are saved in the scene as overrides.</summary>
        static void Store(Object o)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(o);
            var go = o as GameObject;
            if (go != null) PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }

        static MeshRenderer AddMesh(GameObject go, Mesh mesh, Material mat)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static void Quiet(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static float R(System.Random rng, float a, float b) { return a + (b - a) * (float)rng.NextDouble(); }

        // =====================================================================================================
        //  Materials
        // =====================================================================================================

        /// <summary>
        /// Unlit, alpha blended, coloured by the mesh's vertex colours. GPU instancing stays off: the particle shader's
        /// instanced variant expects particle data, and these sit on MeshRenderers.
        /// </summary>
        static Material VertexColourMat(string name, Color tint, int queue)
        {
            Material m = SceneContext.Mat(name, tint, SceneContext.MatKind.Particle, true, 0f, default(Color), false, true);
            m.renderQueue = queue;
            if (m.HasProperty("_QueueOffset")) m.SetFloat("_QueueOffset", queue - (int)RenderQueue.Transparent);
            m.enableInstancing = false;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The puffy toon cloud of the tornado effect, fading out right in front of the camera instead of filling it.</summary>
        static Material DustMaterial()
        {
            Material m = SceneContext.Mat("QuakeDustPuff", new Color(1.25f, 1.22f, 1.18f, 1f), SceneContext.MatKind.Particle, true);
            Texture2D puff = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonPuffPath);
            if (puff == null)
            {
                Debug.LogWarning("[PG] DisastersCPart: toon puff texture not found at " + ToonPuffPath + "; quake dust falls back to soft dots.");
                puff = EnvironmentPart.SoftDot();
            }
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", puff);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", puff);
            if (m.HasProperty("_QueueOffset")) m.SetFloat("_QueueOffset", DustQueue - (int)RenderQueue.Transparent);
            m.renderQueue = DustQueue;

            const float near = 0.6f, far = 2.6f;
            if (m.HasProperty("_CameraFadeParams"))
            {
                m.SetFloat("_CameraFadingEnabled", 1f);
                m.SetFloat("_CameraNearFadeDistance", near);
                m.SetFloat("_CameraFarFadeDistance", far);
                m.SetVector("_CameraFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
                m.EnableKeyword("_FADING_ON");
            }
            FxArt.Sheet(m, FxArt.Smoke, new Color(1.05f, 1.02f, 0.98f, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }

        // =====================================================================================================
        //  Particles
        // =====================================================================================================

        /// <summary>World-space system that is always playing with an emission rate of 0: QuakeFx calls Emit.</summary>
        static ParticleSystem Particles(SceneContext ctx, string name, Transform parent, Material mat, int maxParticles)
        {
            GameObject go = ctx.Create(name, parent);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startSpeed = 0f;
            main.startColor = Color.white;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);     // slight tilt only: the texture is lit from above
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.minParticleSize = 0f;
            r.maxParticleSize = 1.5f;
            Quiet(r);
            return ps;
        }

        static void Drag(ParticleSystem ps, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 1000f;
            limit.dampen = 0f;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        /// <summary>Pops in, holds, thins out. sizeKeys = (time, value) pairs.</summary>
        static void PuffLook(ParticleSystem ps, float inEnd, float outStart, float[] sizeKeys)
        {
            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            FxArt.Flipbook(ps, 0.18f, 0.86f);

            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inEnd),
                    new GradientAlphaKey(0.85f, outStart), new GradientAlphaKey(0f, 1f),
                });
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(g);

            var curve = new AnimationCurve();
            for (int i = 0; i + 1 < sizeKeys.Length; i += 2) curve.AddKey(sizeKeys[i], sizeKeys[i + 1]);
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        // =====================================================================================================
        //  Meshes
        // =====================================================================================================

        /// <summary>Loads or creates Assets/Game/Meshes/{name}.asset, emptied and ready to be filled.</summary>
        static Mesh LoadMesh(string name)
        {
            SceneContext.EnsureFolder(MeshDir);
            string path = MeshDir + "/" + name + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = name };
                AssetDatabase.CreateAsset(mesh, path);
            }
            else mesh.Clear();
            return mesh;
        }

        /// <summary>Flat-shaded low-poly solids: every triangle has its own vertices and faces away from a given inside point.</summary>
        sealed class Facets
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int> tris = new List<int>();

            static readonly int[][] BoxFaces =
            {
                new[] { 0, 2, 6, 4 }, new[] { 1, 3, 7, 5 }, new[] { 0, 1, 5, 4 },
                new[] { 2, 3, 7, 6 }, new[] { 0, 1, 3, 2 }, new[] { 4, 5, 7, 6 },
            };

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f)
                {
                    Vector3 t = b;
                    b = c;
                    c = t;
                    n = -n;
                }
                n.Normalize();
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                normals.Add(n); normals.Add(n); normals.Add(n);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            }

            /// <summary>A rough box: each corner is knocked out of place by up to jitter (fraction of the size).</summary>
            public void Block(Vector3 centre, Quaternion rot, Vector3 size, float jitter, System.Random rng)
            {
                var p = new Vector3[8];
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) != 0 ? 0.5f : -0.5f, (i & 2) != 0 ? 0.5f : -0.5f, (i & 4) != 0 ? 0.5f : -0.5f);
                    c += new Vector3(R(rng, -jitter, jitter), R(rng, -jitter, jitter), R(rng, -jitter, jitter));
                    p[i] = centre + rot * Vector3.Scale(c, size);
                }
                for (int f = 0; f < BoxFaces.Length; f++)
                {
                    int[] q = BoxFaces[f];
                    Tri(p[q[0]], p[q[1]], p[q[2]], centre);
                    Tri(p[q[0]], p[q[2]], p[q[3]], centre);
                }
            }

            public void Fill(Mesh mesh)
            {
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
            }
        }

        /// <summary>One debris chunk, about 1 m across (scaled per piece).</summary>
        static Mesh ChunkMesh(string name, int seed)
        {
            var f = new Facets();
            f.Block(Vector3.zero, Quaternion.identity, Vector3.one, 0.14f, new System.Random(seed));
            Mesh mesh = LoadMesh(name);
            f.Fill(mesh);
            return mesh;
        }

        /// <summary>
        /// A heap of broken blocks on a low mound. Covers x and z from -1 to 1 and is about 1 high: QuakeFx scales it to
        /// the footprint of the structure that fell. The skirt reaches below 0 so it stays closed on sloping ground.
        /// </summary>
        static Mesh RubbleMesh(string name, int seed)
        {
            var rng = new System.Random(seed);
            var f = new Facets();

            const int sides = 14;
            float[] radii = { 0.42f, 0.80f, 1.06f };
            float[] heights = { 0.42f, 0.20f, -0.45f };
            var rings = new Vector3[radii.Length, sides];
            for (int r = 0; r < radii.Length; r++)
            {
                bool rim = r == radii.Length - 1;
                for (int s = 0; s < sides; s++)
                {
                    float a = (s + (rim ? 0f : R(rng, -0.25f, 0.25f))) / sides * Mathf.PI * 2f;
                    float rr = radii[r] * Squareness(a) * R(rng, 0.90f, 1.06f);
                    float y = heights[r] + (rim ? 0f : R(rng, -0.10f, 0.12f));
                    rings[r, s] = new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                }
            }
            var inside = new Vector3(0f, -2f, 0f);
            var top = new Vector3(0.06f, 0.52f, -0.04f);
            for (int s = 0; s < sides; s++)
            {
                int n = (s + 1) % sides;
                f.Tri(top, rings[0, s], rings[0, n], inside);
                for (int r = 0; r < radii.Length - 1; r++)
                {
                    f.Tri(rings[r, s], rings[r + 1, s], rings[r + 1, n], inside);
                    f.Tri(rings[r, s], rings[r + 1, n], rings[r, n], inside);
                }
            }

            const int blocks = 17;
            for (int i = 0; i < blocks; i++)
            {
                float a = (i + R(rng, -0.35f, 0.35f)) * 2.39996f;       // golden angle: spread evenly, no visible rows
                float u = Mathf.Sqrt((i + 0.5f) / blocks) * 0.92f;
                float rr = u * Squareness(a);
                var size = new Vector3(R(rng, 0.20f, 0.42f), R(rng, 0.36f, 0.72f), R(rng, 0.20f, 0.42f));
                float y = Mathf.Lerp(0.52f, 0.10f, u) + R(rng, -0.04f, 0.12f);
                Quaternion rot = Quaternion.Euler(R(rng, -28f, 28f), R(rng, 0f, 360f), R(rng, -28f, 28f));
                f.Block(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr), rot, size, 0.13f, rng);
            }

            Mesh mesh = LoadMesh(name);
            f.Fill(mesh);
            return mesh;
        }

        /// <summary>Pushes a circle towards the square around it, so heaps fill rectangular footprints.</summary>
        static float Squareness(float angle)
        {
            float m = Mathf.Max(Mathf.Abs(Mathf.Cos(angle)), Mathf.Abs(Mathf.Sin(angle)));
            return Mathf.Pow(1f / m, 0.7f);
        }

        // ------------------------------------------------ fissure shape ------------------------------------------------

        /// <summary>Flat ribbons on the XZ plane with vertex colours, drawn strictly in the order they are added (no depth writes).</summary>
        sealed class Ribbons
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly List<int> tris = new List<int>();

            public int Vert(Vector2 p, Color linear)
            {
                verts.Add(new Vector3(p.x, 0f, p.y));
                colors.Add(linear);
                return verts.Count - 1;
            }

            public void Quad(int a, int b, int c, int d)
            {
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }

            public void Tri(int a, int b, int c) { tris.Add(a); tris.Add(b); tris.Add(c); }

            public void Fill(Mesh mesh)
            {
                var normals = new Vector3[verts.Count];
                for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
                mesh.SetVertices(verts);
                mesh.SetColors(colors);
                mesh.normals = normals;
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
            }
        }

        struct Arm
        {
            public Vector2[] points;
            public Vector2[] sides;     // unit normal of the line at each point
            public float[] widths;      // half width at each point
        }

        /// <summary>
        /// A jagged star of cracks inside the unit circle: two long arms that split the ground right across, a few
        /// shorter ones and twigs. Broken-earth edges first (one side catches the light), then the dark gap on top.
        /// </summary>
        static Mesh CrackMesh(string name, int seed)
        {
            var rng = new System.Random(seed);
            var arms = new List<Arm>();
            float heading = R(rng, 0f, 360f);
            MakeArm(arms, Vector2.zero, heading, 1f, 0.17f, 8, true, rng);
            MakeArm(arms, Vector2.zero, heading + 180f + R(rng, -16f, 16f), 0.96f, 0.16f, 8, true, rng);
            MakeArm(arms, Vector2.zero, heading + 68f + R(rng, -14f, 14f), 0.80f, 0.12f, 6, true, rng);
            MakeArm(arms, Vector2.zero, heading + 248f + R(rng, -14f, 14f), 0.72f, 0.11f, 6, false, rng);
            MakeArm(arms, Vector2.zero, heading + 122f + R(rng, -10f, 10f), 0.52f, 0.09f, 5, false, rng);
            MakeArm(arms, Vector2.zero, heading + 306f + R(rng, -10f, 10f), 0.58f, 0.09f, 5, false, rng);

            Color litEdge = new Color(0.56f, 0.44f, 0.32f).linear;
            Color darkEdge = new Color(0.25f, 0.18f, 0.13f).linear;
            Color gap = new Color(0.045f, 0.03f, 0.04f).linear;
            Color depth = new Color(0.22f, 0.06f, 0.32f).linear;        // a breath of purple potion deep in the crack
            const float edge = 0.045f;
            var sun = new Vector2(0.6f, 0.8f);

            var m = new Ribbons();

            // Hub where the arms meet.
            const int hubSides = 9;
            var hub = new Vector2[hubSides];
            for (int i = 0; i < hubSides; i++)
            {
                float a = (i + R(rng, -0.2f, 0.2f)) / hubSides * Mathf.PI * 2f;
                hub[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R(rng, 0.17f, 0.23f);
            }
            for (int i = 0; i < hubSides; i++)
            {
                Vector2 a = hub[i], b = hub[(i + 1) % hubSides];
                Color c = Vector2.Dot((a + b).normalized, sun) < 0f ? litEdge : darkEdge;   // the far wall of a hole is the lit one
                m.Quad(m.Vert(a * 0.8f, c), m.Vert(a + a.normalized * edge, c), m.Vert(b + b.normalized * edge, c), m.Vert(b * 0.8f, c));
            }
            foreach (Arm arm in arms)
            {
                EdgeStrip(m, arm, 1f, edge, litEdge, darkEdge, sun);
                EdgeStrip(m, arm, -1f, edge, litEdge, darkEdge, sun);
            }

            // The gap itself covers the inner part of every edge, so joints stay clean.
            int centre = m.Vert(Vector2.zero, depth);
            var hubRing = new int[hubSides];
            for (int i = 0; i < hubSides; i++) hubRing[i] = m.Vert(hub[i], gap);
            for (int i = 0; i < hubSides; i++) m.Tri(centre, hubRing[i], hubRing[(i + 1) % hubSides]);
            foreach (Arm arm in arms)
            {
                int pl = 0, pc = 0, pr = 0;
                for (int i = 0; i < arm.points.Length; i++)
                {
                    float k = i / (float)(arm.points.Length - 1);
                    int l = m.Vert(arm.points[i] + arm.sides[i] * arm.widths[i], gap);
                    int c = m.Vert(arm.points[i], Color.Lerp(depth, gap, k * 1.4f));
                    int r = m.Vert(arm.points[i] - arm.sides[i] * arm.widths[i], gap);
                    if (i > 0)
                    {
                        m.Quad(pl, l, c, pc);
                        m.Quad(pc, c, r, pr);
                    }
                    pl = l;
                    pc = c;
                    pr = r;
                }
            }

            Mesh mesh = LoadMesh(name);
            m.Fill(mesh);
            return mesh;
        }

        static void EdgeStrip(Ribbons m, Arm arm, float side, float edge, Color lit, Color dark, Vector2 sun)
        {
            int last = arm.points.Length - 1;
            for (int i = 0; i < last; i++)
            {
                Vector2 outA = arm.sides[i] * side, outB = arm.sides[i + 1] * side;
                float ea = edge * Mathf.Lerp(1f, 0.35f, i / (float)last), eb = edge * Mathf.Lerp(1f, 0.35f, (i + 1) / (float)last);
                Color c = Vector2.Dot((outA + outB).normalized, sun) < 0f ? lit : dark;
                m.Quad(m.Vert(arm.points[i], c), m.Vert(arm.points[i] + outA * (arm.widths[i] + ea), c),
                    m.Vert(arm.points[i + 1] + outB * (arm.widths[i + 1] + eb), c), m.Vert(arm.points[i + 1], c));
            }
        }

        static void MakeArm(List<Arm> arms, Vector2 from, float headingDeg, float length, float halfWidth, int segments, bool twigs, System.Random rng)
        {
            var p = new Vector2[segments + 1];
            var w = new float[segments + 1];
            float rad = headingDeg * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            var perp = new Vector2(-dir.y, dir.x);
            float flip = rng.Next(2) == 0 ? 1f : -1f;
            for (int i = 0; i <= segments; i++)
            {
                float k = i / (float)segments;
                float zig = i == 0 || i == segments ? 0f : flip * R(rng, 0.025f, 0.075f) * (i % 2 == 0 ? 1f : -1f);
                p[i] = from + dir * (length * k) + perp * zig;
                w[i] = i == segments ? 0f : halfWidth * Mathf.Pow(1f - k, 0.75f) * R(rng, 0.75f, 1.1f);
            }
            var s = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                Vector2 along = p[Mathf.Min(i + 1, segments)] - p[Mathf.Max(i - 1, 0)];
                along.Normalize();
                s[i] = new Vector2(-along.y, along.x);
            }
            arms.Add(new Arm { points = p, sides = s, widths = w });
            if (!twigs) return;

            int at = segments / 2;
            float turn = rng.Next(2) == 0 ? 1f : -1f;
            MakeArm(arms, p[at], headingDeg + turn * R(rng, 38f, 58f), length * 0.34f, w[at] * 0.65f, 3, false, rng);
            at = Mathf.Min(segments - 2, at + 2);
            MakeArm(arms, p[at], headingDeg - turn * R(rng, 38f, 58f), length * 0.22f, w[at] * 0.65f, 3, false, rng);
        }
    }
}
