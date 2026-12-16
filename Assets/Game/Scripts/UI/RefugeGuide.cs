using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// The fairness guide. While a potion whose colour the player can know is active, it picks the nearest refuge that
    /// protects against it, lights that refuge's beacon (and only that one), and draws a world-anchored marker with the
    /// distance that clamps to the screen edge when the refuge is off-screen. The compass reads the same target.
    /// When the player already stands somewhere safe the marker is replaced by "You are safe here".
    /// With several potions active it follows the most pressing one the player is not safe from yet, and prefers a
    /// refuge that also protects against the others.
    /// </summary>
    [DefaultExecutionOrder(200)]   // after the player has placed the camera, so the marker does not lag a frame
    [DisallowMultipleComponent]
    public class RefugeGuide : MonoBehaviour
    {
        [Tooltip("Fallback when G.Player.Cam is not available.")] public Camera worldCamera;
        [Tooltip("Full-screen rect the marker moves in (centre pivot).")] public RectTransform area;

        [Header("Marker")]
        public RectTransform marker;
        public CanvasGroup markerGroup;
        [Tooltip("Rotates to point at the refuge: down when it is on screen, outwards when it is clamped to the edge.")] public RectTransform arrowPivot;
        public Image icon;
        public Text label;
        public Text distance;
        [Tooltip("Indexed by RefugeKind: Lookout, Shelter, Clearing, HighGround.")] public Sprite[] kindIcons = new Sprite[4];
        [Tooltip("Metres above the stand point the marker hovers.")] public float hoverHeight = 2.6f;
        public float marginSide = 110f;
        public float marginLeft = 110f;
        [Tooltip("The beacon beam goes out when the player is this close.")] public float beaconOff = 16f;
        public float marginTop = 270f;
        public float marginBottom = 250f;

        [Header("\"You are safe here\"")]
        public CanvasGroup safeGroup;
        public RectTransform safePop;

        [Header("Rules")]
        [Tooltip("Seconds between looking for a better refuge.")] public float retargetSeconds = 1f;
        [Tooltip("A new refuge must be at least this much closer before the guide switches.")] public float switchMargin = 8f;
        [Tooltip("Standing this close to a stone circle's stand point counts as being in it.")] public float clearingRadius = 6.5f;

        const float SafeSeconds = 0.25f;
        const float ClimbRange = 16f;
        const string ClimbText = "CLIMB THE RAMP", InsideText = "GET INSIDE";
        static readonly string[] kindNames = { "LOOKOUT TOWER", "STONE SHELTER", "STONE CIRCLE", "HIGH GROUND" };
        // How pressing each potion is when several are active (indexed by PotionType).
        static readonly int[] urgency = { 6, 8, 4, 7, 5, 6, 4, 5 };

        /// <summary>A refuge is being recommended.</summary>
        public bool HasTarget { get { return target != null; } }
        /// <summary>The player is already protected from every potion the guide knows about.</summary>
        public bool SafeHere { get; private set; }
        public Vector3 TargetPosition { get { return target != null ? target.standPoint : Vector3.zero; } }
        /// <summary>Flat distance from the player to the recommended refuge, whole metres.</summary>
        public int DistanceMetres { get; private set; }
        public Refuge Target { get { return target; } }
        public PotionType Threat { get; private set; }

        Refuge target;
        PotionThrow threatThrow;
        bool ready, evaluateNow, retargetNow;
        float safeTimer, retargetTimer, safePopTime = -10f, appliedSafeScale = 1f;
        int shownLabel = -1, shownDistance = -1, shownIcon = -1;
        Vector2 appliedPosition = new Vector2(99999f, 99999f);
        float appliedArrow = 99999f;
        bool nearCentre;   // the marker dims while it sits in the middle of the view

        void Awake()
        {
            ready = area != null && marker != null && markerGroup != null && arrowPivot != null && icon != null
                    && label != null && distance != null && safeGroup != null && safePop != null;
            if (!ready)
            {
                Debug.LogWarning("[PG] RefugeGuide: missing references, component disabled.");
                enabled = false;
                return;
            }
            markerGroup.alpha = 0f;
            safeGroup.alpha = 0f;
        }

        void OnEnable()
        {
            GameEvents.PotionTell += HandleThrow;
            GameEvents.PotionLanded += HandleThrow;
            GameEvents.DisasterEnded += HandleDisasterEnded;
            GameEvents.RunReset += HandleReset;
            GameEvents.RunEnded += HandleRunEnded;
        }

        void OnDisable()
        {
            GameEvents.PotionTell -= HandleThrow;
            GameEvents.PotionLanded -= HandleThrow;
            GameEvents.DisasterEnded -= HandleDisasterEnded;
            GameEvents.RunReset -= HandleReset;
            GameEvents.RunEnded -= HandleRunEnded;
            SetTarget(null);
            SafeHere = false;
        }

        void HandleThrow(PotionThrow t) { evaluateNow = retargetNow = true; }
        void HandleDisasterEnded(Disaster d) { evaluateNow = retargetNow = true; }
        void HandleRunEnded(RunSummary s) { Clear(); }
        void HandleReset() { Clear(); }

        void Clear()
        {
            SetTarget(null);
            threatThrow = null;
            SafeHere = false;
            evaluateNow = retargetNow = false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!HudController.Visible)
            {
                if (target != null || SafeHere) Clear();
            }
            else
            {
                safeTimer -= dt;
                retargetTimer -= dt;
                if (evaluateNow || safeTimer <= 0f)
                {
                    bool retarget = retargetNow || retargetTimer <= 0f;
                    evaluateNow = retargetNow = false;
                    safeTimer = SafeSeconds;
                    if (retarget) retargetTimer = retargetSeconds;
                    Evaluate(retarget);
                }
            }
            if (target != null)
            {
                float away = HudUtil.FlatDistance(G.Player.Position, target.standPoint);
                DistanceMetres = Mathf.RoundToInt(away);
                // The light beam guides from afar. Standing inside it would tint the whole view, so it goes out on arrival.
                if (target.beacon != null) HudUtil.SetActive(target.beacon, away > (target.beacon.activeSelf ? beaconOff : beaconOff + 4f));
            }

            HudUtil.Fade(safeGroup, SafeHere ? 1f : 0f, 5f, dt);
            HudUtil.SetScale(safePop, ref appliedSafeScale, 1f + 0.14f * HudUtil.Pop(Time.time - safePopTime, 0.35f));
        }

        // The camera moves in LateUpdate (head bob, shake), so the marker follows it there.
        void LateUpdate()
        {
            bool show = target != null && !SafeHere;
            HudUtil.Fade(markerGroup, show ? (nearCentre ? 0.6f : 1f) : 0f, 6f, Time.deltaTime);
            if (target != null && markerGroup.alpha > 0f) PlaceMarker();
        }

        // ------------------------------------------------ choosing ------------------------------------------------

        void Evaluate(bool retarget)
        {
            IReadOnlyList<PotionThrow> list = G.Flow.ActiveThrows;
            int n = list != null ? list.Count : 0;

            PotionThrow worst = null;
            int worstScore = int.MinValue;
            bool anyKnown = false, allSafe = true;
            for (int i = 0; i < n; i++)
            {
                PotionThrow t = list[i];
                if (t == null || t.ended || !HudUtil.ColourKnown(t)) continue;
                anyKnown = true;
                bool safe = IsSafeFrom(t);
                if (!safe) allSafe = false;
                int score = urgency[Mathf.Clamp((int)t.type, 0, urgency.Length - 1)];
                if (!safe) score += 100;
                if (ReferenceEquals(t, threatThrow)) score += 1;   // stay with the current one on a tie
                if (score > worstScore) { worstScore = score; worst = t; }
            }

            if (!anyKnown)
            {
                if (target != null || SafeHere) Clear();
                threatThrow = null;
                return;
            }

            if (allSafe && !SafeHere) safePopTime = Time.time;
            SafeHere = allSafe;

            bool threatChanged = !ReferenceEquals(worst, threatThrow);
            threatThrow = worst;
            Threat = worst.type;
            if (retarget || threatChanged || target == null || !target.isActiveAndEnabled) SetTarget(Choose(worst, list, n));
        }

        /// <summary>Nearest refuge for this threat; one that also covers the other active potions may be up to 45 m further away.</summary>
        Refuge Choose(PotionThrow threat, IReadOnlyList<PotionThrow> list, int count)
        {
            Vector3 from = G.Player.Position;
            List<Refuge> all = Refuge.All;
            Refuge best = null;
            float bestCost = float.MaxValue, currentCost = float.MaxValue;
            bool floodComing = Hazards.FloodActive;
            for (int k = 0; k < count && !floodComing; k++)
            {
                PotionThrow o = list[k];
                floodComing = o != null && !o.ended && o.type == PotionType.Blue && HudUtil.ColourKnown(o);
            }
            for (int i = 0; i < all.Count; i++)
            {
                Refuge r = all[i];
                if (r == null || !Refuge.Protects(r.kind, threat.type)) continue;
                if (floodComing && r.standPoint.y < RegionMap.FloodTop) continue;     // would be under water
                float cost = HudUtil.FlatDistance(from, r.standPoint);
                for (int k = 0; k < count; k++)
                {
                    PotionThrow o = list[k];
                    if (o == null || o.ended || ReferenceEquals(o, threat) || !HudUtil.ColourKnown(o)) continue;
                    if (!Refuge.Protects(r.kind, o.type)) cost += 45f;
                }
                if (ReferenceEquals(r, target)) currentCost = cost;
                if (cost < bestCost) { bestCost = cost; best = r; }
            }
            // Everything that protects from this one is flooded: take the deck, the flood is the one that kills.
            if (best == null && floodComing) return Refuge.Nearest(from, PotionType.Blue);
            // Do not flip between two refuges that are about equally far away.
            if (target != null && currentCost < float.MaxValue && bestCost > currentCost - switchMargin) return target;
            return best;
        }

        void SetTarget(Refuge r)
        {
            if (ReferenceEquals(r, target)) return;
            if (target != null && target.beacon != null) HudUtil.SetActive(target.beacon, false);
            target = r;
            if (r != null)
            {
                float away = HudUtil.FlatDistance(G.Player.Position, r.standPoint);
                if (r.beacon != null) HudUtil.SetActive(r.beacon, away > beaconOff);
                DistanceMetres = Mathf.RoundToInt(away);
            }
        }

        /// <summary>Is the player somewhere this potion cannot hurt right now? Matches the rules the disasters use.</summary>
        bool IsSafeFrom(PotionThrow t)
        {
            IPlayer p = G.Player;
            Vector3 pos = p.Position;
            switch (t.type)
            {
                case PotionType.Blue:     // any ground or deck above the top of the flood: tower, cliff plateau
                    return pos.y > RegionMap.FloodTop + 0.3f;
                case PotionType.Green:    // a metre of margin: at 5 m the fog is survivable but laps at your chin
                    return p.EyePosition.y > RegionMap.AcidTop + 1f;
                case PotionType.Yellow:   // the storm spares the lookout decks while a flood leaves nowhere else to go
                    return p.Sheltered || (Hazards.FloodActive && Refuge.OnLookoutAboveFlood(pos));
                case PotionType.White:
                    return p.Sheltered || p.NearFire;
                case PotionType.Orange:   // falls on one wedge, and near players within 30 m of it; houses do not hold
                    return (p.Sheltered && !InHouse(pos)) || MetresOutside(t.region, pos) > 38f;
                case PotionType.Teal:     // stays in its wedge, pulls from 35 m
                    return p.Sheltered || MetresOutside(t.region, pos) > 45f;
                case PotionType.Purple:   // one region, plus buildings near the impact in later waves
                    return InClearing(pos) || (MetresOutside(t.region, pos) > 10f && HudUtil.FlatDistance(pos, t.target) > 50f);
                default:                  // fire spreads, so it is only far away while no flames are near
                    return InClearing(pos) || (MetresOutside(t.region, pos) > 25f && HudUtil.FlatDistance(pos, t.target) > 70f
                                               && !FireSources.AnyWithin(pos, 25f, true));
            }
        }

        /// <summary>Flat distance from a point to the edge of a region's 72 degree wedge, 0 inside it.</summary>
        static float MetresOutside(Region region, Vector3 pos)
        {
            float off = Mathf.Abs(Mathf.DeltaAngle(RegionMap.CentreAngleDeg(region), RegionMap.BlenderAngleDeg(pos.x, pos.z))) - 36f;
            if (off <= 0f) return 0f;
            return RegionMap.Radius(pos) * Mathf.Sin(Mathf.Min(off, 90f) * Mathf.Deg2Rad);
        }

        /// <summary>Houses count as a roof, but a meteor brings them down.</summary>
        static bool InHouse(Vector3 pos)
        {
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || m.kind != MapObjectKind.House) continue;
                if (m.FlatDistance(pos) <= m.footprintRadius) return true;
            }
            return false;
        }

        bool InClearing(Vector3 pos)
        {
            List<Refuge> all = Refuge.All;
            for (int i = 0; i < all.Count; i++)
            {
                Refuge r = all[i];
                if (r == null || r.kind != RefugeKind.Clearing) continue;
                float dx = r.standPoint.x - pos.x, dz = r.standPoint.z - pos.z;
                if (dx * dx + dz * dz <= clearingRadius * clearingRadius) return true;
            }
            return false;
        }

        // ------------------------------------------------ marker ------------------------------------------------

        void PlaceMarker()
        {
            Camera cam = G.Player.Cam;
            if (cam == null) cam = worldCamera;
            if (cam == null) return;

            Vector3 world = target.standPoint;
            world.y += hoverHeight;
            Rect rect = area.rect;
            float halfW = rect.width * 0.5f, halfH = rect.height * 0.5f;
            Vector3 vp = cam.WorldToViewportPoint(world);
            float x = (vp.x - 0.5f) * rect.width;
            float y = (vp.y - 0.5f) * rect.height;

            // Off to the side or behind, the projection blows up or mirrors. There the marker slides along the border
            // by heading instead: right edge at 90 degrees, bottom right corner at 135, bottom centre straight behind.
            Vector3 local = cam.transform.InverseTransformPoint(world);
            float minZ = 0.3f * Mathf.Sqrt(local.x * local.x + local.z * local.z);
            bool projected = local.z > minZ && local.z > 0.05f;
            if (!projected)
            {
                float turn = Mathf.DeltaAngle(G.Player.YawDeg, HudUtil.Bearing(G.Player.Position, target.standPoint));
                float off = Mathf.Abs(turn);
                float focal = halfH / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                x = Mathf.Sign(turn) * rect.width * Mathf.Min(1f, Mathf.Min(off / 40f, (180f - off) / 40f));
                y = Mathf.Clamp(local.y / Mathf.Max(0.05f, minZ) * focal, -rect.height, rect.height);
                y = Mathf.Lerp(y, -rect.height, Mathf.Clamp01((off - 90f) / 45f));
            }

            float left = -halfW + marginLeft, right = halfW - marginSide;
            float bottom = -halfH + marginBottom, top = halfH - marginTop;
            bool inside = projected && x >= left && x <= right && y >= bottom && y <= top;
            nearCentre = inside && Mathf.Abs(x) < 160f && Mathf.Abs(y) < 130f;
            float angle = 0f;   // on screen: the arrow points down at the refuge
            if (!inside)
            {
                float cx = Mathf.Clamp(x, left, right);
                float cy = Mathf.Clamp(y, bottom, top);
                float dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > 1f) angle = Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg;   // 0 = down, 90 = right
                x = cx;
                y = cy;
            }

            var pos = new Vector2(x, y);
            if ((pos - appliedPosition).sqrMagnitude > 0.05f)
            {
                appliedPosition = pos;
                marker.anchoredPosition = pos;
            }
            if (Mathf.Abs(Mathf.DeltaAngle(angle, appliedArrow)) > 0.5f || appliedArrow > 9999f)
            {
                appliedArrow = angle;
                arrowPivot.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            int kind = Mathf.Clamp((int)target.kind, 0, kindNames.Length - 1);
            if (kind != shownIcon)
            {
                shownIcon = kind;
                Sprite s = kindIcons != null && kind < kindIcons.Length ? kindIcons[kind] : null;
                icon.sprite = s;
                icon.enabled = s != null;
            }

            int d = DistanceMetres;
            int line = kind;
            if (target.kind == RefugeKind.Lookout && d < ClimbRange && G.Player.Position.y < target.standPoint.y - 2f) line = 10;
            else if (target.kind == RefugeKind.Shelter && d < 10) line = 11;
            if (line != shownLabel)
            {
                shownLabel = line;
                label.text = line == 10 ? ClimbText : line == 11 ? InsideText : kindNames[kind];
            }
            if (d != shownDistance)
            {
                shownDistance = d;
                distance.text = HudText.Metres(d);
            }
        }
    }
}
