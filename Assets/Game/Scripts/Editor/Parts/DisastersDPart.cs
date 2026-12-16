using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Scene part 330 (Game scene): the Meteor Shower and Tornado disasters under Systems/Disasters, with everything
    /// they show saved in the scene and as assets:
    ///   MeteorDisaster   - Meteors (10 instances of the Meteor prefab: ground telegraph, glowing rock with a fiery puff
    ///                      trail, flash, shockwave), Scorch Marks (16) and Effects (impact smoke, embers)
    ///   TornadoDisaster  - Rig (the user's ToonTornadoEfc prefab on a leaning pivot, dust ring, debris, ground shadow)
    ///                      and Telegraph (two swirls and a wall that tighten onto the spot)
    /// Generated assets: Assets/Game/Meshes/DisastersD_*.asset, Assets/Game/Textures/Fx/DisastersD_*.png,
    /// Assets/Game/Materials/DisastersD_*.mat, Assets/Game/Prefabs/Meteor.prefab.
    /// All puffs use the toon cloud texture of the tornado so the game shares one smoke style.
    /// </summary>
    public class DisastersDPart : IScenePart
    {
        const string MeshDir = SceneContext.Root + "/Meshes";
        const string FxTextureDir = SceneContext.TexturesDir + "/Fx";
        const string ToonPuffTexturePath = "Assets/EzTornado/Textures/toon_albedo.png";
        const string TornadoPrefabPath = "Assets/EzTornado/Prefabs/ToonTornadoEfc.prefab";
        const int MeteorPoolSize = 10;
        const int ScorchPoolSize = 16;

        /// <summary>
        /// Size of the user's tornado. At scale 1 its puffs are still clearly visible about 150 m up (the last, faded
        /// ones reach 230 m) and its foot is 16.6 m in radius: 0.30 gives a 45 m funnel with a 5 m foot, just inside
        /// the 6 m catch radius.
        /// </summary>
        const float FunnelScale = 0.30f;

        // Draw order inside the transparent queue: marks on the ground, then water and fog (0), puffs, telegraphs.
        const int GroundMarkOffset = -40;
        const int PuffOffset = 10;
        const int FillOffset = 20;
        const int GlowOffset = 30;

        public int Order { get { return 330; } }
        public bool AppliesTo(SceneKind kind) { return kind == SceneKind.Game; }

        sealed class Kit
        {
            public Material puff, firePuff, glow, telegraph, fill, swirlA, swirlB, flash, rock, scorch, shadow, debris;
            public Mesh ringOuter, ringInner, wall, fillDisc, shock, disc, swirl, dome, rockMesh, pebble, plank, sphere;
        }

        public void Build(SceneContext ctx)
        {
            Transform disasters = ctx.Group(ctx.systems, "Disasters");
            Kit kit = BuildAssets();
            BuildMeteors(ctx, disasters, kit);
            BuildTornado(ctx, disasters, kit);
            Debug.Log("[PG] DisastersDPart: " + MeteorPoolSize + " meteors, " + ScorchPoolSize + " scorch marks and the tornado rig built.");
        }

        // =====================================================================================================
        //  Meteor shower (Orange)
        // =====================================================================================================

        static void BuildMeteors(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject root = ctx.Create("MeteorDisaster", parent);
            var disaster = root.AddComponent<MeteorDisaster>();

            // Additive tints above 1 so the rings still read on bright sand and reach the bloom threshold.
            disaster.telegraphColor = new Color(1.9f, 0.70f, 0.10f, 1f);
            disaster.telegraphCoreColor = new Color(2.1f, 1.35f, 0.40f, 1f);
            disaster.flashColor = new Color(2.4f, 1.6f, 0.70f, 1f);

            // ---- pool of meteors (instances of one prefab, inactive while idle) ----
            Transform pool = ctx.Create("Meteors", root.transform).transform;
            GameObject template = BuildMeteor(ctx, pool, kit, disaster);
            GameObject prefab = SceneContext.SavePrefabAsset(template, "Meteor");
            var meteors = new MeteorUnit[MeteorPoolSize];
            for (int i = 0; i < MeteorPoolSize; i++)
            {
                GameObject go = prefab != null ? PrefabUtility.InstantiatePrefab(prefab, pool) as GameObject : null;
                if (go == null) go = BuildMeteor(ctx, pool, kit, disaster);      // prefab could not be saved: plain scene objects
                go.name = "Meteor " + i.ToString("00");
                go.SetActive(false);
                if (prefab != null) PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                meteors[i] = go.GetComponent<MeteorUnit>();
            }
            disaster.meteors = meteors;

            // ---- scorch marks: stay on the ground until the next run ----
            Transform marks = ctx.Create("Scorch Marks", root.transform).transform;
            var scorch = new Transform[ScorchPoolSize];
            for (int i = 0; i < ScorchPoolSize; i++)
            {
                MeshRenderer r = MeshChild(ctx, "Scorch " + i.ToString("00"), marks, kit.disc, kit.scorch);
                r.transform.localScale = new Vector3(disaster.scorchSizeMin, 1f, disaster.scorchSizeMin);
                r.gameObject.SetActive(false);
                scorch[i] = r.transform;
            }
            disaster.scorchMarks = scorch;

            // ---- shared impact effects: moved to each impact, then Emit(n). They throw along their own +Z. ----
            Transform fx = ctx.Create("Effects", root.transform).transform;

            ParticleSystem smoke = NewSystem(ctx, "Impact Smoke", fx, kit.puff, 96);
            {
                ParticleSystem.MainModule main = smoke.main;
                main.startLifetime = Range(1.1f, 1.9f);
                main.startSpeed = Range(4f, 11f);
                main.startSize = Range(2.2f, 4.4f);
                main.startColor = Tints(new Color(0.62f, 0.48f, 0.38f, 0.95f), new Color(0.36f, 0.31f, 0.30f, 0.95f));
                main.gravityModifier = -0.05f;      // drifts up
                Dome(smoke, 1.2f);
                Drag(smoke, 2.4f);                  // a poof: fast out, then hangs
                ToonPuffLook(smoke, 0.05f, 0.55f);
            }

            ParticleSystem embers = NewSystem(ctx, "Impact Embers", fx, kit.glow, 64);
            {
                ParticleSystem.MainModule main = embers.main;
                main.startLifetime = Range(0.45f, 0.95f);
                main.startSpeed = Range(9f, 21f);
                main.startSize = Range(0.22f, 0.5f);
                main.startColor = Tints(new Color(1f, 0.75f, 0.28f, 1f), new Color(1f, 0.38f, 0.08f, 1f));
                main.gravityModifier = 2.2f;
                Dome(embers, 0.5f);
                FadeOut(embers);
                Streaks(embers, 0.045f, 2f);
            }

            // The explosion itself: a few big fireballs, a child of the smoke so the same Emit call moves and fires it.
            ParticleSystem blast = NewSystem(ctx, "Impact Fireball", smoke.transform, kit.firePuff, 48);
            {
                ParticleSystem.MainModule main = blast.main;
                main.startLifetime = Range(0.8f, 1.4f);
                main.startSpeed = Range(1.5f, 6f);
                main.startSize = Range(5f, 9f);
                Dome(blast, 1.0f);
                Drag(blast, 3f);
                Spin(blast, 0.4f);
                FxArt.Flipbook(blast, 0.04f, 0.95f);
            }
            disaster.impactFire = blast;
            disaster.impactSmoke = smoke;
            disaster.impactEmbers = embers;
        }

        /// <summary>One meteor: MeteorDisaster moves, scales and tints every child; only the danger fill is static.</summary>
        static GameObject BuildMeteor(SceneContext ctx, Transform parent, Kit kit, MeteorDisaster disaster)
        {
            GameObject go = ctx.Create("Meteor", parent);
            var unit = go.AddComponent<MeteorUnit>();
            float radius = disaster.blastRadius;
            float diameter = radius * 2f;

            // ---- ground telegraph ----
            GameObject telegraph = ctx.Create("Telegraph", go.transform);
            // Alpha-blended patch under the additive rings: keeps the circle orange on sand, snow and water.
            MeshRenderer fill = MeshChild(ctx, "Danger Fill", telegraph.transform, kit.fillDisc, kit.fill);
            fill.transform.localScale = new Vector3(diameter, 1f, diameter);
            MeshRenderer outer = MeshChild(ctx, "Outer Ring", telegraph.transform, kit.ringOuter, kit.telegraph);
            outer.transform.localScale = new Vector3(diameter, 1f, diameter);
            MeshRenderer inner = MeshChild(ctx, "Inner Ring", telegraph.transform, kit.ringInner, kit.telegraph);
            inner.transform.localScale = new Vector3(diameter * 0.6f, 1f, diameter * 0.6f);
            MeshRenderer wall = MeshChild(ctx, "Wall", telegraph.transform, kit.wall, kit.telegraph);
            wall.transform.localScale = new Vector3(radius, disaster.wallHeight, radius);

            // ---- rock + trail (the trail is a child so it follows; its puffs stay behind in world space) ----
            MeshRenderer rock = MeshChild(ctx, "Rock", go.transform, kit.rockMesh, kit.rock);
            rock.transform.localPosition = new Vector3(5f, 12f, 0f);        // preview pose; set per meteor at runtime
            rock.transform.localScale = Vector3.one * disaster.rockSizeMax;

            ParticleSystem trail = NewSystem(ctx, "Trail", rock.transform, kit.firePuff, 48);
            {
                ParticleSystem.MainModule main = trail.main;
                main.startLifetime = Range(0.45f, 0.85f);       // shorter than blastFxTime: the unit switches off after that
                main.startSpeed = Range(0f, 1.2f);
                main.startSize = Range(2.8f, 4.6f);
                ParticleSystem.EmissionModule emission = trail.emission;
                emission.rateOverTime = 46f;
                Ball(trail, 0.35f);
                FxArt.Flipbook(trail, 0.08f, 0.92f);
                Spin(trail, 1.6f);
            }
            ParticleSystem head = NewSystem(ctx, "Head Glow", trail.transform, kit.glow, 8);
            {
                ParticleSystem.MainModule main = head.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;     // sits on the rock
                main.startLifetime = 0.12f;
                main.startSize = Range(5f, 6.5f);
                main.startColor = new Color(1f, 0.50f, 0.14f, 0.32f);
                ParticleSystem.EmissionModule emission = head.emission;
                emission.rateOverTime = 30f;
                FadeOut(head);
            }

            // ---- impact ----
            MeshRenderer flash = MeshChild(ctx, "Flash", go.transform, kit.sphere, kit.flash);
            flash.transform.localScale = Vector3.one * 2f;
            flash.enabled = false;
            MeshRenderer shock = MeshChild(ctx, "Shockwave", go.transform, kit.shock, kit.telegraph);
            shock.transform.localScale = new Vector3(diameter, 1f, diameter);
            shock.enabled = false;

            unit.telegraph = telegraph.transform;
            unit.outerRing = outer.transform;
            unit.outerRingRenderer = outer;
            unit.innerRing = inner.transform;
            unit.innerRingRenderer = inner;
            unit.wall = wall.transform;
            unit.wallRenderer = wall;
            unit.rock = rock.transform;
            unit.rockRenderer = rock;
            unit.trail = trail;
            unit.flash = flash.transform;
            unit.flashRenderer = flash;
            unit.shockwave = shock.transform;
            unit.shockwaveRenderer = shock;
            return go;
        }

        // =====================================================================================================
        //  Tornado (Teal)
        // =====================================================================================================

        static void BuildTornado(SceneContext ctx, Transform parent, Kit kit)
        {
            GameObject root = ctx.Create("TornadoDisaster", parent);
            var disaster = root.AddComponent<TornadoDisaster>();
            disaster.telegraphColor = new Color(0.12f, 1.65f, 1.50f, 1f);

            // ---- rig: everything that travels with the funnel (inactive until a teal potion lands) ----
            GameObject rig = ctx.Create("Rig", root.transform);
            Transform lean = ctx.Create("Funnel Lean", rig.transform).transform;    // tilted by TornadoDisaster, pivot on the ground
            ParticleSystem funnel = BuildFunnel(ctx, lean, kit);

            // Puffs racing round the foot. Same spin direction as the funnel. Emitters lie on their back: local +Z = up.
            ParticleSystem dust = NewSystem(ctx, "Dust Ring", rig.transform, kit.puff, 72);
            {
                LayDown(dust.transform, 0.5f);
                ParticleSystem.MainModule main = dust.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = Range(1.1f, 1.9f);
                main.startSize = Range(2.2f, 4.2f);
                main.startColor = Tints(new Color(0.86f, 0.74f, 0.56f, 0.9f), new Color(0.62f, 0.54f, 0.45f, 0.9f));
                ParticleSystem.EmissionModule emission = dust.emission;
                emission.rateOverTime = 38f;
                Ring(dust, 6f, 0.35f);
                Whirl(dust, 2.6f, 4.2f, 0.4f, 2.0f, 0.4f, 1.8f);
                ToonPuffLook(dust, 0.15f, 0.65f);
            }

            // Left behind as it travels: shows the path from far away. Child of the dust ring, so it plays and stops with it.
            ParticleSystem wake = NewSystem(ctx, "Dust Wake", dust.transform, kit.puff, 32);
            {
                ParticleSystem.MainModule main = wake.main;
                main.startLifetime = Range(1.8f, 2.8f);
                main.startSize = Range(2.4f, 4.4f);
                main.startColor = Tints(new Color(0.82f, 0.72f, 0.56f, 0.55f), new Color(0.66f, 0.58f, 0.48f, 0.55f));
                main.gravityModifier = -0.03f;
                ParticleSystem.EmissionModule emission = wake.emission;
                emission.rateOverTime = 11f;
                Ring(wake, 4.5f, 1f);
                ToonPuffLook(wake, 0.15f, 0.5f);
            }

            // Planks and stones caught in the wind.
            ParticleSystem debris = NewSystem(ctx, "Debris", rig.transform, kit.debris, 48);
            {
                LayDown(debris.transform, 0.8f);
                ParticleSystem.MainModule main = debris.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = Range(1.6f, 2.8f);
                main.startSize = Range(0.55f, 1.5f);
                main.startRotation3D = true;
                main.startRotationX = Range(0f, Mathf.PI * 2f);
                main.startRotationY = Range(0f, Mathf.PI * 2f);
                main.startRotationZ = Range(0f, Mathf.PI * 2f);
                ParticleSystem.EmissionModule emission = debris.emission;
                emission.rateOverTime = 17f;
                Ring(debris, 6.5f, 0.6f);
                Whirl(debris, 2.8f, 5.2f, 2f, 9f, -0.5f, 2.2f);
                SizeOverLife(debris, 0f, 0f, 0.12f, 1f, 0.85f, 1f, 1f, 0f);
                ParticleSystem.RotationOverLifetimeModule tumble = debris.rotationOverLifetime;
                tumble.separateAxes = true;
                tumble.x = Range(-5f, 5f);
                tumble.y = Range(-5f, 5f);
                tumble.z = Range(-5f, 5f);
                tumble.enabled = true;
                var rend = debris.GetComponent<ParticleSystemRenderer>();
                rend.renderMode = ParticleSystemRenderMode.Mesh;
                rend.SetMeshes(new[] { kit.plank, kit.pebble });
                rend.alignment = ParticleSystemRenderSpace.World;
                rend.enableGPUInstancing = false;       // URP/Lit has no particle instancing variant
            }

            MeshRenderer shadow = MeshChild(ctx, "Ground Shadow", rig.transform, kit.dome, kit.shadow);
            shadow.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            shadow.transform.localScale = new Vector3(22f, 1f, 22f);
            rig.SetActive(false);

            // ---- telegraph: stays where the potion landed ----
            GameObject telegraph = ctx.Create("Telegraph", root.transform);
            float d = disaster.telegraphStartRadius * 2f;
            MeshRenderer ringA = MeshChild(ctx, "Swirl", telegraph.transform, kit.swirl, kit.swirlA);
            ringA.transform.localScale = new Vector3(d, 1f, d);
            MeshRenderer ringB = MeshChild(ctx, "Counter Swirl", telegraph.transform, kit.swirl, kit.swirlB);
            ringB.transform.localScale = new Vector3(d * 1.25f, 1f, d * 1.25f);
            MeshRenderer ringWall = MeshChild(ctx, "Wall", telegraph.transform, kit.wall, kit.telegraph);
            ringWall.transform.localScale = new Vector3(d * 0.5f, 1.2f, d * 0.5f);
            telegraph.SetActive(false);

            disaster.rig = rig;
            disaster.funnelLean = lean;
            disaster.funnel = funnel;
            disaster.dustRing = dust;
            disaster.debris = debris;
            disaster.shadow = shadow.transform;
            disaster.shadowRenderer = shadow;
            disaster.telegraph = telegraph;
            disaster.ringA = ringA.transform;
            disaster.ringARenderer = ringA;
            disaster.ringB = ringB.transform;
            disaster.ringBRenderer = ringB;
            disaster.ringWall = ringWall.transform;
            disaster.ringWallRenderer = ringWall;
        }

        /// <summary>
        /// The user's toon tornado as a prefab instance. Its own motion (spin, pinch, flare) is kept; the instance only
        /// overrides size, opacity (the original is very faint at this distance), simulation space and start behaviour.
        /// </summary>
        static ParticleSystem BuildFunnel(SceneContext ctx, Transform parent, Kit kit)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TornadoPrefabPath);
            GameObject go = prefab != null ? PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject : null;
            ParticleSystem ps = go != null ? go.GetComponentInChildren<ParticleSystem>(true) : null;
            if (ps == null)
            {
                Debug.LogWarning("[PG] DisastersDPart: no particle system found in " + TornadoPrefabPath + "; the tornado has no funnel.");
                return null;
            }

            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * FunnelScale;

            // LoopSfx.Tornado carries the wind sound instead.
            foreach (AudioSource source in go.GetComponentsInChildren<AudioSource>(true))
            {
                source.playOnAwake = false;
                source.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(source);
            }

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;             // the transform scale sizes the whole effect
            main.simulationSpace = ParticleSystemSimulationSpace.Local;         // the funnel leans and travels as one piece
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 360;
            main.startColor = Tints(new Color(1f, 1f, 1f, 0.62f), new Color(0.764f, 0.764f, 0.764f, 0.82f));
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 74f;        // about 330 alive; denser puffs make up for the lower count

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            Material funnelMat = FunnelMaterial(rend.sharedMaterial);
            if (funnelMat != null) rend.sharedMaterial = funnelMat;
            rend.sortMode = ParticleSystemSortMode.Distance;                    // near puffs in front: reads as a solid column
            rend.maxParticleSize = 2f;                                          // do not shrink when it passes close by

            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rend);

            // Teal glints spiralling up the funnel: ties it to the potion. Child of the funnel, so it plays and stops with it.
            ParticleSystem glints = NewSystem(ctx, "Teal Glints", ps.transform, kit.glow, 48);
            {
                // The funnel's own pivot already lies on its back (local +Z = up).
                ParticleSystem.MainModule gm = glints.main;
                gm.simulationSpace = ParticleSystemSimulationSpace.Local;
                gm.startLifetime = Range(1.8f, 2.8f);
                gm.startSize = Range(0.35f, 0.75f);
                gm.startColor = Tints(new Color(0.18f, 1f, 0.88f, 0.9f), new Color(0.55f, 1f, 0.95f, 0.9f));
                ParticleSystem.EmissionModule ge = glints.emission;
                ge.rateOverTime = 16f;
                Ring(glints, 4.5f, 0.3f);
                Whirl(glints, 4.2f, 6.2f, 9f, 14f, 0.6f, 2.4f);
                SizeOverLife(glints, 0f, 0.2f, 0.2f, 1f, 1f, 0f);
                Streaks(glints, 0.04f, 2f);
            }
            return ps;
        }

        /// <summary>A copy of the user's smoke material with more body. The original asset is left untouched.</summary>
        static Material FunnelMaterial(Material source)
        {
            if (source == null) return null;
            SceneContext.EnsureFolder(SceneContext.MaterialsDir);
            string path = SceneContext.MaterialsDir + "/DisastersD_TornadoFunnel.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == source) return mat;
            if (mat == null)
            {
                mat = new Material(source);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = source.shader;
                mat.CopyPropertiesFromMaterial(source);
            }
            if (mat.HasProperty("_Color"))
            {
                Color c = source.GetColor("_Color");
                c.a = 0.62f;        // 0.28 in the original: only about 10 % opacity per puff
                mat.SetColor("_Color", c);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================================================
        //  Assets
        // =====================================================================================================

        static Kit BuildAssets()
        {
            var kit = new Kit();

            // ---- textures ----
            Texture2D toonPuff = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonPuffTexturePath);
            Texture2D glow = MakeTexture("DisastersD_Glow", 128, 128, false, GlowPixel);
            Texture2D gradient = MakeTexture("DisastersD_Gradient", 4, 64, false, GradientPixel);
            Texture2D swirlA = MakeTexture("DisastersD_Swirl", 512, 512, true, SwirlPixel);
            Texture2D swirlB = MakeTexture("DisastersD_CounterSwirl", 512, 512, true, CounterSwirlPixel);
            Texture2D scorch = MakeTexture("DisastersD_Scorch", 256, 256, true, ScorchPixel);
            Texture2D shadow = MakeTexture("DisastersD_Shadow", 128, 128, true, ShadowPixel);
            if (toonPuff == null)
            {
                Debug.LogWarning("[PG] DisastersDPart: " + ToonPuffTexturePath + " is missing; puffs fall back to soft dots.");
                toonPuff = glow;
            }

            // ---- materials (URP only) ----
            // The cloud texture is mid grey: tints above 1 lift it, and push the flames into bloom.
            kit.puff = Finish(SceneContext.Mat("DisastersD_ToonPuff", new Color(1.25f, 1.25f, 1.25f, 1f), SceneContext.MatKind.Particle, transparent: true), toonPuff, PuffOffset);
            kit.firePuff = Finish(SceneContext.Mat("DisastersD_FirePuff", new Color(2.1f, 1.7f, 1.35f, 1f), SceneContext.MatKind.Particle, transparent: true), toonPuff, PuffOffset);
            FxArt.Sheet(kit.puff, FxArt.Smoke, new Color(1.05f, 1.05f, 1.05f, 1f));
            FxArt.Sheet(kit.firePuff, FxArt.Fireball, new Color(1.8f, 1.6f, 1.45f, 1f));
            kit.glow = Finish(SceneContext.Mat("DisastersD_Glow", new Color(2.2f, 2.0f, 1.9f, 1f), SceneContext.MatKind.Particle, additive: true), glow, GlowOffset);
            // Telegraphs: alpha comes from the gradient texture (v), the colour is set per renderer at runtime.
            kit.telegraph = Finish(SceneContext.Mat("DisastersD_Telegraph", new Color(1.9f, 0.70f, 0.10f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), gradient, GlowOffset);
            kit.fill = Finish(SceneContext.Mat("DisastersD_DangerFill", new Color(1f, 0.30f, 0.04f, 1f), SceneContext.MatKind.Unlit, transparent: true, doubleSided: true), gradient, FillOffset);
            kit.swirlA = Finish(SceneContext.Mat("DisastersD_Swirl", new Color(0.12f, 1.65f, 1.50f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), swirlA, GlowOffset);
            kit.swirlB = Finish(SceneContext.Mat("DisastersD_CounterSwirl", new Color(0.12f, 1.65f, 1.50f, 1f), SceneContext.MatKind.Unlit, additive: true, doubleSided: true), swirlB, GlowOffset);
            kit.flash = Finish(SceneContext.Mat("DisastersD_Flash", new Color(2.4f, 1.6f, 0.70f, 1f), SceneContext.MatKind.Unlit, additive: true), null, GlowOffset);
            kit.scorch = Finish(SceneContext.Mat("DisastersD_Scorch", new Color(0.06f, 0.05f, 0.045f, 0.85f), SceneContext.MatKind.Unlit, transparent: true), scorch, GroundMarkOffset);
            kit.shadow = Finish(SceneContext.Mat("DisastersD_TornadoShadow", new Color(0f, 0f, 0f, 0.5f), SceneContext.MatKind.Unlit, transparent: true), shadow, GroundMarkOffset + 1);
            // Solids.
            kit.rock = SceneContext.Mat("DisastersD_MeteorRock", new Color(0.24f, 0.12f, 0.08f), SceneContext.MatKind.Lit, smoothness: 0.1f, emission: new Color(2.3f, 0.72f, 0.12f));
            kit.debris = SceneContext.Mat("DisastersD_Debris", new Color(0.42f, 0.29f, 0.18f), SceneContext.MatKind.Lit, smoothness: 0.05f);

            // ---- meshes ----
            // Unit DIAMETER, XZ plane, rows = radius / height in metres / gradient v. The edges are lifted a little so
            // the marks are not swallowed by bumpy ground.
            kit.ringOuter = LoopMesh("DisastersD_RingOuter", 64, new[] { 0.395f, 0.475f, 0.5f }, new[] { 0.10f, 0.20f, 0.24f }, new[] { 0f, 0.65f, 1f }, false);
            kit.ringInner = LoopMesh("DisastersD_RingInner", 64, new[] { 0.43f, 0.455f, 0.5f }, new[] { 0.14f, 0.14f, 0.18f }, new[] { 0f, 0.95f, 1f }, false);
            kit.fillDisc = LoopMesh("DisastersD_DangerFill", 64, new[] { 0f, 0.455f, 0.46f, 0.5f }, new[] { 0.10f, 0.16f, 0.16f, 0.20f }, new[] { 0.22f, 0.36f, 0.85f, 0.85f }, false);
            kit.shock = LoopMesh("DisastersD_Shockwave", 64, new[] { 0.30f, 0.465f, 0.5f }, new[] { 0.10f, 0.25f, 0.15f }, new[] { 0f, 1f, 0.2f }, false);
            kit.disc = LoopMesh("DisastersD_Disc", 32, new[] { 0f, 0.5f }, new[] { 0.15f, 0.04f }, new[] { 0f, 0f }, true);
            kit.swirl = LoopMesh("DisastersD_SwirlDish", 72, new[] { 0.24f, 0.34f, 0.42f, 0.5f }, new[] { 0.12f, 0.35f, 0.75f, 1.25f }, new[] { 0f, 0f, 0f, 0f }, true);
            kit.dome = LoopMesh("DisastersD_ShadowDome", 48, new[] { 0f, 0.25f, 0.5f }, new[] { 0.5f, 0.4f, 0.1f }, new[] { 0f, 0f, 0f }, true);
            // Unit RADIUS, height -1..1: the lower half sinks into the ground, so slopes never open a gap under it.
            kit.wall = LoopMesh("DisastersD_Wall", 64, new[] { 1f, 1f, 1f }, new[] { -1f, 0f, 1f }, new[] { 0.9f, 0.9f, 0f }, false);

            kit.rockMesh = RockMesh("DisastersD_MeteorRock", 7, 0.34f, new Vector3(1f, 0.86f, 0.92f));
            kit.pebble = RockMesh("DisastersD_Pebble", 23, 0.40f, new Vector3(0.6f, 0.45f, 0.5f));
            kit.plank = PlankMesh("DisastersD_Plank", new Vector3(1.5f, 0.10f, 0.28f));
            kit.sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");      // diameter 1
            return kit;
        }

        /// <summary>Assigns the texture and the place in the draw order, and turns instancing off (property blocks and particles drive these).</summary>
        static Material Finish(Material mat, Texture tex, int queueOffset)
        {
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_QueueOffset")) mat.SetFloat("_QueueOffset", queueOffset);
            mat.renderQueue = (int)RenderQueue.Transparent + queueOffset;
            mat.enableInstancing = false;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------ textures ------------------------------------------------

        /// <summary>Draws a texture procedurally and saves it as Assets/Game/Textures/Fx/{name}.png (regenerated on every build).</summary>
        static Texture2D MakeTexture(string name, int width, int height, bool mips, System.Func<float, float, Color> pixel)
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
                bool changed = importer.textureType != TextureImporterType.Default || importer.wrapMode != TextureWrapMode.Clamp
                               || importer.mipmapEnabled != mips || !importer.alphaIsTransparency
                               || importer.textureCompression != TextureImporterCompression.Uncompressed;
                if (changed)
                {
                    importer.textureType = TextureImporterType.Default;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = true;
                    importer.sRGBTexture = true;
                    importer.mipmapEnabled = mips;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float RadiusAt(float u, float v)
        {
            float x = u * 2f - 1f, y = v * 2f - 1f;
            return Mathf.Sqrt(x * x + y * y);       // 1 at the edge of the disc
        }

        static float SStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static Color GlowPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - RadiusAt(u, v)), 2.2f));
        }

        /// <summary>Alpha = v. Meshes put their per-row opacity in uv.y.</summary>
        static Color GradientPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, Mathf.Clamp01(v));
        }

        static Color ShadowPixel(float u, float v)
        {
            return new Color(1f, 1f, 1f, 1f - SStep(0.25f, 0.98f, RadiusAt(u, v)));
        }

        static Color SwirlPixel(float u, float v) { return new Color(1f, 1f, 1f, Swirl(u, v, 3, 1f, 0.080f)); }
        static Color CounterSwirlPixel(float u, float v) { return new Color(1f, 1f, 1f, Swirl(u, v, 5, -1f, 0.045f)); }

        /// <summary>
        /// Comet-shaped arms chasing each other round the ring: a fat head on the inside, a thin tail trailing outwards.
        /// direction +1 suits a clockwise spin seen from above (positive Unity yaw), -1 the opposite.
        /// </summary>
        static float Swirl(float u, float v, int arms, float direction, float headWidth)
        {
            const float armLength = 1.7f;       // in arm spacings, so neighbouring arms overlap
            float r = RadiusAt(u, v);
            float turn = Mathf.Atan2(v * 2f - 1f, u * 2f - 1f) / (Mathf.PI * 2f) * direction * arms;
            float phase = turn - Mathf.Floor(turn);
            float best = 0f;
            for (int k = 0; k < 2; k++)
            {
                float along = (phase + k) / armLength;      // 0 = head, 1 = tip of the tail
                if (along >= 1f) continue;
                float centre = Mathf.Lerp(0.62f, 0.94f, Mathf.Sqrt(along));
                float round = Mathf.Sqrt(Mathf.Clamp01(along / 0.05f));
                float half = Mathf.Lerp(headWidth, 0.010f, along) * round;
                float a = Mathf.Clamp01((half - Mathf.Abs(r - centre)) / 0.012f) * (1f - 0.75f * along);
                if (a > best) best = a;
            }
            return best;
        }

        /// <summary>Burnt splat in two flat tones with a ragged edge and a few thrown-out tongues.</summary>
        static Color ScorchPixel(float u, float v)
        {
            float r = RadiusAt(u, v);
            float turn = Mathf.Atan2(v * 2f - 1f, u * 2f - 1f) / (Mathf.PI * 2f) + 0.5f;
            float ragged = AngleNoise(turn, 9, 3) * 0.6f + AngleNoise(turn, 23, 5) * 0.4f;
            float tongues = Mathf.Pow(AngleNoise(turn, 13, 11), 3f);
            float outer = 0.50f + 0.20f * ragged + 0.28f * tongues;
            float core = 0.26f + 0.16f * ragged;
            float a = 0.55f * (1f - SStep(outer - 0.05f, outer, r)) + 0.45f * (1f - SStep(core - 0.06f, core, r));
            return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        }

        /// <summary>Smooth 0..1 noise round a circle (turn 0..1), with the given number of lattice points.</summary>
        static float AngleNoise(float turn, int points, int seed)
        {
            float x = turn * points;
            int i = Mathf.FloorToInt(x);
            float f = x - i;
            f = f * f * (3f - 2f * f);
            int a = ((i % points) + points) % points, b = (a + 1) % points;
            return Mathf.Lerp(Hash(a, 0, seed), Hash(b, 0, seed), f);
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
        /// Concentric loops joined into strips. One row per loop: its radius, its height and (unless planarUv) the
        /// gradient v that sets its opacity. planarUv maps the XZ footprint onto 0..1 instead.
        /// </summary>
        static Mesh LoopMesh(string name, int segments, float[] radii, float[] heights, float[] vCoords, bool planarUv)
        {
            int rows = radii.Length, cols = segments + 1;
            float full = 0.0001f;
            for (int r = 0; r < rows; r++) full = Mathf.Max(full, radii[r]);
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
                    uvs[i] = planarUv ? new Vector2(x / full * 0.5f + 0.5f, z / full * 0.5f + 0.5f) : new Vector2(s / (float)segments, vCoords[r]);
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
            return SaveMesh(name, verts, normals, uvs, tris);
        }

        /// <summary>Flat-shaded lumpy stone: a subdivided icosahedron with jittered corners, about 1 m across before the stretch.</summary>
        static Mesh RockMesh(string name, int seed, float jitter, Vector3 stretch)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var points = new List<Vector3>
            {
                new Vector3(-1f, g, 0f), new Vector3(1f, g, 0f), new Vector3(-1f, -g, 0f), new Vector3(1f, -g, 0f),
                new Vector3(0f, -1f, g), new Vector3(0f, 1f, g), new Vector3(0f, -1f, -g), new Vector3(0f, 1f, -g),
                new Vector3(g, 0f, -1f), new Vector3(g, 0f, 1f), new Vector3(-g, 0f, -1f), new Vector3(-g, 0f, 1f),
            };
            int[] ico =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var faces = new List<int>(240);
            var middles = new Dictionary<int, int>();
            for (int i = 0; i < ico.Length; i += 3)
            {
                int a = ico[i], b = ico[i + 1], c = ico[i + 2];
                int ab = Middle(points, middles, a, b), bc = Middle(points, middles, b, c), ca = Middle(points, middles, c, a);
                faces.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            for (int i = 0; i < points.Count; i++)
            {
                float radius = 0.5f * (1f - jitter * Hash(i, 1, seed));
                points[i] = Vector3.Scale(points[i].normalized * radius, stretch);
            }
            return FlatMesh(name, points, faces);
        }

        static int Middle(List<Vector3> points, Dictionary<int, int> cache, int a, int b)
        {
            int key = Mathf.Min(a, b) * 1000 + Mathf.Max(a, b);
            int index;
            if (cache.TryGetValue(key, out index)) return index;
            index = points.Count;
            points.Add((points[a] + points[b]) * 0.5f);
            cache.Add(key, index);
            return index;
        }

        static Mesh PlankMesh(string name, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            var points = new List<Vector3>(8);
            for (int i = 0; i < 8; i++)
                points.Add(new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
            var faces = new List<int>
            {
                0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6,     // -z, +z
                0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6,     // -y, +y
                0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5,     // -x, +x
            };
            return FlatMesh(name, points, faces);
        }

        /// <summary>Hard-edged convex mesh around the origin; every face is turned to look outwards.</summary>
        static Mesh FlatMesh(string name, List<Vector3> points, List<int> faces)
        {
            int n = faces.Count;
            var verts = new Vector3[n];
            var normals = new Vector3[n];
            var tris = new int[n];
            for (int i = 0; i < n; i += 3)
            {
                Vector3 a = points[faces[i]], b = points[faces[i + 1]], c = points[faces[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, a + b + c) < 0f)
                {
                    Vector3 swap = b;
                    b = c;
                    c = swap;
                    normal = -normal;
                }
                normal.Normalize();
                verts[i] = a;
                verts[i + 1] = b;
                verts[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = normal;
                tris[i] = i;
                tris[i + 1] = i + 1;
                tris[i + 2] = i + 2;
            }
            return SaveMesh(name, verts, normals, new Vector2[n], tris);
        }

        /// <summary>Saves the mesh as Assets/Game/Meshes/{name}.asset, updating the existing asset in place on re-runs.</summary>
        static Mesh SaveMesh(string name, Vector3[] verts, Vector3[] normals, Vector2[] uvs, int[] tris)
        {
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

        /// <summary>
        /// A stopped, looping, world-space system with an emission rate of 0 and no shape; the callers add what they
        /// need and the disasters call Play, Stop and Emit.
        /// </summary>
        static ParticleSystem NewSystem(SceneContext ctx, string name, Transform parent, Material mat, int maxParticles)
        {
            GameObject go = ctx.Create(name, parent);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 2f;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;     // sizes below are metres whatever the parent's scale
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startSpeed = 0f;
            main.startColor = Color.white;
            main.gravityModifier = 0f;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.alignment = ParticleSystemRenderSpace.View;
            rend.sortMode = ParticleSystemSortMode.None;
            rend.maxParticleSize = 2f;
            Quiet(rend);
            return ps;
        }

        static ParticleSystem.MinMaxCurve Range(float min, float max) { return new ParticleSystem.MinMaxCurve(min, max); }

        static ParticleSystem.MinMaxGradient Tints(Color a, Color b) { return new ParticleSystem.MinMaxGradient(a, b); }

        /// <summary>Turns an emitter onto its back so its local +Z (shape axis, orbital Z) points up.</summary>
        static void LayDown(Transform t, float height)
        {
            t.localPosition = new Vector3(0f, height, 0f);
            t.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        }

        /// <summary>Hemisphere opening along the emitter's +Z.</summary>
        static void Dome(ParticleSystem ps, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = radius;
        }

        static void Ball(ParticleSystem ps, float radius)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
        }

        /// <summary>Circle around the emitter's Z axis. thickness 0 = only the rim, 1 = the whole disc.</summary>
        static void Ring(ParticleSystem ps, float radius, float thickness)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = thickness;
            shape.arc = 360f;
        }

        /// <summary>Spin around, climb along and drift away from the emitter's Z axis (radians/s, m/s, m/s; random per particle).</summary>
        static void Whirl(ParticleSystem ps, float spinMin, float spinMax, float upMin, float upMax, float outMin, float outMax)
        {
            ParticleSystem.VelocityOverLifetimeModule v = ps.velocityOverLifetime;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = Range(0f, 0f);
            v.y = Range(0f, 0f);
            v.z = Range(upMin, upMax);
            v.orbitalX = Range(0f, 0f);
            v.orbitalY = Range(0f, 0f);
            v.orbitalZ = Range(spinMin, spinMax);
            v.radial = Range(outMin, outMax);
            v.enabled = true;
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

        static void Streaks(ParticleSystem ps, float velocityScale, float lengthScale)
        {
            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = velocityScale;
            rend.lengthScale = lengthScale;
            rend.cameraVelocityScale = 0f;
        }

        static void Spin(ParticleSystem ps, float radiansPerSecond)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = Range(0f, Mathf.PI * 2f);
            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = Range(-radiansPerSecond, radiansPerSecond);
        }

        static void OverLife(ParticleSystem ps, Gradient gradient)
        {
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        /// <summary>Size multiplier from (time, value) pairs. Flat tangents: eases between the values and never overshoots them.</summary>
        static void SizeOverLife(ParticleSystem ps, params float[] timeValuePairs)
        {
            var curve = new AnimationCurve();
            for (int i = 0; i + 1 < timeValuePairs.Length; i += 2) curve.AddKey(new Keyframe(timeValuePairs[i], timeValuePairs[i + 1], 0f, 0f));
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        static void FadeOut(ParticleSystem ps)
        {
            OverLife(ps, Ramp(Color.white, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f)));
        }

        /// <summary>Shared look of the toon puffs: slight tilt only (the texture has its light baked from above), pops in, shrinks out.</summary>
        static void ToonPuffLook(ParticleSystem ps, float inEnd, float outStart)
        {
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = Range(-0.45f, 0.45f);
            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = Range(-0.3f, 0.3f);
            FxArt.Flipbook(ps, 0.18f, 0.86f);
            OverLife(ps, Ramp(Color.white, new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inEnd), new GradientAlphaKey(1f, outStart), new GradientAlphaKey(0f, 1f)));
            SizeOverLife(ps, 0f, 0.3f, 0.2f, 1f, 0.75f, 1f, 1f, 0.3f);
        }

        static Gradient Ramp(Color colour, params GradientAlphaKey[] alphas)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(colour, 0f), new GradientColorKey(colour, 1f) }, alphas);
            return g;
        }
    }
}
