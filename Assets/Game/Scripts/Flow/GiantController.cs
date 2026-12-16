using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The Potion Giant. Lives on Actors/Giant with the body mesh, the throwing arm (pivot at the shoulder) and the held
    /// bottle (child of the arm) underneath. Everything is procedural: breathing, watching the player, raising the
    /// bottle for the tell, the overhand throw and the taunts. It only listens to GameEvents, so it also works in the
    /// main menu, where nothing raises them and it simply idles.
    /// </summary>
    [DisallowMultipleComponent]
    public class GiantController : MonoBehaviour
    {
        [Header("Parts (assigned by FlowPart)")]
        public Transform body;
        [Tooltip("Throwing arm. Its pivot is the shoulder; the modelled pose is the raised one.")] public Transform arm;
        [Tooltip("Held bottle, child of the arm.")] public Transform bottle;
        [Tooltip("Material slot 0 is the glass that takes the potion colour.")] public MeshRenderer bottleRenderer;
        [Tooltip("Centre of the hand in the arm's local space.")] public Vector3 handLocal = new Vector3(9.5f, 15f, 4.8f);
        [Tooltip("Bottle centre relative to the hand, in the giant's space. The bottle always stays upright on the hand.")]
        public Vector3 bottleOffset = new Vector3(0f, 4.5f, 0.4f);
        [Tooltip("Bottle centre in the giant's local space with the arm raised.")] public Vector3 raisedBottleLocal = new Vector3(15f, 46f, 5.2f);

        [Header("Arm poses (degrees about the shoulder, in the giant's space)")]
        public Vector3 restEuler = new Vector3(95f, -18f, 0f);
        public Vector3 raisedEuler = Vector3.zero;
        public Vector3 windupEuler = new Vector3(-28f, 0f, 0f);
        public Vector3 releaseEuler = new Vector3(32f, 0f, 0f);
        public Vector3 followEuler = new Vector3(112f, -8f, 0f);

        [Header("Timing")]
        [Tooltip("SmoothDamp time of the turn towards the target; about a quarter of the visible turn (~1.2 s).")] public float turnSmoothTime = 0.3f;
        [Tooltip("How lazily the giant follows the player with its eyes between throws.")] public float watchSmoothTime = 1.1f;
        public float raiseSeconds = 0.8f;
        [Tooltip("The forward swing starts this long before the launch, so the bottle leaves the hand mid-swing.")] public float swingLead = 0.12f;
        public float swingSeconds = 0.22f;
        public float followHold = 0.3f;
        public float returnSeconds = 1.1f;

        [Header("Idle")]
        [Tooltip("Main menu: no run, the bottle slowly cycles through the potion colours.")] public bool menuMode;
        public float breathHeight = 0.3f;
        public float breathSpeed = 0.9f;
        public float swayDegrees = 0.7f;
        public float idleArmSway = 2.5f;
        public float menuYawSway = 10f;

        [Header("Throw feel")]
        public float leanBackDegrees = 2.5f;
        public float leanForwardDegrees = 5f;
        public float tellGrow = 0.22f;
        public float tellShake = 0.45f;

        enum ArmState { Idle, Tell, Swing, Return }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // ------------------------------------------------ voice ------------------------------------------------

        static readonly string[] IntroLines =
        {
            "A visitor! Let's see how you take your potions.",
            "Stand wherever you like. It won't help.",
            "Oh good, something small to throw things at.",
        };

        static readonly string[] WaveLines =
        {
            "Still standing? Try THIS.",
            "Hold still. This next one is my favourite.",
            "You dodge like something that wants to live. Adorable.",
            "I brewed that all morning and you just WALKED away?",
            "Fine. Bigger bottle.",
            "Run, little thing. It makes the island look busy.",
            "That was the mild one.",
            "My shelf is long and my aim is getting better.",
            "You're ruining a perfectly good catastrophe.",
            "Another! I never liked that part of the island anyway.",
            "Lucky. Luck is not a refuge.",
            "Keep those coins warm. I'll collect them later.",
            "Don't look so pleased. I have cupboards of these.",
            "Mm. Sturdier than you look. Let's fix that.",
        };

        static readonly string[] FirstWaveLines =
        {
            "One potion and you're still breathing? Beginner's luck.",
            "That was just me clearing my throat.",
            "Good, you can run. You'll need that.",
        };

        static readonly string[] LowHealthLines =
        {
            "You look terrible. One more sip should do it.",
            "Limping already? I've barely opened the cupboard.",
            "Ooh, so close. I felt that one.",
            "Careful. You're leaking.",
        };

        static readonly string[] DeathLines =
        {
            "And THAT is why you read the label.",
            "Shh. Rest now. I'll tidy the island.",
            "Too slow, little thing. Again?",
            "Splendid. Who's next? ...Oh. Just you. Again, then.",
        };

        static readonly string[] BankLines =
        {
            "Running off with my coins? Coward. Clever coward.",
            "Take your pennies. The island will still be here. So will I.",
            "Leaving so soon? I was just getting to the good bottles.",
        };

        const float TauntSeconds = 3f;
        const float LowHealthFraction = 0.35f;

        // ------------------------------------------------ state ------------------------------------------------

        MaterialPropertyBlock block;
        Vector3 basePosition;
        float baseYaw;
        Quaternion armBase = Quaternion.identity, bottleBase = Quaternion.identity;
        Vector3 bottleBaseScale = Vector3.one;
        bool hasArm, hasBottle, bottleOnArm;
        Quaternion restRot, raisedRot, windupRot, releaseRot, followRot;

        ArmState state = ArmState.Idle;
        float stateTime;
        Quaternion fromRot = Quaternion.identity, armOffset = Quaternion.identity;
        PotionThrow current;
        float tellDuration = 3f;

        float time, yaw, yawVelocity, tellYaw, lean;
        float pulsePhase, bottlePop = 1f, emission;
        bool bottleVisible = true;
        Color bottleColor = PotionLook.Empty, tellColor = PotionLook.Hidden;
        int lastWave = -1, lastFirst = -1, lastLow = -1, lastDeath = -1, lastBank = -1, lastIntro = -1;

        /// <summary>World position of the held bottle right now (where a launched projectile starts).</summary>
        public Vector3 BottlePosition
        {
            get { return hasBottle ? bottle.position : transform.TransformPoint(raisedBottleLocal); }
        }

        /// <summary>Where the bottle will be held up when the giant faces this target (used for the colour-read range in fog).</summary>
        public Vector3 RaisedBottlePoint(Vector3 target)
        {
            return basePosition + Quaternion.Euler(0f, YawTo(target), 0f) * raisedBottleLocal;
        }

        /// <summary>True from the tell until the arm is back down.</summary>
        public bool Busy { get { return state != ArmState.Idle; } }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            block = new MaterialPropertyBlock();
            basePosition = transform.position;
            baseYaw = transform.eulerAngles.y;
            yaw = baseYaw;
            tellYaw = baseYaw;
            hasArm = arm != null;
            hasBottle = bottle != null;
            bottleOnArm = hasArm && hasBottle && bottle.parent == arm;
            if (hasArm) armBase = arm.localRotation;
            if (hasBottle)
            {
                bottleBase = bottle.localRotation;
                bottleBaseScale = bottle.localScale;
            }
            CachePoses();
            ResetPose();
        }

        void OnValidate() { CachePoses(); }

        void CachePoses()
        {
            restRot = Quaternion.Euler(restEuler);
            raisedRot = Quaternion.Euler(raisedEuler);
            windupRot = Quaternion.Euler(windupEuler);
            releaseRot = Quaternion.Euler(releaseEuler);
            followRot = Quaternion.Euler(followEuler);
        }

        void OnEnable()
        {
            GameEvents.PotionTell += HandleTell;
            GameEvents.PotionLaunched += HandleLaunched;
            GameEvents.WaveSurvived += HandleWaveSurvived;
            GameEvents.RunEnded += HandleRunEnded;
            GameEvents.RunReset += HandleRunReset;
            GameEvents.RunStarted += HandleRunStarted;
            GameEvents.PhaseChanged += HandlePhaseChanged;
        }

        void OnDisable()
        {
            GameEvents.PotionTell -= HandleTell;
            GameEvents.PotionLaunched -= HandleLaunched;
            GameEvents.WaveSurvived -= HandleWaveSurvived;
            GameEvents.RunEnded -= HandleRunEnded;
            GameEvents.RunReset -= HandleRunReset;
            GameEvents.RunStarted -= HandleRunStarted;
            GameEvents.PhaseChanged -= HandlePhaseChanged;
        }

        void ResetPose()
        {
            current = null;
            state = ArmState.Idle;
            stateTime = 0f;
            armOffset = restRot;
            fromRot = restRot;
            lean = 0f;
            pulsePhase = 0f;
            bottlePop = 1f;
            emission = 0.05f;
            bottleColor = menuMode ? PotionLook.Of(PotionType.Red) : PotionLook.Empty;
            SetBottleVisible(true);
        }

        // ------------------------------------------------ events ------------------------------------------------

        void HandleRunReset()
        {
            ResetPose();
            yawVelocity = 0f;
        }

        void HandleRunStarted()
        {
            // The run starts with the giant already looking straight at the player.
            if (G.Player.Exists)
            {
                yaw = YawTo(G.Player.Position);
                yawVelocity = 0f;
            }
            if (!menuMode) Say(IntroLines, ref lastIntro, false);
        }

        void HandleTell(PotionThrow t)
        {
            if (t == null) return;
            current = t;
            tellDuration = Mathf.Max(0.2f, t.tellDuration);
            tellYaw = YawTo(t.target);
            tellColor = PotionLook.Shown(t);
            pulsePhase = 0f;
            Enter(ArmState.Tell);
            if (!bottleVisible) bottlePop = 0f;
            else if (bottlePop > 0.6f) bottlePop = 0.6f;    // a little pop as the potion fills the bottle
            SetBottleVisible(true);
            G.Audio.Play(Sfx.PotionRaise);
        }

        void HandleLaunched(PotionThrow t)
        {
            G.Audio.Play(Sfx.PotionThrow);
            if (t == null || t != current || state != ArmState.Tell) return;
            SetBottleVisible(false);    // the projectile takes over from here
            Enter(ArmState.Swing);
        }

        void HandlePhaseChanged(RunPhase phase)
        {
            // The run ended mid-tell (death, quit): put the arm down.
            if (state == ArmState.Tell && (phase == RunPhase.Dead || phase == RunPhase.Banked || phase == RunPhase.Idle))
            {
                current = null;
                Enter(ArmState.Return);
            }
        }

        void HandleWaveSurvived(int wave)
        {
            IPlayer p = G.Player;
            if (wave <= 1) Say(FirstWaveLines, ref lastFirst, true);
            else if (p.Exists && p.Health <= p.MaxHealth * LowHealthFraction) Say(LowHealthLines, ref lastLow, true);
            else Say(WaveLines, ref lastWave, true);
        }

        void HandleRunEnded(RunSummary summary)
        {
            if (summary == null) return;
            if (summary.died) Say(DeathLines, ref lastDeath, true);
            else if (summary.banked) Say(BankLines, ref lastBank, true);
        }

        void Say(string[] lines, ref int last, bool withSound)
        {
            int i = Random.Range(0, lines.Length);
            if (i == last && lines.Length > 1) i = (i + 1) % lines.Length;
            last = i;
            GameEvents.RaiseSubtitle(lines[i], TauntSeconds);
            if (withSound) G.Audio.Play(Sfx.Taunt);
        }

        // ------------------------------------------------ animation ------------------------------------------------

        void Enter(ArmState next)
        {
            fromRot = armOffset;
            state = next;
            stateTime = 0f;
        }

        void SetBottleVisible(bool visible)
        {
            bottleVisible = visible;
            if (hasBottle && bottle.gameObject.activeSelf != visible) bottle.gameObject.SetActive(visible);
        }

        float YawTo(Vector3 point)
        {
            float dx = point.x - basePosition.x, dz = point.z - basePosition.z;
            if (dx * dx + dz * dz < 0.01f) return yaw;
            return Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // paused
            time += dt;
            stateTime += dt;

            float tell01 = state == ArmState.Tell ? Mathf.Clamp01(stateTime / tellDuration) : 0f;
            UpdateArm();
            UpdateBody(dt, tell01);
            UpdateBottle(dt, tell01);
        }

        void UpdateArm()
        {
            // The rest pose breathes a little so the arm never looks frozen.
            Quaternion restNow = restRot * Quaternion.Euler(Mathf.Sin(time * 0.9f) * idleArmSway, 0f, Mathf.Sin(time * 0.63f + 1.3f) * idleArmSway * 0.6f);

            switch (state)
            {
                case ArmState.Idle:
                    armOffset = restNow;
                    break;

                case ArmState.Tell:
                {
                    float raise = Mathf.Min(raiseSeconds, tellDuration * 0.4f);
                    float swingStart = Mathf.Max(raise, tellDuration - swingLead);
                    if (stateTime < raise)
                        armOffset = Quaternion.SlerpUnclamped(fromRot, raisedRot, EaseOutBack(stateTime / raise));
                    else if (stateTime < swingStart)
                        armOffset = Quaternion.Slerp(raisedRot, windupRot, Smooth((stateTime - raise) / Mathf.Max(0.01f, swingStart - raise)));
                    else
                    {
                        float k = Mathf.Clamp01((stateTime - swingStart) / Mathf.Max(0.01f, swingLead));
                        armOffset = Quaternion.Slerp(windupRot, releaseRot, k * k);
                    }
                    // The launch never came (run ended in the same frame, or the throw was cancelled).
                    if (stateTime > tellDuration + 1f)
                    {
                        current = null;
                        Enter(ArmState.Return);
                    }
                    break;
                }

                case ArmState.Swing:
                {
                    float k = Mathf.Clamp01(stateTime / Mathf.Max(0.01f, swingSeconds));
                    float e = 1f - (1f - k) * (1f - k) * (1f - k);
                    armOffset = Quaternion.Slerp(fromRot, followRot, e);
                    if (stateTime >= swingSeconds + followHold) Enter(ArmState.Return);
                    break;
                }

                case ArmState.Return:
                {
                    float k = Mathf.Clamp01(stateTime / Mathf.Max(0.01f, returnSeconds));
                    armOffset = Quaternion.Slerp(fromRot, restNow, Smooth(k));
                    if (k >= 1f)
                    {
                        state = ArmState.Idle;
                        stateTime = 0f;
                        if (!bottleVisible)
                        {
                            // A fresh, empty bottle from the belt.
                            bottlePop = 0f;
                            bottleColor = menuMode ? bottleColor : PotionLook.Empty;
                            emission = 0.05f;
                            SetBottleVisible(true);
                        }
                    }
                    break;
                }
            }

            if (hasArm) arm.localRotation = armOffset * armBase;
        }

        void UpdateBody(float dt, float tell01)
        {
            float targetYaw, smooth;
            if (state == ArmState.Tell || state == ArmState.Swing)
            {
                targetYaw = tellYaw;
                smooth = turnSmoothTime;
            }
            else if (menuMode)
            {
                targetYaw = baseYaw + Mathf.Sin(time * 0.21f) * menuYawSway;
                smooth = 1.2f;
            }
            else if (G.Flow.RunActive && G.Player.Exists)
            {
                targetYaw = YawTo(G.Player.Position);
                smooth = watchSmoothTime;
            }
            else
            {
                targetYaw = yaw;
                smooth = 1f;
            }
            yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, smooth, Mathf.Infinity, dt);

            float targetLean = state == ArmState.Tell ? -leanBackDegrees * tell01
                : state == ArmState.Swing ? leanForwardDegrees : 0f;
            float leanRate = state == ArmState.Swing ? 16f : 4f;
            lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-leanRate * dt));

            float bob = Mathf.Sin(time * breathSpeed) * breathHeight;
            float swayX = Mathf.Sin(time * 0.43f) * swayDegrees;
            float swayZ = Mathf.Sin(time * 0.31f + 2f) * swayDegrees;
            transform.SetPositionAndRotation(
                new Vector3(basePosition.x, basePosition.y + bob, basePosition.z),
                Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean + swayX, 0f, swayZ));
        }

        void UpdateBottle(float dt, float tell01)
        {
            if (!hasBottle || !bottleVisible) return;

            // ---- colour ----
            Color targetColor;
            float targetEmission;
            float beat = 0f;
            if (state == ArmState.Tell)
            {
                pulsePhase += dt * Mathf.Lerp(5f, 26f, tell01 * tell01);
                beat = 0.5f + 0.5f * Mathf.Sin(pulsePhase);
                targetColor = tellColor;
                targetEmission = 0.5f + 1.3f * tell01 + 0.7f * beat;
            }
            else if (menuMode)
            {
                const float hold = 3.2f;
                float cycle = time / hold;
                int index = (int)cycle % PotionCatalog.Count;
                float frac = cycle - Mathf.Floor(cycle);
                Color a = PotionLook.Of((PotionType)index);
                Color b = PotionLook.Of((PotionType)((index + 1) % PotionCatalog.Count));
                targetColor = Color.Lerp(a, b, Smooth(Mathf.InverseLerp(0.7f, 1f, frac)));
                targetEmission = 0.7f + 0.25f * Mathf.Sin(time * 1.7f);
            }
            else
            {
                targetColor = PotionLook.Empty;
                targetEmission = 0.05f;
            }
            float blend = 1f - Mathf.Exp(-12f * dt);
            bottleColor = Color.Lerp(bottleColor, targetColor, blend);
            emission = Mathf.Lerp(emission, targetEmission, blend);
            if (bottleRenderer != null)
            {
                block.SetColor(BaseColorId, bottleColor);
                block.SetColor(EmissionColorId, new Color(bottleColor.r * emission, bottleColor.g * emission, bottleColor.b * emission, 1f));
                bottleRenderer.SetPropertyBlock(block, 0);
            }

            // ---- size: pops in, then swells and throbs as the tell runs out ----
            bottlePop = Mathf.MoveTowards(bottlePop, 1f, dt * 3.5f);
            float scale = Mathf.Max(0.01f, EaseOutBack(bottlePop));
            if (state == ArmState.Tell)
                scale *= 1f + tellGrow * tell01 * tell01 + 0.05f * (beat - 0.5f) * 2f * (0.3f + 0.7f * tell01);
            bottle.localScale = bottleBaseScale * scale;

            if (!bottleOnArm) return;

            // ---- pose: always upright on top of the hand, with a rising shake during the tell ----
            Vector3 offset = bottleOffset * (1f + (scale - 1f) * 0.7f);
            Quaternion wobble;
            if (state == ArmState.Tell)
            {
                float amp = tellShake * tell01 * tell01;
                float n = time * 31f;
                offset.x += (Mathf.PerlinNoise(n, 0.37f) - 0.5f) * 2f * amp;
                offset.y += (Mathf.PerlinNoise(0.71f, n) - 0.5f) * 2f * amp;
                offset.z += (Mathf.PerlinNoise(n, n * 0.5f + 5.3f) - 0.5f) * 2f * amp;
                float tilt = 7f * tell01;
                wobble = Quaternion.Euler(Mathf.Sin(pulsePhase * 0.5f) * tilt, 0f, Mathf.Cos(pulsePhase * 0.37f) * tilt);
            }
            else
            {
                wobble = Quaternion.Euler(Mathf.Sin(time * 1.1f) * 2f, 0f, Mathf.Sin(time * 0.8f + 0.6f) * 2f);
            }
            Quaternion inverseArm = Quaternion.Inverse(arm.localRotation);
            bottle.localPosition = handLocal + inverseArm * offset;
            bottle.localRotation = inverseArm * wobble * bottleBase;
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }
    }
}
