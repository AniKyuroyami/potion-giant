using UnityEngine;

namespace PotionGiant
{
    /// <summary>A refuge reduced to what the fairness maths needs (a copy of the Refuge component's data).</summary>
    public struct RefugeSpot
    {
        public RefugeKind kind;
        public Vector3 point;

        public RefugeSpot(RefugeKind kind, Vector3 point)
        {
            this.kind = kind;
            this.point = point;
        }
    }

    /// <summary>A potion that is already in the giant's hand, in the air or running as a disaster.</summary>
    public struct PotionThreat
    {
        public PotionType type;
        public float landsIn;   // seconds until it lands; negative = landed that long ago
        public float endsIn;    // seconds until its disaster is over
        public Vector3 target;
    }

    /// <summary>How a potion is aimed relative to the player.</summary>
    public enum ThrowRole
    {
        AtPlayer,   // 5-12 m from the player, where he will be when it lands
        Ahead,      // further ahead on the way he is running
        CutOff,     // between the player and the nearest region border
        Neighbour,  // just across the border he is closest to
    }

    /// <summary>Everything ThrowPlanner looks at. One instance is reused, so planning allocates nothing.</summary>
    public sealed class ThrowSituation
    {
        public Vector3 player;
        public Vector3 velocity;
        public float yawDeg;
        public float intensity = 1f;
        public float coldFillMul = 1f;
        public float floodRiseMul = 1f;
        public bool combos;
        public bool telling;                    // the giant's arm is busy with another bottle
        public RefugeSpot[] refuges = new RefugeSpot[0];
        public int refugeCount;
        public readonly PotionThreat[] threats = new PotionThreat[16];
        public int threatCount;

        public bool IsActive(PotionType type)
        {
            for (int i = 0; i < threatCount; i++) if (threats[i].type == type) return true;
            return false;
        }
    }

    /// <summary>The planner's answer for one potion.</summary>
    public struct ThrowPlan
    {
        public bool fair;
        public PotionType type;
        public ThrowRole role;
        public Vector3 target;
        public Region region;
        public float tell;          // seconds the bottle is held up, at least the wave's own tell
        public float tellNeeded;    // what fairness asks for (can be negative: plenty of time)
        public int refuge;          // index into the situation's refuges, or ThrowPlanner.StayPut
        public float travel;        // seconds of running to it
        public bool official;       // that refuge is the advised kind for every potion that is out (HUD and planner agree)
        public float bearingOffset; // for re-aiming until launch
        public float distance01;
    }

    /// <summary>
    /// Decides where a potion lands and whether it may be thrown at all. Pure functions: no scene access, covered by
    /// ThrowPlannerTests (including sweeps over the whole island and simulated runs).
    ///
    /// Aim: the potion comes at the player, 5-12 m from him, led by the way he is running, always on ground he can stand
    /// on and in the region he is in, so the disaster happens where he stands.
    ///
    /// Fairness: a potion is only thrown when the player can get from where he is to ONE place that survives it and
    /// everything else that is out, before the first of them can really hurt him:
    ///     reaction + running time  &lt;=  tell + flight + the disaster's own grace time
    /// The tell is made longer when that is what it takes (up to MaxTell); otherwise another potion is picked. A potion
    /// whose refuge differs from the one the player needs right now is only thrown when the other disaster is over in time.
    /// </summary>
    public static class ThrowPlanner
    {
        /// <summary>Average speed used for planning (walk 4.2 m/s, sprint 7 m/s while the stamina lasts).</summary>
        public const float PlanSpeed = 5f;
        /// <summary>Real ways are longer than straight lines.</summary>
        public const float PathFactor = 1.25f;
        /// <summary>Seconds to see the bottle, read the colour and turn round.</summary>
        public const float ReactionMargin = 1.5f;
        /// <summary>Spare seconds on top when another disaster is already after him: ramps, corners, a wrong turn.</summary>
        public const float RerouteMargin = 1.75f;
        /// <summary>The longest the giant holds a bottle up while other potions are out.</summary>
        public const float MaxTell = 6f;
        /// <summary>With nothing else going on he may wait longer (the player is far from everything).</summary>
        public const float MaxTellAlone = 9f;
        /// <summary>Refuge index meaning "where the player already stands is safe from this".</summary>
        public const int StayPut = -2;
        public const int NoRefuge = -1;

