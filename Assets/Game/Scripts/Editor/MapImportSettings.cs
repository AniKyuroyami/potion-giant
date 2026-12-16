using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Import settings for every Blender model: everything under Assets/Map (the island) and model files under
    /// Assets/Game/Models. Normals come from Blender, tangents are MikkTSpace (the normal maps need them) and Unity
    /// generates the Mesh LOD chain, so each model only needs one good LOD0.
    /// </summary>
    public class MapImportSettings : AssetPostprocessor
    {
        public const string MapFolder = "Assets/Map/";
        public const string ModelsFolder = "Assets/Game/Models/";
        public const string MapPath = "Assets/Map/IslandMap.fbx";

        public override uint GetVersion() { return 5; }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MapFolder) && !assetPath.StartsWith(ModelsFolder)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = true;                 // height bake + MeshColliders on non-uniformly scaled houses
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.meshOptimizationFlags = MeshOptimizationFlags.Everything;
            mi.indexFormat = ModelImporterIndexFormat.Auto;
            mi.generateSecondaryUV = false;
            mi.weldVertices = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.generateMeshLods = true;
            mi.maximumMeshLod = -1;               // as many levels as the mesh allows
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }
    }

    /// <summary>
    /// Import settings for the painted textures: Assets/Game/Textures/Surface (albedo / normal / mask sets and the
    /// cut-out foliage cards) and Assets/Game/Textures/Terrain (splat maps).
    /// </summary>
    public class SurfaceTextureSettings : AssetPostprocessor
    {
        public const string SurfaceFolder = "Assets/Game/Textures/Surface/";
        public const string TerrainFolder = "Assets/Game/Textures/Terrain/";
        /// <summary>Alpha cut-off the foliage mip maps are tuned for; the foliage materials use the same value.</summary>
        public const float CardCutoff = 0.4f;

        static readonly string[] CardPrefixes = { "leaf_", "pine_branch", "grass_tuft", "flower_", "fern", "reed" };

        public override uint GetVersion() { return 1; }

        /// <summary>True for the alpha cut-out cards (leaf clusters, grass tufts, flowers...).</summary>
        public static bool IsCard(string fileName)
        {
            for (int i = 0; i < CardPrefixes.Length; i++)
                if (fileName.StartsWith(CardPrefixes[i], System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(SurfaceFolder)) Surface((TextureImporter)assetImporter, Path.GetFileNameWithoutExtension(assetPath));
            else if (assetPath.StartsWith(TerrainFolder)) Splat((TextureImporter)assetImporter);
        }

        static void Surface(TextureImporter ti, string name)
        {
            bool normal = name.EndsWith("_normal");
            bool mask = name.EndsWith("_mask");
            bool card = !normal && !mask && IsCard(name);

            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = !normal && !mask;
            ti.alphaSource = mask || card ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = card;
            ti.isReadable = false;
            Common(ti);
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.mipMapsPreserveCoverage = card;       // stops leaves thinning out with distance
            if (card) ti.alphaTestReferenceValue = CardCutoff;
            ti.anisoLevel = 8;
            ti.wrapMode = card ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            Platforms(ti, TextureImporterFormat.BC7, TextureImporterFormat.ASTC_6x6);
        }

        static void Splat(TextureImporter ti)
        {
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.isReadable = false;
            Common(ti);
            ti.mipmapFilter = TextureImporterMipFilter.BoxFilter;   // weights must keep summing to 1: no ringing
            ti.mipMapsPreserveCoverage = false;
            ti.anisoLevel = 4;
            ti.wrapMode = TextureWrapMode.Clamp;
            Platforms(ti, TextureImporterFormat.BC7, TextureImporterFormat.ASTC_4x4);
        }

        static void Common(TextureImporter ti)
        {
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.npotScale = TextureImporterNPOTScale.ToNearest;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        static void Platforms(TextureImporter ti, TextureImporterFormat desktop, TextureImporterFormat mobile)
        {
            Platform(ti, "Standalone", desktop);
            Platform(ti, "Android", mobile);
            Platform(ti, "iPhone", mobile);
        }

        static void Platform(TextureImporter ti, string platform, TextureImporterFormat format)
        {
            TextureImporterPlatformSettings s = ti.GetPlatformTextureSettings(platform);
            s.overridden = true;
            s.maxTextureSize = 2048;
            s.format = format;
            s.compressionQuality = 50;
            ti.SetPlatformTextureSettings(s);
        }
    }

    /// <summary>
    /// Builds the two texture arrays PG/Terrain reads from the nine ground texture sets in Textures/Surface, so the
    /// whole island is one material with four textures bound (phones allow only 16). The source file is a small text
    /// file listing the layer names in shader order; it re-imports by itself when one of the painted textures changes,
    /// and picks the right compression for the active build target.
    ///   main asset  "GroundColour" : RGB albedo (sRGB), A height
    ///   sub asset   "GroundDetail" : RG tangent normal xy, B ambient occlusion, A smoothness (linear)
    /// </summary>
    [ScriptedImporter(2, "pgground")]
    public class GroundLayersImporter : ScriptedImporter
    {
        public const string LayersPath = SurfaceTextureSettings.TerrainFolder + "ground_layers.pgground";
        public const string ColourName = "GroundColour";
        public const string DetailName = "GroundDetail";
        const int CacheVersion = 1;

        /// <summary>Slice order. The shader depends on it: splat_a RGBA, splat_b RGBA, then the pit.</summary>
        public static readonly string[] Layers =
        {
            "grass", "forest_floor", "dirt", "mud", "cliff_rock", "heath", "sand", "cobble", "pit_rock"
        };

        // Shown until the painted texture exists (sRGB).
        static readonly Color32[] Fallback =
        {
            new Color32(104, 138, 62, 128), new Color32(92, 98, 54, 128), new Color32(150, 118, 84, 128),
            new Color32(84, 76, 58, 128), new Color32(134, 128, 122, 128), new Color32(118, 132, 78, 128),
            new Color32(214, 190, 146, 128), new Color32(152, 142, 130, 128), new Color32(86, 76, 92, 128)
        };

        public override void OnImportAsset(AssetImportContext ctx)
        {
            TextureFormat format;
            int size;
            switch (ctx.selectedBuildTarget)
            {
                case BuildTarget.Android:
                case BuildTarget.iOS:
                case BuildTarget.tvOS: format = TextureFormat.ASTC_6x6; size = 1024; break;
                case BuildTarget.WebGL: format = TextureFormat.DXT5; size = 1024; break;
                default: format = TextureFormat.BC7; size = 2048; break;
            }

            List<string> names = ReadNames(ctx.assetPath);
            int n = names.Count;
            size = Mathf.Min(size, LargestSource(names));

            var colour = new Texture2DArray(size, size, n, format, true, false) { name = ColourName };
            var detail = new Texture2DArray(size, size, n, format, true, true) { name = DetailName };
            foreach (Texture2DArray a in new[] { colour, detail })
            {
                a.wrapMode = TextureWrapMode.Repeat;
                a.filterMode = FilterMode.Trilinear;
                a.anisoLevel = 8;
            }

            var missing = new List<string>();
            for (int i = 0; i < n; i++)
            {
                byte[] c, d;
                BuildLayer(ctx, names[i], Fallback[Mathf.Min(i, Fallback.Length - 1)], size, format, missing, out c, out d);
                int at = 0;
                for (int mip = 0; mip < colour.mipmapCount; mip++)
                {
                    int bytes = colour.GetPixelData<byte>(mip, i).Length;
                    colour.SetPixelData(c, mip, i, at);
                    detail.SetPixelData(d, mip, i, at);
                    at += bytes;
                }
            }
            colour.Apply(false, true);
            detail.Apply(false, true);
            ctx.AddObjectToAsset(ColourName, colour);
            ctx.AddObjectToAsset(DetailName, detail);
            ctx.SetMainObject(colour);
            if (missing.Count > 0)
                ctx.LogImportWarning("[PG] Ground layers: flat stand-ins used for missing textures: " + string.Join(", ", missing));
        }

        static List<string> ReadNames(string path)
        {
            var names = new List<string>();
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length > 0 && line[0] != '#') names.Add(line);
            }
            if (names.Count == 0) names.AddRange(Layers);
            return names;
        }

        static string SourcePath(string texture) { return SurfaceTextureSettings.SurfaceFolder + texture + ".png"; }

        /// <summary>Width of the biggest albedo on disk (read from the PNG header), 512 if none exists yet.</summary>
        static int LargestSource(List<string> names)
        {
            int best = 0;
            var head = new byte[24];
            foreach (string name in names)
            {
                string p = SourcePath(name + "_albedo");
                if (!File.Exists(p)) continue;
                using (FileStream f = File.OpenRead(p))
                    if (f.Read(head, 0, 24) == 24) best = Mathf.Max(best, (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19]);
            }
            return best == 0 ? 512 : Mathf.ClosestPowerOfTwo(best);
        }

        /// <summary>
        /// Compressed mip chains of one layer. Compressing is slow (seconds per layer), so results are kept in
        /// Library/PgGround by content hash: repainting one texture only costs that one layer.
        /// </summary>
        static void BuildLayer(AssetImportContext ctx, string layer, Color32 flat, int size, TextureFormat format,
            List<string> missing, out byte[] colour, out byte[] detail)
        {
            byte[] albedoPng = Read(ctx, layer + "_albedo", missing), normalPng = Read(ctx, layer + "_normal", missing), maskPng = Read(ctx, layer + "_mask", missing);
            var hash = new Hash128();
            hash.Append(CacheVersion);
            hash.Append(size);
            hash.Append((int)format);
            foreach (byte[] png in new[] { albedoPng, normalPng, maskPng })
            {
                hash.Append(png != null ? png.Length : flat.r * 65536 + flat.g * 256 + flat.b);
                if (png != null) hash.Append(png);
            }
            string cache = Path.Combine("Library", "PgGround", hash + ".bin");
            if (File.Exists(cache))
            {
                byte[] both = File.ReadAllBytes(cache);
                colour = new byte[both.Length / 2];
                detail = new byte[both.Length / 2];
                System.Buffer.BlockCopy(both, 0, colour, 0, colour.Length);
                System.Buffer.BlockCopy(both, colour.Length, detail, 0, detail.Length);
                return;
            }

            Color32[] albedo = Decode(albedoPng, size), normal = Decode(normalPng, size), mask = Decode(maskPng, size);
            var c = new Color32[size * size];
            var d = new Color32[size * size];
            for (int p = 0; p < c.Length; p++)
            {
                Color32 col = albedo != null ? albedo[p] : flat;
                col.a = mask != null ? mask[p].b : (byte)128;
                c[p] = col;
                d[p] = new Color32(
                    normal != null ? normal[p].r : (byte)128, normal != null ? normal[p].g : (byte)128,
                    mask != null ? mask[p].g : (byte)255, mask != null ? mask[p].a : (byte)40);
            }
            colour = Compress(c, size, format, false);
            detail = Compress(d, size, format, true);

            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            string temp = cache + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
            using (FileStream f = File.Create(temp)) { f.Write(colour, 0, colour.Length); f.Write(detail, 0, detail.Length); }
            try { File.Move(temp, cache); }
            catch (IOException) { File.Delete(temp); }      // another import worker was faster
        }

        static byte[] Read(AssetImportContext ctx, string texture, List<string> missing)
        {
            string path = SourcePath(texture);
            ctx.DependsOnSourceAsset(path);       // also re-imports when a missing file appears
            if (File.Exists(path)) return File.ReadAllBytes(path);
            missing.Add(texture);
            return null;
        }

        static Color32[] Decode(byte[] png, int size)
        {
            if (png == null) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try { return t.LoadImage(png, false) ? Resize(t.GetPixels32(), t.width, t.height, size) : null; }
            finally { DestroyImmediate(t); }
        }

        /// <summary>Box filter down, wrapped bilinear up.</summary>
        static Color32[] Resize(Color32[] src, int w, int h, int size)
        {
            if (w == size && h == size) return src;
            var dst = new Color32[size * size];
            if (w < size || h < size)
            {
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) * h / size - 0.5f + h;
                    int y0 = (int)v; float fy = v - y0;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) * w / size - 0.5f + w;
                        int x0 = (int)u; float fx = u - x0;
                        int r0 = y0 % h * w, r1 = (y0 + 1) % h * w, c0 = x0 % w, c1 = (x0 + 1) % w;
                        dst[y * size + x] = Color32.Lerp(Color32.Lerp(src[r0 + c0], src[r0 + c1], fx), Color32.Lerp(src[r1 + c0], src[r1 + c1], fx), fy);
                    }
                }
                return dst;
            }
            for (int y = 0; y < size; y++)
            {
                int y0 = y * h / size, y1 = (y + 1) * h / size;
                for (int x = 0; x < size; x++)
                {
                    int x0 = x * w / size, x1 = (x + 1) * w / size;
                    int r = 0, g = 0, b = 0, a = 0, count = 0;
                    for (int sy = y0; sy < y1; sy++)
                        for (int sx = x0; sx < x1; sx++)
                        {
                            Color32 c = src[sy * w + sx];
                            r += c.r; g += c.g; b += c.b; a += c.a; count++;
                        }
                    dst[y * size + x] = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), (byte)(a / count));
                }
            }
            return dst;
        }

        /// <summary>Mip chain of one slice in the target format, all levels back to back.</summary>
        static byte[] Compress(Color32[] pixels, int size, TextureFormat format, bool linear)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear);
            try
            {
                t.SetPixels32(pixels);
                t.Apply(true, false);
                EditorUtility.CompressTexture(t, format, UnityEditor.TextureCompressionQuality.Normal);
                return t.GetRawTextureData();
            }
            finally { DestroyImmediate(t); }
        }
    }
}
