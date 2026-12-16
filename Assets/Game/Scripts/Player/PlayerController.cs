using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// First-person player: movement and look on a CharacterController, and the IPlayer service everything else uses.
    /// Health, status meters and camera effects live in the sibling components it drives.
    /// There is no swimming on purpose: deep water only slows the player down, so a flood has to be climbed away from.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour, IPlayer, IKnockback
    {
        [Header("Parts (assigned by PlayerPart)")]
        public CharacterController body;
        public PlayerHealth health;
        public PlayerStatus status;
        public PlayerCameraRig rig;
        public PlayerFootsteps footsteps;
        public PlayerArms arms;

        [Header("Movement")]
        public float walkSpeed = 4.2f;
        public float sprintSpeed = 7f;
        public float crouchSpeed = 2.2f;
        [Tooltip("Walking backwards is this much slower.")] public float backwardFactor = 0.8f;
        public float standHeight = 1.8f;
        public float crouchHeight = 1.15f;
        [Tooltip("How much of the wind still moves a crouching player.")] public float crouchWindFactor = 0.4f;
        public float jumpHeight = 1.25f;
        public float gravity = 25f;
        public float groundAcceleration = 30f;
        public float stopAcceleration = 42f;
        public float airAcceleration = 12f;
        public float iceAcceleration = 5f;
        public float coyoteTime = 0.12f;
        public float jumpBuffer = 0.13f;
        [Tooltip("Water deeper than this halves the speed.")] public float wadeDepth = 1.2f;

        [Header("Stamina")]
        public float staminaSeconds = 7f;
        public float staminaRefillSeconds = 5f;
        public float staminaRegenDelay = 1f;

        [Header("Look")]
        public float mouseDegreesPerCount = 0.085f;
        public float stickDegreesPerSecond = 190f;

        const float KillHeight = -30f;
        const float MaxStep = 1f / 30f;
        const float MaxFall = 45f;
        const float SteepNormal = 0.62f;

        PlayerControls controls;
        Transform tr;
        Vector3 move;              // own horizontal velocity
        Vector3 push;              // knockback, horizontal
        float vertical;            // vertical velocity
        float pendingLift;         // upward impulses since the last step
        float yaw;
        float stamina = 1f, staminaDelay;
        float sinceGrounded = 1f, sinceJumpPressed = 1f;
        bool grounded, onIce, sprintToggled, sprinting, crouching, controlEnabled = true, airJumpUsed;
        Vector3 groundNormal = Vector3.up;
        int groundLayer = -1;
        bool tooSteep;
        float steepTime;
        float sensitivity = 1f;
        bool invertY;
        float hurtSoundTimer;

        // ------------------------------------------------ IPlayer ------------------------------------------------

        public bool Exists { get { return true; } }
        public Vector3 Position { get { return tr.position; } }
        public Vector3 EyePosition { get { return rig != null && rig.head != null ? rig.head.position : tr.position + Vector3.up * 1.65f; } }
        public Vector3 Forward { get { float a = yaw * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); } }
        public float YawDeg { get { return yaw; } }
        public Vector3 Velocity { get; private set; }
        public Camera Cam { get { return rig != null ? rig.cam : null; } }
        public float Health { get { return health.Health; } }
        public float MaxHealth { get { return health.maxHealth; } }
        public float Stamina01 { get { return stamina; } }
        public bool IsAlive { get { return health.IsAlive; } }
        public bool IsGrounded { get { return grounded; } }
        public Region Region { get { return status.Region; } }
        public bool Sheltered { get { return status.Sheltered; } }
        public float WaterDepth { get { return status.WaterDepth; } }
        public bool HeadUnderwater { get { return status.HeadUnderwater; } }
        public float Breath01 { get { return status.Breath01; } }
        public float Cold01 { get { return status.Cold01; } }
        public bool InAcidFog { get { return status.InAcidFog; } }
        public bool NearFire { get { return status.NearFire; } }
        public bool OnIce { get { return onIce; } }
        public bool Crouching { get { return crouching; } }
        public bool Sprinting { get { return sprinting; } }
        public bool SecondWindUsed { get { return health.SecondWindUsed; } }

        public void Damage(DamageInfo info)
        {
            DamageOutcome outcome = health.Apply(ref info);
            if (outcome == DamageOutcome.Ignored) return;
            GameEvents.RaisePlayerDamaged(info);
            if (hurtSoundTimer <= 0f && outcome != DamageOutcome.Died)
            {
                hurtSoundTimer = 0.4f;
                G.Audio.Play(Sfx.Hurt, Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(info.amount / 30f)));
            }
            if (info.amount >= 12f) Shake(Mathf.Clamp(info.amount * 0.05f, 0.6f, 3f), 0.35f);

            if (outcome == DamageOutcome.Revived)
            {
                status.ResetMeters();      // full lungs and warm again, or the same hazard would kill right away
                G.Audio.Play(Sfx.Revive);
                GameEvents.RaisePlayerRevived();
                GameEvents.RaiseToast("Second Wind! Back up with 30 HP");
            }
            else if (outcome == DamageOutcome.Died) Die(info);
        }

        public void Kill(DamageInfo info)
        {
            if (!health.Kill(ref info)) return;
            GameEvents.RaisePlayerDamaged(info);
            Die(info);
        }

        void Die(DamageInfo info)
        {
            controlEnabled = false;
            sprinting = false;
            rig.SetDead(true);
            G.Audio.Play(Sfx.Death);
            GameEvents.RaisePlayerDied(info);
        }

        public void Heal(float amount) { health.Heal(amount); }
        public void Shake(float amplitude, float duration) { rig.Shake(amplitude, duration); }
        public void SetControl(bool enabled) { controlEnabled = enabled; }

        public void Teleport(Vector3 feet, float yawDeg)
        {
            body.enabled = false;
            tr.position = feet + Vector3.up * (body.skinWidth + 0.01f);
            yaw = yawDeg;
            tr.rotation = Quaternion.Euler(0f, yaw, 0f);
            body.enabled = true;
            Physics.SyncTransforms();
            move = push = Vector3.zero;
            vertical = 0f;
            pendingLift = 0f;
            Velocity = Vector3.zero;
            sinceJumpPressed = 1f;
            status.Refresh(tr.position, EyePosition, false);
        }

        public void ResetForRun(Vector3 feet, float yawDeg)
        {
            health.ResetFull();
            status.ResetMeters();
            rig.ResetView();
            stamina = 1f;
            staminaDelay = 0f;
            sprintToggled = false;
            sprinting = false;
            SetCrouch(false);
            airJumpUsed = false;
            hurtSoundTimer = 0f;
            controlEnabled = true;
            Teleport(feet, yawDeg);
        }

        /// <inheritdoc cref="IKnockback.AddImpulse"/>
        public void AddImpulse(Vector3 v)
        {
            if (!health.IsAlive || float.IsNaN(v.x + v.y + v.z)) return;
            push.x += v.x;
            push.z += v.z;
            float m = new Vector2(push.x, push.z).magnitude;
            if (m > 32f) { push.x *= 32f / m; push.z *= 32f / m; }
            pendingLift += v.y;
        }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            tr = transform;
            if (body == null) body = GetComponent<CharacterController>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (status == null) status = GetComponent<PlayerStatus>();
            if (rig == null) rig = GetComponent<PlayerCameraRig>();
            if (footsteps == null) footsteps = GetComponent<PlayerFootsteps>();
            if (arms == null) arms = GetComponent<PlayerArms>();
            controls = new PlayerControls();
            yaw = tr.eulerAngles.y;
            health.Init();
            status.ResetMeters();
            G.Player = this;
        }

        void OnEnable()
        {
            controls.Enable();
            GameEvents.SettingsChanged += ReadSettings;
            ReadSettings();
        }

        void OnDisable()
        {
            controls.Disable();
            GameEvents.SettingsChanged -= ReadSettings;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnDestroy()
        {
            controls.Dispose();
            if (ReferenceEquals(G.Player, this)) G.Player = NullPlayer.Instance;
        }

        void ReadSettings()
        {
            GameSettings s = G.Settings;
            sensitivity = s.mouseSensitivity;
            invertY = s.invertY;
            rig.SetBaseFov(s.fov);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool hasControl = controlEnabled && health.IsAlive && !UiState.ModalOpen && !G.Flow.Paused;
            if (hasControl && G.Flow.RunActive && Cursor.lockState != CursorLockMode.Locked && Application.isFocused)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (dt <= 0f) return;

            if (hurtSoundTimer > 0f) hurtSoundTimer -= dt;
            if (hasControl) Look(dt);

            Vector2 input = hasControl ? Vector2.ClampMagnitude(controls.Move, 1f) : Vector2.zero;
            sinceJumpPressed += dt;
            if (hasControl && controls.JumpPressed) sinceJumpPressed = 0f;
            UpdateCrouch(hasControl && controls.CrouchHeld);
            UpdateSprint(dt, hasControl, input);

            // Small fixed-size steps keep the motion the same at any frame rate or time scale.
            Vector3 before = tr.position;
            float left = Mathf.Min(dt, 0.35f);
            while (left > 1e-5f)
            {
                float step = Mathf.Min(left, MaxStep);
                left -= step;
                Step(step, input);
            }
            Velocity = (tr.position - before) / dt;

            float speed = new Vector2(move.x, move.z).magnitude;
            bool running = sprinting && speed > walkSpeed * 0.8f;
            rig.Apply(dt, speed, Vector3.Dot(move, tr.right), grounded, running, crouching);
            if (arms != null) arms.Apply(dt, this, grounded ? speed : 0f, running, crouching);

            if (!health.IsAlive) return;
            Vector3 feet = tr.position;
            if (footsteps != null)
            {
                if (rig.FootDown) footsteps.Step(feet, status.WaterDepth, crouching, running);
                footsteps.Breathe(dt, stamina);
            }
            status.Tick(dt, this, feet, EyePosition, onIce);
            health.Tick(dt, G.Flow.Phase == RunPhase.Calm);

            if (!health.IsAlive) return;
            if (RegionMap.InPit(feet) && feet.y < RegionMap.PoolLevel + 0.2f) Kill(new DamageInfo(0f, DamageKind.PotionPool));
            else if (feet.y < KillHeight)
                Kill(new DamageInfo(0f, RegionMap.Radius(feet) > RegionMap.RegionOuter ? DamageKind.Drowning : DamageKind.Other));
        }

        void Look(float dt)
        {
            Vector2 mouse = controls.MouseDelta * (mouseDegreesPerCount * sensitivity);
            Vector2 stick = controls.StickLook;
            stick *= stick.magnitude * stickDegreesPerSecond * Mathf.Lerp(0.6f, 1.4f, Mathf.InverseLerp(0.2f, 3f, sensitivity)) * dt;
            yaw = Mathf.Repeat(yaw + mouse.x + stick.x, 360f);
            rig.AddPitch((mouse.y + stick.y) * (invertY ? -1f : 1f));
            tr.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void UpdateCrouch(bool wanted)
        {
            if (wanted == crouching) return;
            if (!wanted)
            {
                // Stay down while there is no room to stand up.
                float r = body.radius * 0.85f;
                Vector3 from = tr.position + Vector3.up * (crouchHeight - r);
                if (Physics.SphereCast(from, r, Vector3.up, out RaycastHit hit, standHeight - crouchHeight, Layers.SolidMask, QueryTriggerInteraction.Ignore)) return;
            }
            SetCrouch(wanted);
        }

        void SetCrouch(bool on)
        {
            crouching = on;
            float h = on ? crouchHeight : standHeight;
            body.height = h;
            body.center = new Vector3(0f, h * 0.5f, 0f);
        }

        void UpdateSprint(float dt, bool hasControl, Vector2 input)
        {
            if (hasControl && controls.SprintTogglePressed) sprintToggled = !sprintToggled;
            if (input.sqrMagnitude < 0.05f) sprintToggled = false;
            bool wants = hasControl && !crouching && (controls.SprintHeld || sprintToggled) && input.y > 0.1f;

            // Once empty, sprinting needs a little stamina back before it starts again.
            if (wants && stamina > 0f && (sprinting || stamina > 0.12f))
            {
                sprinting = true;
                stamina = Mathf.Max(0f, stamina - dt / Mathf.Max(0.1f, staminaSeconds));
                staminaDelay = staminaRegenDelay;
                if (stamina <= 0f) sprinting = false;
            }
            else
            {
                sprinting = false;
                if (staminaDelay > 0f) staminaDelay -= dt;
                else stamina = Mathf.Min(1f, stamina + dt / Mathf.Max(0.1f, staminaRefillSeconds));
            }
        }

        // ------------------------------------------------ movement ------------------------------------------------

        void Step(float dt, Vector2 input)
        {
            sinceGrounded = grounded ? 0f : sinceGrounded + dt;

            // Wanted horizontal velocity.
            float target = sprinting ? sprintSpeed : crouching ? crouchSpeed : walkSpeed;
            if (input.y < -0.1f) target *= backwardFactor;
            if (status.WaterDepth > wadeDepth) target *= 0.5f;
            float a = yaw * Mathf.Deg2Rad;
            float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            var wish = new Vector3((input.x * cos + input.y * sin) * target, 0f, (input.y * cos - input.x * sin) * target);
            float accel = !grounded ? airAcceleration : onIce ? iceAcceleration
                : wish.sqrMagnitude < 0.01f ? stopAcceleration : groundAcceleration;
            move = Vector3.MoveTowards(move, wish, accel * dt);

            // Knockback fades: fast on the ground, slowly in the air and on ice.
            float drag = grounded ? (onIce ? 0.8f : 7f) : 0.7f;
            push *= Mathf.Exp(-drag * dt);
            if (push.sqrMagnitude < 0.01f) push = Vector3.zero;

            // Vertical.
            bool wasGrounded = grounded;
            if (grounded)
            {
                if (!tooSteep) airJumpUsed = false;
                // Keeps the body on slopes and ramps at any speed (1.2 = tangent of the 50 degree slope limit).
                if (vertical < 0f) vertical = -Mathf.Max(3f, new Vector2(move.x + push.x, move.z + push.z).magnitude * 1.2f);
                if (pendingLift > gravity * dt) { vertical = pendingLift; grounded = false; sinceGrounded = 1f; }
            }
            else vertical += pendingLift;
            pendingLift = 0f;

            if (sinceJumpPressed < jumpBuffer)
            {
                // No climbing of cliff faces by jumping, but never trap someone who is wedged on one.
                bool groundJump = sinceGrounded < coyoteTime && (!tooSteep || steepTime > 0.35f);
                bool airJump = !groundJump && !airJumpUsed && G.Progress.HasPerk(PerkId.DoubleJump);
                if (groundJump || airJump)
                {
                    vertical = Mathf.Sqrt(2f * gravity * jumpHeight);
                    if (airJump) airJumpUsed = true;
                    grounded = false;
                    sinceGrounded = 1f;
                    sinceJumpPressed = 1f;
                }
            }
            if (!grounded) vertical = Mathf.Max(vertical - gravity * dt, -MaxFall);

            Vector3 velocity = move + push;
            Vector3 here = tr.position;
            if (!status.Sheltered)
            {
                // Wind never blows anyone into the pit.
                Vector3 wind = MeteorTornadoMath.SafePush(here, G.Weather.WindAt(here), RegionMap.RoadOuter, RegionMap.CoastRadius - 6f, false);
                float catches = crouching ? crouchWindFactor : 1f;
                velocity.x += wind.x * catches;
                velocity.z += wind.z * catches;
            }

            // Too steep to stand on: slide down.
            if (wasGrounded && tooSteep)
            {
                var down = new Vector3(groundNormal.x, 0f, groundNormal.z).normalized;
                velocity += down * 6f;
            }
            // The island ends at the waterline: no walking out over the ice.
            velocity = MeteorTornadoMath.SafePush(here, velocity, 0f, RegionMap.CoastRadius - 2f, false);
            velocity.y = vertical;

            float fallSpeed = -vertical;
            groundLayer = -1;
            groundNormal = Vector3.up;
            CollisionFlags hit = body.Move(velocity * dt);
            bool below = (hit & CollisionFlags.Below) != 0;
            if ((hit & CollisionFlags.Above) != 0 && vertical > 0f) vertical = 0f;
            if (below && vertical <= 0f)
            {
                if (!wasGrounded && fallSpeed > 4f)
                {
                    rig.Land(fallSpeed);
                    if (footsteps != null && health.IsAlive) footsteps.Land(tr.position, status.WaterDepth, fallSpeed);
                }
                grounded = true;
                onIce = groundLayer >= 0 && groundLayer == Layers.Water;
                tooSteep = IsTooSteep();
                steepTime = tooSteep ? steepTime + dt : 0f;
            }
            else
            {
                if (wasGrounded && vertical < 0f) vertical = 0f;   // walked off an edge: start falling from rest
                grounded = false;
                onIce = false;
                tooSteep = false;
                steepTime = 0f;
            }
        }

        /// <summary>
        /// The contact normal alone is not enough: a capsule resting on the edge of a step reports a steep normal too.
        /// Only a steep surface right below the feet counts.
        /// </summary>
        bool IsTooSteep()
        {
            if (groundNormal.y >= SteepNormal || groundNormal.y < 0.05f) return false;
            RaycastHit hit;
            Vector3 from = tr.position + Vector3.up * 0.5f;
            if (!Physics.Raycast(from, Vector3.down, out hit, 1.4f, Layers.GroundMask, QueryTriggerInteraction.Ignore)) return true;
            return hit.normal.y < SteepNormal;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y < 0.05f) return;
            if (groundLayer >= 0 && hit.normal.y < groundNormal.y) return;   // keep the flattest contact of this step
            groundNormal = hit.normal;
            groundLayer = hit.gameObject.layer;
        }
    }
}
