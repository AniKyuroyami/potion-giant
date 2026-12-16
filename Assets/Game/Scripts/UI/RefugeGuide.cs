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
        [Tooltip("Indexed by RefugeKind: Lookout, Shelter, Clearing.")] public Sprite[] kindIcons = new Sprite[3];
        [Tooltip("Metres above the stand point the marker hovers.")] public float hoverHeight = 2.6f;
        public float marginSide = 110f;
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
        static readonly string[] kindNames = { "LOOKOUT TOWER", "STONE SHELTER", "STONE CIRCLE" };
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
            if (target != null) DistanceMetres = Mathf.RoundToInt(HudUtil.FlatDistance(G.Player.Position, target.standPoint));

            HudUtil.Fade(safeGroup, SafeHere ? 1f : 0f, 5f, dt);
            HudUtil.SetScale(safePop, ref appliedSafeScale, 1f + 0.14f * HudUtil.Pop(Time.time - safePopTime, 0.35f));
        }

        // The camera moves in LateUpdate (head bob, shake), so the marker follows it there.
        void LateUpdate()
        {
            bool show = target != null && !SafeHere;
            HudUtil.Fade(markerGroup, show ? 1f : 0f, 6f, Time.deltaTime);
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
                bool safe = IsSafeFrom(t.type);
                if (!safe) allSafe = false;
                int score = urgency[Mathf.Clamp((int)t.type, 0, urgency.Length - 1)];
                if (!safe) score += 100;
                if (Affects(t)) score += 50;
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
            for (int i = 0; i < all.Count; i++)
            {
                Refuge r = all[i];
                if (r == null || !Refuge.Protects(r.kind, threat.type)) continue;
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
                if (r.beacon != null) HudUtil.SetActive(r.beacon, true);
                DistanceMetres = Mathf.RoundToInt(HudUtil.FlatDistance(G.Player.Position, r.standPoint));
            }
        }

        /// <summary>False for a local disaster far away from the player: it still gets a marker, but others go first.</summary>
        static bool Affects(PotionThrow t)
        {
            IPlayer p = G.Player;
            switch (t.type)
            {
                case PotionType.Purple: return p.Region == t.region;
                case PotionType.Red:
                case PotionType.Orange:
                    return p.Region == t.region || HudUtil.FlatDistance(p.Position, t.target) < 70f;
                default: return true;
            }
        }

        /// <summary>Is the player standing somewhere this potion cannot hurt? Matches the rules the disasters use.</summary>
        bool IsSafeFrom(PotionType type)
        {
            IPlayer p = G.Player;
            switch (type)
            {
                case PotionType.Blue:     // any ground or deck above the top of the flood: tower, cliff plateau
                    return p.Position.y > RegionMap.FloodTop + 0.3f;
                case PotionType.Green:    // a metre of margin: at 5 m the fog is survivable but laps at your chin
                    return p.EyePosition.y > RegionMap.AcidTop + 1f;
                case PotionType.Yellow:
                case PotionType.Orange:
                case PotionType.Teal:
                    return p.Sheltered;
                case PotionType.White:
                    return p.Sheltered || p.NearFire;
                default:                  // fire, quake: inside a stone circle
                    return InClearing(p.Position);
            }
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
            Vector3 vp = cam.WorldToViewportPoint(world);
            Rect rect = area.rect;
            float halfW = rect.width * 0.5f, halfH = rect.height * 0.5f;
            float x = (vp.x - 0.5f) * rect.width;
            float y = (vp.y - 0.5f) * rect.height;
            bool behind = vp.z <= 0.05f;
            if (behind)
            {
                // Behind the camera the projection is mirrored; push it to the bottom / side the player should turn to.
                x = -x;
                y = -Mathf.Abs(y) - halfH;
            }

            float left = -halfW + marginSide, right = halfW - marginSide;
            float bottom = -halfH + marginBottom, top = halfH - marginTop;
            bool inside = !behind && x >= left && x <= right && y >= bottom && y <= top;
            float angle = 0f;   // arrow points down at the refuge
            if (!inside)
            {
                // Straight up the screen under the compass (a tower deck seen from its foot) only clamps the height.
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