        // ---- aim ----
        public const float MinDistance = 5f, MaxDistance = 12f;
        /// <summary>Landing points keep to this band: off the pit, the road's inner half, the beach and the sea.</summary>
        public const float MinRadius = RegionMap.RoadOuter + 2f, MaxRadius = RegionMap.RegionOuter - 4f;
        /// <summary>Deepest water a potion may land in, below sea level (the player can still wade there).</summary>
        public const float WadingDepth = 0.9f;
        const float HardMinDistance = 4.5f;

        // ---- body ----
        const float EyeHeight = 1.65f;
        const float ClimbSpeed = 2.1f;          // metres of height per second on the lookout ramps
        const float LookoutApproach = 2f;       // seconds to find the foot of the ramp
        const float SlowDepth = 1.2f;           // flood deeper than this halves the player's speed
        const float BreathSeconds = 2.5f;
        const float DryGround = RegionMap.FloodTop + 0.5f;
        const float AboveAcid = RegionMap.AcidTop + 0.35f - EyeHeight;      // ground on which your eyes stay clear of the fog
        const float FloodRiseSeconds = 20f;

        static readonly float[] RoleMin = { MinDistance, 12f, 10f, 14f };
        static readonly float[] RoleMax = { MaxDistance, 22f, 20f, 40f };
        static readonly float[] Fan = { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f, 150f, -150f, 180f };

        // ------------------------------------------------ disasters ------------------------------------------------

        /// <summary>Seconds each disaster runs (the same numbers the disasters use).</summary>
        public static float Duration(PotionType type)
        {
            switch (type)
            {
                case PotionType.Red: return 30f;
                case PotionType.Blue: return 40f;
                case PotionType.Yellow: return 25f;
                case PotionType.Green: return 35f;
                case PotionType.White: return 30f;
                case PotionType.Purple: return 20f;
                case PotionType.Orange: return 25f;
                default: return 28f;
            }
        }

        /// <summary>
        /// Does this spot really survive this potion? The advised kind always does. On top of that: towers and bunkers
        /// do not burn or collapse, and high ground stays above the water and the fog whatever stands on it.
        /// </summary>
        public static bool Survives(RefugeSpot r, PotionType type)
        {
            if (Refuge.Protects(r.kind, type)) return true;
            switch (type)
            {
                case PotionType.Red:
                case PotionType.Purple: return r.kind == RefugeKind.Lookout || r.kind == RefugeKind.Shelter;
                case PotionType.Blue: return r.point.y >= DryGround;
                case PotionType.Green: return r.point.y >= AboveAcid;
                default: return false;
            }
        }

        /// <summary>Is the player already safe from this one where he stands (above the water line, above the fog)?</summary>
        public static bool SafeWhereHeStands(PotionType type, Vector3 player)
        {
            float feet = Mathf.Max(player.y, RegionMap.GroundHeight(player.x, player.z));
            if (type == PotionType.Blue) return feet >= DryGround;
            if (type == PotionType.Green) return feet >= AboveAcid;
            return false;
        }

        /// <summary>Would this potion bother the player at all here? (A flood does not reach the cliffs, acid only fills low ground.)</summary>
        public static bool Matters(PotionType type, Vector3 player) { return !SafeWhereHeStands(type, player); }

        /// <summary>Seconds of running from a position to a refuge, climbing down from a deck included.</summary>
        public static float TravelSeconds(Vector3 from, RefugeSpot to)
        {
            float d = Flat(from, to.point);
            if (d <= 3f && Mathf.Abs(from.y - to.point.y) < 3f) return 0f;
            float seconds = d * PathFactor / PlanSpeed;
            float above = from.y - RegionMap.GroundHeight(from.x, from.z);
            if (above > 3f) seconds += above / ClimbSpeed;
            if (to.kind == RefugeKind.Lookout) seconds += LookoutApproach;
            return seconds;
        }

