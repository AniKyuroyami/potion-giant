#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PotionGiant.Dev
{
    /// <summary>
    /// Dev only. AutoPlaytest step 3 (every potion at a safe and a deadly spot, with the performance samples of 8),
    /// step 4 (weather), step 6 (pause) and step 7 (quit to the menu). Step 5 is in AutoPlaytestRun.cs.
    ///
    /// The run keeps throwing its own potions while the scripted ones are tested. They are ended one frame after they
    /// land (see policing in AutoPlaytest.cs). A natural potion of the SAME type replaces the one under test, because
    /// there is only one Disaster per type: such an attempt is detected as interrupted and repeated.
    /// </summary>
    public partial class AutoPlaytest
    {
        const int MaxAttempts = 3;
        const float MaxAverageFrameMs = 33f;
        const float PerfWindowSeconds = 3f;

        // ---- result of the last Watch ----
        bool watchInterrupted;          // a natural potion of the same type took the disaster over, or it ended early
        bool watchTimedOut;             // it never ended
        bool watchSheltered;            // G.Player.Sheltered at the disaster's peak

        // ---- performance samples, indexed by PotionType ----
        readonly float[] perfAverageMs = new float[PotionCatalog.Count];
        readonly float[] perfWorstMs = new float[PotionCatalog.Count];
        readonly int[] perfFrames = new int[PotionCatalog.Count];
        readonly int[] perfParticles = new int[PotionCatalog.Count];

        /// <summary>False (with a FAIL line) when the player or the game flow is missing: nothing can be driven then.</summary>
        static bool CanDrive(string what)
        {
            if (G.Player.Exists && !(G.Flow is NullFlow)) return true;
            PlaytestReport.Fail(what + " not run: " + (G.Player.Exists ? "" : "there is no player in the scene. ") +
                (G.Flow is NullFlow ? "There is no game flow in the scene." : ""));
            return false;
        }

        bool OverBudget(float budget, string what)
        {
            if (Elapsed <= budget) return false;
            PlaytestReport.Fail(what + ": not run, earlier steps used up the time (" + F(Elapsed) + " s of " + F(budget) + " s)");
            return true;
        }

        // ====================================================================================================
        //  3. potions
        // ====================================================================================================

        IEnumerator StepPotions()
        {
            if (!CanDrive("the potion tests")) yield break;
            policing = true;
            lockClear = true;
            SetTimeScale(ScriptedTimeScale);
            yield return Restart(true, "the spawn checks");

            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                var type = (PotionType)i;
                if (OverBudget(BudgetPotions, Label(type))) continue;
                if (Disaster.Get(type) == null)
                {
                    PlaytestReport.Fail(Label(type) + ": not tested, the scene has no disaster for it");
                    continue;
                }
                // Its own RunSafe: a harness fault in one potion does not cost the other seven.
                yield return RunSafe("3." + (i + 1) + " " + Label(type), PotionTest(type));
            }
            PlaytestReport.Section("8. Performance during the potion tests");
            ReportPerformance();
        }

        IEnumerator PotionTest(PotionType type)
        {
            yield return SafeTest(type);
            yield return DeadlyTest(type);
            yield return Restart(true, Label(type) + (winDied ? " (the player had died)" : " (stopped while it was running)"));
        }

        static Region SafeRegion(PotionType type)
        {
            switch (type)
            {
                case PotionType.Red: return Region.Forest;
                case PotionType.Blue: return Region.Swamp;
                case PotionType.Yellow: return Region.Cliffs;
                case PotionType.Green: return Region.Swamp;
                case PotionType.White: return Region.Cliffs;
                case PotionType.Purple: return Region.Village;
                case PotionType.Orange: return Region.Village;
                default: return Region.Ruins;
            }
        }

        static RefugeKind SafeKind(PotionType type)
        {
            switch (type)
            {
                case PotionType.Red:
                case PotionType.Purple: return RefugeKind.Clearing;
                case PotionType.Blue:
                case PotionType.Green: return RefugeKind.Lookout;
                default: return RefugeKind.Shelter;
            }
        }

        /// <summary>Seconds after landing at which the disaster looks its worst (for the screenshot).</summary>
        static float PeakTime(PotionType type)
        {
            switch (type)
            {
                case PotionType.Red: return 14f;
                case PotionType.Blue: return 24f;       // 12 m, held from 20 to 30 s
                case PotionType.Yellow: return 12f;
                case PotionType.Green: return 27f;      // fully risen at 25 s
                case PotionType.White: return 14f;
                case PotionType.Purple: return 10f;
                case PotionType.Orange: return 12f;
                default: return 13f;
            }
        }

        // ---------------------------------------------- throwing ----------------------------------------------

        /// <summary>Throws the potion under test. throwOk says whether the flow took it; myThrow is then set.</summary>
        IEnumerator ThrowPotion(PotionType type, Region region)
        {
            throwOk = false;
            landOk = false;
            landWaited = 0f;
            myThrow = null;
            myDisaster = null;
            myLaunched = false;
            myLanded = false;

            // Let a natural potion of the same type land (and be ended) first, or it would replace ours.
            yield return WaitFor(() => !HasActiveThrow(type) && !Disaster.IsRunning(type), 8f);
            if (!G.Flow.RunActive) yield break;

            pendingType = type;
            expecting = true;
            G.Flow.DebugThrow(type, region);
            if (myThrow == null) yield return WaitFor(() => myThrow != null, 1f);
            if (myThrow == null) myThrow = FindActiveThrow(type);
            expecting = false;
            throwOk = myThrow != null;
        }

        /// <summary>Waits until the potion under test has landed. landOk = its disaster has begun.</summary>
        IEnumerator AwaitLanding(PotionType type)
        {
            float gameSeconds = myThrow.tellDuration + myThrow.flightDuration;
            float timeout = gameSeconds / Mathf.Max(0.05f, desiredTimeScale) * 2f + 4f;
            yield return WaitFor(() => myLanded || winDied || !G.Flow.RunActive, timeout);
            landWaited = waitTook;
            if (myLanded && myDisaster == null)
            {
                Disaster d = Disaster.Get(type);
                if (d != null && IsMineThrow(d.Throw)) myDisaster = d;
            }
            landOk = myLanded && myDisaster != null;
        }

        string LandingProblem()
        {
            return (myLaunched ? "it was launched but never landed" : "it was never launched") + " (waited " + F(landWaited) + " s at x" +
                F(desiredTimeScale) + ", phase " + G.Flow.Phase + ")";
        }

        /// <summary>
        /// Follows the running disaster to its end, or (stopOnDamage) until the player has clearly been hurt by it.
        /// Takes a screenshot at the peak and, at safe spots, samples frame times and live particles.
        /// </summary>
        IEnumerator Watch(PotionType type, bool stopOnDamage, string shotName)
        {
            watchInterrupted = false;
            watchTimedOut = false;
            watchSheltered = false;

            Disaster d = myDisaster;
            float peak = Mathf.Min(PeakTime(type), d.Duration * 0.8f);
            float cap = d.Duration / Mathf.Max(0.05f, desiredTimeScale) * 2.5f + 6f;
            float real = 0f;
            bool shotTaken = stopOnDamage;          // deadly spots get their screenshot when the damage arrives

            int index = (int)type;
            bool sampling = !stopOnDamage;
            float sampleFrom = Mathf.Max(1.5f, peak - 7f);
            float sampleSum = 0f, sampleWorst = 0f;
            int sampleCount = 0, particles = 0, skipFrames = 1;

            while (true)
            {
                TrackHealth();
                if (winDied || !IsMine(d) || !d.Running) break;
                if (stopOnDamage && RelevantDamage(type) >= ConfirmDamage) break;
                if (real >= cap) { watchTimedOut = true; break; }

                if (!shotTaken && d.Elapsed >= peak)
                {
                    shotTaken = true;
                    watchSheltered = G.Player.Sheltered;
                    yield return Shot(shotName);
                    skipFrames = 2;                 // the capture itself must not count as a slow frame
                    continue;
                }

                yield return null;
                real += RealDt;

                if (!sampling || d.Elapsed < sampleFrom) continue;
                if (skipFrames > 0) { skipFrames--; continue; }
                float ms = Time.unscaledDeltaTime * 1000f;
                sampleSum += ms;
                if (ms > sampleWorst) sampleWorst = ms;
                if (sampleCount % 5 == 0) particles = Mathf.Max(particles, CountParticles());
                sampleCount++;
                if (sampleSum >= PerfWindowSeconds * 1000f) sampling = false;
            }
            TrackHealth();

            // Elapsed keeps its last value after End(), so a disaster that ran its full course is easy to tell apart.
            watchInterrupted = !winDied && !watchTimedOut && (!IsMine(d) || (!d.Running && d.Elapsed < d.Duration - 0.5f));

            if (!stopOnDamage && sampleCount > 0)
            {
                perfAverageMs[index] = sampleSum / sampleCount;
                perfWorstMs[index] = sampleWorst;
                perfFrames[index] = sampleCount;
                perfParticles[index] = particles;
            }
        }

        string CutShortReason()
        {
            if (winDied) return "the player died of " + winKilledBy + ", which is not part of this potion";
            return "a natural potion of the same type took over";
        }

        string DriftNote(Vector3 spot)
        {
            float drift = FlatDist(G.Player.Position, spot);
            return drift > 2f ? "; NOTE the player ended up " + F(drift) + " m off the spot" : "";
        }

        // ---------------------------------------------- safe spot ----------------------------------------------

        IEnumerator SafeTest(PotionType type)
        {
            RefugeKind kind = SafeKind(type);
            string label = Label(type) + ": safe spot ";
            PlaytestReport.Check(Refuge.Protects(kind, type), label + "- Refuge.Protects says a " + kind + " is the refuge for it");

            Refuge refuge = FindRefuge(kind, SafeRegion(type));
            if (refuge == null) { PlaytestReport.Fail(label + "not tested: the scene has no " + kind + " refuge"); yield break; }
            Vector3 spot = refuge.standPoint;
            Region region = RegionMap.RegionAt(spot);       // thrown at the player's own region it lands within 25 m
            string where = "'" + refuge.name + "' (" + kind + ", " + region + ")";

            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                bool last = attempt == MaxAttempts;
                yield return EnsureRunning();
                G.Player.Heal(999f);
                yield return Park(spot, YawTowards(spot, RegionMap.Point(region, 85f)));
                string parkNote = ParkNote(spot);

                yield return ThrowPotion(type, region);
                if (!throwOk)
                {
                    if (!last && !G.Flow.RunActive) continue;
                    PlaytestReport.Fail(label + "not tested: G.Flow.DebugThrow(" + type + ", " + region + ") raised no PotionTell");
                    yield break;
                }
                Vector3 impact = myThrow.target;
                if (!TargetValid(impact)) PlaytestReport.Fail(label + "- the landing point " + V(impact) + " is not on the island");
                if (FlatDist(G.Player.Position, lastParkFeet) > 1.5f) yield return Park(lastParkFeet, lastParkYaw);
                G.Player.Teleport(G.Player.Position, YawTowards(spot, impact));     // face the impact for the screenshot

                BeginWindow();
                yield return AwaitLanding(type);
                if (!landOk)
                {
                    if (!last && (winDied || !G.Flow.RunActive)) continue;
                    PlaytestReport.Fail(label + "not tested: " + LandingProblem());
                    yield break;
                }

                yield return Watch(type, false, PotionCatalog.DisasterName(type) + " peak");
                bool diedOfIt = winDied && IsRelevant(winKilledBy, type);
                bool cutShort = !diedOfIt && (winDied || watchInterrupted);
                if (cutShort && !last)
                {
                    PlaytestReport.Info(label + "- attempt " + attempt + " was cut short (" + CutShortReason() + "), trying again");
                    continue;
                }

                float lost = RelevantDamage(type);
                string facts = where + ", impact " + F(FlatDist(spot, impact)) + " m away: " + DamageSummary() + ", lowest health " +
                    F(winMinHealth) + (kind == RefugeKind.Shelter ? ", Sheltered " + watchSheltered : "") + parkNote + DriftNote(spot) + ForeignNote();
                if (cutShort && lost <= Tolerance)
                    PlaytestReport.Warn(label + "inconclusive after " + attempt + " attempts (" + CutShortReason() + ") - " + facts);
                else
                    PlaytestReport.Check(!diedOfIt && lost <= Tolerance, label + (diedOfIt ? "KILLS the player" : lost <= Tolerance ? "holds" : "does not hold") + " - " + facts);

                float unexplained = winStartHealth - winMinHealth - TotalDamage();
                if (unexplained > Tolerance)
                    PlaytestReport.Fail(label + "- health fell by " + F(unexplained) + " HP without a PlayerDamaged event");
                if (watchTimedOut)
                    PlaytestReport.Fail(Label(type) + ": still running long after its " + F(myDisaster.Duration) + " s were over");
                else if (!winDied)
                    yield return LeakCheck(type);
                yield break;
            }
        }

        /// <summary>The disaster has ended: the world hazards must go back to neutral by themselves.</summary>
        IEnumerator LeakCheck(PotionType type)
        {
            string label = Label(type) + ": ";
            yield return WaitFor(() => !Disaster.AnyRunning && HazardProblems(true).Length == 0, 3f);
            if (waitOk)
            {
                PlaytestReport.Pass(label + "hazards are back to neutral after it ended");
            }
            else
            {
                string leaked = HazardProblems(false);
                string running = RunningDisasters();
                if (leaked.Length > 0 || running.Length > 0)
                    PlaytestReport.Fail(label + "a hazard leaked after it ended: " + leaked + (running.Length > 0 ? "still running: " + running : ""));
                else
                    PlaytestReport.Warn(label + "left behind after it ended: " + HazardProblems(true));
            }

            // Burning things may smoulder on for a few seconds, then every flame has to be gone.
            yield return WaitFor(() => FireSources.HarmfulCount == 0, 5f);
            if (!waitOk) PlaytestReport.Warn(label + FireSources.HarmfulCount + " harmful FireSources still burn " + F(waitTook * desiredTimeScale) + " game seconds after it ended");
        }

        // ---------------------------------------------- deadly spot ----------------------------------------------

        IEnumerator DeadlyTest(PotionType type)
        {
            string label = Label(type) + ": deadly spot ";
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                bool last = attempt == MaxAttempts;
                // A fresh map: the safe test has just burnt or flattened this one.
                yield return Restart(false, "before the " + Label(type) + " deadly test");
                yield return EnsureRunning();

                Region region;
                Vector3 spot;
                string where;
                if (!DeadlySpot(type, out region, out spot, out where))
                {
                    PlaytestReport.Fail(label + "not tested: " + where);
                    yield break;
                }
                yield return Park(spot, YawTowards(spot, RegionMap.Point(region, 85f)));
                yield return ThrowPotion(type, region);
                if (!throwOk)
                {
                    if (!last && !G.Flow.RunActive) continue;
                    PlaytestReport.Fail(label + "not tested: G.Flow.DebugThrow(" + type + ", " + region + ") raised no PotionTell");
                    yield break;
                }
                Vector3 impact = myThrow.target;
                MoveToImpact(type, impact, ref spot, ref where);
                yield return Park(spot, YawTowards(spot, impact));
                string parkNote = ParkNote(spot);

                G.Player.Heal(999f);
                BeginWindow();
                yield return AwaitLanding(type);
                if (!landOk)
                {
                    if (!last && (winDied || !G.Flow.RunActive)) continue;
                    PlaytestReport.Fail(label + "not tested: " + LandingProblem());
                    yield break;
                }

                yield return Watch(type, true, "");
                float lost = RelevantDamage(type);
                bool diedOfIt = winDied && IsRelevant(winKilledBy, type);
                bool hurt = diedOfIt || lost >= ConfirmDamage;
                if (!hurt && (winDied || watchInterrupted) && !last)
                {
                    PlaytestReport.Info(label + "- attempt " + attempt + " was cut short (" + CutShortReason() + "), trying again");
                    continue;
                }

                string facts = where + ", impact " + F(FlatDist(spot, impact)) + " m away: " + DamageSummary() +
                    (winFirstDamageAfter >= 0f ? ", first hit " + F(winFirstDamageAfter) + " s after the throw was seen" : "") +
                    (winDied ? ", killed by " + winKilledBy : "") + parkNote + ForeignNote();
                if (hurt)
                {
                    PlaytestReport.Pass(label + "hurts - " + facts);
                    yield return Shot(PotionCatalog.DisasterName(type) + " deadly");
                }
                else if (winDied || watchInterrupted)
                    PlaytestReport.Warn(label + "inconclusive after " + attempt + " attempts (" + CutShortReason() + ") - " + facts);
                else
                    PlaytestReport.Fail(label + "does not hurt (expected at least " + F(ConfirmDamage) + " HP) - " + facts + DriftNote(spot));
                yield break;
            }
        }

        /// <summary>Where to stand before the throw. The potion then lands within 25 m, in the same region.</summary>
        static bool DeadlySpot(PotionType type, out Region region, out Vector3 spot, out string where)
        {
            spot = Vector3.zero;
            where = "";
            bool found;
            switch (type)
            {
                case PotionType.Red:
                {
                    region = Region.Forest;
                    MapObject tree = DensestTree(region);
                    if (tree == null) { where = "no standing tree in the Forest"; return false; }
                    spot = BesideTree(tree, Vector3.zero);
                    where = "beside '" + tree.name + "'";
                    return true;
                }
                case PotionType.Blue:
                case PotionType.Green:
                    region = Region.Swamp;
                    found = FindOpenGround(region, false, Vector3.zero, 3f, -0.2f, 2.5f, 45f, 135f, out spot) ||
                            FindOpenGround(region, false, Vector3.zero, 1.2f, -1f, 3f, 40f, 140f, out spot);
                    where = found ? "swamp ground at " + V(spot) : "no open swamp ground found";
                    return found;
                case PotionType.Yellow:
                {
                    region = Region.Cliffs;
                    Refuge tower = FindRefuge(RefugeKind.Lookout, region);
                    if (tower == null) { where = "the scene has no lookout tower"; return false; }
                    spot = tower.standPoint;
                    region = RegionMap.RegionAt(spot);
                    where = "on top of '" + tower.name + "' (" + region + ")";
                    return true;
                }
                case PotionType.White:
                    region = Region.Cliffs;
                    found = FindOpenGround(region, false, Vector3.zero, 8f, 17f, 26f, 100f, 140f, out spot) ||
                            FindOpenGround(region, false, Vector3.zero, 3f, 15f, 30f, 96f, 145f, out spot);
                    where = found ? "open cliff plateau at " + V(spot) : "no open cliff plateau found";
                    return found;
                case PotionType.Purple:
                {
                    region = Region.Village;
                    MapObject house = NearestHouse(region, RegionMap.Point(region, 75f));
                    if (house == null) { where = "no standing house in the Village"; return false; }
                    spot = AgainstHouse(house);
                    where = "against the wall of '" + house.name + "'";
                    return true;
                }
                default:    // Orange, Teal
                    region = Region.Village;
                    found = FindOpenGround(region, false, Vector3.zero, 6f, 3f, 8f, 45f, 130f, out spot) ||
                            FindOpenGround(region, false, Vector3.zero, 2.5f, 2f, 10f, 40f, 140f, out spot);
                    where = found ? "open village ground at " + V(spot) : "no open village ground found";
                    return found;
            }
        }

        /// <summary>Once the landing point is known: fire is tested at the nearest tree to it, the tornado 10 m from it.</summary>
        static void MoveToImpact(PotionType type, Vector3 impact, ref Vector3 spot, ref string where)
        {
            if (type == PotionType.Red)
            {
                MapObject tree = NearestTree(impact, 45f);
                if (tree == null) return;
                spot = BesideTree(tree, impact);
                where = "beside '" + tree.name + "', " + F(tree.FlatDistance(impact)) + " m from the impact";
            }
            else if (type == PotionType.Teal)
            {
                spot = RingSpot(impact, 10f);
                where = "open ground at " + V(spot);
            }
        }

        /// <summary>The tree of a region with the most other trees within 10 m: anything thrown there lands in wood.</summary>
        static MapObject DensestTree(Region region)
        {
            MapObject best = null;
            int bestCount = -1;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || m.destroyed || !m.IsTreeLike || RegionMap.RegionAt(m.Position) != region) continue;
                float r = RegionMap.Radius(m.Position);
                if (r < 45f || r > 135f) continue;
                int count = 0;
                for (int k = 0; k < all.Count; k++)
                {
                    MapObject other = all[k];
                    if (other != null && other != m && other.IsTreeLike && other.FlatDistance(m.Position) <= 10f) count++;
                }
                if (count > bestCount) { bestCount = count; best = m; }
            }
            return best;
        }

        // ---------------------------------------------- 8. performance ----------------------------------------------

        void ReportPerformance()
        {
            int busiest = -1;
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                if (perfFrames[i] == 0) continue;
                PlaytestReport.Line("PERF", Label((PotionType)i) + ": average " + F(perfAverageMs[i]) + " ms, worst " + F(perfWorstMs[i]) + " ms over " +
                    perfFrames[i] + " frames, up to " + perfParticles[i] + " live particles");
                if (busiest < 0 || perfParticles[i] > perfParticles[busiest] ||
                    (perfParticles[i] == perfParticles[busiest] && perfAverageMs[i] > perfAverageMs[busiest])) busiest = i;
            }
            if (busiest < 0) { PlaytestReport.Fail("performance: no disaster ran long enough to be sampled"); return; }

            PlaytestReport.Check(perfAverageMs[busiest] <= MaxAverageFrameMs, "performance: the busiest disaster, " + Label((PotionType)busiest) + ", averages " +
                F(perfAverageMs[busiest]) + " ms per frame (limit " + F(MaxAverageFrameMs) + "), worst " + F(perfWorstMs[busiest]) + " ms, " +
                perfParticles[busiest] + " particles");
            if (perfParticles[busiest] > 2000) PlaytestReport.Warn("performance: " + perfParticles[busiest] + " live particles is over the 2000 budget");
            PlaytestReport.Info("performance: measured inside the editor at x" + F(ScriptedTimeScale) + " (" + F(ScriptedTimeScale) +
                " times the physics steps), editor window " + (Application.isFocused ? "focused" : "NOT focused") + ", quality " + G.Settings.quality +
                ", " + Screen.width + "x" + Screen.height + " Game view");
        }

        // ====================================================================================================
        //  4. weather
        // ====================================================================================================

        IEnumerator StepWeather()
        {
            if (!CanDrive("the weather tests") || OverBudget(BudgetWeather, "weather")) yield break;
            if (G.Weather is NullWeather) { PlaytestReport.Fail("weather: not tested, there is no weather system in the scene"); yield break; }

            lockClear = false;
            policing = true;
            SetTimeScale(WeatherTimeScale);
            yield return EnsureRunning();
            Vector3 road = RegionMap.Point(Region.Village, 26.5f);
            yield return Park(road, YawTowards(road, RegionMap.Point(Region.Forest, 85f)));

            float clearVisibility = 0f;
            for (int i = 0; i < 6; i++)
            {
                var kind = (WeatherKind)i;
                yield return EnsureRunning();
                G.Weather.Force(kind);
                yield return WaitReal(0.25f);
                PlaytestReport.Check(G.Weather.Current == kind, "weather: Force(" + kind + ") makes it the current state (is " + G.Weather.Current + ")");

                yield return WaitFor(FogFollowsWeather, 1.5f);
                WeatherModifiers mods = G.Weather.Mods;
                PlaytestReport.Check(waitOk, "weather: " + kind + " fog ends at " + F(RenderSettings.fogEndDistance) + " m for a visibility of " + F(mods.visibility) +
                    " m" + (RenderSettings.fog ? "" : " - RenderSettings.fog is OFF") +
                    (Hazards.VisibilityCap < float.MaxValue ? " (capped at " + F(Hazards.VisibilityCap) + " m by a disaster)" : ""));

                string rule = WeatherRuleProblem(kind, mods, ref clearVisibility);
                PlaytestReport.Check(rule.Length == 0, "weather: " + kind + " changes the rules as designed" + (rule.Length == 0 ? "" : " - " + rule));
                if (kind != WeatherKind.Clear && kind != WeatherKind.Overcast) yield return Shot("weather " + kind);
            }
            G.Weather.Force(WeatherKind.Clear);
        }

        static bool FogFollowsWeather()
        {
            float expected = Mathf.Min(G.Weather.Mods.visibility, Hazards.VisibilityCap);
            float end = RenderSettings.fogEndDistance;
            return RenderSettings.fog && end >= expected * 0.6f && end <= expected * 1.6f;
        }

        /// <summary>Empty when the state's gameplay modifiers point the way HANDOFF section 5 says (not the exact numbers).</summary>
        static string WeatherRuleProblem(WeatherKind kind, WeatherModifiers m, ref float clearVisibility)
        {
            switch (kind)
            {
                case WeatherKind.Clear:
                    clearVisibility = m.visibility;
                    return m.visibility >= 200f ? "" : "visibility is only " + F(m.visibility) + " m";
                case WeatherKind.Rain:
                    if (m.fireSpreadIntervalMul <= 1f) return "fire does not spread slower";
                    return m.floodRiseSpeedMul > 1f ? "" : "the flood does not rise faster";
                case WeatherKind.Fog:
                    if (m.visibility >= clearVisibility * 0.5f) return "visibility " + F(m.visibility) + " m is not much less than in clear weather";
                    return m.colourReadRange < 1000f ? "" : "the bottle colour stays readable at any distance";
                case WeatherKind.Storm:
                    if (G.Weather.WindAt(G.Player.Position).magnitude < 0.2f) return "there is no wind";
                    return m.lightningRateMul > 1f ? "" : "lightning is not more frequent";
                case WeatherKind.Snow:
                    if (m.coldFillMul <= 1f) return "the cold meter does not fill faster";
                    if (!m.pondsFrozen) return "the ponds are not frozen";
                    return Hazards.WaterFrozen ? "" : "Mods.pondsFrozen is set but Hazards.WaterFrozen is not";
                default:
                    return "";
            }
        }

        // ====================================================================================================
        //  6. pause
        // ====================================================================================================

        IEnumerator StepPause()
        {
            if (!CanDrive("the pause test")) yield break;
            policing = false;
            lockClear = false;
            SetTimeScale(1f);
            yield return EnsureRunning();

            pauseExpected = true;
            G.Flow.SetPaused(true);
            yield return Frames(2);
            PlaytestReport.Check(G.Flow.Paused && Time.timeScale == 0f, "pause: SetPaused(true) stops the game (Paused " + G.Flow.Paused + ", timeScale " + F2(Time.timeScale) + ")");
            float runTime = G.Flow.RunTime;
            yield return WaitReal(0.4f);
            PlaytestReport.Check(Mathf.Approximately(runTime, G.Flow.RunTime), "pause: the run clock stands still while paused");
            PlaytestReport.Info("pause: visible buttons: " + ButtonList());
            yield return Shot("paused");

            G.Flow.SetPaused(false);
            pauseExpected = false;
            yield return Frames(2);
            PlaytestReport.Check(!G.Flow.Paused && Mathf.Approximately(Time.timeScale, 1f), "pause: SetPaused(false) restores it (Paused " + G.Flow.Paused + ", timeScale " + F2(Time.timeScale) + ")");
            yield return WaitReal(0.3f);
            PlaytestReport.Check(G.Flow.RunTime > runTime, "pause: the run clock moves again (" + F2(runTime) + " -> " + F2(G.Flow.RunTime) + " s)");
        }

        // ====================================================================================================
        //  7. back to the menu
        // ====================================================================================================

        IEnumerator StepQuit()
        {
            if (G.Flow is NullFlow) { PlaytestReport.Fail("quit to menu: not tested, there is no game flow in the scene"); yield break; }
            policing = false;
            lockClear = false;
            SetTimeScale(1f);
            G.Flow.QuitToMenu();
            yield return WaitFor(() => SceneManager.GetActiveScene().name == G.MenuScene, 15f);
            if (!PlaytestReport.Check(waitOk, "quit to menu: the '" + G.MenuScene + "' scene loads" + (waitOk ? " (" + F(waitTook) + " s)" : " - still in '" +
                SceneManager.GetActiveScene().name + "' after 15 s"))) yield break;

            yield return WaitReal(1f);
            PlaytestReport.Check(G.Player is NullPlayer && G.Flow is NullFlow, "quit to menu: the Game scene's services are gone (G.Player " + G.Player.GetType().Name +
                ", G.Flow " + G.Flow.GetType().Name + ")");
            PlaytestReport.Check(Mathf.Approximately(Time.timeScale, 1f) && !UiState.ModalOpen, "quit to menu: time runs and no modal screen is left open (timeScale " +
                F2(Time.timeScale) + ", ModalOpen " + UiState.ModalOpen + ")");
            string hazards = HazardProblems(true);
            PlaytestReport.Check(hazards.Length == 0, "quit to menu: hazards are neutral" + (hazards.Length == 0 ? "" : ": " + hazards));
            Button play = FindButton("play");
            PlaytestReport.Check(play != null && play.isActiveAndEnabled && play.IsInteractable(), "quit to menu: the Play button is usable again");
            yield return Shot("menu again");
        }
    }
}
#endif
