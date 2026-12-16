using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Scene part 310 (Game scene): the Lightning, Acid Fog and Blizzard disasters under Systems/Disasters, with
    /// everything they show saved in the scene and as assets:
    ///   LightningDisaster  - Strikes (pool of LightningStrike prefab instances: warning circle, bolt, water rings)
    ///                        and Effects (flash, sparks, toon scorch smoke, water sparks)
    ///   AcidFogDisaster    - Fog Surface (two drifting discs) + toon puff systems
    ///   BlizzardDisaster   - Snow (slab of streaks blown past the camera) + toon frost puffs
    /// Generated assets: Assets/Game/Meshes/DisastersB_*.asset, Assets/Game/Textures/Fx/DisastersB_*.png,
    /// Assets/Game/Materials/DisastersB_*.mat, Assets/Game/Prefabs/LightningStrike.prefab.
    /// All puffs use the toon cloud texture of the user's tornado effect so the game shares one smoke style.
    /// </summary>
    public class DisastersBPart : IScenePart
    {
        const string MeshDir = SceneContext.Root + "/Meshes";
        const string FxTextureDir = SceneContext.TexturesDir + "/Fx";
        const string ToonPuffTexturePath = "Assets/EzTornado/Textures/toon_albedo.png";
        const int StrikePoolSize = 8;
        const int FxQueue = 3100;   // after water and fog surfaces, so telegraphs are never hidden behind them

        public int Order { get { return 310; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        sealed class Kit
        {
            public Material puff, glow, snow, bolt, warn, water, fog;
            public Mesh disc, ring, fill, fence, waterRing;
        }

        public void Build(SceneContext ctx)
        {
            Transform disasters = ctx.Group(ctx.systems, "Disasters");
            Kit kit = BuildAssets();
            BuildLightning(ctx, disasters, kit);
            BuildAcidFog(ctx, disasters, kit);
            BuildBlizzard(ctx, disasters, kit);
        }

        // =====================================================================================================
        //  Assets
        // =====================================================================================================

        static Kit BuildAssets()
        {
            var kit = new Kit();

            // ---- textures ----
            Texture2D toonPuff = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonPuffTexturePath);
            Texture2D glow = MakeTexture("DisastersB_Glow", 128, 128, false, false, GlowPixel);
            Texture2D gradient = MakeTexture("DisastersB_Gradient", 4, 64, false, false, GradientPixel);
            Texture2D boltCore = MakeTexture("DisastersB_BoltCore", 4, 32, false, false, BoltCorePixel);
            Texture2D acidNoise = MakeTexture("DisastersB_AcidNoise", 256, 256, true, true, AcidPixel);
            if (toonPuff == null)
            {
                Debug.LogWarning("[PG] DisastersBPart: " + ToonPuffTexturePath + " is missing; puffs fall back to soft dots.");
                toonPuff = glow;
            }

            // ---- materials (URP only) ----
            // Toon cloud puffs: tinted per system through the particle colour.
            kit.puff = Finish(SceneContext.Mat("DisastersB_ToonPuff", Color.white, SceneContext.MatKind.Particle, transparent: true), toonPuff, -1);
            FxArt.Sheet(kit.puff, FxArt.Smoke, new Color(1.1f, 1.1f, 1.1f, 1f));
            // Soft additive dot: flash and sparks.
            kit.glow = Finish(SceneContext.Mat("DisastersB_Glow", Color.white, SceneContext.MatKind.Particle, additive: true), glow, FxQueue);
            // Snow streaks: alpha blended so they stay visible against a bright, foggy sky.
            kit.snow = Finish(SceneContext.Mat("DisastersB_Snow", new Color(1f, 1f, 1f, 0.95f), SceneContext.MatKind.Particle, transparent: true), glow, -1);
            // Bolt: bright core with soft edges across the line width.
            kit.bolt = Finish(SceneContext.Mat("DisastersB_Bolt", new Color(2.3f, 2.1f, 1.5f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), boltCore, FxQueue);
            // Warning circle / electrified water: alpha comes from the gradient texture (v), colour from a property block.
            kit.warn = Finish(SceneContext.Mat("DisastersB_StrikeWarn", new Color(1f, 0.78f, 0.08f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), gradient, FxQueue);
            kit.water = Finish(SceneContext.Mat("DisastersB_StrikeWater", new Color(0.30f, 0.95f, 1.30f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), gradient, FxQueue);
            // Acid fog surface: seen from above and from inside.
            kit.fog = Finish(SceneContext.Mat("DisastersB_AcidFog", new Color(1f, 1f, 1f, 0.58f), SceneContext.MatKind.Unlit, transparent: true, doubleSided: true), acidNoise, -1);

            // ---- meshes (unit radius, XZ plane; rows are radius / height / gradient v) ----
            kit.disc = LoopMesh("DisastersB_Disc", 64, new[] { 0f, 1f }, new[] { 0f, 0f }, new[] { 0f, 0f }, true);
            kit.ring = LoopMesh("DisastersB_StrikeRing", 48, new[] { 0.62f, 0.92f, 1f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0.45f, 1f }, false);
            kit.fill = LoopMesh("DisastersB_StrikeFill", 48, new[] { 0f, 0.88f, 1f }, new[] { 0f, 0f, 0f }, new[] { 0.35f, 0.5f, 0.95f }, false);
            kit.fence = LoopMesh("DisastersB_StrikeFence", 48, new[] { 1f, 1f, 1f }, new[] { -1f, 0f, 1f }, new[] { 0.9f, 0.9f, 0f }, false);
            kit.waterRing = LoopMesh("DisastersB_WaterRing", 72, new[] { 0.90f, 0.985f, 1f }, new[] { 0f, 0f, 0f }, new[] { 0f, 1f, 0.6f }, false);
            return kit;
        }

        /// <summary>Assigns the texture, optionally a render queue, and turns instancing off (these are driven by property blocks).</summary>
        static Material Finish(Material mat, Texture tex, int queue)
        {
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (queue > 0) mat.renderQueue = queue;
            mat.enableInstancing = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------ textures ------------------------------------------------

        /// <summary>Draws a texture procedurally and saves it as Assets/Game/Textures/Fx/{name}.png (regenerated on every build).</summary>
        static Texture2D MakeTexture(string name, int width, int height, bool repeat, bool mips, System.Func<float, float, Color> pixel)
        {
            SceneContext.EnsureFolder(FxTextureDir);
            string path = FxTextureDir + "/" + name + ".png";
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var px = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    px[y * width + x] = pixel((x + 0.5f) / width, (y + 0.5f) / height);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                TextureWrapMode wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                bool changed = importer.textureType != TextureImporterType.Default || importer.wrapMode != wrap
                               || importer.mipmapEnabled != mips || !importer.alphaIsTransparency
                               || importer.textureCompression != TextureImporterCompression.Uncompressed;
                if (changed)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = true;
                    importer.sRGBTexture = true;
                    importer.mipmapEnabled = mips;
                    importer.wrapMode = wrap;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color GlowPixel(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f);
            return new Color(1f, 1f, 1f, Mathf.Pow(a, 2.2f));
        }

        /// <summary>Alpha = v. Meshes put their per-row opacity in uv.y.</summary>
        static Color GradientPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, Mathf.Clamp01(v));
        }

        /// <summary>Across a line's width: solid core, soft edges.</summary>
        static Color BoltCorePixel(float u, float v)
        {
            float e = 1f - Mathf.Abs(2f * v - 1f);
            return new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 0.55f, e));
        }

        /// <summary>Tileable, toon-banded sickly green blotches for the fog surface.</summary>
        static Color AcidPixel(float u, float v)
        {
            float n = Fbm(u, v, 11);
            float m = Fbm(u, v, 47);
            float band = Mathf.Round(Mathf.SmoothStep(0.25f, 0.75f, n) * 3f) / 3f;       // four flat bands
            Color c = Color.Lerp(new Color(0.28f, 0.60f, 0.10f), new Color(0.76f, 0.96f, 0.30f), band);
            c.a = Mathf.Lerp(0.55f, 1f, Mathf.Round(Mathf.SmoothStep(0.2f, 0.8f, m) * 2f) / 2f);
            return c;
        }

        static float Fbm(float u, float v, int seed)
        {
            return 0.55f * ValueNoise(u, v, 4, seed) + 0.30f * ValueNoise(u, v, 8, seed + 1) + 0.15f * ValueNoise(u, v, 16, seed + 2);
        }

        /// <summary>Value noise that repeats every 1 in u and v (period = lattice cells per tile).</summary>
        static float ValueNoise(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period;
            int ya = ((y0 % period) + period) % period, yb = (ya + 1) % period;
            float a = Mathf.Lerp(Hash(xa, ya, seed), Hash(xb, ya, seed), fx);
            float b = Mathf.Lerp(Hash(xa, yb, seed), Hash(xb, yb, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777215f;
            }
        }

        // ------------------------------------------------ meshes ------------------------------------------------

        /// <summary>
        /// Concentric loops joined into strips, saved as Assets/Game/Meshes/{name}.asset. One row per loop: its
        /// radius, its height and (unless planarUv) the gradient v that sets its opacity. planarUv maps the XZ
        /// footprint onto 0..1 instead (fog disc).
        /// </summary>
        static Mesh LoopMesh(string name, int segments, float[] radii, float[] heights, float[] vCoords, bool planarUv)
        {
            int rows = radii.Length, cols = segments + 1;
            var verts = new Vector3[rows * cols];
            var normals = new Vector3[rows * cols];
            var uvs = new Vector2[rows * cols];
            for (int r = 0; r < rows; r++)
            {
                for (int s = 0; s < cols; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * radii[r], z = Mathf.Sin(a) * radii[r];
                    int i = r * cols + s;
                    verts[i] = new Vector3(x, heights[r], z);
                    normals[i] = Vector3.up;
                    uvs[i] = planarUv ? new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f) : new Vector2(s / (float)segments, vCoords[r]);
                }
            }
            var tris = new int[(rows - 1) * segments * 6];
            int t = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a0 = r * cols + s, a1 = a0 + 1, b0 = a0 + cols, b1 = b0 + 1;
                    tris[t++] = a0; tris[t++] = a1; tris[t++] = b0;
                    tris[t++] = a1; tris[t++] = b1; tris[t++] = b0;
                }
            }

            SceneContext.EnsureFolder(MeshDir);
            string path = MeshDir + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = name };
            else mesh.Clear();
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // ------------------------------------------------ object helpers ------------------------------------------------

        static MeshRenderer MeshChild(SceneContext ctx, string name, Transform parent, Mesh mesh, Material mat)
        {
            GameObject go = ctx.Create(name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            Quiet(r);
            return r;
        }

        static void Quiet(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static LineRenderer Line(SceneContext ctx, string name, Transform parent, Material mat, int points, float width)
        {
            GameObject go = ctx.Create(name, parent);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.positionCount = points;
            for (int i = 0; i < points; i++) lr.SetPosition(i, new Vector3(0f, (points - 1 - i) * 10f, 0f));   // placeholder; set per strike
            lr.widthCurve = AnimationCurve.Linear(0f, 1.15f, 1f, 0.8f);
            lr.widthMultiplier = width;
            lr.numCornerVertices = 2;
            lr.numCapVertices = 2;
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            Quiet(lr);
            lr.enabled = false;
            return lr;
        }

        /// <summary>
        /// A world-space particle system that is always "playing" with an emission rate of 0: runtime code either
        /// sets the rate or calls Emit, so nothing shows until a disaster asks for it.
        /// </summary>
        static ParticleSystem Particles(SceneContext ctx, string name, Transform parent, Material mat, int maxParticles)
        {
            GameObject go = ctx.Create(name, parent);
            var ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = 0f;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (rend == null) rend = go.AddComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            Quiet(rend);
            return ps;
        }

        static ParticleSystem.MinMaxCurve Range(float min, float max) { return new ParticleSystem.MinMaxCurve(min, max); }

        static ParticleSystem.MinMaxGradient Tints(Color a, Color b) { return new ParticleSystem.MinMaxGradient(a, b); }

        /// <summary>Multiplier curve from (time, value) pairs.</summary>
        static ParticleSystem.MinMaxCurve Curve(params float[] timeValuePairs)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i + 1 < timeValuePairs.Length; i += 2) curve.AddKey(timeValuePairs[i], timeValuePairs[i + 1]);
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            return new ParticleSystem.MinMaxCurve(1f, curve);
        }

        /// <summary>Alpha 0 -> 1 by inEnd, held until outStart, 0 at the end of the particle's life.</summary>
        static ParticleSystem.MinMaxGradient AlphaRamp(float inEnd, float outStart)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inEnd),
                    new GradientAlphaKey(1f, outStart), new GradientAlphaKey(0f, 1f),
                });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static ParticleSystem.MinMaxGradient FadeOut()
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            return new ParticleSystem.MinMaxGradient(g);
        }

        static void ShapeUpHemisphere(ParticleSystem ps, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);     // dome up
        }

        static void ShapeBox(ParticleSystem ps, Vector3 size)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = size;
        }

        /// <summary>Shared look of every toon puff: slight tilt only (the texture has its light baked from above), pops in, shrinks out.</summary>
        static void ToonPuffLook(ParticleSystem ps, float inEnd, float outStart)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = Range(-0.45f, 0.45f);
            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = Range(-0.25f, 0.25f);
            FxArt.Flipbook(ps, 0.18f, 0.86f);
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = AlphaRamp(inEnd, outStart);
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = Curve(0f, 0.25f, 0.25f, 1f, 0.75f, 1f, 1f, 0.2f);
        }

        // =====================================================================================================
        //  Lightning (Yellow)
        // =====================================================================================================

        static void BuildLightning(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject root = ctx.Create("LightningDisaster", parent);
            var disaster = root.AddComponent<LightningDisaster>();

            // ---- pool of strikes (instances of one prefab, inactive while idle) ----
            Transform pool = ctx.Create("Strikes", root.transform).transform;
            GameObject prefab = BuildStrikePrefab(ctx, pool, kit);
            var strikes = new LightningStrike[StrikePoolSize];
            for (int i = 0; i < StrikePoolSize; i++)
            {
                GameObject inst = prefab != null ? PrefabUtility.InstantiatePrefab(prefab, pool) as GameObject : null;
                if (inst == null) inst = BuildStrike(ctx, pool, kit);       // prefab could not be saved: plain scene objects
                inst.name = "Strike " + i;
                inst.SetActive(false);
                strikes[i] = inst.GetComponent<LightningStrike>();
            }
            disaster.strikes = strikes;

            // ---- shared impact effects ----
            Transform fx = ctx.Create("Effects", root.transform).transform;

            ParticleSystem flash = Particles(ctx, "Flash", fx, kit.glow, 16);
            {
                ParticleSystem.MainModule main = flash.main;
                main.startLifetime = 0.22f;
                main.startSpeed = 0f;
                main.startSize = Range(24f, 32f);
                main.startColor = new Color(1f, 0.96f, 0.80f, 0.85f);
                ParticleSystem.ShapeModule shape = flash.shape;
                shape.enabled = false;
                ParticleSystem.ColorOverLifetimeModule col = flash.colorOverLifetime;
                col.enabled = true;
                col.color = FadeOut();
                ParticleSystem.SizeOverLifetimeModule size = flash.sizeOverLifetime;
                size.enabled = true;
                size.size = Curve(0f, 0.55f, 0.25f, 1f, 1f, 1.25f);
                flash.GetComponent<ParticleSystemRenderer>().maxParticleSize = 4f;     // may fill the screen up close
            }

            ParticleSystem sparks = Particles(ctx, "Sparks", fx, kit.glow, 96);
            {
                ParticleSystem.MainModule main = sparks.main;
                main.startLifetime = Range(0.25f, 0.6f);
                main.startSpeed = Range(7f, 18f);
                main.startSize = Range(0.14f, 0.32f);
                main.startColor = Tints(new Color(1f, 0.88f, 0.35f, 1f), new Color(1f, 1f, 0.9f, 1f));
                main.gravityModifier = 2f;
                ShapeUpHemisphere(sparks, 0.4f);
                ParticleSystem.ColorOverLifetimeModule col = sparks.colorOverLifetime;
                col.enabled = true;
                col.color = FadeOut();
                var rend = sparks.GetComponent<ParticleSystemRenderer>();
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = 0.05f;
                rend.lengthScale = 2f;
            }

            ParticleSystem smoke = Particles(ctx, "Scorch Smoke", fx, kit.puff, 32);
            {
                ParticleSystem.MainModule main = smoke.main;
                main.startLifetime = Range(1.0f, 1.7f);
                main.startSpeed = Range(0.6f, 1.8f);
                main.startSize = Range(1.2f, 2.4f);
                main.startColor = Tints(new Color(0.30f, 0.30f, 0.34f, 0.9f), new Color(0.50f, 0.49f, 0.52f, 0.9f));
                main.gravityModifier = -0.06f;      // drifts up
                ShapeUpHemisphere(smoke, 1.2f);
                ToonPuffLook(smoke, 0.08f, 0.6f);
            }

            ParticleSystem waterSparks = Particles(ctx, "Water Sparks", fx, kit.glow, 64);
            {
                ParticleSystem.MainModule main = waterSparks.main;
                main.startLifetime = Range(0.2f, 0.5f);
                main.startSpeed = Range(2f, 7f);
                main.startSize = Range(0.18f, 0.45f);
                main.startColor = Tints(new Color(0.35f, 0.95f, 1f, 1f), new Color(0.9f, 1f, 1f, 1f));
                main.gravityModifier = 1f;
                ShapeUpHemisphere(waterSparks, 0.6f);
                ParticleSystem.ColorOverLifetimeModule col = waterSparks.colorOverLifetime;
                col.enabled = true;
                col.color = FadeOut();
                var rend = waterSparks.GetComponent<ParticleSystemRenderer>();
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = 0.06f;
                rend.lengthScale = 2f;
            }

            disaster.flashFx = flash;
            disaster.sparkFx = sparks;
            disaster.smokeFx = smoke;
            disaster.waterSparkFx = waterSparks;
        }

        static GameObject BuildStrikePrefab(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject temp = BuildStrike(ctx, parent, kit);
            temp.name = "LightningStrike";
            return SceneContext.SavePrefabAsset(temp, "LightningStrike");
        }

        static GameObject BuildStrike(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject go = ctx.Create("Strike", parent);
            var strike = go.AddComponent<LightningStrike>();
            float r = LightningDisaster.StrikeRadius;
            float wr = LightningDisaster.ElectrifyRadius;

            MeshRenderer ring = MeshChild(ctx, "Warning Ring", go.transform, kit.ring, kit.warn);
            ring.transform.localScale = new Vector3(r, 1f, r);
            MeshRenderer fill = MeshChild(ctx, "Warning Fill", go.transform, kit.fill, kit.warn);
            fill.transform.localPosition = new Vector3(0f, -0.03f, 0f);
            fill.transform.localScale = new Vector3(r * 0.5f, 1f, r * 0.5f);
            MeshRenderer fence = MeshChild(ctx, "Warning Fence", go.transform, kit.fence, kit.warn);
            fence.transform.localScale = new Vector3(r, 1.2f, r);

            MeshRenderer waterRing = MeshChild(ctx, "Electrified Water Ring", go.transform, kit.waterRing, kit.water);
            waterRing.transform.localScale = new Vector3(wr, 1f, wr);
            waterRing.gameObject.SetActive(false);
            MeshRenderer waterShock = MeshChild(ctx, "Electrified Water Shock", go.transform, kit.waterRing, kit.water);
            waterShock.transform.localScale = new Vector3(wr * 0.5f, 1f, wr * 0.5f);
            waterShock.gameObject.SetActive(false);

            strike.ring = ring.transform;
            strike.fill = fill.transform;
            strike.fence = fence.transform;
            strike.ringRenderer = ring;
            strike.fillRenderer = fill;
            strike.fenceRenderer = fence;
            strike.waterRing = waterRing.transform;
            strike.waterShock = waterShock.transform;
            strike.waterRingRenderer = waterRing;
            strike.waterShockRenderer = waterShock;
            strike.bolt = Line(ctx, "Bolt", go.transform, kit.bolt, LightningStrike.BoltPoints, strike.boltWidth);
            strike.branch = Line(ctx, "Bolt Fork", go.transform, kit.bolt, LightningStrike.BranchPoints, strike.branchWidth);
            return go;
        }

        // =====================================================================================================
        //  Acid fog (Green)
        // =====================================================================================================

        static void BuildAcidFog(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject root = ctx.Create("AcidFogDisaster", parent);
            var disaster = root.AddComponent<AcidFogDisaster>();

            // ---- fog surface: two discs drifting over each other (hidden until a green potion lands) ----
            GameObject surface = ctx.Create("Fog Surface", root.transform);
            surface.transform.position = new Vector3(0f, RegionMap.AcidTop, 0f);
            MeshRenderer layerA = MeshChild(ctx, "Fog Layer A", surface.transform, kit.disc, kit.fog);
            layerA.transform.localScale = new Vector3(160f, 1f, 160f);
            layerA.sortingOrder = 1;
            MeshRenderer layerB = MeshChild(ctx, "Fog Layer B", surface.transform, kit.disc, kit.fog);
            layerB.transform.localPosition = new Vector3(0f, -0.3f, 0f);
            layerB.transform.localScale = new Vector3(150f, 1f, 150f);
            surface.SetActive(false);

            // ---- billows on the surface around the player ----
            ParticleSystem puffs = Particles(ctx, "Surface Puffs", root.transform, kit.puff, 96);
            {
                ParticleSystem.MainModule main = puffs.main;
                main.startLifetime = Range(2.6f, 3.8f);
                main.startSpeed = 0f;
                main.startSize = Range(2.2f, 4.4f);
                main.startColor = Tints(new Color(0.42f, 0.78f, 0.16f, 0.62f), new Color(0.72f, 0.92f, 0.30f, 0.62f));
                main.gravityModifier = -0.02f;      // slowly rising
                ShapeBox(puffs, new Vector3(44f, 0.3f, 44f));
                ToonPuffLook(puffs, 0.15f, 0.7f);
            }

            // ---- vent at the impact point ----
            ParticleSystem bubbles = Particles(ctx, "Origin Bubbles", root.transform, kit.puff, 48);
            {
                ParticleSystem.MainModule main = bubbles.main;
                main.startLifetime = Range(1.0f, 1.8f);
                main.startSpeed = Range(1.5f, 4f);
                main.startSize = Range(0.5f, 1.5f);
                main.startColor = Tints(new Color(0.50f, 0.88f, 0.18f, 0.85f), new Color(0.82f, 1f, 0.40f, 0.85f));
                ParticleSystem.ShapeModule shape = bubbles.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 24f;
                shape.radius = 3.2f;
                shape.rotation = new Vector3(-90f, 0f, 0f);     // straight up
                ToonPuffLook(bubbles, 0.1f, 0.75f);
            }

            ParticleSystem burst = Particles(ctx, "Origin Burst", root.transform, kit.puff, 32);
            {
                ParticleSystem.MainModule main = burst.main;
                main.startLifetime = Range(1.4f, 2.4f);
                main.startSpeed = Range(5f, 11f);
                main.startSize = Range(2.2f, 4.6f);
                main.startColor = Tints(new Color(0.45f, 0.82f, 0.16f, 0.78f), new Color(0.78f, 0.96f, 0.32f, 0.78f));
                ShapeUpHemisphere(burst, 1.5f);
                ParticleSystem.LimitVelocityOverLifetimeModule limit = burst.limitVelocityOverLifetime;
                limit.enabled = true;       // a poof: fast out, then hangs
                limit.limit = 1f;
                limit.dampen = 0.15f;
                ToonPuffLook(burst, 0.06f, 0.6f);
            }

            disaster.surface = surface.transform;
            disaster.layerA = layerA.transform;
            disaster.layerB = layerB.transform;
            disaster.layerARenderer = layerA;
            disaster.layerBRenderer = layerB;
            disaster.surfacePuffs = puffs;
            disaster.originBubbles = bubbles;
            disaster.originBurst = burst;
        }

        // =====================================================================================================
        //  Blizzard (White)
        // =====================================================================================================

        static void BuildBlizzard(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject root = ctx.Create("BlizzardDisaster", parent);
            var disaster = root.AddComponent<BlizzardDisaster>();

            // ---- snow: a slab upwind of the camera; flakes fly along the emitter's forward axis ----
            ParticleSystem snow = Particles(ctx, "Snow", root.transform, kit.snow, 600);
            {
                ParticleSystem.MainModule main = snow.main;
                main.startLifetime = disaster.snowLifetime;
                main.startSpeed = Range(11.5f, 14.5f);
                main.startSize = Range(0.07f, 0.16f);
                main.startColor = Tints(new Color(1f, 1f, 1f, 0.7f), new Color(0.92f, 0.96f, 1f, 1f));
                ParticleSystem.ShapeModule shape = snow.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(36f, 18f, 4f);
                shape.randomDirectionAmount = 0.04f;

                ParticleSystem.NoiseModule noise = snow.noise;
                noise.enabled = true;       // swirls
                noise.strength = 1.4f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.6f;
                noise.octaveCount = 1;
                noise.quality = ParticleSystemNoiseQuality.Low;
                noise.damping = true;

                // Flakes die on the map's static colliders, so roofs and walls really keep the snow out.
                ParticleSystem.CollisionModule collision = snow.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.mode = ParticleSystemCollisionMode.Collision3D;
                collision.quality = ParticleSystemCollisionQuality.Low;
                collision.voxelSize = 0.8f;
                collision.collidesWith = (1 << SceneContext.Layer(GameLayers.Terrain)) | (1 << SceneContext.Layer(GameLayers.Structure));
                collision.enableDynamicColliders = false;
                collision.sendCollisionMessages = false;
                collision.bounce = 0f;
                collision.dampen = 0f;
                collision.lifetimeLoss = 1f;
                collision.radiusScale = 0.5f;

                ParticleSystem.ColorOverLifetimeModule col = snow.colorOverLifetime;
                col.enabled = true;
                col.color = AlphaRamp(0.12f, 0.85f);

                var rend = snow.GetComponent<ParticleSystemRenderer>();
                rend.renderMode = ParticleSystemRenderMode.Stretch;
                rend.velocityScale = 0.03f;
                rend.lengthScale = 2f;
                rend.cameraVelocityScale = 0f;
            }
            snow.transform.localPosition = new Vector3(0f, 30f, 0f);
            snow.transform.localRotation = Quaternion.LookRotation(new Vector3(1f, -0.25f, 0f).normalized, Vector3.up);

            // ---- spindrift: toon puffs blown along the ground around the player ----
            ParticleSystem frost = Particles(ctx, "Ground Frost", root.transform, kit.puff, 48);
            {
                ParticleSystem.MainModule main = frost.main;
                main.startLifetime = Range(1.6f, 2.4f);
                main.startSpeed = Range(3f, 6.5f);
                main.startSize = Range(1.6f, 3.4f);
                main.startColor = Tints(new Color(0.84f, 0.93f, 1f, 0.42f), new Color(1f, 1f, 1f, 0.42f));
                ShapeBox(frost, new Vector3(30f, 0.2f, 30f));
                ToonPuffLook(frost, 0.2f, 0.65f);
            }

            disaster.snow = snow;
            disaster.groundFrost = frost;
        }
    }
}
