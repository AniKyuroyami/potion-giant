using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The telegraph on the ground where a potion is about to land: a bright outline of fixed radius, a disc that fills
    /// from the centre as the bottle approaches, and a soft column of light so the spot reads from across the island.
    /// The disc hugs the terrain (or the water surface) so it stays visible on the cliff ramp and in the swamp.
    /// Pooled: four instances live under Systems/Pools, inactive, and are handed to a PotionProjectile per throw.
    /// </summary>
    [DisallowMultipleComponent]
    public class LandingRing : MonoBehaviour
    {
        public const int Segments = 40;
        public const int FillRings = 4;
        public const float Radius = 9f;
        public const int BeamSegments = 12;
        const float OutlineInner = 0.91f;                 // outline band = 91%..100% of the radius
        const int FillVertexCount = 1 + FillRings * Segments;
        const int VertexCount = FillVertexCount + 2 * Segments;

        [Header("Parts (assigned by FlowPart)")]
        public MeshFilter discFilter;
        public MeshRenderer discRenderer;
        public Transform beam;
        public MeshRenderer beamRenderer;

        [Header("Look")]
        [Tooltip("How far the disc floats above the ground or the water.")] public float heightOffset = 0.35f;
        public float beamHeight = 70f;
        public float beamWidth = 2.2f;
        [Range(0f, 1f)] public float beamAlpha = 0.5f;
        public float impactFadeSeconds = 0.45f;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static float[] cosTable, sinTable;

        Mesh mesh;
        Vector3[] verts;
        MaterialPropertyBlock block;
        bool prepared, fading;
        Vector3 centre;
        Color color = Color.white;
        float progress, fadeTime, pulseTime;

        public bool Visible { get { return gameObject.activeSelf; } }

        // ------------------------------------------------ mesh ------------------------------------------------

        static void EnsureTables()
        {
            if (cosTable != null) return;
            cosTable = new float[Segments];
            sinTable = new float[Segments];
            for (int j = 0; j < Segments; j++)
            {
                float a = j * Mathf.PI * 2f / Segments;
                cosTable[j] = Mathf.Cos(a);
                sinTable[j] = Mathf.Sin(a);
            }
        }

        /// <summary>
        /// The disc mesh, flat and at full size: a filled polar grid plus the outline band. Vertex alpha carries the
        /// look (soft fill, strong outline); the colour comes from the material. FlowPart saves this as an asset and the
        /// runtime deforms a private copy, so the vertex layout lives only here.
        /// </summary>
        public static Mesh BuildMesh()
        {
            EnsureTables();
            var v = new Vector3[VertexCount];
            var c = new Color32[VertexCount];
            var uv = new Vector2[VertexCount];
            var n = new Vector3[VertexCount];

            v[0] = Vector3.zero;
            c[0] = new Color32(255, 255, 255, 46);
            int idx = 1;
            for (int k = 1; k <= FillRings; k++)
            {
                float f = (float)k / FillRings;
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Lerp(46f, 112f, f));
                for (int j = 0; j < Segments; j++, idx++)
                {
                    v[idx] = new Vector3(cosTable[j] * Radius * f, 0f, sinTable[j] * Radius * f);
                    c[idx] = new Color32(255, 255, 255, alpha);
                }
            }
            for (int j = 0; j < Segments; j++, idx++)
            {
                v[idx] = new Vector3(cosTable[j] * Radius * OutlineInner, 0.05f, sinTable[j] * Radius * OutlineInner);
                c[idx] = new Color32(255, 255, 255, 245);
            }
            for (int j = 0; j < Segments; j++, idx++)
            {
                v[idx] = new Vector3(cosTable[j] * Radius, 0.05f, sinTable[j] * Radius);
                c[idx] = new Color32(255, 255, 255, 245);
            }
            for (int i = 0; i < VertexCount; i++)
            {
                n[i] = Vector3.up;
                uv[i] = new Vector2(0.5f + v[i].x / (2f * Radius), 0.5f + v[i].z / (2f * Radius));
            }

            var tris = new int[Segments * 3 + (FillRings - 1) * Segments * 6 + Segments * 6];
            int t = 0;
            for (int j = 0; j < Segments; j++)
            {
                int j1 = (j + 1) % Segments;
                tris[t++] = 0;
                tris[t++] = 1 + j1;
                tris[t++] = 1 + j;
            }
            for (int k = 1; k < FillRings; k++)
            {
                int inner = 1 + (k - 1) * Segments, outer = 1 + k * Segments;
                t = Band(tris, t, inner, outer);
            }
            Band(tris, t, FillVertexCount, FillVertexCount + Segments);

            var m = new Mesh { name = "LandingRing" };
            m.vertices = v;
            m.normals = n;
            m.uv = uv;
            m.colors32 = c;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, new Vector3(Radius * 3f, 40f, Radius * 3f));
            return m;
        }

        static int Band(int[] tris, int t, int inner, int outer)
        {
            for (int j = 0; j < Segments; j++)
            {
                int j1 = (j + 1) % Segments;
                tris[t++] = inner + j;
                tris[t++] = inner + j1;
                tris[t++] = outer + j1;
                tris[t++] = inner + j;
                tris[t++] = outer + j1;
                tris[t++] = outer + j;
            }
            return t;
        }

        /// <summary>The light column: an open unit cylinder (radius 0.5, y 0..1) whose vertex alpha fades to nothing at the top.</summary>
        public static Mesh BuildBeamMesh()
        {
            int count = BeamSegments * 2;
            var v = new Vector3[count];
            var c = new Color32[count];
            var uv = new Vector2[count];
            var n = new Vector3[count];
            for (int j = 0; j < BeamSegments; j++)
            {
                float a = j * Mathf.PI * 2f / BeamSegments;
                float x = Mathf.Cos(a) * 0.5f, z = Mathf.Sin(a) * 0.5f;
                v[j] = new Vector3(x, 0f, z);
                v[j + BeamSegments] = new Vector3(x, 1f, z);
                c[j] = new Color32(255, 255, 255, 255);
                c[j + BeamSegments] = new Color32(255, 255, 255, 0);
                uv[j] = new Vector2((float)j / BeamSegments, 0f);
                uv[j + BeamSegments] = new Vector2((float)j / BeamSegments, 1f);
                n[j] = n[j + BeamSegments] = new Vector3(x * 2f, 0f, z * 2f);
            }
            var tris = new int[BeamSegments * 6];
            int t = 0;
            for (int j = 0; j < BeamSegments; j++)
            {
                int j1 = (j + 1) % BeamSegments;
                tris[t++] = j;
                tris[t++] = j + BeamSegments;
                tris[t++] = j1 + BeamSegments;
                tris[t++] = j;
                tris[t++] = j1 + BeamSegments;
                tris[t++] = j1;
            }
            var m = new Mesh { name = "LandingBeam" };
            m.vertices = v;
            m.normals = n;
            m.uv = uv;
            m.colors32 = c;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------ pool API ------------------------------------------------

        /// <summary>One-off setup (private deformable mesh copy, buffers). Safe to call while the object is inactive.</summary>
        public void Prepare()
        {
            if (prepared) return;
            prepared = true;
            EnsureTables();
            block = new MaterialPropertyBlock();
            verts = new Vector3[VertexCount];
            Mesh source = discFilter != null ? discFilter.sharedMesh : null;
            mesh = source != null && source.vertexCount == VertexCount ? Instantiate(source) : BuildMesh();
            mesh.name = "LandingRing (runtime)";
            mesh.hideFlags = HideFlags.DontSave;
            mesh.MarkDynamic();
            if (discFilter != null) discFilter.sharedMesh = mesh;
        }

        /// <summary>Shows the ring at a landing point, empty. Drive it with SetProgress, finish with Impact.</summary>
        public void Show(Vector3 target, Color ringColor)
        {
            Prepare();
            centre = target;
            color = ringColor;
            progress = 0f;
            fading = false;
            fadeTime = 0f;
            pulseTime = 0f;
            transform.SetPositionAndRotation(target, Quaternion.identity);
            if (beam != null)
            {
                beam.localPosition = Vector3.zero;
                beam.localRotation = Quaternion.identity;
                beam.localScale = new Vector3(beamWidth, beamHeight, beamWidth);
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Rebuild(0f, 1f);
            ApplyColor(1f, 1f);
        }

        /// <summary>0 = just thrown, 1 = the bottle is about to hit. The disc fills as this rises.</summary>
        public void SetProgress(float u) { progress = Mathf.Clamp01(u); }

        /// <summary>Changes the colour while it is showing (a hidden colour is revealed on impact).</summary>
        public void SetColor(Color ringColor) { color = ringColor; }

        /// <summary>The bottle hit: flash, expand, fade out and return to the pool.</summary>
        public void Impact()
        {
            if (!gameObject.activeSelf) return;
            progress = 1f;
            fading = true;
            fadeTime = 0f;
        }

        public void Hide()
        {
            fading = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        // ------------------------------------------------ animation ------------------------------------------------

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !prepared) return;
            pulseTime += dt;

            if (fading)
            {
                fadeTime += dt;
                float k = fadeTime / Mathf.Max(0.05f, impactFadeSeconds);
                if (k >= 1f) { Hide(); return; }
                float grow = 1f + 0.4f * (1f - (1f - k) * (1f - k));
                Rebuild(Radius * grow, grow);
                float a = (1f - k) * (1f - k);
                ApplyColor(1.6f * a, a);
                return;
            }

            Rebuild(Radius * progress, 1f);
            float rate = Mathf.Lerp(5f, 20f, progress * progress);
            float pulse = 0.78f + 0.22f * Mathf.Sin(pulseTime * rate);
            ApplyColor(pulse, 0.7f + 0.3f * pulse);
        }

        float SurfaceY(float x, float z)
        {
            float ground = RegionMap.GroundHeight(x, z);
            float water = Hazards.WaterLevel;
            return (ground > water ? ground : water) + heightOffset;
        }

        void Rebuild(float fillRadius, float outlineScale)
        {
            float cx = centre.x, cy = centre.y, cz = centre.z;
            verts[0] = new Vector3(0f, SurfaceY(cx, cz) - cy, 0f);
            int idx = 1;
            for (int k = 1; k <= FillRings; k++)
            {
                float r = fillRadius * k / FillRings;
                for (int j = 0; j < Segments; j++, idx++)
                {
                    float dx = cosTable[j] * r, dz = sinTable[j] * r;
                    verts[idx] = new Vector3(dx, SurfaceY(cx + dx, cz + dz) - cy, dz);
                }
            }
            float rin = Radius * OutlineInner * outlineScale, rout = Radius * outlineScale;
            for (int j = 0; j < Segments; j++, idx++)
            {
                float dx = cosTable[j] * rin, dz = sinTable[j] * rin;
                verts[idx] = new Vector3(dx, SurfaceY(cx + dx, cz + dz) - cy + 0.05f, dz);
            }
            for (int j = 0; j < Segments; j++, idx++)
            {
                float dx = cosTable[j] * rout, dz = sinTable[j] * rout;
                verts[idx] = new Vector3(dx, SurfaceY(cx + dx, cz + dz) - cy + 0.05f, dz);
            }
            mesh.vertices = verts;
        }

        void ApplyColor(float discAlpha, float beamFade)
        {
            Color c = color;
            c.a = Mathf.Clamp01(discAlpha);
            if (discRenderer != null)
            {
                block.SetColor(BaseColorId, c);
                discRenderer.SetPropertyBlock(block);
            }
            if (beamRenderer != null)
            {
                c.a = Mathf.Clamp01(beamAlpha * beamFade);
                block.SetColor(BaseColorId, c);
                beamRenderer.SetPropertyBlock(block);
            }
        }
    }
}
