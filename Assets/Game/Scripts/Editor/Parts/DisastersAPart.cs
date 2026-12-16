using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 300, Game scene. Builds the Fire and Flood disasters under Systems/Disasters with everything they show
    /// as saved Hierarchy objects and assets: the pooled flame emitters (prefab Assets/Game/Prefabs/FlameEmitter),
    /// the ground fire, impact burst and steam, the flood's wave front, splash and shoreline foam, and the particle
    /// materials. Every puff uses the toon cloud texture of the EzTornado effect so the game shares one look.
    /// Also bakes the fire volume of every Burnable the environment part placed.
    /// </summary>
    public class DisastersAPart : IScenePart
    {
        public const int FlamePoolSize = 24;
        const string ToonPuffPath = "Assets/EzTornado/Textures/toon_albedo.png";
        const int QueueOffset = 10;     // draw after the water, ice and fog surfaces

        public int Order { get { return 300; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        Material flameMat, smokeMat, steamMat, emberMat, foamMat, dropletMat;

        public void Build(SceneContext ctx)
        {
            MakeMaterials();
            Transform disasters = ctx.Group(ctx.systems, "Disasters");
            BuildFire(ctx, disasters);
            BuildFlood(ctx, disasters);
            BakeBurnables(ctx);
        }

        // ------------------------------------------------ materials ------------------------------------------------

        void MakeMaterials()
        {
            Texture2D puff = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonPuffPath);
            if (puff == null)
                Debug.LogWarning("[PG] DisastersAPart: toon puff texture not found at " + ToonPuffPath + "; fire and flood puffs will be plain quads.");
            Sprite dotSprite = UiKit.MakeIcon("FireFloodSoftDot", 64, SoftDot);
            Texture2D dot = dotSprite != null ? dotSprite.texture : null;

            // Tints above 1 lift the grey cloud texture to full brightness (and into bloom for the flames).
            flameMat = ParticleMat("FireFlamePuff", new Color(1.9f, 1.7f, 1.5f, 1f), puff, false);
            smokeMat = ParticleMat("FireSmokePuff", new Color(1f, 1f, 1f, 1f), puff, false);
            steamMat = ParticleMat("FireSteamPuff", new Color(1.35f, 1.37f, 1.4f, 1f), puff, false);
            emberMat = ParticleMat("FireEmber", new Color(2.4f, 1.5f, 0.6f, 1f), dot, true);
            foamMat = ParticleMat("FloodFoamPuff", new Color(1.32f, 1.38f, 1.45f, 1f), puff, false);
            FxArt.Sheet(flameMat, FxArt.Flame, new Color(1.9f, 1.75f, 1.6f, 1f));
            FxArt.Sheet(smokeMat, FxArt.Smoke, new Color(1f, 1f, 1f, 0.8f));
            FxArt.Sheet(steamMat, FxArt.Smoke, new Color(1.1f, 1.12f, 1.15f, 1f));
            FxArt.Sheet(foamMat, FxArt.Smoke, new Color(1.1f, 1.14f, 1.2f, 1f));
            dropletMat = ParticleMat("FloodDroplet", new Color(0.85f, 0.95f, 1.1f, 1f), dot, false);
        }

        static Color SoftDot(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f);
            return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
        }

        static Material ParticleMat(string name, Color tint, Texture2D texture, bool additive)
        {
            Material m = SceneContext.Mat(name, tint, SceneContext.MatKind.Particle, true, 0f, default(Color), additive);
            if (texture != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
            }
            if (m.HasProperty("_QueueOffset")) m.SetFloat("_QueueOffset", QueueOffset);
            m.renderQueue = (int)RenderQueue.Transparent + QueueOffset;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------ fire ------------------------------------------------

        void BuildFire(SceneContext ctx, Transform parent)
        {
            GameObject root = ctx.Create("FireDisaster", parent);
            FireDisaster fire = root.AddComponent<FireDisaster>();

            // The pooled emitter is a prefab, so one edit restyles every flame in the game.
            GameObject template = BuildEmitter("FlameEmitter", null, false);
            GameObject prefab = SceneContext.SavePrefabAsset(template, "FlameEmitter");

            Transform poolRoot = ctx.Create("FlamePool", root.transform).transform;
            var pool = new FlameEmitter[FlamePoolSize];
            for (int i = 0; i < FlamePoolSize; i++)
            {
                string name = "Flame " + i.ToString("00");
                GameObject go;
                if (prefab != null)
                {
                    go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, poolRoot);
                    go.name = name;
                }
                else go = BuildEmitter(name, poolRoot, false);
                go.SetActive(false);
                if (prefab != null) PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                pool[i] = go.GetComponent<FlameEmitter>();
            }
            fire.flamePool = pool;

            GameObject ground = BuildEmitter("GroundFire", root.transform, true);
            ground.SetActive(false);
            fire.groundFire = ground.GetComponent<FlameEmitter>();

            fire.impactBurst = MakeImpactBurst(root.transform);
            fire.steam = MakeSteam(root.transform);
        }

        /// <summary>Flames + smoke + embers under one FlameEmitter. patch = the bigger, disc-shaped ground fire.</summary>
        GameObject BuildEmitter(string name, Transform parent, bool patch)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            FlameEmitter emitter = go.AddComponent<FlameEmitter>();

            ParticleSystem flames = NewSystem("Flames", go.transform, flameMat, patch ? 48 : 30, true, 1f);
            Lifetime(flames, 0.9f, 1.5f);
            StartSize(flames, 2.6f, 4.4f);
            Rate(flames, patch ? 16f : 11f);
            Velocity(flames, new Vector3(-0.1f, 0.2f, -0.1f), new Vector3(0.1f, 0.7f, 0.1f));
            FxArt.StandingFlame(flames);

            ParticleSystem smoke = NewSystem("Smoke", go.transform, smokeMat, patch ? 14 : 10, true, 1f);
            Lifetime(smoke, 2.2f, 3.2f);
            StartSize(smoke, 1.8f, 3.0f);
            Rate(smoke, patch ? 3.2f : 2.6f);
            Velocity(smoke, new Vector3(-0.5f, 2.2f, -0.5f), new Vector3(0.5f, 3.8f, 0.5f));
            ColorOverLife(smoke, SmokeGradient());
            SizeOverLife(smoke, new Keyframe(0f, 0.5f), new Keyframe(1f, 1.5f));
            Spin(smoke, 0.5f);

            ParticleSystem embers = NewSystem("Embers", go.transform, emberMat, patch ? 12 : 8, true, 1f);
            Lifetime(embers, 1.0f, 1.8f);
            StartSize(embers, 0.10f, 0.22f);
            Rate(embers, patch ? 4f : 3f);
            Velocity(embers, new Vector3(-1f, 2.5f, -1f), new Vector3(1f, 5f, 1f));
            ColorOverLife(embers, Grad(
                new[] { CK(1f, 0.85f, 0.40f, 0f), CK(1f, 0.40f, 0.08f, 1f) },
                new[] { AK(1f, 0f), AK(1f, 0.6f), AK(0f, 1f) }));
            ParticleSystem.NoiseModule noise = embers.noise;
            noise.enabled = true;
            noise.strength = 0.8f;
            noise.frequency = 0.6f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            // FlameEmitter.Attach scales these shapes to the burning object: a box for objects, a flat disc for the patch.
            if (patch)
            {
                Ball(flames, new Vector3(12f, 0.6f, 12f));
                Ball(smoke, new Vector3(10f, 0.4f, 10f));
                Ball(embers, new Vector3(12f, 0.6f, 12f));
            }
            else
            {
                Box(flames, new Vector3(3f, 3f, 3f));
                Box(smoke, new Vector3(2.4f, 1.2f, 2.4f));
                Box(embers, new Vector3(3f, 3f, 3f));
            }

            emitter.flames = flames;
            emitter.smoke = smoke;
            emitter.embers = embers;
            return go;
        }

        ParticleSystem MakeImpactBurst(Transform parent)
        {
            ParticleSystem burst = NewSystem("ImpactBurst", parent, flameMat, 26, false, 1.2f);
            Lifetime(burst, 0.7f, 1.3f);
            StartSize(burst, 3.0f, 5.5f);
            StartSpeed(burst, 5f, 11f);
            Bursts(burst, new ParticleSystem.Burst(0f, (short)24));
            ParticleSystem.ShapeModule shape = burst.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 1.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);     // dome up
            Drag(burst, 2.2f);
            Spin(burst, 0.6f);
            ParticleSystemRenderer burstLook = burst.GetComponent<ParticleSystemRenderer>();
            burstLook.sharedMaterial = FxArt.Sheet(ParticleMat("FireBurst", Color.white, null, false), FxArt.Fireball, new Color(1.8f, 1.6f, 1.45f, 1f));
            FxArt.Flipbook(burst, 0.05f, 0.95f);

            ParticleSystem smoke = NewSystem("ImpactSmoke", burst.transform, smokeMat, 12, false, 1.2f);
            Lifetime(smoke, 1.6f, 2.6f);
            StartSize(smoke, 2.2f, 3.8f);
            StartSpeed(smoke, 1f, 3f);
            Bursts(smoke, new ParticleSystem.Burst(0.05f, (short)10));
            Ball(smoke, new Vector3(3f, 2f, 3f));
            Velocity(smoke, new Vector3(-0.4f, 1.8f, -0.4f), new Vector3(0.4f, 3.4f, 0.4f));
            ColorOverLife(smoke, SmokeGradient());
            SizeOverLife(smoke, new Keyframe(0f, 0.5f), new Keyframe(1f, 1.5f));
            Spin(smoke, 0.5f);
            return burst;
        }

        ParticleSystem MakeSteam(Transform parent)
        {
            // Emitted by script (FireDisaster.EmitSteam) wherever a fire is put out.
            ParticleSystem steam = NewSystem("Steam", parent, steamMat, 110, true, 1f);
            ManualEmission(steam);
            Lifetime(steam, 2f, 3.2f);
            StartSize(steam, 1.6f, 3.2f);
            Velocity(steam, new Vector3(-0.6f, 1.2f, -0.6f), new Vector3(0.6f, 2.6f, 0.6f));
            ColorOverLife(steam, Grad(
                new[] { CK(1f, 1f, 1f, 0f), CK(0.92f, 0.95f, 1f, 1f) },
                new[] { AK(0f, 0f), AK(0.85f, 0.15f), AK(0.5f, 0.6f), AK(0f, 1f) }));
            SizeOverLife(steam, new Keyframe(0f, 0.45f), new Keyframe(1f, 1.5f));
            Spin(steam, 0.5f);
            return steam;
        }

        // ------------------------------------------------ flood ------------------------------------------------

        void BuildFlood(SceneContext ctx, Transform parent)
        {
            GameObject root = ctx.Create("FloodDisaster", parent);
            FloodDisaster flood = root.AddComponent<FloodDisaster>();

            // A ring of foam that races out from the impact in three ripples and slows down.
            ParticleSystem wave = NewSystem("WaveFront", root.transform, foamMat, 96, false, 1.5f);
            Lifetime(wave, 2.2f, 2.9f);
            StartSize(wave, 2.2f, 3.6f);
            StartSpeed(wave, 12f, 16f);
            Bursts(wave, new ParticleSystem.Burst(0f, (short)30), new ParticleSystem.Burst(0.35f, (short)30), new ParticleSystem.Burst(0.7f, (short)30));
            ParticleSystem.ShapeModule ring = wave.shape;
            ring.enabled = true;
            ring.shapeType = ParticleSystemShapeType.Circle;
            ring.radius = 2.5f;
            ring.radiusThickness = 0f;
            ring.arc = 360f;
            ring.rotation = new Vector3(90f, 0f, 0f);       // lay the circle flat on the ground
            Drag(wave, 0.55f);
            ColorOverLife(wave, FoamGradient());
            SizeOverLife(wave, new Keyframe(0f, 0.5f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1.35f));
            Spin(wave, 0.6f);

            // A fountain where the bottle smashes, with droplets.
            ParticleSystem splash = NewSystem("ImpactSplash", root.transform, foamMat, 30, false, 1.2f);
            Lifetime(splash, 1.3f, 1.9f);
            StartSize(splash, 1.5f, 2.8f);
            StartSpeed(splash, 12f, 20f);
            Gravity(splash, 1.8f);
            Bursts(splash, new ParticleSystem.Burst(0f, (short)26));
            ConeUp(splash, 16f, 1f);
            ColorOverLife(splash, FoamGradient());
            SizeOverLife(splash, new Keyframe(0f, 0.6f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0.7f));
            Spin(splash, 0.8f);

            ParticleSystem splashDrops = NewSystem("SplashDroplets", splash.transform, dropletMat, 48, false, 1.2f);
            Lifetime(splashDrops, 0.9f, 1.6f);
            StartSize(splashDrops, 0.14f, 0.32f);
            StartSpeed(splashDrops, 9f, 22f);
            Gravity(splashDrops, 2.2f);
            Bursts(splashDrops, new ParticleSystem.Burst(0f, (short)44));
            ConeUp(splashDrops, 32f, 0.8f);
            ColorOverLife(splashDrops, DropletGradient());

            // Emitted by script (FloodDisaster.EmitShore) on the waterline around the player.
            ParticleSystem foam = NewSystem("ShoreFoam", root.transform, foamMat, 64, true, 1f);
            ManualEmission(foam);
            Lifetime(foam, 0.8f, 1.2f);
            StartSize(foam, 1f, 1.8f);
            ColorOverLife(foam, FoamGradient());
            SizeOverLife(foam, new Keyframe(0f, 0.45f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.3f));
            Spin(foam, 0.8f);

            ParticleSystem drops = NewSystem("ShoreDroplets", root.transform, dropletMat, 96, true, 1f);
            ManualEmission(drops);
            Lifetime(drops, 0.4f, 0.75f);
            StartSize(drops, 0.08f, 0.2f);
            Gravity(drops, 2.6f);
            ColorOverLife(drops, DropletGradient());

            flood.waveFront = wave;
            flood.impactSplash = splash;
            flood.shoreFoam = foam;
            flood.shoreDroplets = drops;
        }

        // ------------------------------------------------ burnables ------------------------------------------------

        static void BakeBurnables(SceneContext ctx)
        {
            int count = 0;
            foreach (GameObject rootObject in ctx.scene.GetRootGameObjects())
            {
                foreach (Burnable b in rootObject.GetComponentsInChildren<Burnable>(true))
                {
                    b.BakeShape();
                    EditorUtility.SetDirty(b);
                    if (PrefabUtility.IsPartOfPrefabInstance(b)) PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                    count++;
                }
            }
            Debug.Log("[PG] DisastersAPart: fire volumes baked for " + count + " burnables; flame pool of " + FlamePoolSize + ".");
        }

        // ------------------------------------------------ gradients ------------------------------------------------

        static Gradient SmokeGradient()
        {
            return Grad(
                new[] { CK(0.20f, 0.19f, 0.18f, 0f), CK(0.34f, 0.33f, 0.32f, 1f) },
                new[] { AK(0f, 0f), AK(0.72f, 0.18f), AK(0.4f, 0.65f), AK(0f, 1f) });
        }

        static Gradient FoamGradient()
        {
            return Grad(
                new[] { CK(1f, 1f, 1f, 0f), CK(0.82f, 0.92f, 1f, 1f) },
                new[] { AK(0f, 0f), AK(0.9f, 0.12f), AK(0.6f, 0.6f), AK(0f, 1f) });
        }

        static Gradient DropletGradient()
        {
            return Grad(
                new[] { CK(0.85f, 0.94f, 1f, 0f), CK(0.75f, 0.90f, 1f, 1f) },
                new[] { AK(1f, 0f), AK(1f, 0.7f), AK(0f, 1f) });
        }

        static Gradient Grad(GradientColorKey[] colours, GradientAlphaKey[] alphas)
        {
            var g = new Gradient();
            g.SetKeys(colours, alphas);
            return g;
        }

        static GradientColorKey CK(float r, float g, float b, float time) { return new GradientColorKey(new Color(r, g, b, 1f), time); }
        static GradientAlphaKey AK(float alpha, float time) { return new GradientAlphaKey(alpha, time); }

        // ------------------------------------------------ particle system helpers ------------------------------------------------

        /// <summary>A stopped, world-space particle system with no emission and no shape; the callers add what they need.</summary>
        ParticleSystem NewSystem(string name, Transform parent, Material material, int maxParticles, bool looping, float duration)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = looping;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = 0f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.minParticleSize = 0f;
            r.maxParticleSize = 2f;
            if (material == smokeMat || material == steamMat || material == foamMat) FxArt.Flipbook(ps, 0.18f, 0.86f);
            return ps;
        }

        static void Lifetime(ParticleSystem ps, float min, float max)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(min, max);
        }

        static void StartSize(ParticleSystem ps, float min, float max)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startSize = new ParticleSystem.MinMaxCurve(min, max);
        }

        static void StartSpeed(ParticleSystem ps, float min, float max)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(min, max);
        }

        static void Gravity(ParticleSystem ps, float gravity)
        {
            ParticleSystem.MainModule main = ps.main;
            main.gravityModifier = gravity;
        }

        static void Rate(ParticleSystem ps, float perSecond)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = perSecond;
        }

        static void Bursts(ParticleSystem ps, params ParticleSystem.Burst[] bursts)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(bursts);
        }

        /// <summary>No automatic emission: the runtime script calls Emit.</summary>
        static void ManualEmission(ParticleSystem ps)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
        }

        static void Box(ParticleSystem ps, Vector3 scale)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = scale;
        }

        /// <summary>Unit-diameter sphere scaled to an ellipsoid (a flat disc when y is small).</summary>
        static void Ball(ParticleSystem ps, Vector3 scale)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            shape.radiusThickness = 1f;
            shape.scale = scale;
        }

        static void ConeUp(ParticleSystem ps, float angle, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);     // the cone opens along +Z: turn it to point up
        }

        /// <summary>World-space drift, random between min and max per particle.</summary>
        static void Velocity(ParticleSystem ps, Vector3 min, Vector3 max)
        {
            ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(min.x, max.x);
            velocity.y = new ParticleSystem.MinMaxCurve(min.y, max.y);
            velocity.z = new ParticleSystem.MinMaxCurve(min.z, max.z);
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

        static void ColorOverLife(ParticleSystem ps, Gradient gradient)
        {
            ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        static void SizeOverLife(ParticleSystem ps, params Keyframe[] keys)
        {
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(keys));
        }

        static void Spin(ParticleSystem ps, float radiansPerSecond)
        {
            ParticleSystem.RotationOverLifetimeModule rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-radiansPerSecond, radiansPerSecond);
        }
    }
}
