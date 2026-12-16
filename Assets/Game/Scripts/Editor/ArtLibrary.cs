using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// The one place that says what every map material looks like. Apply() recognises a material by its name (the Blender
    /// material name) and gives it the right shader, painted textures, tiling, tint and glow. Model UVs are in metres, so
    /// tiling is 1 / tile size. New names without an entry are matched by keyword (stone, wood, roof, leaf, cloth...).
    /// Safe to run again at any time. Called by EnvironmentPart.
    /// </summary>
    public static class ArtLibrary
    {
        public const string TerrainMaterialPath = SceneContext.MapMaterialsDir + "/Island Terrain.mat";
        const string SurfaceDir = SurfaceTextureSettings.SurfaceFolder;
        const string TerrainDir = SurfaceTextureSettings.TerrainFolder;
        const string LitName = "Universal Render Pipeline/Lit";
        const string FoliageName = "PG/Foliage";
        const string FoliagePath = "Assets/Game/Shaders/PG_Foliage.shader";
        const string TerrainName = "PG/Terrain";
        const string TerrainPath = "Assets/Game/Shaders/PG_Terrain.shader";

        enum Kind { Lit, Glass, Card, Ground }

        /// <summary>One line of the table below. The small methods fill in what differs from a plain painted surface.</summary>
        class Look
        {
            public string name, surface;        // surface = texture set in Textures/Surface, null = plain colour
            public Kind kind = Kind.Lit;
            public float tile = 1f, smooth = 1f, bump = 1f, metallic;
            public float translucency = 0.8f, wind = 1f;
            public Color tint = Color.white, glow = Color.black;
            public bool flat;                   // use the relief of the surface but a plain colour instead of its albedo
            public bool glowFromAlbedo;         // emission patterned by the albedo (hot coals)
            public bool burns;                  // Burnable drives _EmissionColor at runtime: keep the emission path on
            public bool twoSided;

            public Look Smooth(float s) { smooth = s; return this; }
            public Look Bump(float b) { bump = b; return this; }
            public Look Metal(float m) { metallic = m; return this; }
            public Look Glow(float r, float g, float b) { glow = new Color(r, g, b, 1f); return this; }
            public Look GlowPattern() { glowFromAlbedo = true; return this; }
            public Look Flat() { flat = true; return this; }
            public Look Burns() { burns = true; return this; }
            public Look TwoSided() { twoSided = true; return this; }
            public Look Through(float t) { translucency = t; return this; }
            public Look Wind(float w) { wind = w; return this; }
        }

        /// <summary>Painted surface: texture set, tile size in metres, tint.</summary>
        static Look S(string name, string surface, float tile, float r = 1f, float g = 1f, float b = 1f)
        {
            return new Look { name = name, surface = surface, tile = tile, tint = new Color(r, g, b, 1f) };
        }

        /// <summary>Plain colour, no textures.</summary>
        static Look P(string name, float r, float g, float b, float smooth = 0.3f)
        {
            return new Look { name = name, tint = new Color(r, g, b, 1f), smooth = smooth };
        }

        /// <summary>Potion glass: deep saturated colour, polished, glowing softly from inside.</summary>
        static Look Glass(string name, float r, float g, float b, float glow = 0.55f)
        {
            return new Look { name = name, kind = Kind.Glass, tint = new Color(r, g, b, 1f), smooth = 0.94f, glow = new Color(r * glow, g * glow, b * glow, 1f) };
        }

        /// <summary>Alpha cut-out card (leaves, needles, grass).</summary>
        static Look C(string name, string card, float r = 1f, float g = 1f, float b = 1f)
        {
            return new Look { name = name, surface = card, kind = Kind.Card, tint = new Color(r, g, b, 1f) };
        }

        static Look Ground(string name) { return new Look { name = name, kind = Kind.Ground }; }

        static readonly Look[] Table =
        {
            // Ground. All of it is the one terrain material; the old per-region names keep working.
            Ground("Island Terrain"), Ground("Map Pit Rock"), Ground("Map Road Sand"), Ground("Map Beach"),
            Ground("Map Village Ground"), Ground("Map Cliff Rock"), Ground("Map Cliff Top"), Ground("Map Swamp Mud"),
            Ground("Map Ruins Ground"), Ground("Map Forest Floor"),
            P("Map Sea", 0.10f, 0.42f, 0.58f, 0.92f),
            P("Map Potion Pool", 0.50f, 0.12f, 0.80f, 0.90f).Glow(0.70f, 0.16f, 1.25f),

            // Village.
            S("House Wall", "plaster", 4f, 1.00f, 0.95f, 0.85f).Burns(),
            S("House Roof", "roof_tiles", 2f).Burns(),
            S("House Timber", "wood_beam", 2f, 0.66f, 0.54f, 0.46f).Burns(),
            S("House Dark", "wood_planks", 2f, 0.55f, 0.46f, 0.40f).Burns(),
            S("House Door", "wood_beam", 2f, 0.42f, 0.95f, 1.05f).Burns().Smooth(1.3f),
            S("House Stone", "boulder_rock", 4f, 1.00f, 0.95f, 0.88f).Burns(),
            P("House Window", 1.00f, 0.66f, 0.26f, 0.85f).Glow(1.90f, 1.02f, 0.30f),
            S("House Plant", "grass", 2f, 0.85f, 1.00f, 0.75f).Burns(),
            P("House Bloom", 0.92f, 0.24f, 0.30f, 0.25f).Burns(),
            S("Clock Face", "plaster", 4f, 1.00f, 0.98f, 0.90f).Bump(0.4f).Smooth(1.6f),

            // Refuges.
            S("Tower Stone", "stone_brick", 3f),
            S("Tower Trim", "boulder_rock", 4f, 1.10f, 1.03f, 0.94f),
            S("Tower Wood", "wood_beam", 2f, 1.00f, 0.92f, 0.82f).Burns(),
            S("Tower Flag", "robe_fabric", 2f, 0.95f, 0.36f, 0.06f).Flat().TwoSided(),
            S("Shelter Roof", "slate", 2f, 0.90f, 0.95f, 1.00f),
            S("Clearing Stone", "boulder_rock", 4f, 1.12f, 1.06f, 0.96f),
            S("Brazier Coals", "pit_rock", 3f, 1.00f, 0.55f, 0.35f).Glow(3.20f, 0.85f, 0.12f).GlowPattern(),
            P("Rune Glow", 0.25f, 0.85f, 1.00f, 0.6f).Glow(0.55f, 2.10f, 2.60f),
            S("Rope", "bark_dead", 1.5f, 1.00f, 0.82f, 0.55f).Burns(),
            S("Iron", "gold", 2f, 0.16f, 0.16f, 0.19f).Flat().Smooth(0.75f),

            // Ruins and rocks.
            S("Ruin Stone", "ruin_stone", 4f),
            S("Ruin Stone Dark", "boulder_rock", 4f, 0.80f, 0.76f, 0.70f),
            S("Boulder", "boulder_rock", 4f, 1.04f, 1.00f, 0.94f),

            // Swamp.
            S("Swamp Wood", "wood_planks", 2f, 0.74f, 0.71f, 0.62f).Burns(),
            S("Swamp Post", "bark_dead", 1.5f, 0.62f, 0.55f, 0.46f).Burns(),
            S("Lily Pad", "beard_hair", 2f, 0.34f, 0.58f, 0.20f).Smooth(2.4f).Bump(0.7f).TwoSided(),
            P("Lily Flower", 0.98f, 0.78f, 0.88f, 0.35f),

            // Trees.
            S("Tree Bark", "bark_broad", 1.5f).Burns(),
            S("Pine Bark", "bark_pine", 1.5f).Burns(),
            S("Dead Wood", "bark_dead", 1.5f).Burns(),
            C("Leaves Green", "leaf_cluster", 1.00f, 1.00f, 0.96f),
            C("Leaves Light Green", "leaf_cluster", 1.00f, 1.00f, 0.74f).Through(1.0f),
            C("Leaves Deep Green", "leaf_cluster_b", 0.80f, 0.94f, 0.84f),
            C("Leaves Olive", "leaf_cluster_b", 1.00f, 0.92f, 0.66f),
            C("Pine Needles", "pine_branch", 0.92f, 1.00f, 0.92f).Through(0.5f).Wind(0.6f),
            C("Pine Needles Blue", "pine_branch", 0.74f, 0.92f, 1.00f).Through(0.5f).Wind(0.6f),

            // The giant.
            S("Giant Robe", "robe_fabric", 4f).Bump(1.2f),
            S("Giant Robe Trim", "gold", 2f, 1.00f, 0.84f, 0.62f).Smooth(0.8f),
            S("Giant Lining", "robe_fabric", 4f, 0.55f, 0.07f, 0.14f).Flat(),
            S("Giant Hat", "hat_felt", 4f).Bump(1.2f),
            S("Giant Skin", "giant_skin", 4f).Smooth(1.25f),
            S("Giant Beard", "beard_hair", 2f),
            S("Giant Gold", "gold", 2f),
            S("Giant Belt Leather", "leather", 2f),
            P("Giant Eye", 1.00f, 0.86f, 0.28f, 0.92f).Glow(1.90f, 1.35f, 0.22f),
            S("Giant Nails", "giant_skin", 4f, 0.86f, 0.78f, 0.52f).Flat().Smooth(2.0f),
            P("Giant Mouth", 0.22f, 0.03f, 0.06f, 0.55f),
            Glass("Potion Red", 0.95f, 0.06f, 0.05f), Glass("Potion Held", 0.95f, 0.06f, 0.05f, 0.9f),
            Glass("Potion Blue", 0.05f, 0.28f, 1.00f), Glass("Potion Yellow", 1.00f, 0.72f, 0.02f),
            Glass("Potion Green", 0.12f, 0.85f, 0.08f), Glass("Potion White", 0.82f, 0.94f, 1.00f, 0.4f),
            Glass("Potion Purple", 0.60f, 0.10f, 0.95f), Glass("Potion Orange", 1.00f, 0.36f, 0.02f),
            Glass("Potion Teal", 0.02f, 0.80f, 0.72f),
            S("Potion Cork", "wood_beam", 1f, 1.15f, 1.00f, 0.80f).Bump(1.4f),

            // The player's arms.
            S("Arm Sleeve", "robe_fabric", 2f, 0.20f, 0.32f, 0.46f).Flat(),
            S("Arm Leather", "leather", 1f),
            S("Arm Skin", "giant_skin", 1f, 0.86f, 0.60f, 0.46f).Flat().Bump(0.5f).Smooth(1.3f),
        };

        /// <summary>Names without an entry: the first keyword found in the lower-case name decides. Order matters.</summary>
        static readonly KeyValuePair<string, Look>[] Keywords =
        {
            K("terrain", Ground("")), K("map ground", Ground("")),
            K("potion", Glass("", 0.80f, 0.15f, 0.90f)), K("glass", Glass("", 0.55f, 0.85f, 0.95f, 0.15f)),
            K("window", P("", 1.00f, 0.66f, 0.26f, 0.85f).Glow(1.90f, 1.02f, 0.30f)),
            K("coal", S("", "pit_rock", 3f, 1.00f, 0.55f, 0.35f).Glow(3.20f, 0.85f, 0.12f).GlowPattern()),
            K("glow", P("", 1.00f, 0.80f, 0.40f, 0.5f).Glow(2.00f, 1.40f, 0.50f)),
            K("flower yellow", C("", "flower_yellow")), K("flower violet", C("", "flower_violet")), K("flower", C("", "flower_white")),
            K("fern", C("", "fern")), K("reed", C("", "reed")), K("tuft", C("", "grass_tuft")), K("grass", C("", "grass_tuft")),
            K("needle", C("", "pine_branch").Through(0.5f).Wind(0.6f)), K("leaves", C("", "leaf_cluster")), K("leaf", C("", "leaf_cluster")),
            K("bush", C("", "leaf_cluster_b")), K("ivy", C("", "leaf_cluster_b")),
            K("bark", S("", "bark_broad", 1.5f).Burns()), K("trunk", S("", "bark_broad", 1.5f).Burns()), K("stump", S("", "bark_broad", 1.5f).Burns()),
            K("slate", S("", "slate", 2f)), K("roof", S("", "roof_tiles", 2f).Burns()), K("shingle", S("", "roof_tiles", 2f).Burns()),
            K("plank", S("", "wood_planks", 2f).Burns()), K("wood", S("", "wood_beam", 2f).Burns()), K("timber", S("", "wood_beam", 2f).Burns()),
            K("post", S("", "wood_beam", 2f).Burns()), K("door", S("", "wood_planks", 2f).Burns()),
            K("brick", S("", "stone_brick", 3f)), K("ruin", S("", "ruin_stone", 4f)), K("cobble", S("", "cobble", 3f)),
            K("cliff", S("", "cliff_rock", 8f)), K("stone", S("", "boulder_rock", 4f)), K("rock", S("", "boulder_rock", 4f)), K("boulder", S("", "boulder_rock", 4f)),
            K("plaster", S("", "plaster", 4f).Burns()), K("wall", S("", "plaster", 4f).Burns()),
            K("gold", S("", "gold", 2f)), K("brass", S("", "gold", 2f)), K("iron", S("", "gold", 2f, 0.16f, 0.16f, 0.19f).Flat().Smooth(0.75f)), K("metal", S("", "gold", 2f, 0.40f, 0.41f, 0.44f).Flat()),
            K("leather", S("", "leather", 2f)), K("belt", S("", "leather", 2f)), K("boot", S("", "leather", 2f)),
            K("beard", S("", "beard_hair", 2f)), K("hair", S("", "beard_hair", 2f)), K("skin", S("", "giant_skin", 4f)),
            K("felt", S("", "hat_felt", 4f)), K("hat", S("", "hat_felt", 4f)),
            K("robe", S("", "robe_fabric", 4f)), K("cloth", S("", "robe_fabric", 4f)), K("fabric", S("", "robe_fabric", 4f)), K("sleeve", S("", "robe_fabric", 4f)),
            K("rope", S("", "bark_dead", 1.5f, 1.00f, 0.82f, 0.55f).Burns()), K("sand", S("", "sand", 4f)), K("mud", S("", "mud", 4f)), K("dirt", S("", "dirt", 4f)),
        };

        static KeyValuePair<string, Look> K(string key, Look look) { return new KeyValuePair<string, Look>(key, look); }

        static readonly HashSet<string> Warned = new HashSet<string>();

        // ------------------------------------------------ public API ------------------------------------------------

        /// <summary>Gives one map material its look, chosen by its name. Does nothing (one warning) for unknown names.</summary>
        public static void Apply(Material m)
        {
            if (m == null) return;
            Look look = Find(m.name);
            if (look == null) { WarnOnce("no look for material \"" + m.name + "\", left as it is"); return; }
            switch (look.kind)
            {
                case Kind.Ground: ConfigureTerrain(m); break;
                case Kind.Card: ConfigureCard(m, look); break;
                default: ConfigureLit(m, look); break;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Runs Apply on every material in Assets/Map/Materials. Returns how many.</summary>
        public static int ApplyAll()
        {
            int n = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { SceneContext.MapMaterialsDir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null) continue;
                Apply(m);
                n++;
            }
            return n;
        }

        /// <summary>The island ground: one material for the whole terrain mesh (every sub-mesh may use it).</summary>
        public static Material TerrainMaterial()
        {
            SceneContext.EnsureFolder(SceneContext.MapMaterialsDir);
            var m = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
            if (m == null)
            {
                m = new Material(FindShader(TerrainName, TerrainPath) ?? Shader.Find(LitName));
                AssetDatabase.CreateAsset(m, TerrainMaterialPath);
            }
            ConfigureTerrain(m);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------ terrain ------------------------------------------------

        static void ConfigureTerrain(Material m)
        {
            Shader shader = FindShader(TerrainName, TerrainPath);
            if (shader == null)
            {
                WarnOnce("shader " + TerrainName + " is missing, the ground falls back to plain grass");
                ConfigureLit(m, S("", "grass", 4f));
                return;
            }
            if (m.shader != shader) m.shader = shader;
            m.shaderKeywords = new string[0];
            m.renderQueue = -1;

            EnsureGroundLayers();
            Texture2DArray colour = null, detail = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(GroundLayersImporter.LayersPath))
            {
                var a = o as Texture2DArray;
                if (a == null) continue;
                if (a.name == GroundLayersImporter.DetailName) detail = a;
                else colour = a;                                   // Unity names the main asset after the file
            }
            if (colour == null || detail == null) WarnOnce("ground layers did not import: " + GroundLayersImporter.LayersPath);
            m.SetTexture("_GroundColour", colour);
            m.SetTexture("_GroundDetail", detail);
            m.SetTexture("_SplatA", Load(TerrainDir + "splat_a.png"));
            m.SetTexture("_SplatB", Load(TerrainDir + "splat_b.png"));

            m.SetVector("_MapRect", new Vector4(-170f, -170f, 1f / 340f, 1f / 340f));
            m.SetVector("_WorldOffset", Vector4.zero);
            m.SetVector("_TilesA", new Vector4(4f, 4f, 4f, 4f));      // grass, forest floor, dirt, mud
            m.SetVector("_TilesB", new Vector4(8f, 4f, 4f, 3f));      // cliff rock, heath, sand, cobble
            m.SetFloat("_PitTile", 6f);
            m.SetFloat("_PitRadius", 22.5f);
            m.SetColor("_Tint0", new Color(1f, 1f, 1f));              // village grass
            m.SetColor("_Tint1", new Color(1f, 1f, 1f));              // forest floor
            m.SetColor("_Tint2", new Color(1f, 1f, 1f));              // ruins dirt
            m.SetColor("_Tint3", new Color(1f, 1f, 1f));              // swamp mud
            m.SetColor("_Tint4", new Color(1f, 1f, 1f));              // cliff rock
            m.SetColor("_Tint5", new Color(1f, 1f, 1f));              // cliff-top heath
            m.SetColor("_Tint6", new Color(1f, 1f, 1f));              // sand
            m.SetColor("_Tint7", new Color(1f, 1f, 1f));              // cobble road
            m.SetColor("_Tint8", new Color(1f, 1f, 1f));              // pit rock
            m.SetFloat("_HeightBlend", 8f);
            m.SetFloat("_NormalStrength", 1f);
            m.SetFloat("_OcclusionStrength", 1f);
            m.SetFloat("_SmoothnessScale", 0.8f);
            m.SetFloat("_SlopeStart", 0.80f);
            m.SetFloat("_SlopeEnd", 0.64f);
            m.SetFloat("_MacroStrength", 0.8f);
            m.SetFloat("_FarScale", 4.7f);
            m.SetVector("_FarRange", new Vector4(14f, 70f, 0f, 0f));
            m.SetFloat("_WaterLine", 0.8f);
            m.SetFloat("_WetDarken", 0.5f);
            m.SetColor("_BaseColor", Color.white);
            m.SetColor("_EmissionColor", Color.black);
        }

        /// <summary>The little text file that lists the ground layers; GroundLayersImporter turns it into the texture arrays.</summary>
        static void EnsureGroundLayers()
        {
            if (File.Exists(GroundLayersImporter.LayersPath)) return;
            SceneContext.EnsureFolder(TerrainDir.TrimEnd('/'));
            File.WriteAllText(GroundLayersImporter.LayersPath,
                "# Ground layers of the island, in the slice order PG/Terrain expects (see GroundLayersImporter).\n"
                + "# splat_a R G B A, splat_b R G B A, then the pit.\n" + string.Join("\n", GroundLayersImporter.Layers) + "\n");
            AssetDatabase.ImportAsset(GroundLayersImporter.LayersPath, ImportAssetOptions.ForceSynchronousImport);
        }

        // ------------------------------------------------ foliage ------------------------------------------------

        static void ConfigureCard(Material m, Look look)
        {
            Texture2D card = Card(look.surface);
            Shader shader = FindShader(FoliageName, FoliagePath);
            if (shader == null)
            {
                WarnOnce("shader " + FoliageName + " is missing, foliage falls back to URP/Lit");
                ConfigureLit(m, look);
                SetTexture(m, card, Vector2.one);
                m.SetFloat("_Smoothness", 0.1f);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", SurfaceTextureSettings.CardCutoff);
                m.SetFloat("_AlphaToMask", 1f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.doubleSidedGI = true;
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)RenderQueue.AlphaTest;
                return;
            }
            if (m.shader != shader) m.shader = shader;
            m.shaderKeywords = new string[0];
            m.SetOverrideTag("RenderType", "");
            m.renderQueue = -1;
            SetTexture(m, card, Vector2.one);
            SetColor(m, "_BaseColor", look.tint);
            SetColor(m, "_Color", look.tint);
            SetColor(m, "_EmissionColor", Color.black);
            SetFloat(m, "_Cutoff", SurfaceTextureSettings.CardCutoff);
            SetFloat(m, "_WindStrength", look.wind);
            SetFloat(m, "_Translucency", look.translucency);
        }

        // ------------------------------------------------ URP/Lit ------------------------------------------------

        static void ConfigureLit(Material m, Look look)
        {
            Shader lit = Shader.Find(LitName);
            if (lit != null && m.shader != lit) m.shader = lit;

            // Opaque, metallic workflow, nothing left over from the FBX import.
            m.shaderKeywords = new string[0];
            SetFloat(m, "_WorkflowMode", 1f);
            SetFloat(m, "_Surface", 0f);
            SetFloat(m, "_Blend", 0f);
            SetFloat(m, "_AlphaClip", 0f);
            SetFloat(m, "_AlphaToMask", 0f);
            SetFloat(m, "_SrcBlend", (float)BlendMode.One);
            SetFloat(m, "_DstBlend", (float)BlendMode.Zero);
            SetFloat(m, "_SrcBlendAlpha", (float)BlendMode.One);
            SetFloat(m, "_DstBlendAlpha", (float)BlendMode.Zero);
            SetFloat(m, "_ZWrite", 1f);
            SetFloat(m, "_ReceiveShadows", 1f);
            SetFloat(m, "_SpecularHighlights", 1f);
            SetFloat(m, "_EnvironmentReflections", 1f);
            SetFloat(m, "_SmoothnessTextureChannel", 0f);
            SetFloat(m, "_Cull", (float)(look.twoSided ? CullMode.Off : CullMode.Back));
            m.doubleSidedGI = look.twoSided;
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = -1;

            bool painted = look.surface != null && look.kind != Kind.Card;
            Texture2D albedo = painted && (!look.flat || look.glowFromAlbedo) ? Load(SurfaceDir + look.surface + "_albedo.png") : null;
            Texture2D normal = painted ? Load(SurfaceDir + look.surface + "_normal.png") : null;
            Texture2D mask = painted ? Load(SurfaceDir + look.surface + "_mask.png") : null;

            SetTexture(m, look.flat ? null : albedo, Vector2.one / Mathf.Max(0.01f, look.tile));
            SetColor(m, "_BaseColor", look.tint);
            SetColor(m, "_Color", look.tint);

            m.SetTexture("_BumpMap", normal);
            SetFloat(m, "_BumpScale", look.bump);
            Keyword(m, "_NORMALMAP", normal != null);

            // With a mask the smoothness slider multiplies the map's alpha; without one it is the value itself.
            m.SetTexture("_MetallicGlossMap", mask);
            SetFloat(m, "_Metallic", look.metallic);
            SetFloat(m, "_Smoothness", mask != null ? look.smooth : painted ? 0.2f : Mathf.Clamp01(look.smooth));
            Keyword(m, "_METALLICSPECGLOSSMAP", mask != null);

            m.SetTexture("_OcclusionMap", mask);
            SetFloat(m, "_OcclusionStrength", 1f);
            Keyword(m, "_OCCLUSIONMAP", mask != null);

            // A colour of exactly black makes Unity strip the emission path, and then a burning house could not glow.
            bool glows = look.glow.maxColorComponent > 0f;
            m.SetTexture("_EmissionMap", look.glowFromAlbedo ? albedo : null);
            SetColor(m, "_EmissionColor", glows ? look.glow : look.burns ? new Color(0.0005f, 0.0005f, 0.0005f) : Color.black);
            m.globalIlluminationFlags = glows || look.burns
                ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            Keyword(m, "_EMISSION", glows || look.burns);
        }

        // ------------------------------------------------ helpers ------------------------------------------------

        static Look Find(string materialName)
        {
            string name = materialName.Trim();
            int dot = name.LastIndexOf('.');                         // Blender's "House Wall.001"
            int number;
            if (dot > 0 && int.TryParse(name.Substring(dot + 1), out number)) name = name.Substring(0, dot);
            for (int i = 0; i < Table.Length; i++)
                if (string.Equals(Table[i].name, name, System.StringComparison.OrdinalIgnoreCase)) return Table[i];
            string lower = name.ToLowerInvariant();
            for (int i = 0; i < Keywords.Length; i++)
                if (lower.Contains(Keywords[i].Key)) return Keywords[i].Value;
            return null;
        }

        static Shader FindShader(string shaderName, string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Shader>(path);
            return s != null ? s : Shader.Find(shaderName);
        }

        /// <summary>Cut-out cards are saved as name.png; name_albedo.png works too.</summary>
        static Texture2D Card(string card)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(SurfaceDir + card + ".png");
            return t != null ? t : Load(SurfaceDir + card + "_albedo.png");
        }

        static Texture2D Load(string path)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t == null) WarnOnce("texture missing: " + path);
            return t;
        }

        static void WarnOnce(string message)
        {
            if (Warned.Add(message)) Debug.LogWarning("[PG] Art library: " + message);
        }

        static void SetTexture(Material m, Texture2D t, Vector2 scale)
        {
            foreach (string p in new[] { "_BaseMap", "_MainTex" })
            {
                if (!m.HasProperty(p)) continue;
                m.SetTexture(p, t);
                m.SetTextureScale(p, scale);
                m.SetTextureOffset(p, Vector2.zero);
            }
        }

        static void SetFloat(Material m, string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
        static void SetColor(Material m, string p, Color v) { if (m.HasProperty(p)) m.SetColor(p, v); }
        static void Keyword(Material m, string k, bool on) { if (on) m.EnableKeyword(k); else m.DisableKeyword(k); }
    }
}
