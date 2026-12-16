using System;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>Every bonus objective the game can ask for. Which ones fit which potion is decided by ObjectiveTracker.Suits.</summary>
    public enum ObjectiveKind
    {
        NoDamage,           // take no damage this wave
        HealthAbove,        // finish above 50 HP
        VisitRegions,       // set foot in two (later three) regions
        NoSprint,
        NoRoof,             // never take cover under a roof
        NearGiant,          // within 30 m of the giant when a potion lands
        NearImpact,         // within 25 m of where the potion lands
        LookoutAtEnd,       // on a lookout tower when the wave ends
        StoneCircleAtEnd,   // in a stone circle when the wave ends
        ReachPlateau,       // climb the cliffs
        RegionDuring,       // spend time in a dangerous region while the disaster runs
        StayDry,            // flood only
        OutOfAcid,          // acid fog only
        NeverFreeze,        // blizzard only
        BesideFire,         // fire and blizzard
    }

    /// <summary>What an objective needs to know about the player, captured a few times per second. Plain data, so tests can fake it.</summary>
    public struct ObjectiveSample
    {
        public Vector3 position;
        public Region region;
        public float health;
        public float stamina01;
        public bool sheltered;
        public float waterDepth;
        public bool inAcidFog;
        public float cold01;
        public bool nearFire;
        public bool onLookout;
        public bool inStoneCircle;

        /// <summary>Reads G.Player and the refuge registry. Allocation-free.</summary>
        public static ObjectiveSample Capture()
        {
            IPlayer p = G.Player;
            var s = new ObjectiveSample
            {
                position = p.Position,
                health = p.Health,
                stamina01 = p.Stamina01,
                sheltered = p.Sheltered,
                waterDepth = p.WaterDepth,
                inAcidFog = p.InAcidFog,
                cold01 = p.Cold01,
                nearFire = p.NearFire,
            };
            s.region = RegionMap.RegionAt(s.position);
            for (int i = 0; i < Refuge.All.Count; i++)
            {
                Refuge r = Refuge.All[i];
                if (r.kind == RefugeKind.Lookout)
                {
                    // On the deck itself, not under it or on the ramp.
                    if (s.position.y > r.standPoint.y - 1.5f && FlatSqr(s.position, r.standPoint) <= ObjectiveTracker.LookoutRadius * ObjectiveTracker.LookoutRadius) s.onLookout = true;
                }
                else if (r.kind == RefugeKind.Clearing)
                {
                    if (FlatSqr(s.position, r.transform.position) <= ObjectiveTracker.StoneCircleRadius * ObjectiveTracker.StoneCircleRadius) s.inStoneCircle = true;
                }
            }
            return s;
        }

        static float FlatSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }

    /// <summary>
    /// Picks and judges the wave's bonus objective. No MonoBehaviour and no scene access: the Progression component
    /// feeds it samples and game events, the EditMode tests feed it made-up ones. Methods returning bool say whether
    /// the BonusObjective changed in a way the HUD should show.
    /// </summary>
    public class ObjectiveTracker
    {
        public const int KindCount = 15;

        public const float HealthGoal = 50f;
        public const float GiantRange = 30f;
        public const float ImpactRange = 25f;
        public const float RegionSeconds = 10f;
        public const float FireSeconds = 6f;
        public const float LookoutRadius = 6.5f;      // the deck is 7.7 x 9.6 m
        public const float StoneCircleRadius = 9f;
        public const int ManyRegionsFromWave = 4;     // three regions instead of two once waves throw two potions

        // Slips that are forgiven, so a brushed sprint key or an arch overhead does not cost the bonus.
        const float ReactSeconds = 1.5f;              // nothing can fail this soon after the objective appears
        const float SprintSlack = 0.08f;              // share of the stamina bar (about 0.4 s of sprinting)
        const float RoofSlack = 0.75f;
        const float WetDepth = 0.3f;
        const float WetSlack = 1f;
        const float AcidSlack = 0.6f;
        const float FrozenAt = 0.98f;
        const float ProgressStep = 0.05f;             // the HUD hears about progress in 5% steps

        public BonusObjective Current { get; private set; }
        public ObjectiveKind Kind { get; private set; }
        public bool Active { get { return Current != null && Current.state == ObjectiveState.Active; } }

        PotionThrow target;         // the potion the objective is about; null when its colour could not be read
        float age, slip, timer, lastStamina, shownProgress;
        int regionsNeeded;
        readonly bool[] visited = new bool[RegionMap.RegionCount];
        Region goalRegion;

        static readonly string[] during =
        {
            "during the fire", "during the flood", "during the lightning storm", "during the acid fog",
            "during the blizzard", "during the quake", "during the meteor shower", "during the tornado",
        };

        // Two regions per potion where being out during that disaster takes nerve.
        static readonly Region[] braveA =
        {
            Region.Forest, Region.Swamp, Region.Cliffs, Region.Swamp, Region.Cliffs, Region.Village, Region.Cliffs, Region.Cliffs,
        };
        static readonly Region[] braveB =
        {
            Region.Village, Region.Ruins, Region.Forest, Region.Ruins, Region.Swamp, Region.Ruins, Region.Swamp, Region.Village,
        };

        // ------------------------------------------------ picking ------------------------------------------------

        /// <summary>
        /// Does this objective make sense right now? <paramref name="known"/> is false when the bottle's colour is
        /// hidden by fog: only objectives that give nothing away are offered then. Nothing that asks the player to
        /// stand where the potion certainly kills is ever offered.
        /// </summary>
        public static bool Suits(ObjectiveKind kind, bool known, PotionType potion, ObjectiveSample s)
        {
            switch (kind)
            {
                case ObjectiveKind.NoDamage:
                case ObjectiveKind.VisitRegions:
                case ObjectiveKind.NearGiant:
                    return true;
                case ObjectiveKind.HealthAbove:
                    return s.health > HealthGoal + 5f;
            }
            if (!known) return false;
            switch (kind)
            {
                case ObjectiveKind.NoSprint:
                    return potion == PotionType.Red || potion == PotionType.Yellow || potion == PotionType.Green || potion == PotionType.Purple;
                case ObjectiveKind.NoRoof:
                    return !s.sheltered && (potion == PotionType.Red || potion == PotionType.Blue || potion == PotionType.Green
                        || potion == PotionType.White || potion == PotionType.Purple);
                case ObjectiveKind.NearImpact:
                    return potion != PotionType.Teal && potion != PotionType.Orange;
                case ObjectiveKind.LookoutAtEnd:
                    return potion == PotionType.Red || potion == PotionType.Blue || potion == PotionType.Green || potion == PotionType.Purple;
                case ObjectiveKind.StoneCircleAtEnd:
                    return potion == PotionType.Red || potion == PotionType.White || potion == PotionType.Purple;
                case ObjectiveKind.ReachPlateau:
                    return !OnPlateau(s) && (potion == PotionType.Red || potion == PotionType.Blue || potion == PotionType.Green || potion == PotionType.Purple);
                case ObjectiveKind.RegionDuring: return potion != PotionType.Teal;
                case ObjectiveKind.StayDry: return potion == PotionType.Blue;
                case ObjectiveKind.OutOfAcid: return potion == PotionType.Green;
                case ObjectiveKind.NeverFreeze: return potion == PotionType.White;
                case ObjectiveKind.BesideFire: return potion == PotionType.Red || potion == PotionType.White;
                default: return false;
            }
        }

        /// <summary>
        /// Random objective for a wave. <paramref name="first"/> is the wave's first potion (null if unknown).
        /// <paramref name="avoid"/> (last wave's kind, or -1) is not picked again straight away.
        /// </summary>
        public static ObjectiveKind Pick(System.Random rng, PotionThrow first, ObjectiveSample s, int avoid)
        {
            bool known = first != null && !first.colourHidden;
            PotionType potion = first != null ? first.type : PotionType.Red;
            int n = 0;
            for (int i = 0; i < KindCount; i++)
                if (i != avoid && Suits((ObjectiveKind)i, known, potion, s)) n++;
            if (n == 0) return ObjectiveKind.NoDamage;
            int pick = rng != null ? rng.Next(n) : 0;
            for (int i = 0; i < KindCount; i++)
            {
                if (i == avoid || !Suits((ObjectiveKind)i, known, potion, s)) continue;
                if (pick-- == 0) return (ObjectiveKind)i;
            }
            return ObjectiveKind.NoDamage;
        }

        /// <summary>Starts an objective and returns it. One small allocation per wave.</summary>
        public BonusObjective Begin(ObjectiveKind kind, PotionThrow first, int wave, System.Random rng, ObjectiveSample s)
        {
            Clear();
            Kind = kind;
            target = first;
            lastStamina = s.stamina01;
            regionsNeeded = wave >= ManyRegionsFromWave ? 3 : 2;
            PotionType potion = first != null ? first.type : PotionType.Red;
            goalRegion = (rng != null && rng.Next(2) == 1 ? braveB : braveA)[(int)potion];
            Current = new BonusObjective { text = Text(kind, potion, goalRegion, regionsNeeded) };
            return Current;
        }

        public void Clear()
        {
            Current = null;
            target = null;
            age = slip = timer = shownProgress = 0f;
            lastStamina = 1f;
            Array.Clear(visited, 0, visited.Length);
        }

        public static string Text(ObjectiveKind kind, PotionType potion, Region region, int regions)
        {
            switch (kind)
            {
                case ObjectiveKind.NoDamage: return "Take no damage this wave";
                case ObjectiveKind.HealthAbove: return "Finish the wave above 50 HP";
                case ObjectiveKind.VisitRegions: return regions >= 3 ? "Visit three regions this wave" : "Visit two regions this wave";
                case ObjectiveKind.NoSprint: return "Don't sprint this wave";
                case ObjectiveKind.NoRoof: return "Stay out from under roofs this wave";
                case ObjectiveKind.NearGiant: return "Be within 30 m of the giant when a potion lands";
                case ObjectiveKind.NearImpact: return "Be within 25 m of the landing ring when the potion hits";
                case ObjectiveKind.LookoutAtEnd: return "Stand on a lookout tower when the wave ends";
                case ObjectiveKind.StoneCircleAtEnd: return "Stand in a stone circle when the wave ends";
                case ObjectiveKind.ReachPlateau: return "Reach the cliff plateau this wave";
                case ObjectiveKind.RegionDuring: return "Spend 10 s in the " + RegionMap.DisplayName(region) + " " + during[(int)potion];
                case ObjectiveKind.StayDry: return "Keep your feet dry during the flood";
                case ObjectiveKind.OutOfAcid: return "Never breathe the acid fog";
                case ObjectiveKind.NeverFreeze: return "Don't let the cold meter fill up";
                case ObjectiveKind.BesideFire: return "Spend 6 s beside a fire (braziers count)";
                default: return "";
            }
        }

        // ------------------------------------------------ judging ------------------------------------------------

        /// <summary>Call a few times per second while the wave runs.</summary>
        public bool Tick(ObjectiveSample s, float dt)
        {
            if (!Active) return false;
            age += dt;
            bool disasterOn = target != null && target.landed && !target.ended;
            bool disasterOver = target != null && target.ended;
            switch (Kind)
            {
                case ObjectiveKind.VisitRegions:
                    if (InRegion(s)) visited[(int)s.region] = true;
                    int count = 0;
                    for (int i = 0; i < visited.Length; i++) if (visited[i]) count++;
                    return count >= regionsNeeded ? Complete() : Progress(count / (float)regionsNeeded);

                case ObjectiveKind.NoSprint:
                    // Stamina only ever drops while sprinting.
                    float drop = lastStamina - s.stamina01;
                    lastStamina = s.stamina01;
                    if (age > ReactSeconds && drop > 0f) slip += drop;
                    return slip > SprintSlack && Fail();

                case ObjectiveKind.NoRoof:
                    if (age > ReactSeconds && s.sheltered) slip += dt;
                    return slip > RoofSlack && Fail();

                case ObjectiveKind.NearGiant:
                    return Progress(RegionMap.Radius(s.position) <= GiantRange ? 1f : 0f);

                case ObjectiveKind.NearImpact:
                    // The bar may only react once the landing ring is out, or it would give the target away.
                    return target != null && age > target.tellDuration && Progress(WithinImpact(s) ? 1f : 0f);

                case ObjectiveKind.LookoutAtEnd: return Progress(s.onLookout ? 1f : 0f);
                case ObjectiveKind.StoneCircleAtEnd: return Progress(s.inStoneCircle ? 1f : 0f);

                case ObjectiveKind.ReachPlateau:
                    if (OnPlateau(s)) return Complete();
                    return Progress(s.region != Region.Cliffs ? 0f
                        : Mathf.Clamp01((RegionMap.Radius(s.position) - RegionMap.RoadOuter) / (RegionMap.PlateauRadius - 8f - RegionMap.RoadOuter)));

                case ObjectiveKind.RegionDuring:
                    if (disasterOn && s.region == goalRegion && InRegion(s)) timer += dt;
                    if (timer >= RegionSeconds) return Complete();
                    return disasterOver ? Fail() : Progress(timer / RegionSeconds);

                case ObjectiveKind.StayDry:
                    if (disasterOn && s.waterDepth > WetDepth) slip += dt;
                    if (slip > WetSlack) return Fail();
                    return disasterOver && Complete();

                case ObjectiveKind.OutOfAcid:
                    if (disasterOn && s.inAcidFog) slip += dt;
                    if (slip > AcidSlack) return Fail();
                    return disasterOver && Complete();

                case ObjectiveKind.NeverFreeze:
                    if (disasterOn && s.cold01 >= FrozenAt) return Fail();
                    return disasterOver && Complete();

                case ObjectiveKind.BesideFire:
                    if (s.nearFire) timer += dt;
                    return timer >= FireSeconds ? Complete() : Progress(timer / FireSeconds);

                default:
                    return false;
            }
        }

        public bool OnDamaged(float amount)
        {
            return Active && Kind == ObjectiveKind.NoDamage && amount > 0f && Fail();
        }

        public bool OnPotionLanded(PotionThrow t, ObjectiveSample s)
        {
            if (!Active || t == null) return false;
            if (Kind == ObjectiveKind.NearGiant) return RegionMap.Radius(s.position) <= GiantRange && Complete();
            if (Kind == ObjectiveKind.NearImpact && ReferenceEquals(t, target)) return WithinImpact(s) ? Complete() : Fail();
            return false;
        }

        /// <summary>The wave is over and the player is alive: settles whatever is still open. True if it ended up completed.</summary>
        public bool OnWaveSurvived(ObjectiveSample s)
        {
            if (Current == null) return false;
            if (Active)
            {
                bool done;
                switch (Kind)
                {
                    case ObjectiveKind.NoDamage:
                    case ObjectiveKind.NoSprint:
                    case ObjectiveKind.NoRoof:
                    case ObjectiveKind.StayDry:
                    case ObjectiveKind.OutOfAcid:
                    case ObjectiveKind.NeverFreeze:
                        done = true;
                        break;
                    case ObjectiveKind.HealthAbove: done = s.health > HealthGoal; break;
                    case ObjectiveKind.LookoutAtEnd: done = s.onLookout; break;
                    case ObjectiveKind.StoneCircleAtEnd: done = s.inStoneCircle; break;
                    case ObjectiveKind.ReachPlateau: done = OnPlateau(s); break;
                    default: done = false; break;
                }
                if (done) Complete(); else Fail();
            }
            return Current.state == ObjectiveState.Completed;
        }

        /// <summary>The run ended before the objective was decided.</summary>
        public bool Abandon() { return Active && Fail(); }

        bool WithinImpact(ObjectiveSample s)
        {
            float dx = s.position.x - target.target.x, dz = s.position.z - target.target.z;
            return dx * dx + dz * dz <= ImpactRange * ImpactRange;
        }

        /// <summary>Properly inside a region: the ring road belongs to none of them.</summary>
        static bool InRegion(ObjectiveSample s)
        {
            float r = RegionMap.Radius(s.position);
            return r > RegionMap.RoadOuter && r <= RegionMap.CoastRadius;
        }

        static bool OnPlateau(ObjectiveSample s)
        {
            return RegionMap.OnCliffPlateau(s.position) && s.position.y > RegionMap.PlateauHeight - 4f;
        }

        bool Complete()
        {
            Current.state = ObjectiveState.Completed;
            Current.progress01 = 1f;
            return true;
        }

        bool Fail()
        {
            Current.state = ObjectiveState.Failed;
            Current.progress01 = 0f;
            return true;
        }

        bool Progress(float value)
        {
            Current.progress01 = value;
            float diff = value - shownProgress;
            if (diff > -ProgressStep && diff < ProgressStep) return false;
            shownProgress = value;
            return true;
        }
    }
}