        /// <summary>
        /// Seconds after landing until the disaster can really hurt somebody who is still on his way to this refuge.
        /// Telegraphed strikes (lightning, meteors, fissures) count from the moment a running player could be boxed in.
        /// </summary>
        public static float Grace(PotionType type, ThrowSituation s, Vector3 impact, RefugeSpot refuge)
        {
            float hits = Mathf.Max(1f, s.intensity);
            switch (type)
            {
                case PotionType.Red:
                    // It catches within 12 m, then jumps at most 8 m every 2 s: the front runs at 4 m/s.
                    return 3f + Mathf.Max(0f, Flat(impact, refuge.point) - 12f) / 4f - Detour(s.player, impact, refuge.point);

                case PotionType.Blue:
                {
                    float low = Mathf.Max(0f, LowestGround(s.player, refuge.point));
                    if (low >= DryGround) return 999f;
                    float mul = Mathf.Max(0.25f, s.floodRiseMul) * (s.combos && s.IsActive(PotionType.Purple) ? 2f : 1f);
                    float wade = FloodSeconds(low + SlowDepth, mul);
                    float under = FloodSeconds(low + EyeHeight, mul) + BreathSeconds;
                    return wade + 0.5f * (under - wade);        // half speed once it is above the waist
                }

                case PotionType.Green:
                {
                    float eye = Mathf.Max(0f, LowestGround(s.player, refuge.point)) + EyeHeight;
                    if (eye >= RegionMap.AcidTop + 0.2f) return 999f;
                    const float start = 0.3f;
                    return Mathf.Clamp01((eye - start) / (RegionMap.AcidTop - start)) * AcidFogDisaster.RiseTime + 1.5f / hits;
                }

                case PotionType.Yellow:     // every second bolt is aimed, one second of warning; high ground is hunted at once
                    return RegionMap.GroundHeight(s.player.x, s.player.z) + EyeHeight > 12f ? (hits < 1.6f ? 6f : 4.5f) : 7f;

                case PotionType.White:      // the cold meter, then 10 HP/s
                    return 6f / Mathf.Max(0.25f, s.coldFillMul) + 2f / hits;

                case PotionType.Purple:     // 1.2 s rings around everything that falls or splits
                    return hits < 2f ? 6f : 5f;

                case PotionType.Orange:     // first rock lands after 2.3 s, 1.6 s of warning each
                    return hits < 2f ? 6.5f : 5f;

                default:                    // 2.5 s telegraph and 2 s spin-up, then it has to catch up with a running player
                    return 4.5f + (hits < 2f ? 4f : 2.5f) - Detour(s.player, impact, refuge.point);
            }
        }

        /// <summary>How long somebody can be on the move while this disaster is already running.</summary>
        public static float Exposure(PotionType type, ThrowSituation s, Vector3 from, RefugeSpot to)
        {
            switch (type)
            {
                case PotionType.White:
                    return 6f / Mathf.Max(0.25f, s.coldFillMul) + 2f / Mathf.Max(1f, s.intensity);
                case PotionType.Blue:
                    return LowestGround(from, to.point) >= DryGround ? 999f : 0f;
                case PotionType.Green:
                    return LowestGround(from, to.point) >= AboveAcid ? 999f : 2f;
                case PotionType.Teal:
                case PotionType.Orange:
                    return 6f;
                default:
                    return 8f;
            }
        }

        /// <summary>Two more seconds when the impact is right in the way.</summary>
        static float Detour(Vector3 player, Vector3 impact, Vector3 refuge)
        {
            float ax = impact.x - player.x, az = impact.z - player.z;
            float bx = refuge.x - player.x, bz = refuge.z - player.z;
            float a = Mathf.Sqrt(ax * ax + az * az), b = Mathf.Sqrt(bx * bx + bz * bz);
            if (a < 0.5f || b < a) return 0f;
            return (ax * bx + az * bz) / (a * b) > 0.7f ? 2f : 0f;
        }

