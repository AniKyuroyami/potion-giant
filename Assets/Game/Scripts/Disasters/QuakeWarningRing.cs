using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// One pooled ground telegraph of the quake: a red disc that hugs the terrain, outlines the exact danger zone
    /// (a rounded rectangle around a structure's footprint, or a circle for a fissure) and fills from the centre to
    /// the rim as the time runs out. The shape is rebuilt once per use; only vertex colours change per frame.
    /// Lives as an inactive child of the QuakeDisaster object; QuakeFx owns the pool and ticks it.
    /// </summary>
    public class QuakeWarningRing : MonoBehaviour
    {
        public const int Segments = 48;
        /// <summary>Metres of soft edge outside the danger boundary.</summary>
        public const float Feather = 0.28f;
        /// <summary>Height above the ground (or water) so the disc never z-fights with the terrain.</summary>
        public const float Lift = 0.14f;

        /// <summary>Radial position of each vertex band as a fraction of the boundary distance (centre vertex excluded).</summary>
        static readonly float[] Bands = { 0.16f, 0.32f, 0.48f, 0.64f, 0.78f, 0.90f, 1f };
        static readonly float[] Cos = new float[Segments];
        static readonly float[] Sin = new float[Segments];

        public MeshFilter filter;
        public MeshRenderer rend;

        public bool Active { get; private set; }
        public float Elapsed { get; private set; }
        public float Duration { get; private set; }

        Mesh mesh;
        Vector3[] verts;
        Color32[] colors;
        Color tint = new Color(1f, 0.16f, 0.10f, 1f);

        static QuakeWarningRing()
        {
            for (int s = 0; s < Segments; s++)
            {
                float a = s * (Mathf.PI * 2f / Segments);
                Cos[s] = Mathf.Cos(a);
                Sin[s] = Mathf.Sin(a);
            }
        }

        public static int VertexCount { get { return 1 + (Bands.Length + 1) * Segments; } }

        /// <summary>
        /// Fills a mesh with the flat unit disc this component expects (also used by the scene builder to make the
        /// shared mesh asset, so the editor and the runtime can never disagree about the layout).
        /// Layout: vertex 0 = centre, then one loop of Segments vertices per band, innermost first, feather loop last.
        /// </summary>
        public static void BuildMesh(Mesh m)
        {
            int rows = Bands.Length + 1;
            var v = new Vector3[VertexCount];
            var c = new Color32[VertexCount];
            var uv = new Vector2[VertexCount];
            var tris = new int[Segments * 3 + (rows - 1) * Segments * 6];
            v[0] = Vector3.zero;
            c[0] = new Color32(255, 40, 26, 40);
            uv[0] = new Vector2(0.5f, 0.5f);
            for (int b = 0; b < rows; b++)
            {
                bool feather = b == Bands.Length;
                float rf = feather ? 1f + Feather : Bands[b];
                byte alpha = feather ? (byte)0 : (b == Bands.Length - 1 ? (byte)240 : (byte)40);
                for (int s = 0; s < Segments; s++)
                {
                    int i = 1 + b * Segments + s;
                    v[i] = new Vector3(Cos[s] * rf, 0f, Sin[s] * rf);
                    c[i] = new Color32(255, 40, 26, alpha);
                    uv[i] = new Vector2(0.5f + Cos[s] * 0.5f * rf, 0.5f + Sin[s] * 0.5f * rf);
                }
            }
            int t = 0;
            for (int s = 0; s < Segments; s++)
            {
                int n = (s + 1) % Segments;
                tris[t++] = 0;
                tris[t++] = 1 + n;
                tris[t++] = 1 + s;
            }
            for (int b = 0; b < rows - 1; b++)
            {
                for (int s = 0; s < Segments; s++)
                {
                    int n = (s + 1) % Segments;
                    int i0 = 1 + b * Segments + s, i1 = 1 + b * Segments + n;
                    int o0 = 1 + (b + 1) * Segments + s, o1 = 1 + (b + 1) * Segments + n;
                    tris[t++] = i0; tris[t++] = i1; tris[t++] = o1;
                    tris[t++] = i0; tris[t++] = o1; tris[t++] = o0;
                }
            }
            m.Clear();
            m.vertices = v;
            m.colors32 = c;
            m.uv = uv;
            m.triangles = tris;
            m.RecalculateBounds();
        }

        /// <summary>
        /// Distance from the centre to the boundary of a rounded rectangle (half extents hx, hz grown by round) along
        /// the direction (ca, sa) given in the rectangle's own axes. hx = hz = 0 gives a circle of radius round.
        /// </summary>
        public static float EdgeDistance(float ca, float sa, float hx, float hz, float round)
        {
            float a = Mathf.Abs(ca), b = Mathf.Abs(sa);
            if (hx <= 0.001f && hz <= 0.001f) return round;
            if (a > 1e-5f)
            {
                float t = (hx + round) / a;
                if (t * b <= hz) return t;
            }
            if (b > 1e-5f)
            {
                float t = (hz + round) / b;
                if (t * a <= hx) return t;
            }
            float bb = a * hx + b * hz;
            float cc = hx * hx + hz * hz - round * round;
            return bb + Mathf.Sqrt(Mathf.Max(0f, bb * bb - cc));
        }

        static float SurfaceHeight(float x, float z)
        {
            float g = RegionMap.GroundHeight(x, z);
            float w = Hazards.WaterLevel;
            return g > w ? g : w;
        }

        void EnsureMesh()
        {
            if (mesh != null) return;
            mesh = filter.mesh;     // private copy of the shared disc asset: every ring bends to its own patch of ground
            if (mesh.vertexCount != VertexCount) BuildMesh(mesh);
            mesh.MarkDynamic();
            verts = new Vector3[VertexCount];
            colors = new Color32[VertexCount];
        }

        /// <summary>
        /// Lays the disc on the ground and starts the countdown. centre is any point above or on the ground; axisX and
        /// axisZ are the flat unit axes of the footprint; halfX / halfZ its half extents; round the margin added all
        /// around. The fill reaches the rim after duration seconds.
        /// </summary>
        public void Show(Vector3 centre, Vector3 axisX, Vector3 axisZ, float halfX, float halfZ, float round, float duration, Color color)
        {
            if (filter == null) return;
            EnsureMesh();
            tint = color;
            Duration = Mathf.Max(0.05f, duration);
            Elapsed = 0f;

            float baseY = SurfaceHeight(centre.x, centre.z);
            transform.SetPositionAndRotation(new Vector3(centre.x, baseY, centre.z), Quaternion.identity);
            verts[0] = new Vector3(0f, Lift, 0f);
            int rows = Bands.Length + 1;
            for (int s = 0; s < Segments; s++)
            {
                float edge = EdgeDistance(Cos[s], Sin[s], halfX, halfZ, round);
                float dx = axisX.x * Cos[s] + axisZ.x * Sin[s];
                float dz = axisX.z * Cos[s] + axisZ.z * Sin[s];
                for (int b = 0; b < rows; b++)
                {
                    float d = b < Bands.Length ? edge * Bands[b] : edge + Feather;
                    float lx = dx * d, lz = dz * d;
                    float y = SurfaceHeight(centre.x + lx, centre.z + lz) - baseY + Lift;
                    verts[1 + b * Segments + s] = new Vector3(lx, y, lz);
                }
            }
            mesh.vertices = verts;
            mesh.RecalculateBounds();
            Paint();
            Active = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>Advances the countdown. Returns false once the ring is long overdue and should be put back in the pool.</summary>
        public bool Tick(float dt)
        {
            if (!Active) return false;
            Elapsed += dt;
            Paint();
            return Elapsed < Duration + 0.6f;
        }

        void Paint()
        {
            float k = Mathf.Clamp01(Elapsed / Duration);
            float fadeIn = Mathf.Clamp01(Elapsed / 0.12f);
            float pulse = 0.78f + 0.22f * Mathf.Sin(Elapsed * (9f + 16f * k));
            float flash = Mathf.Clamp01((k - 0.88f) / 0.12f);          // goes white-hot just before it hits
            Color col = Color.Lerp(tint, Color.white, flash * 0.65f);
            byte r = (byte)(Mathf.Clamp01(col.r) * 255f);
            byte g = (byte)(Mathf.Clamp01(col.g) * 255f);
            byte bl = (byte)(Mathf.Clamp01(col.b) * 255f);
            float front = k * 1.16f;                                   // the fill reaches the rim exactly at k = 1

            colors[0] = new Color32(r, g, bl, (byte)(Mathf.Clamp01((0.10f + 0.34f * Mathf.Clamp01(front / 0.15f)) * fadeIn) * 255f));
            int rows = Bands.Length + 1;
            for (int b = 0; b < rows; b++)
            {
                float a;
                if (b == Bands.Length) a = 0f;
                else if (b == Bands.Length - 1) a = 0.95f * pulse;
                else
                {
                    float fill = Mathf.Clamp01((front - Bands[b]) / 0.15f);
                    a = 0.10f + 0.34f * fill;
                    if (b == Bands.Length - 2) a += 0.10f;
                }
                var c = new Color32(r, g, bl, (byte)(Mathf.Clamp01(a * fadeIn) * 255f));
                int start = 1 + b * Segments;
                for (int s = 0; s < Segments; s++) colors[start + s] = c;
            }
            mesh.colors32 = colors;
        }

        public void Hide()
        {
            Active = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }
    }
}
