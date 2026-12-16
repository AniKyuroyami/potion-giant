#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant.Dev
{
    /// <summary>Dev only. AutoPlaytest tools: where to stand, finding buttons, screenshots, hazard and reset checks.</summary>
    public partial class AutoPlaytest
    {
        // ====================================================================================================
        //  places
        // ====================================================================================================

        /// <summary>A refuge of this kind, preferably standing in the given region (nearest to its middle).</summary>
        static Refuge FindRefuge(RefugeKind kind, Region preferred)
        {
            Refuge best = null;
            float bestScore = float.MaxValue;
            Vector3 middle = RegionMap.Point(preferred, 85f);
            for (int i = 0; i < Refuge.All.Count; i++)
            {
                Refuge r = Refuge.All[i];
                if (r == null || r.kind != kind) continue;
                float score = FlatDist(r.standPoint, middle);
                if (RegionMap.RegionAt(r.standPoint) != preferred) score += 1000f;
                if (score < bestScore) { bestScore = score; best = r; }
            }
            return best;
        }

        static bool IsObstacle(MapObjectKind kind)
        {
            return kind != MapObjectKind.Terrain && kind != MapObjectKind.Sea && kind != MapObjectKind.PotionPool &&
                   kind != MapObjectKind.Giant && kind != MapObjectKind.LilyPad;
        }

        /// <summary>Metres from a point to the edge of the nearest map object's footprint (negative = inside one).</summary>
        static float Clearance(Vector3 p)
        {
            float best = 999f;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || !IsObstacle(m.kind)) continue;
                float c = m.FlatDistance(p) - m.footprintRadius;
                if (c < best) best = c;
            }
            return best;
        }

        /// <summary>
        /// Open ground in a region: at least minClear metres from every map object, ground height within [minY, maxY].
        /// With hasNear the point closest to near wins, otherwise the most open one. False if nothing qualifies
        /// (result is then the middle of the region).
        /// </summary>
        static bool FindOpenGround(Region region, bool hasNear, Vector3 near, float minClear, float minY, float maxY,
            float rMin, float rMax, out Vector3 result)
        {
            bool found = false;
            float bestScore = float.MinValue;
            result = RegionMap.Point(region, 85f);
            for (float r = rMin; r <= rMax; r += 4f)
            {
                for (float off = -30f; off <= 30f; off += 3f)
                {
                    Vector3 p = RegionMap.Point(region, r, off);
                    if (p.y < minY || p.y > maxY) continue;
                    float c = Clearance(p);
                    if (c < minClear) continue;
                    float score = hasNear ? -FlatDist(p, near) : Mathf.Min(c, 14f) - Mathf.Abs(r - 85f) * 0.02f;
                    if (score > bestScore) { bestScore = score; result = p; found = true; }
                }
            }
            return found;
        }

        static bool TargetValid(Vector3 target)
        {
            float r = RegionMap.Radius(target);
            return r > 5f && r < RegionMap.CoastRadius + 10f;
        }

        /// <summary>The nearest standing tree to a point, or null if none within maxDistance.</summary>
        static MapObject NearestTree(Vector3 p, float maxDistance)
        {
            MapObject best = null;
            float bestD = maxDistance;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || m.destroyed || !m.IsTreeLike) continue;
                float d = m.FlatDistance(p);
                if (d <= bestD) { bestD = d; best = m; }
            }
            return best;
        }

        /// <summary>A spot 1.3 m from a tree's trunk, on the side facing a point.</summary>
        static Vector3 BesideTree(MapObject tree, Vector3 facing)
        {
            Vector3 c = tree.Position;
            Vector3 dir = new Vector3(facing.x - c.x, 0f, facing.z - c.z);
            if (dir.sqrMagnitude < 0.01f) dir = new Vector3(-c.x, 0f, -c.z);
            dir.Normalize();
            Vector3 p = c + dir * 1.3f;
            p.y = RegionMap.GroundHeight(p);
            return p;
        }

        /// <summary>The nearest standing house of a region to a point, or null.</summary>
        static MapObject NearestHouse(Region region, Vector3 p)
        {
            MapObject best = null;
            float bestD = float.MaxValue;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++)
            {
                MapObject m = all[i];
                if (m == null || m.destroyed || m.kind != MapObjectKind.House) continue;
                float d = m.FlatDistance(p);
                if (RegionMap.RegionAt(m.Position) != region) d += 1000f;
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        /// <summary>
        /// A spot right against a house wall (0.7 m outside it), which is well inside "footprint plus 2 m" however the
        /// quake measures it, and does not need the player to be put inside a solid mesh.
        /// </summary>
        static Vector3 AgainstHouse(MapObject house)
        {
            Transform t = house.transform;
            Vector3 c = t.position;
            Vector3 f = new Vector3(t.forward.x, 0f, t.forward.z);
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            f.Normalize();
            Vector3 right = new Vector3(f.z, 0f, -f.x);
            float reach = Mathf.Max(2f, house.footprintRadius) + 6f;
            float bestWall = float.MaxValue;
            Vector3 best = c + f * Mathf.Max(1f, house.footprintRadius);
            best.y = RegionMap.GroundHeight(best);
            int mask = Layers.StructureMask;
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = i == 0 ? f : i == 1 ? -f : i == 2 ? right : -right;
                Vector3 origin = new Vector3(c.x, house.baseY + 1.0f, c.z) + dir * reach;
                RaycastHit hit;
                if (!Physics.Raycast(origin, -dir, out hit, reach, mask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.GetComponentInParent<MapObject>() != house) continue;
                float wall = reach - hit.distance;
                if (wall >= bestWall) continue;
                Vector3 p = new Vector3(c.x, 0f, c.z) + dir * (wall + 0.7f);
                p.y = RegionMap.GroundHeight(p);
                if (Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.5f, 0.35f, mask, QueryTriggerInteraction.Ignore)) continue;
                bestWall = wall;
                best = p;
            }
            return best;
        }

        /// <summary>Open ground at a given distance from a point (best of 16 directions), kept inside the region band.</summary>
        static Vector3 RingSpot(Vector3 centre, float distance)
        {
            Vector3 best = centre;
            float bestScore = float.MinValue;
            for (int i = 0; i < 16; i++)
            {
                float a = i * 22.5f * Mathf.Deg2Rad;
                Vector3 p = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance;
                p.y = RegionMap.GroundHeight(p);
                float r = RegionMap.Radius(p);
                if (r < RegionMap.RoadOuter + 3f || r > RegionMap.RegionOuter - 5f) continue;
                float score = Mathf.Min(Clearance(p), 10f) - Mathf.Abs(p.y - centre.y);
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        // ---- parking the player ----

        /// <summary>Teleports the player and waits until it stands. parkedAt is where it really ended up.</summary>
        IEnumerator Park(Vector3 feet, float yawDeg)
        {
            lastParkFeet = feet;
            lastParkYaw = yawDeg;
            G.Player.Teleport(feet + Vector3.up * 0.05f, yawDeg);
            yield return Frames(2);
            yield return WaitFor(() => G.Player.IsGrounded, 1f);
            parkedAt = G.Player.Position;
            parkOk = waitOk && FlatDist(parkedAt, feet) < 1.5f && Mathf.Abs(parkedAt.y - feet.y) < 1.5f;
        }

        string ParkNote(Vector3 wanted)
        {
            if (parkOk) return "";
            return "; NOTE the player did not settle on the spot " + V(wanted) + ": it is at " + V(parkedAt) +
                   (G.Player.IsGrounded ? "" : " and not grounded");
        }

        /// <summary>A run in progress with a living player (restarts the run if it is over).</summary>
        IEnumerator EnsureRunning()
        {
            if (G.Flow.Paused) G.Flow.SetPaused(false);
            if (G.Flow.RunActive && G.Player.IsAlive) yield break;
            G.Flow.RestartRun();
            yield return WaitFor(() => G.Flow.RunActive && G.Player.IsAlive, 4f);
            if (!waitOk)
            {
                G.Flow.StartRun(false);
                yield return WaitFor(() => G.Flow.RunActive && G.Player.IsAlive, 4f);
            }
            if (enforceTimeScale) Time.timeScale = desiredTimeScale;
        }

        // ====================================================================================================
        //  hazards and reset
        // ====================================================================================================

        static string RunningDisasters()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < PotionCatalog.Count; i++)
                if (Disaster.IsRunning((PotionType)i)) sb.Append(sb.Length > 0 ? ", " : "").Append((PotionType)i);
            return sb.ToString();
        }

        /// <summary>Empty when the world hazards are back to neutral. strict also checks the values a new run must clear.</summary>
        static string HazardProblems(bool strict)
        {
            var sb = new StringBuilder();
            if (Mathf.Abs(Hazards.WaterLevel - RegionMap.SeaLevel) > 0.02f) sb.Append("WaterLevel ").Append(F2(Hazards.WaterLevel)).Append(" (sea level is ").Append(F(RegionMap.SeaLevel)).Append("); ");
            if (Hazards.FloodActive) sb.Append("FloodActive still true; ");
            if (Hazards.WaterContactDps != 0f) sb.Append("WaterContactDps ").Append(F(Hazards.WaterContactDps)).Append("; ");
            if (!float.IsNegativeInfinity(Hazards.AcidLevel)) sb.Append("AcidLevel ").Append(F2(Hazards.AcidLevel)).Append(" (expected -infinity); ");
            if (Hazards.BlizzardActive) sb.Append("BlizzardActive still true; ");
            if (Hazards.WaterFrozen && !G.Weather.Mods.pondsFrozen) sb.Append("WaterFrozen still true without snow weather; ");
            if (strict && Hazards.VisibilityCap < float.MaxValue) sb.Append("VisibilityCap ").Append(F(Hazards.VisibilityCap)).Append("; ");
            return sb.ToString();
        }

        static bool HasActiveThrow(PotionType type) { return FindActiveThrow(type) != null; }

        static PotionThrow FindActiveThrow(PotionType type)
        {
            IReadOnlyList<PotionThrow> list = G.Flow.ActiveThrows;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                PotionThrow t = list[i];
                if (t != null && t.type == type && !t.ended) return t;
            }
            return null;
        }

        /// <summary>
        /// G.Flow.RestartRun(), then (when report is set) one PASS / FAIL line for everything a new run must have reset.
        /// Returns with the run in Countdown, hazards neutral and the map restored - or says what was not.
        /// </summary>
        IEnumerator Restart(bool report, string label)
        {
            myThrow = null;
            myDisaster = null;
            expecting = false;
            runResetSeen = false;
            runStartedSeen = false;
            float t0 = Time.realtimeSinceStartup;
            G.Flow.RestartRun();
            yield return WaitFor(() => G.Flow.Phase == RunPhase.Countdown && G.Player.IsAlive, 4f);
            bool reached = waitOk;
            float took = Time.realtimeSinceStartup - t0;
            yield return Frames(3);
            if (enforceTimeScale) Time.timeScale = desiredTimeScale;

            var sb = new StringBuilder();
            if (!reached) sb.Append("phase ").Append(G.Flow.Phase).Append(" after 4 s (expected Countdown); ");
            if (!G.Player.IsAlive) sb.Append("player not alive; ");
            if (G.Player.Health < G.Player.MaxHealth - 0.5f) sb.Append("health ").Append(F(G.Player.Health)).Append('/').Append(F(G.Player.MaxHealth)).Append("; ");
            if (!runResetSeen) sb.Append("GameEvents.RunReset was not raised; ");
            if (!runStartedSeen) sb.Append("GameEvents.RunStarted was not raised; ");
            sb.Append(HazardProblems(true));
            string running = RunningDisasters();
            if (running.Length > 0) sb.Append("disasters still running: ").Append(running).Append("; ");
            IReadOnlyList<PotionThrow> throws = G.Flow.ActiveThrows;
            if (throws != null && throws.Count > 0) sb.Append(throws.Count).Append(" throws still active; ");
            int destroyed = 0;
            List<MapObject> all = MapObject.All;
            for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].destroyed) destroyed++;
            if (destroyed > 0) sb.Append(destroyed).Append(" MapObjects still flagged destroyed; ");
            if (initialMapObjects >= 0 && all.Count != initialMapObjects)
                sb.Append("MapObject.All has ").Append(all.Count).Append(" objects (").Append(initialMapObjects).Append(" at the start); ");
            if (FireSources.HarmfulCount > 0) sb.Append(FireSources.HarmfulCount).Append(" harmful FireSources left; ");
            if (G.Flow.Wave != 0) sb.Append("wave ").Append(G.Flow.Wave).Append(" (expected 0 in Countdown); ");
            if (UiState.ModalOpen) sb.Append("a modal screen is still open (UiState.ModalOpen); ");
            if (Mathf.Abs(RegionMap.Radius(G.Player.Position) - RegionMap.SpawnRadius) > 3f) sb.Append("player at ").Append(V(G.Player.Position)).Append(", not back at the spawn point; ");

            if (report)
            {
                PlaytestReport.Check(sb.Length == 0, "reset after " + label + ": " + (sb.Length == 0
                    ? "Countdown, full health, hazards neutral, map restored, no fire left (" + F2(took) + " s)"
                    : sb.ToString()));
            }
            else if (sb.Length > 0)
            {
                PlaytestReport.Fail("restart " + label + " left state behind: " + sb);
            }
        }

        // ====================================================================================================
        //  buttons
        // ====================================================================================================

        static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '<') { inTag = true; continue; }
                if (ch == '>' && inTag) { inTag = false; continue; }
                if (!inTag) sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        static string LabelOf(Button b)
        {
            Text t = b.GetComponentInChildren<Text>(true);
            return t != null ? StripTags(t.text) : "";
        }

        /// <summary>
        /// The Button whose child Text matches one of the labels (case-insensitive; exact beats "starts with" beats
        /// "contains"; visible buttons beat hidden ones). Null when nothing matches.
        /// </summary>
        static Button FindButton(params string[] labels)
        {
            Button[] buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Button best = null;
            int bestScore = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (b == null) continue;
                string label = LabelOf(b).ToLowerInvariant();
                if (label.Length == 0) continue;
                int score = 0;
                for (int k = 0; k < labels.Length; k++)
                {
                    string wanted = labels[k];
                    int s = label == wanted ? 300 : label.StartsWith(wanted, StringComparison.Ordinal) ? 200 : label.Contains(wanted) ? 100 : 0;
                    if (s > 0) s -= k;
                    if (s > score) score = s;
                }
                if (score == 0) continue;
                if (b.gameObject.activeInHierarchy) score += 1000;
                if (score > bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        static string ButtonList()
        {
            Button[] buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var sb = new StringBuilder();
            int shown = 0, hidden = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (b == null) continue;
                if (!b.gameObject.activeInHierarchy) { hidden++; continue; }
                if (shown++ > 0) sb.Append(", ");
                string label = LabelOf(b);
                sb.Append('"').Append(label.Length > 0 ? label : b.name).Append('"');
                if (!b.IsInteractable()) sb.Append(" (disabled)");
            }
            if (shown == 0) sb.Append("none visible");
            sb.Append(" (+").Append(hidden).Append(" on hidden screens)");
            return sb.ToString();
        }

        // ====================================================================================================
        //  7. screenshots
        // ====================================================================================================

        const int ShotWidth = 960, ShotHeight = 540;
        int shotIndex;
        int camShots;
        readonly List<string> shotFiles = new List<string>(48);
        Texture2D shotTexture;
        readonly List<Canvas> swappedCanvases = new List<Canvas>(8);
        readonly List<float> swappedScale = new List<float>(8);
        readonly List<float> swappedPlane = new List<float>(8);
        readonly List<Camera> swappedCamera = new List<Camera>(8);

        /// <summary>
        /// NN_name.png from the Game view (needs the Game view to be visible) and NN_name_cam.png rendered from the
        /// main camera into a 960x540 texture, which works even when the Game view is hidden.
        /// </summary>
        IEnumerator Shot(string shotName)
        {
            shotIndex++;
            string baseName = shotIndex.ToString("00") + "_" + shotName.ToLowerInvariant().Replace(' ', '_');
            string dir = PlaytestReport.ShotsDir;
            string note = "";
            try
            {
                Directory.CreateDirectory(dir);
                string full = Path.Combine(dir, baseName + ".png");
                if (File.Exists(full)) File.Delete(full);       // left by an earlier playtest: it must not pass for this one
                ScreenCapture.CaptureScreenshot(full, 1);
                shotFiles.Add(full);
            }
            catch (Exception e) { note += "  (Game-view capture failed: " + e.Message + ")"; }
            try
            {
                string problem = CaptureCamera(Path.Combine(dir, baseName + "_cam.png"));
                if (problem.Length == 0) camShots++; else note += "  (" + problem + ")";
            }
            catch (Exception e) { note += "  (camera capture failed: " + e.GetType().Name + ": " + e.Message + ")"; }
            PlaytestReport.Line("SHOT", baseName + ".png + " + baseName + "_cam.png" + note);
            yield return null;      // the Game-view capture is written at the end of this frame
        }

        /// <summary>Renders the main camera (with the overlay UI moved onto it for the one render). Returns "" or what went wrong.</summary>
        string CaptureCamera(string path)
        {
            Camera cam = Camera.main;
            if (cam == null && G.Player.Exists) cam = G.Player.Cam;
            if (cam == null)
            {
                Camera[] all = Camera.allCameras;
                if (all.Length > 0) cam = all[0];
            }
            if (cam == null) return "no camera for the fallback shot";

            RenderTexture rt = RenderTexture.GetTemporary(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previousTarget = cam.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                MoveOverlayCanvasesTo(cam);
                cam.Render();
                RenderTexture.active = rt;
                if (shotTexture == null) shotTexture = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false);
                shotTexture.ReadPixels(new Rect(0f, 0f, ShotWidth, ShotHeight), 0, 0, false);
                shotTexture.Apply(false);
                File.WriteAllBytes(path, shotTexture.EncodeToPNG());
            }
            finally
            {
                RestoreOverlayCanvases();
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
            return "";
        }

        /// <summary>Screen-space overlay canvases are not part of a camera render: put them on the camera for one render.</summary>
        void MoveOverlayCanvasesTo(Camera cam)
        {
            swappedCanvases.Clear();
            swappedScale.Clear();
            swappedPlane.Clear();
            swappedCamera.Clear();
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == null || !c.isRootCanvas || !c.isActiveAndEnabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                swappedCanvases.Add(c);
                swappedScale.Add(c.scaleFactor);
                swappedPlane.Add(c.planeDistance);
                swappedCamera.Add(c.worldCamera);
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = cam.nearClipPlane + 0.05f;
                var scaler = c.GetComponent<CanvasScaler>();
                if (scaler != null) c.scaleFactor = ScaleFor(scaler, ShotWidth, ShotHeight, c.scaleFactor);
            }
            if (swappedCanvases.Count > 0) Canvas.ForceUpdateCanvases();
        }

        void RestoreOverlayCanvases()
        {
            for (int i = 0; i < swappedCanvases.Count; i++)
            {
                Canvas c = swappedCanvases[i];
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.worldCamera = swappedCamera[i];
                c.planeDistance = swappedPlane[i];
                c.scaleFactor = swappedScale[i];
            }
            if (swappedCanvases.Count > 0) Canvas.ForceUpdateCanvases();
            swappedCanvases.Clear();
        }

        /// <summary>What a CanvasScaler would pick for a width x height screen.</summary>
        static float ScaleFor(CanvasScaler scaler, float width, float height, float current)
        {
            if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize)
                return Screen.width > 0 ? scaler.scaleFactor * width / Screen.width : current;
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return current;
            Vector2 reference = scaler.referenceResolution;
            if (reference.x <= 0f || reference.y <= 0f) return current;
            float sx = width / reference.x, sy = height / reference.y;
            switch (scaler.screenMatchMode)
            {
                case CanvasScaler.ScreenMatchMode.Expand: return Mathf.Min(sx, sy);
                case CanvasScaler.ScreenMatchMode.Shrink: return Mathf.Max(sx, sy);
                default:
                    return Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(sx, 2f), Mathf.Log(sy, 2f), scaler.matchWidthOrHeight));
            }
        }

        // ====================================================================================================
        //  8. performance sampling helper
        // ====================================================================================================

        int CountParticles()
        {
            int total = 0;
            for (int i = 0; i < particleSystems.Length; i++)
            {
                ParticleSystem ps = particleSystems[i];
                if (ps != null) total += ps.particleCount;
            }
            return total;
        }
    }
}
#endif
