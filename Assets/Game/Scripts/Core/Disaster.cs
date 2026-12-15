using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// Base class of the eight disasters. ONE instance of each lives in the Game scene under Systems/Disasters and is
    /// reused every time its potion lands (a wave never throws the same potion twice). The base class runs the clock,
    /// ends the disaster after Duration seconds and raises DisasterStarted / DisasterEnded. Subclasses implement the rules.
    /// </summary>
    public abstract class Disaster : MonoBehaviour
    {
        static readonly Disaster[] registry = new Disaster[PotionCatalog.Count];

        public abstract PotionType Type { get; }
        /// <summary>Total seconds from landing until it is over (durations never scale with intensity).</summary>
        public abstract float Duration { get; }

        public PotionThrow Throw { get; private set; }
        public bool Running { get; private set; }
        public float Elapsed { get; private set; }
        public float Intensity { get { return Throw != null ? Throw.intensity : 1f; } }
        public Vector3 Impact { get { return Throw != null ? Throw.target : Vector3.zero; } }
        public Region TargetRegion { get { return Throw != null ? Throw.region : Region.Village; } }
        public float Remaining { get { return Running ? Mathf.Max(0f, Duration - Elapsed) : 0f; } }

        public static Disaster Get(PotionType type) { return registry[(int)type]; }
        public static bool IsRunning(PotionType type) { Disaster d = registry[(int)type]; return d != null && d.Running; }
        public static bool AnyRunning
        {
            get
            {
                for (int i = 0; i < registry.Length; i++) if (registry[i] != null && registry[i].Running) return true;
                return false;
            }
        }

        protected virtual void Awake() { registry[(int)Type] = this; }

        protected virtual void OnEnable() { GameEvents.RunReset += HandleRunReset; }
        protected virtual void OnDisable() { GameEvents.RunReset -= HandleRunReset; }

        protected virtual void OnDestroy()
        {
            if (registry[(int)Type] == this) registry[(int)Type] = null;
        }

        /// <summary>Called by the GameManager when the potion lands.</summary>
        public void Begin(PotionThrow t)
        {
            if (Running) End();
            Throw = t;
            if (t != null) t.disaster = this;
            Elapsed = 0f;
            Running = true;
            OnBegin();
            GameEvents.RaiseDisasterStarted(this);
        }

        /// <summary>Stops the disaster now (also called automatically when Elapsed reaches Duration).</summary>
        public void End()
        {
            if (!Running) return;
            Running = false;
            OnEnd();
            if (Throw != null) Throw.ended = true;
            GameEvents.RaiseDisasterEnded(this);
        }

        protected virtual void Update()
        {
            if (!Running) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Elapsed += dt;
            OnTick(dt);
            if (Running && Elapsed >= Duration) End();
        }

        void HandleRunReset()
        {
            if (Running) { Running = false; OnEnd(); }
            Throw = null;
            Elapsed = 0f;
            OnRunReset();
        }

        protected abstract void OnBegin();
        protected abstract void OnTick(float dt);
        /// <summary>Stop effects and hazards owned by this disaster. Lasting damage (burnt, collapsed) stays.</summary>
        protected abstract void OnEnd();
        /// <summary>New run: undo everything, including lasting damage this disaster did to the map.</summary>
        protected virtual void OnRunReset() { }
    }
}
