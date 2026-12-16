using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 350, both scenes. Creates / updates the six WeatherState assets (with icons) and stores them in the
    /// database, then builds Systems/WeatherSystem with its Rain, Snow and Mist particle systems as real children,
    /// and gives the saved scene the Clear look so it matches what Play mode starts with.
    /// The menu scene gets the same object in menu mode (a slow Clear / Overcast drift).
    /// </summary>
    public class WeatherPart : IScenePart
    {
        const string WeatherDir = SceneContext.DataDir + "/Weather";
        const string ToonPuffPath = "Assets/EzTornado/Textures/toon_albedo.png";
        const string DotIcon = "weather_dot";
        // Outside Play mode the fog is pushed this much further away, so the whole island stays readable in the Scene view.
        const float EditFogScale = 4f;

        public int Order { get { return 350; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        public void Build(SceneContext ctx)
        {
            WeatherState[] states = BuildStates(ctx);
            ctx.database.weather = states;
            EditorUtility.SetDirty(ctx.database);

            // ---- materials: a soft dot for rain streaks and snow flakes, the toon cloud puff for splashes and mist ----
            string dotPath = SceneContext.TexturesDir + "/Icons/" + DotIcon + ".png";
            if (ctx.IsGame || AssetDatabase.LoadAssetAtPath<Texture2D>(dotPath) == null) UiKit.MakeIcon(DotIcon, 64, DotPixel);
            var dot = AssetDatabase.LoadAssetAtPath<Texture2D>(dotPath);
            var puff = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonPuffPath);
            if (puff == null) Debug.LogWarning("[PG] Weather: toon cloud texture not found at " + ToonPuffPath + " (splashes and mist will be plain quads).");

            Material rainMat = ParticleMat("Weather_Rain", dot, 0f, 0f);
            Material snowMat = ParticleMat("Weather_Snow", dot, 0f, 0f);
            Material splashMat = ParticleMat("Weather_SplashPuff", puff, 0f, 0f);
            Material mistMat = ParticleMat("Weather_MistPuff", puff, 4f, 12f);     // fades out near the camera: no popping

            // ---- hierarchy ----
            GameObject root = ctx.Create("WeatherSystem", ctx.systems);
            var weather = root.AddComponent<WeatherSystem>();
            weather.states = states;
            weather.sun = ctx.sun;
            weather.targetCamera = ctx.mainCamera;      // null in the menu (its camera is made later): found at runtime
            weather.menuMode = !ctx.IsGame;

            int solid = (1 << SceneContext.Layer(GameLayers.Terrain))
                        | (1 << SceneContext.Layer(GameLayers.Structure))
                        | (1 << SceneContext.Layer(GameLayers.Water));

            // Edit-time placement only (above the spawn point); at runtime the systems follow the camera.
            var eye = new Vector3(0f, RegionMap.RoadHeight + 1.7f, -26f);
            weather.rain = BuildRain(ctx, root.transform, eye + Vector3.up * weather.rainHeight, rainMat, splashMat, solid);
            weather.snow = BuildSnow(ctx, root.transform, eye + Vector3.up * weather.snowHeight, snowMat, solid);
            weather.mist = BuildMist(ctx, root.transform, new Vector3(eye.x, RegionMap.RoadHeight + weather.mistHeight, eye.z), mistMat);

            ApplyEditTimeLook(ctx, states[(int)WeatherKind.Clear]);
        }

        // ------------------------------------------------ assets ------------------------------------------------

        static WeatherState[] BuildStates(SceneContext ctx)
        {
            SceneContext.EnsureFolder(WeatherDir);
            var states = new WeatherState[WeatherChain.KindCount];
            // Icons first: importing a texture can unload data assets that were loaded just before it.
            for (int i = 0; i < states.Length; i++) Icon((WeatherKind)i, ctx.IsGame);
            for (int i = 0; i < states.Length; i++)
            {
                var kind = (WeatherKind)i;
                WeatherState s = SceneContext.LoadOrCreate<WeatherState>(WeatherDir + "/Weather_" + WeatherDefaults.Name(kind) + ".asset");
                WeatherDefaults.ApplyTo(s, kind);
                s.icon = Icon(kind, false);
                EditorUtility.SetDirty(s);
                states[i] = s;
            }
            return states;
        }

        /// <summary>URP Particles/Unlit, alpha blended, textured. cameraFadeFar > 0 fades particles out close to the camera.</summary>
        static Material ParticleMat(string name, Texture2D texture, float cameraFadeNear, float cameraFadeFar)
        {
            Material m = SceneContext.Mat(name, Color.white, SceneContext.MatKind.Particle, transparent: true);
            if (texture != null) m.SetTexture("_BaseMap", texture);
            bool fade = cameraFadeFar > cameraFadeNear;
            m.SetFloat("_CameraFadingEnabled", fade ? 1f : 0f);
            if (fade)
            {
                m.SetFloat("_CameraNearFadeDistance", cameraFadeNear);
                m.SetFloat("_CameraFarFadeDistance", cameraFadeFar);
                m.SetVector("_CameraFadeParams", new Vector4(cameraFadeNear, 1f / (cameraFadeFar - cameraFadeNear), 0f, 0f));
                m.EnableKeyword("_FADING_ON");
            }
            else m.DisableKeyword("_FADING_ON");
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------ particle systems ------------------------------------------------

        static ParticleSystem NewSystem(SceneContext ctx, string name, Transform parent)
        {
            GameObject go = ctx.Create(name, parent);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        static void SetupRenderer(ParticleSystemRenderer r, Material material, ParticleSystemRenderMode mode)
        {
            r.renderMode = mode;
            r.sharedMaterial = material;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Drops die on the first solid thing they touch, so it never rains or snows under a roof.</summary>
        static void DieOnWorld(ParticleSystem ps, int layerMask)
        {
            var c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.World;
            c.mode = ParticleSystemCollisionMode.Collision3D;
            c.quality = ParticleSystemCollisionQuality.Medium;     // cached voxels: cheap on a static map
            c.voxelSize = 0.75f;
            c.collidesWith = layerMask;
            c.dampen = 0f;
            c.bounce = 0f;
            c.lifetimeLoss = 1f;
            c.radiusScale = 1f;
            c.maxCollisionShapes = 64;
            c.enableDynamicColliders = false;
            c.sendCollisionMessages = false;
        }

        static Gradient AlphaRamp(params float[] timeAlphaPairs)
        {
            var keys = new GradientAlphaKey[timeAlphaPairs.Length / 2];
            for (int i = 0; i < keys.Length; i++) keys[i] = new GradientAlphaKey(timeAlphaPairs[i * 2 + 1], timeAlphaPairs[i * 2]);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, keys);
            return g;
        }

        /// <summary>About 500 stretched streaks falling from a 30 x 30 m sheet above the camera, each with a chance of a toon splash.</summary>
        static ParticleSystem BuildRain(SceneContext ctx, Transform parent, Vector3 position, Material streak, Material splashMaterial, int solid)
        {
            ParticleSystem ps = NewSystem(ctx, "Rain", parent);
            ps.transform.position = position;
            ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);     // local +Z (the emit direction) points down

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.prewarm = false;
            main.playOnAwake = false;                                   // the WeatherSystem starts it when it rains
            main.startLifetime = 1.3f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(22f, 26f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.08f);
            main.startColor = new Color(0.80f, 0.89f, 1.00f, 0.55f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 660f;                               // rate at full strength (Storm); scaled at runtime

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30f, 30f, 0.5f);
            shape.randomDirectionAmount = 0f;
            shape.sphericalDirectionAmount = 0f;

            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(AlphaRamp(0f, 0f, 0.06f, 1f, 1f, 1f));

            DieOnWorld(ps, solid);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            SetupRenderer(renderer, streak, ParticleSystemRenderMode.Stretch);
            renderer.lengthScale = 2f;
            renderer.velocityScale = 0.035f;
            renderer.cameraVelocityScale = 0f;

            // ---- splash: a small toon puff where a drop lands ----
            ParticleSystem splash = NewSystem(ctx, "Splash", ps.transform);
            var sm = splash.main;
            sm.duration = 1f;
            sm.loop = false;
            sm.playOnAwake = false;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.34f);
            sm.startSpeed = 0f;
            sm.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.50f);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = new Color(0.86f, 0.92f, 1.00f, 0.60f);
            sm.gravityModifier = 0f;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.maxParticles = 90;

            var se = splash.emission;
            se.enabled = true;
            se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });

            var ss = splash.shape;
            ss.enabled = false;

            var size = splash.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1f)));

            var sc = splash.colorOverLifetime;
            sc.enabled = true;
            sc.color = new ParticleSystem.MinMaxGradient(AlphaRamp(0f, 1f, 0.4f, 0.8f, 1f, 0f));

            SetupRenderer(splash.GetComponent<ParticleSystemRenderer>(), splashMaterial, ParticleSystemRenderMode.Billboard);

            var sub = ps.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.3f);
            return ps;
        }

        /// <summary>About 350 chunky flakes drifting down from a 34 x 34 m sheet above the camera.</summary>
        static ParticleSystem BuildSnow(SceneContext ctx, Transform parent, Vector3 position, Material flake, int solid)
        {
            ParticleSystem ps = NewSystem(ctx, "Snow", parent);
            ps.transform.position = position;
            ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.prewarm = false;
            main.playOnAwake = false;
            main.startLifetime = 5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.15f);
            main.startColor = new Color(1f, 1f, 1f, 0.92f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 350;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 95f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(34f, 34f, 0.5f);
            shape.randomDirectionAmount = 0f;
            shape.sphericalDirectionAmount = 0f;

            var noise = ps.noise;                                       // flutter
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.35f;
            noise.scrollSpeed = 0.3f;
            noise.damping = true;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Low;

            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(AlphaRamp(0f, 0f, 0.08f, 1f, 1f, 1f));

            DieOnWorld(ps, solid);

            SetupRenderer(ps.GetComponent<ParticleSystemRenderer>(), flake, ParticleSystemRenderMode.Billboard);
            return ps;
        }

        /// <summary>A loose ring of big, faint toon cloud puffs on the ground around the camera. Only emits in thick fog.</summary>
        static ParticleSystem BuildMist(SceneContext ctx, Transform parent, Vector3 position, Material puff)
        {
            ParticleSystem ps = NewSystem(ctx, "Mist", parent);
            ps.transform.position = position;
            ps.transform.rotation = Quaternion.Euler(90f, 0f, 0f);     // the emitter circle lies flat

            var main = ps.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(9f, 15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.93f, 0.95f, 0.96f, 0.28f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 22;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 2.3f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 30f;
            shape.radiusThickness = 0.55f;                              // 13.5 .. 30 m out: never born on top of the camera
            shape.arc = 360f;

            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(AlphaRamp(0f, 0f, 0.25f, 1f, 0.7f, 1f, 1f, 0f));

            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            SetupRenderer(renderer, puff, ParticleSystemRenderMode.Billboard);
            renderer.maxParticleSize = 1.5f;
            return ps;
        }

        // ------------------------------------------------ saved scene look ------------------------------------------------

        /// <summary>
        /// Fog (Linear, so its shader variants are kept in builds), flat ambient, sun and camera background as Clear.
        /// The WeatherSystem takes over all of these on the first frame of Play mode.
        /// </summary>
        static void ApplyEditTimeLook(SceneContext ctx, WeatherState clear)
        {
            float end = clear.modifiers.visibility * EditFogScale;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = clear.fogColor;
            RenderSettings.fogStartDistance = end * 0.25f;
            RenderSettings.fogEndDistance = end;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = clear.ambientColor;

            if (ctx.sun != null)
            {
                ctx.sun.color = clear.lightColor;
                ctx.sun.intensity = clear.lightIntensity;
            }
            if (ctx.mainCamera != null)
            {
                ctx.mainCamera.clearFlags = CameraClearFlags.Skybox;
                ctx.mainCamera.backgroundColor = clear.skyColor;
            }
        }

        // ------------------------------------------------ icons ------------------------------------------------

        static readonly Color SunGold = new Color(1.00f, 0.82f, 0.22f, 1f);
        static readonly Color CloudWhite = new Color(0.97f, 0.98f, 1.00f, 1f);
        static readonly Color CloudGrey = new Color(0.66f, 0.70f, 0.78f, 1f);
        static readonly Color CloudRain = new Color(0.80f, 0.85f, 0.93f, 1f);
        static readonly Color CloudDark = new Color(0.44f, 0.47f, 0.60f, 1f);
        static readonly Color DropBlue = new Color(0.36f, 0.66f, 1.00f, 1f);
        static readonly Color FogGrey = new Color(0.86f, 0.89f, 0.92f, 1f);
        static readonly Color Blank = new Color(1f, 1f, 1f, 0f);

        /// <summary>The HUD icon of a state (Assets/Game/Textures/Icons/weather_*.png). Drawn once per build run.</summary>
        static Sprite Icon(WeatherKind kind, bool regenerate)
        {
            string name = "weather_" + WeatherDefaults.Name(kind).ToLowerInvariant();
            if (!regenerate)
            {
                Sprite existing = UiKit.Icon(name);
                if (existing != null) return existing;
            }
            switch (kind)
            {
                case WeatherKind.Overcast: return UiKit.MakeIcon(name, 128, OvercastPixel);
                case WeatherKind.Rain: return UiKit.MakeIcon(name, 128, RainPixel);
                case WeatherKind.Fog: return UiKit.MakeIcon(name, 128, FogPixel);
                case WeatherKind.Storm: return UiKit.MakeIcon(name, 128, StormPixel);
                case WeatherKind.Snow: return UiKit.MakeIcon(name, 128, SnowPixel);
                default: return UiKit.MakeIcon(name, 128, ClearPixel);
            }
        }

        static Color DotPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, UiKit.Disc(u, v, 0.5f, 0.5f, 0.47f, 0.14f));
        }

        static Color ClearPixel(float u, float v)
        {
            float a = UiKit.Disc(u, v, 0.5f, 0.5f, 0.19f);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4f;
                float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                a = Mathf.Max(a, Capsule(u, v, 0.5f + c * 0.29f, 0.5f + s * 0.29f, 0.5f + c * 0.41f, 0.5f + s * 0.41f, 0.035f));
            }
            return new Color(SunGold.r, SunGold.g, SunGold.b, a);
        }

        static Color OvercastPixel(float u, float v)
        {
            Color c = Paint(Blank, CloudGrey, Cloud(u, v, 0.60f, 0.60f, 0.95f));
            return Paint(c, CloudWhite, Cloud(u, v, 0.44f, 0.42f, 1.15f));
        }

        static Color RainPixel(float u, float v)
        {
            Color c = Blank;
            for (int i = 0; i < 3; i++)
            {
                float x = 0.36f + 0.17f * i;
                c = Paint(c, DropBlue, Capsule(u, v, x, 0.33f, x - 0.05f, 0.15f, 0.032f));
            }
            return Paint(c, CloudRain, Cloud(u, v, 0.50f, 0.62f, 1.15f));
        }

        static Color FogPixel(float u, float v)
        {
            float a = Capsule(u, v, 0.20f, 0.72f, 0.70f, 0.72f, 0.045f);
            a = Mathf.Max(a, Capsule(u, v, 0.32f, 0.57f, 0.82f, 0.57f, 0.045f));
            a = Mathf.Max(a, Capsule(u, v, 0.18f, 0.42f, 0.64f, 0.42f, 0.045f));
            a = Mathf.Max(a, Capsule(u, v, 0.36f, 0.27f, 0.80f, 0.27f, 0.045f));
            return new Color(FogGrey.r, FogGrey.g, FogGrey.b, a);
        }

        static Color StormPixel(float u, float v)
        {
            float bolt = Capsule(u, v, 0.57f, 0.46f, 0.45f, 0.29f, 0.036f);
            bolt = Mathf.Max(bolt, Capsule(u, v, 0.45f, 0.29f, 0.56f, 0.29f, 0.030f));
            bolt = Mathf.Max(bolt, Capsule(u, v, 0.56f, 0.29f, 0.45f, 0.09f, 0.034f));
            Color c = Paint(Blank, SunGold, bolt);
            return Paint(c, CloudDark, Cloud(u, v, 0.50f, 0.62f, 1.15f));
        }

        static Color SnowPixel(float u, float v)
        {
            float flakes = UiKit.Disc(u, v, 0.32f, 0.27f, 0.045f);
            flakes = Mathf.Max(flakes, UiKit.Disc(u, v, 0.50f, 0.16f, 0.045f));
            flakes = Mathf.Max(flakes, UiKit.Disc(u, v, 0.68f, 0.27f, 0.045f));
            Color c = Paint(Blank, CloudWhite, flakes);
            return Paint(c, CloudRain, Cloud(u, v, 0.50f, 0.62f, 1.15f));
        }

        /// <summary>Coverage of a puffy cloud: three bumps on a flat-bottomed base.</summary>
        static float Cloud(float u, float v, float cx, float cy, float s)
        {
            float a = UiKit.Disc(u, v, cx - 0.16f * s, cy, 0.14f * s);
            a = Mathf.Max(a, UiKit.Disc(u, v, cx + 0.02f * s, cy + 0.09f * s, 0.19f * s));
            a = Mathf.Max(a, UiKit.Disc(u, v, cx + 0.19f * s, cy + 0.01f * s, 0.13f * s));
            a = Mathf.Max(a, Capsule(u, v, cx - 0.20f * s, cy - 0.07f * s, cx + 0.22f * s, cy - 0.07f * s, 0.09f * s));
            return a;
        }

        /// <summary>Coverage of a thick line with round ends from (ax, ay) to (bx, by).</summary>
        static float Capsule(float u, float v, float ax, float ay, float bx, float by, float radius, float soft = 0.02f)
        {
            float pax = u - ax, pay = v - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Clamp01((radius - Mathf.Sqrt(dx * dx + dy * dy)) / soft);
        }

        /// <summary>Alpha-composites colour c with coverage a over what is already there.</summary>
        static Color Paint(Color under, Color c, float a)
        {
            if (a <= 0f) return under;
            float keep = under.a * (1f - a);
            float outA = a + keep;
            return new Color((c.r * a + under.r * keep) / outA, (c.g * a + under.g * keep) / outA, (c.b * a + under.b * keep) / outA, outA);
        }
    }
}