        /// <summary>Seconds until an undisturbed flood reaches a level (the inverse of FloodDisaster.LevelAt).</summary>
        public static float FloodSeconds(float level, float riseMul)
        {
            if (level <= RegionMap.SeaLevel) return 0f;
            float y = level / RegionMap.FloodTop;
            if (y >= 1f) return 999f;
            float x = 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * y) / 3f);       // inverse of x * x * (3 - 2x)
            return x * FloodRiseSeconds / Mathf.Max(0.05f, riseMul);
        }

        /// <summary>Lowest ground on the straight line between two points (seven samples, ends included).</summary>
        public static float LowestGround(Vector3 a, Vector3 b)
        {
            float low = float.MaxValue;
            for (int i = 0; i <= 6; i++)
            {
                float u = i / 6f;
                float x = a.x + (b.x - a.x) * u, z = a.z + (b.z - a.z) * u;
                float r = RegionMap.Radius(x, z);
                if (r < RegionMap.PitRadius + 2f) continue;     // nobody runs through the pit: the road goes round it
                float h = RegionMap.GroundHeight(x, z);
                if (h < low) low = h;
            }
            return low < float.MaxValue ? low : RegionMap.RoadHeight;
        }

        // ------------------------------------------------ fairness ------------------------------------------------

        /// <summary>
        /// Can the player survive this potion on top of everything that is out? Fills in the tell it takes and the refuge
        /// that does it. fair is true when that tell is at most maxTell.
        /// </summary>
        public static ThrowPlan Evaluate(PotionType type, Vector3 impact, float waveTell, float maxTell, ThrowSituation s)
        {
            var plan = new ThrowPlan
            {
                type = type, target = impact, region = RegionMap.RegionAt(impact), refuge = NoRefuge, tellNeeded = float.MaxValue, tell = waveTell,
            };

            // Standing where he is may be enough: above the water, above the fog.
            if (SafeWhereHeStands(type, s.player))
            {
                bool allFine = true;
                for (int i = 0; i < s.threatCount && allFine; i++) allFine = SafeWhereHeStands(s.threats[i].type, s.player);
                if (allFine)
                {
                    plan.fair = true;
                    plan.official = true;
                    plan.refuge = StayPut;
                    plan.tellNeeded = 0f;
                    return plan;
                }
            }

            for (int i = 0; i < s.refugeCount; i++)
            {
                RefugeSpot r = s.refuges[i];
                if (!Survives(r, type)) continue;
                bool official = Refuge.Protects(r.kind, type);
                if (!official && s.threatCount == 0) continue;      // on its own: only what the HUD points at

                float needed = TellNeeded(type, impact, s, r, ref official);
                if (needed >= float.MaxValue) continue;
                // A refuge the HUD advises for all of them wins unless it costs a much longer tell.
                bool better = plan.refuge == NoRefuge
                              || (official && !plan.official && needed <= maxTell)
                              || (official == plan.official && needed < plan.tellNeeded)
                              || (!official && plan.official && plan.tellNeeded > maxTell && needed < plan.tellNeeded);
                if (!better) continue;
                plan.refuge = i;
                plan.tellNeeded = needed;
                plan.travel = TravelSeconds(s.player, r);
                plan.official = official;
            }
            plan.fair = plan.refuge != NoRefuge && plan.tellNeeded <= maxTell;
            plan.tell = Mathf.Max(waveTell, plan.tellNeeded);
            return plan;
        }

        /// <summary>The tell that makes this potion fair with this refuge, float.MaxValue when none does.</summary>
        static float TellNeeded(PotionType type, Vector3 impact, ThrowSituation s, RefugeSpot r, ref bool official)
        {
            float travel = TravelSeconds(s.player, r);
            float wait = 0f;
            for (int i = 0; i < s.threatCount; i++)
            {
                PotionThreat a = s.threats[i];
                if (a.endsIn <= 0.5f) continue;

                if (Survives(r, a.type))
                {
                    if (!Refuge.Protects(r.kind, a.type)) official = false;
                    // He must also get there before the other one hurts him, or be quick if it already does.
                    if (travel <= 0f) continue;
                    float limit = a.landsIn + Grace(a.type, s, a.target, r);
                    if (a.landsIn <= 0f)
                    {
                        // Leaving one refuge for another starts a fresh count; somebody still on the run has used part of it up.
                        float exposure = Exposure(a.type, s, s.player, r);
                        if (!InRefuge(s, a.type)) exposure += a.landsIn;
                        limit = Mathf.Max(limit, exposure);
                    }
                    if (travel + ReactionMargin + RerouteMargin > limit) return float.MaxValue;
                    continue;
                }

                // This refuge does not survive that one. Only possible when he can wait it out in its own refuge first.
                // So he has to be in there already: nobody is sent somewhere else while he is still running for his life.
                if (s.threatCount > 1 || !InRefuge(s, a.type)) return float.MaxValue;
                wait = a.endsIn;
                int hideout = NearestProtected(s, a.type);
                if (hideout >= 0) travel = Mathf.Max(travel, TravelSeconds(s.refuges[hideout].point, r));
                official = Refuge.Protects(r.kind, type);
            }
            return wait + travel + ReactionMargin - WaveMath.FlightDuration - Grace(type, s, impact, r);
        }

        /// <summary>Is he standing in (or within a few steps of) a place that survives this potion?</summary>
        static bool InRefuge(ThrowSituation s, PotionType type)
        {
            if (SafeWhereHeStands(type, s.player)) return true;
            for (int i = 0; i < s.refugeCount; i++)
                if (Survives(s.refuges[i], type) && TravelSeconds(s.player, s.refuges[i]) <= 0f) return true;
            return false;
        }

        static int NearestProtected(ThrowSituation s, PotionType type)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < s.refugeCount; i++)
            {
                if (!Refuge.Protects(s.refuges[i].kind, type)) continue;
                float d = Flat(s.player, s.refuges[i].point);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------ choosing a potion ------------------------------------------------

        /// <summary>
        /// Picks the next potion: the first of order[] that is fair right now. Passes, strictest first: one advised refuge
        /// covers everything and the potion matters where the player stands; any refuge that covers everything; potions the
        /// wave has already used; potions that do not reach him here. used[] may be null.
        /// </summary>
        public static bool Choose(PotionType[] order, int count, bool[] used, ThrowRole role, float bearingOffset, float distance01,
            float waveTell, ThrowSituation s, out ThrowPlan plan)
        {
            float maxTell = s.threatCount == 0 ? MaxTellAlone : MaxTell;
            for (int pass = 0; pass < 5; pass++)
            {
                bool needOfficial = pass == 0 || pass == 2, allowUsed = pass >= 2, needMatters = pass < 4;
                for (int i = 0; i < count; i++)
                {
                    PotionType type = order[i];
                    if (s.IsActive(type)) continue;                                     // one disaster of each kind at a time
                    if (!allowUsed && used != null && used[(int)type]) continue;
                    if (needMatters && !Matters(type, s.player)) continue;
                    ThrowRole r = role == ThrowRole.Neighbour && RegionBound(type) ? ThrowRole.CutOff : role;
                    Vector3 target = LandingPoint(s, r, bearingOffset, distance01);
                    ThrowPlan p = Evaluate(type, target, waveTell, maxTell, s);
                    if (!p.fair || (needOfficial && !p.official)) continue;
                    p.role = r;
                    p.bearingOffset = bearingOffset;
                    p.distance01 = distance01;
                    plan = p;
                    return true;
                }
            }
            plan = default(ThrowPlan);
            return false;
        }

        /// <summary>These only strike inside one region, so they must land in the player's own.</summary>
        public static bool RegionBound(PotionType type)
        {
            return type == PotionType.Purple || type == PotionType.Orange || type == PotionType.Teal;
        }

        // ------------------------------------------------ aim ------------------------------------------------

        /// <summary>
        /// The landing point for a role. bearingOffset (degrees, about -40..40) and distance01 (0..1) are drawn once per
        /// throw, so calling this again while the bottle is held up follows the player without jumping about.
        /// </summary>
        public static Vector3 LandingPoint(ThrowSituation s, ThrowRole role, float bearingOffset, float distance01)
        {
            Vector3 p = s.player;
            float speed = Mathf.Sqrt(s.velocity.x * s.velocity.x + s.velocity.z * s.velocity.z);
            float min = RoleMin[(int)role], max = RoleMax[(int)role];
            float bearing, distance;
            if (role == ThrowRole.CutOff || role == ThrowRole.Neighbour)
            {
                float toBorder;
                bearing = BorderBearing(p, out toBorder) + bearingOffset * 0.5f;
                distance = role == ThrowRole.CutOff ? Mathf.Clamp(toBorder * 0.7f, min, max) : toBorder + 8f + 6f * distance01;
                if (distance > max) { role = ThrowRole.AtPlayer; min = RoleMin[0]; max = RoleMax[0]; }
            }
            else
            {
                bearing = 0f;
                distance = 0f;
            }
            if (role == ThrowRole.AtPlayer || role == ThrowRole.Ahead)
            {
                if (speed > 1f)
                {
                    // Where he will be when the bottle comes down.
                    bearing = Mathf.Atan2(s.velocity.x, s.velocity.z) * Mathf.Rad2Deg + bearingOffset;
                    distance = speed * WaveMath.FlightDuration + (role == ThrowRole.Ahead ? 8f : 0f) - 2f * distance01;
                }
                else
                {
                    bearing = s.yawDeg + bearingOffset * 1.5f;      // standing still: somewhere in front, where he sees it
                    distance = Mathf.Lerp(min, max, distance01);
                }
                distance = Mathf.Clamp(distance, min, max);
            }

            Region home = RegionMap.RegionAt(p);
            bool sameRegion = role != ThrowRole.Neighbour;
            // The wanted spot, then the same distance fanned out to both sides, then nearer and further.
            for (int relax = 0; relax < 2; relax++)
            {
                for (int d = 0; d < 4; d++)
                {
                    float dist = d == 0 ? distance : d == 1 ? Mathf.Lerp(min, max, 0.5f) : d == 2 ? min : max;
                    for (int a = 0; a < Fan.Length; a++)
                    {
                        float rad = (bearing + Fan[a]) * Mathf.Deg2Rad;
                        float x = p.x + Mathf.Sin(rad) * dist, z = p.z + Mathf.Cos(rad) * dist;
                        if (!Landable(x, z)) continue;
                        if (sameRegion && RegionMap.RegionAt(x, z) != home) continue;
                        if (relax == 0 && OnRefuge(s, x, z)) continue;
                        return new Vector3(x, RegionMap.GroundHeight(x, z), z);
                    }
                }
            }
            // He is on the beach or on the inner edge of the road: the nearest landable ground on his own spoke.
            return Nearest(p);
        }

        /// <summary>Solid or wadable ground inside the island's ring of regions.</summary>
        public static bool Landable(float x, float z)
        {
            float r = RegionMap.Radius(x, z);
            return r >= MinRadius && r <= MaxRadius && RegionMap.GroundHeight(x, z) >= RegionMap.SeaLevel - WadingDepth;
        }

        static Vector3 Nearest(Vector3 p)
        {
            float r = RegionMap.Radius(p);
            if (r < 0.5f) { p = new Vector3(0f, 0f, -1f); r = 1f; }
            float want = Mathf.Clamp(r, MinRadius, MaxRadius);
            if (Mathf.Abs(want - r) < HardMinDistance) want = r > 90f ? want - HardMinDistance : want + HardMinDistance;
            float bestX = p.x / r * want, bestZ = p.z / r * want;
            for (int i = 0; i < 24 && !Landable(bestX, bestZ); i++)
            {
                float ang = (i / 2 + 1) * 4f * ((i & 1) == 0 ? 1f : -1f) * Mathf.Deg2Rad;
                float c = Mathf.Cos(ang), s = Mathf.Sin(ang);
                float ux = p.x / r, uz = p.z / r;
                bestX = (ux * c - uz * s) * want;
                bestZ = (ux * s + uz * c) * want;
            }
            return new Vector3(bestX, RegionMap.GroundHeight(bestX, bestZ), bestZ);
        }

        static bool OnRefuge(ThrowSituation s, float x, float z)
        {
            for (int i = 0; i < s.refugeCount; i++)
            {
                Vector3 c = s.refuges[i].point;
                float keep = s.refuges[i].kind == RefugeKind.Clearing ? 10f : 7f;
                float dx = c.x - x, dz = c.z - z;
                if (dx * dx + dz * dz < keep * keep) return true;
            }
            return false;
        }

        /// <summary>Compass bearing (degrees, 0 = +Z) from a point to the nearest region border, and how far it is.</summary>
        public static float BorderBearing(Vector3 p, out float metres)
        {
            Region home = RegionMap.RegionAt(p);
            float off = Mathf.DeltaAngle(RegionMap.CentreAngleDeg(home), RegionMap.BlenderAngleDeg(p.x, p.z));
            float side = off >= 0f ? 1f : -1f;
            float r = RegionMap.Radius(p);
            metres = r * Mathf.Sin(Mathf.Clamp(36f - Mathf.Abs(off), 0f, 36f) * Mathf.Deg2Rad);
            // Straight across the border: at right angles to its spoke, away from the region's middle.
            float spoke = (RegionMap.CentreAngleDeg(home) + side * 36f) * Mathf.Deg2Rad;
            float nx = Mathf.Sin(spoke) * side, nz = -Mathf.Cos(spoke) * side;      // tangent of (-cos, -sin), pointing along +side
            return Mathf.Atan2(nx, nz) * Mathf.Rad2Deg;
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
