using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Top-centre compass: a heading tape driven by G.Player.YawDeg with markers for the five regions (each aims at
    /// the middle of its wedge, so it shows which way to walk), the giant, the landing point of every active potion
    /// in the potion colour and the refuge the RefugeGuide recommends. The end caps show the region the player is
    /// in and the player's height, which matters for the flood (12 m) and acid (6.2 m) lines.
    /// </summary>
    [DisallowMultipleComponent]
    public class CompassStrip : MonoBehaviour
    {
        [Header("Tape")]
        [Tooltip("Screen units per degree of heading.")] public float pixelsPerDegree = 3.6f;
        [Tooltip("Half the width of the visible tape.")] public float tapeHalfWidth = 360f;
        public RectTransform[] ticks = new RectTransform[0];
        public float tickStepDeg = 15f;
        public float minorTickHeight = 7f;
        public float majorTickHeight = 13f;

        [Header("Regions (indexed by Region; children of the masked tape)")]
        public RectTransform[] regionMarkers = new RectTransform[0];
        public CanvasGroup[] regionGroups = new CanvasGroup[0];
        [Tooltip("Distance from the island centre of the point each region marker aims at.")] public float regionAnchorRadius = 90f;

        [Header("Markers (not masked: they clamp to the ends of the tape)")]
        public RectTransform giantMarker;
        public CanvasGroup giantGroup;
        public RectTransform[] potionMarkers = new RectTransform[0];
        public CanvasGroup[] potionGroups = new CanvasGroup[0];
        public Image[] potionIcons = new Image[0];
        public Text[] potionDistances = new Text[0];
        public Color hiddenPotionColor = new Color(0.80f, 0.80f, 0.88f, 1f);
        public RectTransform refugeMarker;
        public CanvasGroup refugeGroup;
        public Text refugeDistance;
        public RefugeGuide guide;

        [Header("Readouts")]
        public Text regionName;
        public Text heightText;
        public Color heightNeutral = new Color(0.96f, 0.95f, 0.92f, 1f);
        public Color heightSafe = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color heightDanger = new Color(0.95f, 0.30f, 0.28f, 1f);

        const string RingRoadName = "RING ROAD";
        const int RingRoadCode = RegionMap.RegionCount;
        const float Unset = 99999f;

        readonly Vector3[] anchors = new Vector3[RegionMap.RegionCount];
        readonly string[] regionNames = new string[RegionMap.RegionCount];
        readonly Color[] regionColors = new Color[RegionMap.RegionCount];
        readonly float[] regionX = new float[RegionMap.RegionCount];
        readonly float[] regionAlpha = new float[RegionMap.RegionCount];
        int[] tickMajor;
        float[] potionX, potionAlpha, potionScale;
        int[] potionDist;
        float giantX = Unset, giantAlpha = Unset, refugeX = Unset, refugeAlpha = Unset, lastTickYaw = Unset;
        int refugeDist = -1, shownRegion = -1, shownHeight = int.MinValue;
        bool ready;

        void Awake()
        {
            ready = ticks != null && regionMarkers != null && regionGroups != null
                    && regionMarkers.Length == RegionMap.RegionCount && regionGroups.Length == RegionMap.RegionCount
                    && giantMarker != null && giantGroup != null && refugeMarker != null && refugeGroup != null && refugeDistance != null
                    && potionMarkers != null && potionGroups != null && potionIcons != null && potionDistances != null
                    && potionGroups.Length == potionMarkers.Length && potionIcons.Length == potionMarkers.Length
                    && potionDistances.Length == potionMarkers.Length && regionName != null && heightText != null;
            for (int i = 0; ready && i < ticks.Length; i++) if (ticks[i] == null) ready = false;
            for (int i = 0; ready && i < regionMarkers.Length; i++) if (regionMarkers[i] == null || regionGroups[i] == null) ready = false;
            for (int i = 0; ready && i < potionMarkers.Length; i++)
                if (potionMarkers[i] == null || potionGroups[i] == null || potionIcons[i] == null || potionDistances[i] == null) ready = false;
            if (!ready)
            {
                Debug.LogWarning("[PG] CompassStrip: missing references, component disabled.");
                enabled = false;
                return;
            }

            for (int r = 0; r < RegionMap.RegionCount; r++)
            {
                anchors[r] = RegionMap.Direction((Region)r) * regionAnchorRadius;
                regionNames[r] = RegionMap.DisplayName((Region)r).ToUpperInvariant();
                regionColors[r] = Color.Lerp(RegionMap.Tint((Region)r), Color.white, 0.25f);
                regionX[r] = Unset;
                regionAlpha[r] = Unset;
            }
            tickMajor = new int[ticks.Length];
            for (int i = 0; i < tickMajor.Length; i++) tickMajor[i] = -1;
            int n = potionMarkers.Length;
            potionX = new float[n];
            potionAlpha = new float[n];
            potionScale = new float[n];
            potionDist = new int[n];
            for (int i = 0; i < n; i++)
            {
                potionX[i] = Unset;
                potionAlpha[i] = Unset;
                potionScale[i] = 1f;
                potionDist[i] = -1;
                SetAlpha(potionGroups[i], ref potionAlpha[i], 0f);
            }
            SetAlpha(refugeGroup, ref refugeAlpha, 0f);
        }

        void Update()
        {
            if (!HudController.Visible) return;
            IPlayer p = G.Player;
            Vector3 pos = p.Position;
            float yaw = p.YawDeg;
            float now = Time.time;

            if (Mathf.Abs(Mathf.DeltaAngle(yaw, lastTickYaw)) > 0.02f || lastTickYaw == Unset)
            {
                lastTickYaw = yaw;
                LayoutTicks(yaw);
            }

            // ---- regions: aim at the middle of each wedge, fade out when the player is standing on it ----
            for (int r = 0; r < RegionMap.RegionCount; r++)
            {
                Vector3 a = anchors[r];
                float dx = a.x - pos.x, dz = a.z - pos.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float x = Mathf.DeltaAngle(yaw, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg) * pixelsPerDegree;
                SetX(regionMarkers[r], ref regionX[r], x);
                SetAlpha(regionGroups[r], ref regionAlpha[r], Mathf.Clamp01((dist - 10f) / 14f));
            }

            // ---- the giant stands at the island centre ----
            float centre = pos.x * pos.x + pos.z * pos.z;
            PlaceClamped(giantMarker, giantGroup, ref giantX, ref giantAlpha, HudUtil.Bearing(pos, Vector3.zero), yaw, centre > 4f ? 1f : 0f);

            // ---- landing points of the active potions ----
            IReadOnlyList<PotionThrow> list = G.Flow.ActiveThrows;
            int count = list != null ? list.Count : 0;
            int m = 0;
            for (int i = 0; i < count && m < potionMarkers.Length; i++)
            {
                PotionThrow t = list[i];
                if (t == null || t.ended) continue;
                PlaceClamped(potionMarkers[m], potionGroups[m], ref potionX[m], ref potionAlpha[m], HudUtil.Bearing(pos, t.target), yaw, 1f);
                potionIcons[m].color = HudUtil.ColourKnown(t) ? PotionCatalog.Color(t.type) : hiddenPotionColor;
                int d = Mathf.RoundToInt(HudUtil.FlatDistance(pos, t.target));
                if (d != potionDist[m])
                {
                    potionDist[m] = d;
                    potionDistances[m].text = HudText.Metres(d);
                }
                // The pin pulses while the bottle is still on its way.
                HudUtil.SetScale(potionMarkers[m], ref potionScale[m], t.landed ? 1f : 1f + 0.18f * Mathf.Abs(Mathf.Sin(now * 6f)));
                m++;
            }
            for (; m < potionMarkers.Length; m++) SetAlpha(potionGroups[m], ref potionAlpha[m], 0f);

            // ---- recommended refuge ----
            if (guide != null && guide.HasTarget && !guide.SafeHere)
            {
                PlaceClamped(refugeMarker, refugeGroup, ref refugeX, ref refugeAlpha, HudUtil.Bearing(pos, guide.TargetPosition), yaw, 1f);
                int d = guide.DistanceMetres;
                if (d != refugeDist)
                {
                    refugeDist = d;
                    refugeDistance.text = HudText.Metres(d);
                }
            }
            else SetAlpha(refugeGroup, ref refugeAlpha, 0f);

            // ---- where am I ----
            int code = pos.x * pos.x + pos.z * pos.z < RegionMap.RoadOuter * RegionMap.RoadOuter
                ? RingRoadCode
                : Mathf.Clamp((int)p.Region, 0, RegionMap.RegionCount - 1);
            if (code != shownRegion)
            {
                shownRegion = code;
                if (code == RingRoadCode)
                {
                    regionName.text = RingRoadName;
                    regionName.color = heightNeutral;
                }
                else
                {
                    regionName.text = regionNames[code];
                    regionName.color = regionColors[code];
                }
            }

            int h = Mathf.RoundToInt(pos.y);
            if (h != shownHeight)
            {
                shownHeight = h;
                heightText.text = HudText.Metres(h);
            }
            bool flood = Hazards.FloodActive;
            bool acid = !float.IsNegativeInfinity(Hazards.AcidLevel);
            if (!flood && !acid) heightText.color = heightNeutral;
            else
            {
                bool safe = (!flood || pos.y > RegionMap.FloodTop) && (!acid || p.EyePosition.y > RegionMap.AcidTop);
                heightText.color = safe ? heightSafe : heightDanger;
            }
        }

        void LayoutTicks(float yaw)
        {
            float half = tapeHalfWidth / pixelsPerDegree;
            float first = Mathf.Ceil((yaw - half) / tickStepDeg) * tickStepDeg;
            for (int i = 0; i < ticks.Length; i++)
            {
                float a = first + i * tickStepDeg;
                float d = a - yaw;
                RectTransform t = ticks[i];
                Vector2 ap = t.anchoredPosition;
                ap.x = d <= half ? d * pixelsPerDegree : tapeHalfWidth + 60f;   // spare ticks park outside the mask
                t.anchoredPosition = ap;
                int ia = Mathf.RoundToInt(a);
                int major = ((ia % 45) + 45) % 45 == 0 ? 1 : 0;
                if (major != tickMajor[i])
                {
                    tickMajor[i] = major;
                    Vector2 size = t.sizeDelta;
                    size.y = major == 1 ? majorTickHeight : minorTickHeight;
                    t.sizeDelta = size;
                }
            }
        }

        void PlaceClamped(RectTransform rt, CanvasGroup group, ref float lastX, ref float lastAlpha, float bearing, float yaw, float alpha)
        {
            float x = Mathf.DeltaAngle(yaw, bearing) * pixelsPerDegree;
            float limit = tapeHalfWidth - 12f;
            if (x > limit) { x = limit; alpha *= 0.55f; }
            else if (x < -limit) { x = -limit; alpha *= 0.55f; }
            SetX(rt, ref lastX, x);
            SetAlpha(group, ref lastAlpha, alpha);
        }

        static void SetX(RectTransform rt, ref float last, float x)
        {
            if (Mathf.Abs(x - last) < 0.05f) return;
            last = x;
            Vector2 p = rt.anchoredPosition;
            p.x = x;
            rt.anchoredPosition = p;
        }

        static void SetAlpha(CanvasGroup group, ref float last, float alpha)
        {
            if (alpha == last) return;
            if (Mathf.Abs(alpha - last) < 0.01f && alpha != 0f && alpha != 1f) return;
            last = alpha;
            group.alpha = alpha;
        }
    }
}
