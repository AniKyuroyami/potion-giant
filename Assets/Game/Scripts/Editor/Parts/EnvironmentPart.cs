using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Order 100. Puts the island into the scene: instantiates the FBX, sorts its objects into region folders, extracts
    /// and tunes the materials, adds colliders, layers and the gameplay tags (MapObject, Burnable, Collapsible,
    /// RollingBoulder, Refuge), builds the water surface and bakes the ground height field.
    /// </summary>
    public class EnvironmentPart : IScenePart
    {
        public int Order { get { return 100; } }
        public bool AppliesTo(SceneKind kind) { return true; }

        const string HeightDataPath = SceneContext.DataDir + "/MapHeightData.asset";

        struct KindRule
        {
            public string prefix; public MapObjectKind kind;
            public KindRule(string p, MapObjectKind k) { prefix = p; kind = k; }
        }

        // Longest / most specific prefixes first.
        static readonly KindRule[] Rules =
        {
            new KindRule("Island Terrain", MapObjectKind.Terrain),
            new KindRule("Potion Pool", MapObjectKind.PotionPool),
            new KindRule("Potion Giant", MapObjectKind.Giant),
            new KindRule("Giant Arm", MapObjectKind.Giant),
            new KindRule("Giant Bottle", MapObjectKind.Giant),
            new KindRule("Clock Tower", MapObjectKind.ClockTower),
            new KindRule("Lookout Tower", MapObjectKind.LookoutTower),
            new KindRule("Stone Shelter", MapObjectKind.StoneShelter),
            new KindRule("Stone Circle", MapObjectKind.StoneCircle),
            new KindRule("Dead Tree", MapObjectKind.DeadTree),
            new KindRule("Ruin Tunnel", MapObjectKind.RuinTunnel),
            new KindRule("Ruin Arch", MapObjectKind.RuinArch),
            new KindRule("Ruin Wall", MapObjectKind.RuinWall),
            new KindRule("Ruin Pillar", MapObjectKind.RuinPillar),
            new KindRule("Lily Pad", MapObjectKind.LilyPad),
            new KindRule("Boardwalk", MapObjectKind.Boardwalk),
            new KindRule("Boulder", MapObjectKind.Boulder),
            new KindRule("House", MapObjectKind.House),
            new KindRule("Pine", MapObjectKind.Pine),
            new KindRule("Tree", MapObjectKind.Tree),
            new KindRule("Sea", MapObjectKind.Sea),
        };

        static bool KindOf(string name, out MapObjectKind kind)
        {
            for (int i = 0; i < Rules.Length; i++)
                if (name.StartsWith(Rules[i].prefix, System.StringComparison.Ordinal)) { kind = Rules[i].kind; return true; }
            kind = MapObjectKind.Terrain;
            return false;
        }

        public void Build(SceneContext ctx)
        {
            ExtractMaterials();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(MapImportSettings.MapPath);
            if (model == null) throw new FileNotFoundException("Island FBX not found at " + MapImportSettings.MapPath);

            var island = (GameObject)PrefabUtility.InstantiatePrefab(model, ctx.scene);
            PrefabUtility.UnpackPrefabInstance(island, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            island.name = "Island";
            island.transform.SetParent(ctx.environment, false);
            ctx.island = island;

            int terrainLayer = SceneContext.Layer(GameLayers.Terrain);
            int structureLayer = SceneContext.Layer(GameLayers.Structure);
            int waterLayer = LayerMask.NameToLayer(GameLayers.Water);
            bool game = ctx.IsGame;

            // Snapshot the children first: we re-parent while iterating.
            var children = new List<Transform>(island.transform.childCount);
            foreach (Transform t in island.transform) children.Add(t);

            // Pass 1: terrain collider and height bake, so everything else can use exact ground heights.
            MeshCollider terrainCollider = null;
            foreach (Transform t in children)
            {
                MapObjectKind k;
                if (!KindOf(t.name, out k) || k != MapObjectKind.Terrain) continue;
                t.gameObject.layer = terrainLayer;
                var mf = t.GetComponent<MeshFilter>();
                terrainCollider = t.gameObject.AddComponent<MeshCollider>();
                terrainCollider.sharedMesh = mf.sharedMesh;
                var mr = t.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.On;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
            }
            MapHeightData heightData = BakeHeights(terrainCollider);
            RegionMap.SetHeightData(heightData);
            var mapRoot = ctx.environment.gameObject.AddComponent<MapRoot>();
            mapRoot.heightData = heightData;

            // Region folders.
            var regionGroups = new Transform[RegionMap.RegionCount];
            for (int i = 0; i < RegionMap.RegionCount; i++)
                regionGroups[i] = ctx.Group(island.transform, RegionMap.DisplayName((Region)i));
            Transform terrainGroup = ctx.Group(island.transform, "Terrain and Water");

            Material beaconLookout = SceneContext.Mat("BeaconLookout", new Color(0.35f, 0.75f, 1f, 0.30f), SceneContext.MatKind.Unlit, true, 0f, default(Color), true, true);
            Material beaconShelter = SceneContext.Mat("BeaconShelter", new Color(1f, 0.85f, 0.35f, 0.30f), SceneContext.MatKind.Unlit, true, 0f, default(Color), true, true);
            Material beaconClearing = SceneContext.Mat("BeaconClearing", new Color(1f, 0.55f, 0.25f, 0.30f), SceneContext.MatKind.Unlit, true, 0f, default(Color), true, true);
            Material flameMat = FlameMaterial();
            Mesh cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

            int counted = 0;
            foreach (Transform t in children)
            {
                MapObjectKind kind;
                if (!KindOf(t.name, out kind)) { Debug.LogWarning("[PG] Unknown map object: " + t.name); continue; }
                GameObject go = t.gameObject;
                var filter = go.GetComponent<MeshFilter>();
                var renderer = go.GetComponent<MeshRenderer>();
                Bounds b = renderer != null ? renderer.bounds : new Bounds(t.position, Vector3.one);
                Vector3 pos = t.position;
                Region region = RegionMap.RegionAt(pos.x, pos.z);

                if (kind == MapObjectKind.Giant) { AddMapObject(go, kind, region, b, pos); continue; }  // FlowPart moves these to Actors/Giant

                bool flatGroup = kind == MapObjectKind.Terrain || kind == MapObjectKind.Sea || kind == MapObjectKind.PotionPool;
                t.SetParent(flatGroup ? terrainGroup : regionGroups[(int)region], true);
                AddMapObject(go, kind, region, b, pos);
                counted++;

                switch (kind)
                {
                    case MapObjectKind.Terrain:
                        break;

                    case MapObjectKind.Sea:
                        BuildWater(go, renderer, waterLayer);
                        break;

                    case MapObjectKind.PotionPool:
                        renderer.sharedMaterial = SceneContext.Mat("PotionPool", new Color(0.55f, 0.16f, 0.85f, 1f), SceneContext.MatKind.Lit, false, 0.9f, new Color(0.9f, 0.25f, 1.6f));
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        BuildPoolBubbles(go);
                        break;

                    case MapObjectKind.LilyPad:
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                        break;

                    case MapObjectKind.Tree:
                    case MapObjectKind.Pine:
                    case MapObjectKind.DeadTree:
                        if (game)
                        {
                            go.layer = structureLayer;
                            var cap = go.AddComponent<CapsuleCollider>();
                            float h = Mathf.Min(b.size.y, kind == MapObjectKind.Pine ? 5f : 4f);
                            Vector3 ls = t.lossyScale;
                            float sy = Mathf.Max(0.01f, Mathf.Abs(ls.y)), sx = Mathf.Max(0.01f, Mathf.Abs(ls.x));
                            cap.direction = 1;
                            cap.height = h / sy;
                            cap.radius = (kind == MapObjectKind.DeadTree ? 0.3f : 0.42f) / sx;
                            cap.center = new Vector3(0f, h * 0.5f / sy, 0f);
                            go.AddComponent<Burnable>();
                        }
                        break;

                    case MapObjectKind.Boulder:
                        if (game)
                        {
                            go.layer = structureLayer;
                            var sph = go.AddComponent<SphereCollider>();
                            Bounds lb = filter.sharedMesh.bounds;
                            sph.center = lb.center;
                            sph.radius = (lb.extents.x + lb.extents.y + lb.extents.z) / 3f;
                            go.AddComponent<RollingBoulder>();
                        }
                        break;

                    default:   // houses, clock tower, ruins, boardwalks, refuges: exact mesh colliders
                        if (game)
                        {
                            go.layer = structureLayer;
                            var mc = go.AddComponent<MeshCollider>();
                            mc.sharedMesh = filter.sharedMesh;
                        }
                        break;
                }

                if (!game) continue;

                if (kind == MapObjectKind.House || kind == MapObjectKind.Boardwalk) go.AddComponent<Burnable>();
                if (kind == MapObjectKind.House || kind == MapObjectKind.ClockTower || kind == MapObjectKind.RuinTunnel
                    || kind == MapObjectKind.RuinArch || kind == MapObjectKind.RuinWall || kind == MapObjectKind.RuinPillar)
                    go.AddComponent<Collapsible>();

                if (kind == MapObjectKind.LookoutTower)
                {
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    // Deck top is 14.7 m above the pivot; its middle is 1 m off the pivot (Blender +x = Unity local -x).
                    AddRefuge(ctx, go, RefugeKind.Lookout, region, t.TransformPoint(new Vector3(-1f, 14.75f, 0f)), 14.7f, beaconLookout, cylinder);
                }
                else if (kind == MapObjectKind.StoneShelter)
                {
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    Vector3 sp = pos;
                    sp.y = Mathf.Max(pos.y, RegionMap.GroundHeight(pos.x, pos.z)) + 0.08f;
                    AddRefuge(ctx, go, RefugeKind.Shelter, region, sp, 3.8f, beaconShelter, cylinder);
                }
                else if (kind == MapObjectKind.StoneCircle)
                {
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    Vector3 sp = t.TransformPoint(new Vector3(-4f, 0.18f, 0f));
                    AddRefuge(ctx, go, RefugeKind.Clearing, region, sp, 0.2f, beaconClearing, cylinder);
                    BuildBrazier(ctx, go, flameMat);
                }
            }

            if (game)
            {
                // The cliff plateau itself is the flood and acid refuge of the cliffs; two flagged spots let the HUD point at it.
                Transform cliffs = regionGroups[(int)Region.Cliffs];
                AddHighGround(ctx, cliffs, RegionMap.Point(Region.Cliffs, 100f, -8f), beaconLookout, cylinder);
                AddHighGround(ctx, cliffs, RegionMap.Point(Region.Cliffs, 126f, 14f), beaconLookout, cylinder);
            }

            Debug.Log("[PG] Environment: " + counted + " map objects placed (" + ctx.kind + ").");
        }

        // ------------------------------------------------------------------------------------------------------------

        static void AddMapObject(GameObject go, MapObjectKind kind, Region region, Bounds b, Vector3 pos)
        {
            var mo = go.AddComponent<MapObject>();
            mo.kind = kind;
            mo.region = region;
            mo.topY = b.max.y;
            float ground = RegionMap.GroundHeight(pos.x, pos.z);
            mo.baseY = kind == MapObjectKind.Terrain || kind == MapObjectKind.Sea || kind == MapObjectKind.PotionPool
                ? b.min.y : Mathf.Clamp(ground, b.min.y, b.max.y);
            mo.footprintRadius = Mathf.Max(0.5f, Mathf.Max(b.extents.x, b.extents.z));
            if (kind == MapObjectKind.Tree || kind == MapObjectKind.Pine || kind == MapObjectKind.DeadTree)
                mo.footprintRadius = Mathf.Min(mo.footprintRadius, 3f);
        }

        static void AddRefuge(SceneContext ctx, GameObject go, RefugeKind kind, Region region, Vector3 standPoint,
            float beamBaseAbovePivot, Material beamMat, Mesh cylinder)
        {
            var refuge = go.AddComponent<Refuge>();
            refuge.kind = kind;
            refuge.region = region;
            refuge.standPoint = standPoint;

            // Beacon: a tall soft light beam above the refuge, off until the HUD guide switches it on.
            var beacon = new GameObject("Beacon");
            beacon.transform.SetParent(go.transform, false);
            beacon.transform.position = new Vector3(standPoint.x, go.transform.position.y + beamBaseAbovePivot, standPoint.z);
            beacon.transform.rotation = Quaternion.identity;
            SetWorldScale(beacon.transform, Vector3.one);

            const float beamHeight = 70f;
            MakeBeam(beacon.transform, "Beam", cylinder, beamMat, 1.1f, beamHeight);
            MakeBeam(beacon.transform, "Beam Core", cylinder, beamMat, 0.35f, beamHeight);
            beacon.SetActive(false);
            refuge.beacon = beacon;
        }

        static void AddHighGround(SceneContext ctx, Transform parent, Vector3 point, Material beam, Mesh cylinder)
        {
            GameObject go = ctx.Create("High Ground", parent);
            go.transform.position = point;
            AddRefuge(ctx, go, RefugeKind.HighGround, Region.Cliffs, point + Vector3.up * 0.1f, 0.2f, beam, cylinder);
        }

        static void MakeBeam(Transform parent, string name, Mesh cylinder, Material mat, float radius, float height)
        {
            var beam = new GameObject(name);
            beam.transform.SetParent(parent, false);
            beam.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            beam.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);   // builtin cylinder: 2 m tall, 1 m wide
            beam.AddComponent<MeshFilter>().sharedMesh = cylinder;
            var r = beam.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static void SetWorldScale(Transform t, Vector3 world)
        {
            Vector3 p = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(world.x / Mathf.Max(1e-4f, p.x), world.y / Mathf.Max(1e-4f, p.y), world.z / Mathf.Max(1e-4f, p.z));
        }

        static void BuildBrazier(SceneContext ctx, GameObject circle, Material flameMat)
        {
            var fire = new GameObject("Brazier Fire");
            fire.transform.SetParent(circle.transform, false);
            fire.transform.position = circle.transform.TransformPoint(new Vector3(0f, 1.15f, 0f));
            fire.transform.rotation = Quaternion.identity;
            SetWorldScale(fire.transform, Vector3.one);

            var brazier = circle.AddComponent<Brazier>();
            brazier.flamePoint = fire.transform;
            brazier.warmRadius = 1.5f;

            var ps = fire.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.25f, 1f), new Color(1f, 0.42f, 0.1f, 1f));
            main.maxParticles = 24;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.15f;
            var em = ps.emission;
            em.rateOverTime = 18f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 12f;
            sh.radius = 0.45f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 0.6f), new GradientColorKey(new Color(0.5f, 0.1f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));
            var pr = fire.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = flameMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        /// <summary>Slow glowing bubbles rising off the potion pool in the pit.</summary>
        static void BuildPoolBubbles(GameObject pool)
        {
            var fx = new GameObject("Pool Bubbles");
            fx.transform.SetParent(pool.transform, false);
            fx.transform.position = new Vector3(0f, RegionMap.PoolLevel + 0.1f, 0f);
            fx.transform.rotation = Quaternion.identity;
            SetWorldScale(fx.transform, Vector3.one);

            Material mat = SceneContext.Mat("PoolBubble", new Color(0.95f, 0.55f, 1f, 0.9f), SceneContext.MatKind.Particle, true, 0f, default(Color), true);
            Texture2D tex = SoftDot();
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            EditorUtility.SetDirty(mat);

            var ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 1f, 0.9f), new Color(0.6f, 0.4f, 1f, 0.9f));
            main.maxParticles = 70;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 16f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 17f;
            sh.radiusThickness = 0.75f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            vel.y = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var pr = fx.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        static Material FlameMaterial()
        {
            Material m = SceneContext.Mat("BrazierFlame", new Color(1f, 0.8f, 0.5f, 1f), SceneContext.MatKind.Particle, true, 0f, default(Color), true);
            Texture2D tex = SoftDot();
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Soft round blob texture shared by glow-type particles (Assets/Game/Textures/fx_soft.png).</summary>
        public static Texture2D SoftDot()
        {
            const string path = SceneContext.TexturesDir + "/fx_soft.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            SceneContext.EnsureFolder(SceneContext.TexturesDir);
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float a = d * d * (3f - 2f * d);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void BuildWater(GameObject sea, MeshRenderer renderer, int waterLayer)
        {
            sea.layer = waterLayer;
            Material water = SceneContext.Mat("Water", new Color(0.10f, 0.42f, 0.62f, 0.80f), SceneContext.MatKind.Lit, true, 0.92f, default(Color), false, true);
            Material ice = SceneContext.Mat("WaterIce", new Color(0.80f, 0.92f, 0.98f, 0.94f), SceneContext.MatKind.Lit, true, 0.75f, new Color(0.05f, 0.08f, 0.1f), false, true);
            Material acid = SceneContext.Mat("WaterAcid", new Color(0.36f, 0.72f, 0.16f, 0.84f), SceneContext.MatKind.Lit, true, 0.85f, new Color(0.08f, 0.22f, 0.02f), false, true);
            renderer.sharedMaterial = water;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var iceGo = new GameObject("Ice Collider");
            iceGo.layer = waterLayer;
            iceGo.transform.SetParent(sea.transform, false);
            iceGo.transform.position = sea.transform.position;
            iceGo.transform.rotation = Quaternion.identity;
            SetWorldScale(iceGo.transform, Vector3.one);
            var box = iceGo.AddComponent<BoxCollider>();
            box.size = new Vector3(820f, 0.6f, 820f);
            box.center = new Vector3(0f, -0.3f, 0f);
            box.enabled = false;

            var ws = sea.AddComponent<WaterSurface>();
            ws.waterRenderer = renderer;
            ws.waterMaterial = water;
            ws.iceMaterial = ice;
            ws.acidMaterial = acid;
            ws.iceCollider = box;
        }

        static MapHeightData BakeHeights(MeshCollider terrain)
        {
            MapHeightData data = SceneContext.LoadOrCreate<MapHeightData>(HeightDataPath);
            if (terrain == null) return data;
            Physics.SyncTransforms();
            int n = data.size;
            var h = new float[n * n];
            int misses = 0;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    float wx = data.originX + x * data.cell, wz = data.originZ + z * data.cell;
                    RaycastHit hit;
                    if (terrain.Raycast(new Ray(new Vector3(wx, 200f, wz), Vector3.down), out hit, 400f)) h[z * n + x] = hit.point.y;
                    else { h[z * n + x] = -4f; misses++; }
                }
            // If the collider did not answer in edit mode, keep whatever was baked before rather than a flat sheet.
            if (misses >= n * n) { Debug.LogWarning("[PG] Height bake: no ray hit the terrain; keeping previous data."); return data; }
            data.heights = h;
            EditorUtility.SetDirty(data);
            return data;
        }

        /// <summary>
        /// Moves the FBX's embedded materials to Assets/Map/Materials so they are editable and instanced, then tunes them
        /// for the low-poly look (matte, no specular sparkle).
        /// </summary>
        static void ExtractMaterials()
        {
            string path = MapImportSettings.MapPath;
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            SceneContext.EnsureFolder(SceneContext.MapMaterialsDir);
            bool changed = false;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var m = o as Material;
                if (m == null) continue;
                string dest = SceneContext.MapMaterialsDir + "/" + Safe(m.name) + ".mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(dest);
                if (existing != null)
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(m), existing);
                    changed = true;
                }
                else
                {
                    string err = AssetDatabase.ExtractAsset(m, dest);
                    if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[PG] Could not extract material " + m.name + ": " + err);
                    else changed = true;
                }
            }
            if (changed)
            {
                AssetDatabase.WriteImportSettingsIfDirty(path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { SceneContext.MapMaterialsDir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null) continue;
                m.enableInstancing = true;
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", m.name.Contains("Potion") ? 0.8f : 0.08f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", m.name.Contains("Potion") ? 1f : 0f);
                if (!m.name.Contains("Potion")) m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                if (m.name == "Giant Eye")
                {
                    // Glowing eyes: readable against the sky from anywhere on the island.
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(1.6f, 1.25f, 0.25f));
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                EditorUtility.SetDirty(m);
            }
        }

        static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }
    }
}
