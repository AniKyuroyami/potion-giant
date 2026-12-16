using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 250. Both scenes: Actors/Giant (body, throwing arm and held bottle moved out of the island, GiantController).
    /// Game scene only: Systems/GameManager and the potion pools (PotionProjectile x4, LandingRing x4) with their
    /// prefabs, meshes and materials.
    /// </summary>
    public class FlowPart : IScenePart
    {
        const string MapModelPath = "Assets/Map/IslandMap.fbx";
        const string ToonCloudTexture = "Assets/EzTornado/Textures/toon_albedo.png";
        const string MeshDir = SceneContext.Root + "/Meshes";
        const int PoolSize = 4;

        public int Order { get { return 250; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        public void Build(SceneContext ctx)
        {
            // The glass both the held bottle and the thrown bottles use. Colour and glow are set per renderer at runtime.
            Material glass = SceneContext.Mat("FlowPotionGlass", new Color(0.95f, 0.35f, 0.31f), SceneContext.MatKind.Lit, false, 0.85f,
                new Color(0.55f, 0.16f, 0.14f));

            Mesh bottleMesh;
            Material cork;
            GiantController giant = BuildGiant(ctx, glass, out bottleMesh, out cork);
            if (!ctx.IsGame) return;

            // ---------------- materials ----------------
            Material trailMat = SceneContext.Mat("FlowPotionTrail", Color.white, SceneContext.MatKind.Particle, true, 0f, default(Color), true);
            Material puffMat = SceneContext.Mat("FlowToonPuff", Color.white, SceneContext.MatKind.Particle, true);
            var cloud = AssetDatabase.LoadAssetAtPath<Texture2D>(ToonCloudTexture);
            if (cloud != null)
            {
                puffMat.SetTexture("_BaseMap", cloud);
                if (puffMat.HasProperty("_MainTex")) puffMat.SetTexture("_MainTex", cloud);
                EditorUtility.SetDirty(puffMat);
            }
            else Debug.LogWarning("[PG] Toon cloud texture not found at " + ToonCloudTexture + "; potion puffs will be plain squares.");
            Material shardMat = SceneContext.Mat("FlowPotionShard", Color.white, SceneContext.MatKind.Particle, true, 0f, default(Color), true);
            Material ringMat = SceneContext.Mat("FlowLandingRing", Color.white, SceneContext.MatKind.Particle, true, 0f, default(Color), false, true);
            Material beamMat = SceneContext.Mat("FlowLandingBeam", Color.white, SceneContext.MatKind.Particle, true, 0f, default(Color), true, true);
            // These two sit on MeshRenderers. The particle shader's instanced variant expects particle data, so keep
            // them out of GPU instancing (SceneContext.Mat switches it on for everything).
            ringMat.enableInstancing = false;
            beamMat.enableInstancing = false;
            EditorUtility.SetDirty(ringMat);
            EditorUtility.SetDirty(beamMat);
            if (cork == null) cork = SceneContext.Mat("FlowPotionCork", new Color(0.70f, 0.58f, 0.42f));

            // ---------------- meshes ----------------
            Mesh ringMesh = SaveMesh(LandingRing.BuildMesh(), "LandingRing");
            Mesh beamMesh = SaveMesh(LandingRing.BuildBeamMesh(), "LandingBeam");
            if (bottleMesh == null)
            {
                bottleMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                Debug.LogWarning("[PG] Giant Bottle mesh not found; thrown potions use a sphere.");
            }
            Material[] bottleMats = bottleMesh.subMeshCount >= 2 ? new[] { glass, cork } : new[] { glass };

            // ---------------- pools ----------------
            Transform pools = ctx.Group(ctx.systems, "Pools");

            var projectiles = new PotionProjectile[PoolSize];
            GameObject projectileProto = BuildProjectile(pools, bottleMesh, bottleMats, trailMat, puffMat, shardMat);
            GameObject projectilePrefab = SceneContext.SavePrefabConnected(projectileProto, "PotionProjectile");
            for (int i = 0; i < PoolSize; i++)
            {
                GameObject go = i == 0 ? projectileProto : (GameObject)PrefabUtility.InstantiatePrefab(projectilePrefab, pools);
                go.name = "PotionProjectile " + (i + 1);
                go.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                projectiles[i] = go.GetComponent<PotionProjectile>();
            }

            var rings = new LandingRing[PoolSize];
            GameObject ringProto = BuildRing(pools, ringMesh, beamMesh, ringMat, beamMat);
            GameObject ringPrefab = SceneContext.SavePrefabConnected(ringProto, "LandingRing");
            for (int i = 0; i < PoolSize; i++)
            {
                GameObject go = i == 0 ? ringProto : (GameObject)PrefabUtility.InstantiatePrefab(ringPrefab, pools);
                go.name = "LandingRing " + (i + 1);
                go.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                rings[i] = go.GetComponent<LandingRing>();
            }

            // ---------------- game manager ----------------
            GameObject managerGo = ctx.Create("GameManager", ctx.systems);
            managerGo.transform.SetAsFirstSibling();
            var manager = managerGo.AddComponent<GameManager>();
            manager.database = ctx.database;
            manager.giant = giant;
            manager.projectiles = projectiles;
            manager.rings = rings;

            Debug.Log("[PG] Flow: giant, GameManager, " + PoolSize + " potion projectiles and landing rings built.");
        }

        // ------------------------------------------------ giant ------------------------------------------------

        static GiantController BuildGiant(SceneContext ctx, Material glass, out Mesh bottleMesh, out Material cork)
        {
            bottleMesh = null;
            cork = null;

            Transform body = Claim(ctx, "Potion Giant");
            Transform arm = Claim(ctx, "Giant Arm");
            Transform bottle = Claim(ctx, "Giant Bottle");

            GameObject root = ctx.Create("Giant", ctx.actors);
            Vector3 origin = body != null ? body.position : Vector3.zero;
            root.transform.SetPositionAndRotation(origin, Quaternion.identity);

            if (body != null) body.SetParent(root.transform, true);
            if (arm != null) arm.SetParent(root.transform, true);
            if (bottle != null) bottle.SetParent(arm != null ? arm : root.transform, true);

            // The giant moves: nothing under it may be static-batched, and the swinging arm must not push physics around.
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)0);
            StripColliders(arm);
            StripColliders(bottle);

            MeshRenderer bottleRenderer = null;
            if (bottle != null)
            {
                var filter = bottle.GetComponent<MeshFilter>();
                if (filter != null) bottleMesh = filter.sharedMesh;
                bottleRenderer = bottle.GetComponent<MeshRenderer>();
                if (bottleRenderer != null)
                {
                    Material[] mats = bottleRenderer.sharedMaterials;
                    if (mats.Length > 1) cork = mats[1];
                    if (mats.Length > 0)
                    {
                        mats[0] = glass;    // slot 0 = glass; needs emission for the tell pulse
                        bottleRenderer.sharedMaterials = mats;
                    }
                }
            }

            var giant = root.AddComponent<GiantController>();
            giant.body = body;
            giant.arm = arm;
            giant.bottle = bottle;
            giant.bottleRenderer = bottleRenderer;
            giant.menuMode = !ctx.IsGame;
            if (bottle != null)
            {
                giant.raisedBottleLocal = root.transform.InverseTransformPoint(bottle.position);
                // The modelled pose is the raised one: the bottle sits bottleOffset above the hand.
                if (arm != null) giant.handLocal = arm.InverseTransformPoint(bottle.position) - giant.bottleOffset;
            }

            if (body == null || arm == null || bottle == null)
                Debug.LogWarning("[PG] Flow: giant is incomplete (body " + (body != null) + ", arm " + (arm != null) + ", bottle " + (bottle != null) + ").");

            // Saved facing the village, where every run starts. At runtime he turns to the player by himself.
            if (ctx.IsGame)
            {
                Vector3 spawn = RegionMap.Point(Region.Village, RegionMap.SpawnRadius);
                root.transform.rotation = Quaternion.LookRotation(new Vector3(spawn.x, 0f, spawn.z));
            }
            ctx.giant = root;
            return giant;
        }

        /// <summary>
        /// Finds a giant piece the environment part left in the island and frees it for re-parenting. If the island is
        /// missing it (or this scene has no island), a copy is taken straight from the map model.
        /// </summary>
        static Transform Claim(SceneContext ctx, string name)
        {
            Transform found = null;
            if (ctx.island != null) found = FindDeep(ctx.island.transform, name);
            if (found == null)
            {
                foreach (GameObject sceneRoot in ctx.scene.GetRootGameObjects())
                {
                    found = FindDeep(sceneRoot.transform, name);
                    if (found != null) break;
                }
            }
            if (found != null)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(found.gameObject))
                {
                    GameObject instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(found.gameObject);
                    if (instanceRoot != null)
                        PrefabUtility.UnpackPrefabInstance(instanceRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                return found;
            }

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(MapModelPath);
            Transform source = model != null ? FindDeep(model.transform, name) : null;
            if (source == null)
            {
                Debug.LogWarning("[PG] Flow: '" + name + "' is neither in the scene nor in " + MapModelPath + ".");
                return null;
            }
            GameObject copy = Object.Instantiate(source.gameObject);
            copy.name = name;
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copy, ctx.scene);
            copy.transform.SetPositionAndRotation(source.position, source.rotation);
            return copy.transform;
        }

        static Transform FindDeep(Transform root, string name)
        {
            string n = root.name;
            if (n == name || n.StartsWith(name + ".", System.StringComparison.Ordinal)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform hit = FindDeep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        static void StripColliders(Transform t)
        {
            if (t == null) return;
            foreach (Collider c in t.GetComponents<Collider>()) Object.DestroyImmediate(c);
        }

        // ------------------------------------------------ assets ------------------------------------------------

        /// <summary>Saves a generated mesh under Assets/Game/Meshes, updating the existing asset in place on re-runs.</summary>
        static Mesh SaveMesh(Mesh built, string name)
        {
            SceneContext.EnsureFolder(MeshDir);
            string path = MeshDir + "/" + name + ".asset";
            built.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(built, path);
                return built;
            }
            EditorUtility.CopySerialized(built, existing);
            Object.DestroyImmediate(built);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        // ------------------------------------------------ projectile ------------------------------------------------

        static GameObject BuildProjectile(Transform parent, Mesh bottleMesh, Material[] bottleMats, Material trailMat, Material puffMat, Material shardMat)
        {
            var go = new GameObject("PotionProjectile");
            go.transform.SetParent(parent, false);
            var projectile = go.AddComponent<PotionProjectile>();

            // Bottle: the giant's own bottle mesh, pivot at the centre of the glass.
            var bottleGo = new GameObject("Bottle");
            bottleGo.transform.SetParent(go.transform, false);
            bottleGo.AddComponent<MeshFilter>().sharedMesh = bottleMesh;
            var bottleRenderer = bottleGo.AddComponent<MeshRenderer>();
            bottleRenderer.sharedMaterials = bottleMats;
            bottleRenderer.shadowCastingMode = ShadowCastingMode.On;
            bottleRenderer.receiveShadows = false;
            bottleRenderer.lightProbeUsage = LightProbeUsage.Off;
            bottleRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            // Trail: a short tapering streak in the potion's colour.
            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(go.transform, false);
            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.time = 0.55f;
            trail.minVertexDistance = 1.2f;
            trail.widthMultiplier = 1f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 3.2f), new Keyframe(0.5f, 1.6f), new Keyframe(1f, 0f));
            trail.numCapVertices = 3;
            trail.numCornerVertices = 2;
            trail.alignment = LineAlignment.View;
            trail.textureMode = LineTextureMode.Stretch;
            trail.sharedMaterial = trailMat;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.lightProbeUsage = LightProbeUsage.Off;
            trail.reflectionProbeUsage = ReflectionProbeUsage.Off;
            trail.autodestruct = false;
            trail.emitting = false;
            trail.startColor = new Color(1f, 1f, 1f, 0.9f);
            trail.endColor = new Color(1f, 1f, 1f, 0f);

            ParticleSystem burst = BuildPuffs(go.transform, puffMat);
            ParticleSystem shards = BuildShards(burst.transform, shardMat);

            projectile.bottle = bottleGo.transform;
            projectile.bottleRenderer = bottleRenderer;
            projectile.trail = trail;
            projectile.burst = burst;
            projectile.shards = shards;

            go.SetActive(false);
            return go;
        }

        /// <summary>The impact cloud: a ring of fat toon puffs that pop out, slow down and shrink away.</summary>
        static ParticleSystem BuildPuffs(Transform parent, Material mat)
        {
            var go = new GameObject("Burst");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 19f);
            main.startSize = new ParticleSystem.MinMaxCurve(3.5f, 7.5f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = -0.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = 32;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)28) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 2.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f);     // dome up

            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 2.2f;
            limit.dampen = 0.09f;

            ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.35f), new Keyframe(0.14f, 1f), new Keyframe(0.6f, 0.9f), new Keyframe(1f, 0.45f)));

            ParticleSystem.RotationOverLifetimeModule rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 2f;
            return ps;
        }

        /// <summary>Glass and droplets: small bright squares thrown high that fall back down.</summary>
        static ParticleSystem BuildShards(Transform parent, Material mat)
        {
            var go = new GameObject("Shards");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(12f, 30f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = 3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = 24;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)20) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 1.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f);     // cone up

            ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystem.RotationOverLifetimeModule rotation = ps.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        // ------------------------------------------------ landing ring ------------------------------------------------

        static GameObject BuildRing(Transform parent, Mesh discMesh, Mesh beamMesh, Material ringMat, Material beamMat)
        {
            var go = new GameObject("LandingRing");
            go.transform.SetParent(parent, false);
            var ring = go.AddComponent<LandingRing>();

            var disc = new GameObject("Disc");
            disc.transform.SetParent(go.transform, false);
            var discFilter = disc.AddComponent<MeshFilter>();
            discFilter.sharedMesh = discMesh;
            var discRenderer = disc.AddComponent<MeshRenderer>();
            Flat(discRenderer, ringMat);

            var beam = new GameObject("Beam");
            beam.transform.SetParent(go.transform, false);
            beam.transform.localScale = new Vector3(ring.beamWidth, ring.beamHeight, ring.beamWidth);
            beam.AddComponent<MeshFilter>().sharedMesh = beamMesh;
            var beamRenderer = beam.AddComponent<MeshRenderer>();
            Flat(beamRenderer, beamMat);

            ring.discFilter = discFilter;
            ring.discRenderer = discRenderer;
            ring.beam = beam.transform;
            ring.beamRenderer = beamRenderer;

            go.SetActive(false);
            return go;
        }

        static void Flat(MeshRenderer renderer, Material mat)
        {
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
