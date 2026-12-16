using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// What the on-screen controls say this frame. Written by TouchControls, read by PlayerControls. Everything is zero
    /// while the player uses another device.
    /// </summary>
    public static class TouchInput
    {
        /// <summary>The player is playing with their fingers: on-screen controls up, and nobody should lock the cursor.</summary>
        public static bool Active { get; private set; }
        public static Vector2 Move { get; private set; }            // magnitude 0..1
        public static Vector2 LookCounts { get; private set; }      // finger drag of this frame, in mouse counts
        public static bool JumpPressed { get; private set; }        // true for one frame
        public static bool SprintHeld { get; private set; }
        public static bool CrouchHeld { get; private set; }

        public static void Set(Vector2 move, Vector2 lookCounts, bool jump, bool sprint, bool crouch)
        {
            Move = move;
            LookCounts = lookCounts;
            JumpPressed = jump;
            SprintHeld = sprint;
            CrouchHeld = crouch;
        }

        public static void SetActive(bool active)
        {
            Active = active;
            if (!active) Set(Vector2.zero, Vector2.zero, false, false, false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { SetActive(false); }
    }

    /// <summary>
    /// On-screen controls for phones and touch laptops: a movement stick that appears under the left thumb (push it to
    /// the rim to sprint), drag anywhere on the right half to look, and jump, crouch, pause and (while the offer is up)
    /// bank buttons. The layer shows up with the first touch and goes away as soon as a key, the mouse or a gamepad is used.
    /// Fingers are read straight from the touch screen, not through the EventSystem, so all of them work at once; the
    /// menus keep using the EventSystem. Runs before the player reads its input. Built by TouchPart.
    /// </summary>
    [DefaultExecutionOrder(-120)]
    [DisallowMultipleComponent]
    public class TouchControls : MonoBehaviour
    {
        [Header("Parts (assigned by TouchPart)")]
        public CanvasGroup group;
        [Tooltip("Kept inside the safe area of the screen (notch, rounded corners).")] public RectTransform safeRoot;
        public RectTransform stickBase;
        public RectTransform stickKnob;
        public Image stickRim;
        public RectTransform jumpButton;
        public RectTransform crouchButton;
        public RectTransform pauseButton;
        public RectTransform bankButton;
        public Image jumpImage, crouchImage, pauseImage, bankImage;
        public Text bankText;

        [Header("Feel")]
        [Tooltip("Stick radius in canvas units.")] public float stickRadius = 120f;
        [Range(0f, 0.4f)] public float stickDeadZone = 0.12f;
        [Tooltip("Share of the radius at which the player walks at full speed.")] [Range(0.5f, 1f)] public float fullWalkAt = 0.72f;
        [Tooltip("Share of the radius at which sprinting starts (the finger may go past the rim).")] public float sprintAt = 1.0f;
        [Tooltip("Share of the screen width that belongs to the stick.")] [Range(0.3f, 0.6f)] public float stickSide = 0.42f;
        [Tooltip("Mouse counts for a drag across the full height of the screen. 1900 is about 160 degrees at sensitivity 1.")]
        public float lookCountsPerScreen = 1900f;
        [Tooltip("Extra room around every button, in canvas units.")] public float buttonPadding = 22f;
        [Range(0f, 1f)] public float idleAlpha = 0.62f;

        [Header("Look")]
        public Color normalColor = new Color(1f, 1f, 1f, 0.55f);
        public Color pressedColor = new Color(1f, 1f, 1f, 0.95f);
        public Color activeColor = new Color(0.86f, 0.62f, 1f, 0.95f);

        const int None = -1;
        const float MouseMutedAfterTouch = 0.8f;       // Windows moves the mouse pointer to every touch

        int stickFinger = None, lookFinger = None, jumpFinger = None;
        Vector2 stickOrigin, stickPos, lookLast, jumpLast, lookPixels;
        bool jumpNow, sprint, crouch, bankOffered, visible, touchDevice;
        float lastTouchTime = -10f, alpha;
        Vector2 stickRest;
        Rect appliedSafeArea;
        Vector2Int appliedScreen;
        Canvas canvas;
        PauseMenu pauseMenu;

        void Awake()
        {
            canvas = GetComponentInParent<Canvas>();
            if (canvas != null) canvas = canvas.rootCanvas;
            if (stickBase != null) stickRest = stickBase.anchoredPosition;
            touchDevice = Application.isMobilePlatform || SystemInfo.deviceType == DeviceType.Handheld;
            TouchInput.SetActive(touchDevice && Touchscreen.current != null);
            ShowBank(false);
            SetAlpha(0f);
        }

        void Start()
        {
            pauseMenu = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            GameEvents.CashOutOffered += HandleOffer;
            GameEvents.CashOutClosed += HandleOfferClosed;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.CashOutOffered -= HandleOffer;
            GameEvents.CashOutClosed -= HandleOfferClosed;
            GameEvents.RunReset -= HandleReset;
            TouchInput.SetActive(false);
        }

        void HandleOffer(int coins, float seconds)
        {
            if (bankText != null) bankText.text = "BANK " + coins.ToString();
            ShowBank(true);
        }

        void HandleOfferClosed(bool banked) { ShowBank(false); }

        void HandleReset()
        {
            ShowBank(false);
            ReleaseAll();
            crouch = false;
        }

        void ShowBank(bool on)
        {
            bankOffered = on;
            if (bankButton != null && bankButton.gameObject.activeSelf != on) bankButton.gameObject.SetActive(on);
        }

        void Update()
        {
            jumpNow = false;
            lookPixels = Vector2.zero;

            Touchscreen screen = Touchscreen.current;
            bool playing = G.Flow.RunActive && !G.Flow.Paused && !UiState.ModalOpen;
            if (screen != null) ReadFingers(screen, playing);
            else if (stickFinger != None || lookFinger != None) ReleaseAll();
            if (TouchInput.Active && OtherDeviceUsed())
            {
                TouchInput.SetActive(false);
                ReleaseAll();
                crouch = false;
            }

            bool show = TouchInput.Active && playing && G.Player.IsAlive;
            if (!show && visible) ReleaseAll();
            visible = show;

            if (TouchInput.Active)
            {
                Vector2 move = StickMove();
                if (sprint) crouch = false;
                float perPixel = lookCountsPerScreen / Mathf.Max(1, Screen.height);
                TouchInput.Set(move, lookPixels * perPixel, jumpNow, sprint, crouch);
            }

            float target = show ? (stickFinger != None || lookFinger != None ? 1f : idleAlpha) : 0f;
            if (alpha != target) SetAlpha(Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime * 5f));
            if (!show) return;
            FitSafeArea();
            Draw();
        }

        // ------------------------------------------------ fingers ------------------------------------------------

        void ReadFingers(Touchscreen screen, bool playing)
        {
            bool stickDown = false, lookDown = false, jumpDown = false;
            var touches = screen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl touch = touches[i];
                bool began = touch.press.wasPressedThisFrame, down = touch.press.isPressed;
                if (!began && !down) continue;
                lastTouchTime = Time.unscaledTime;
                if (!TouchInput.Active) TouchInput.SetActive(true);
                if (!playing) continue;

                int id = touch.touchId.ReadValue();
                if (began) Begin(id, touch.startPosition.ReadValue());
                Drag(id, touch.position.ReadValue());
                if (!down) continue;             // pressed and released within one frame
                stickDown |= id == stickFinger;
                lookDown |= id == lookFinger;
                jumpDown |= id == jumpFinger;
            }
            if (!stickDown) { stickFinger = None; sprint = false; }
            if (!lookDown) lookFinger = None;
            if (!jumpDown) jumpFinger = None;
        }

        void Begin(int id, Vector2 p)
        {
            if (bankOffered && Hit(bankButton, p))
            {
                ShowBank(false);
                G.Flow.BankAndLeave();
                return;
            }
            if (Hit(pauseButton, p))
            {
                if (pauseMenu != null) pauseMenu.Pause();
                else G.Flow.SetPaused(true);
                return;
            }
            if (Hit(crouchButton, p)) { crouch = !crouch; return; }
            if (Hit(jumpButton, p))
            {
                jumpNow = true;
                crouch = false;
                jumpFinger = id;          // the thumb that jumps may go on to turn the view
                jumpLast = p;
                return;
            }
            if (p.x < Screen.width * stickSide)
            {
                if (stickFinger != None) return;
                stickFinger = id;
                stickOrigin = stickPos = p;
            }
            else if (lookFinger == None)
            {
                lookFinger = id;
                lookLast = p;
            }
        }

        void Drag(int id, Vector2 p)
        {
            if (id == stickFinger) stickPos = p;
            else if (id == lookFinger) { lookPixels += p - lookLast; lookLast = p; }
            else if (id == jumpFinger) { lookPixels += p - jumpLast; jumpLast = p; }
        }

        void ReleaseAll()
        {
            stickFinger = lookFinger = jumpFinger = None;
            sprint = false;
        }

        bool Hit(RectTransform button, Vector2 p)
        {
            if (button == null || !button.gameObject.activeInHierarchy) return false;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(button, p, null, out local)) return false;
            Rect r = button.rect;
            return local.x > r.xMin - buttonPadding && local.x < r.xMax + buttonPadding
                && local.y > r.yMin - buttonPadding && local.y < r.yMax + buttonPadding;
        }

        Vector2 StickMove()
        {
            if (stickFinger == None) return Vector2.zero;
            float radius = Mathf.Max(1f, stickRadius * UnitsToPixels());
            Vector2 v = (stickPos - stickOrigin) / radius;
            float m = v.magnitude;
            // The base follows a thumb that runs far past the rim, so turning around never needs a long way back.
            if (m > 1.35f)
            {
                stickOrigin = stickPos - v / m * (radius * 1.35f);
                v = v / m * 1.35f;
                m = 1.35f;
            }
            if (sprint) sprint = m > sprintAt * 0.82f && v.y > 0f;
            else sprint = m >= sprintAt && v.y > m * 0.45f;
            if (m <= stickDeadZone) return Vector2.zero;
            float speed = sprint ? 1f : Mathf.Clamp01((m - stickDeadZone) / Mathf.Max(0.05f, fullWalkAt - stickDeadZone));
            return v / m * speed;
        }

        float UnitsToPixels() { return canvas != null && canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f; }

        // ------------------------------------------------ other devices ------------------------------------------------

        bool OtherDeviceUsed()
        {
            Keyboard kb = Keyboard.current;
            // Escape is the Back button of an Android phone: it opens the pause menu, it does not mean "keyboard".
            if (kb != null && kb.anyKey.wasPressedThisFrame && !kb.escapeKey.wasPressedThisFrame) return true;
            Gamepad pad = Gamepad.current;
            if (pad != null && pad.wasUpdatedThisFrame && PadUsed(pad)) return true;
            Mouse mouse = Mouse.current;
            if (mouse == null || touchDevice || Time.unscaledTime - lastTouchTime < MouseMutedAfterTouch) return false;
            return mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame
                || mouse.delta.ReadValue().sqrMagnitude > 9f;
        }

        static bool PadUsed(Gamepad pad)
        {
            return pad.leftStick.ReadValue().sqrMagnitude > 0.1f || pad.rightStick.ReadValue().sqrMagnitude > 0.1f
                || pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame
                || pad.buttonWest.wasPressedThisFrame || pad.startButton.wasPressedThisFrame || pad.leftTrigger.wasPressedThisFrame;
        }

        // ------------------------------------------------ drawing ------------------------------------------------

        void SetAlpha(float a)
        {
            alpha = a;
            if (group != null) group.alpha = a;
            if (safeRoot != null && safeRoot.gameObject.activeSelf != a > 0f) safeRoot.gameObject.SetActive(a > 0f);
        }

        void FitSafeArea()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            Rect area = Screen.safeArea;
            if (safeRoot == null || (area == appliedSafeArea && size == appliedScreen) || size.x <= 0 || size.y <= 0) return;
            appliedSafeArea = area;
            appliedScreen = size;
            CanvasFit.Inset(safeRoot, area, size);
        }

        void Draw()
        {
            if (stickBase != null && stickKnob != null)
            {
                float toUnits = 1f / UnitsToPixels();
                if (stickFinger != None)
                {
                    Vector2 local;
                    var parent = (RectTransform)stickBase.parent;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, stickOrigin, null, out local);
                    stickBase.anchoredPosition = local - parent.rect.min;       // anchored to the lower left corner
                    stickKnob.anchoredPosition = Vector2.ClampMagnitude((stickPos - stickOrigin) * toUnits, stickRadius);
                }
                else
                {
                    stickBase.anchoredPosition = stickRest;
                    stickKnob.anchoredPosition = Vector2.zero;
                }
                Tint(stickRim, sprint ? activeColor : normalColor);
            }
            Tint(jumpImage, jumpFinger != None ? pressedColor : normalColor);
            Tint(crouchImage, crouch ? activeColor : normalColor);
        }

        static void Tint(Image image, Color c) { if (image != null && image.color != c) image.color = c; }
    }

    /// <summary>
    /// Keeps the main canvas readable from a 6 inch phone to a desktop monitor. Every screen is laid out for 1920 x 1080
    /// units; the canvas never shows less than that, so nothing is cut off on any aspect ratio. Phones get a smaller
    /// reference, which makes everything about 20 % larger. The HUD is also pulled in from the notch.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    [RequireComponent(typeof(CanvasScaler))]
    public class CanvasFit : MonoBehaviour
    {
        public Vector2 desktopReference = new Vector2(1920f, 1080f);
        [Tooltip("The tallest screens (settings, shop) are 870 units high: do not go below 900.")]
        public Vector2 phoneReference = new Vector2(1700f, 900f);
        [Tooltip("Screens with a shorter side below this many inches count as phones.")] public float phoneInches = 4f;
        [Tooltip("Full-screen layers whose content must stay clear of the notch.")] public RectTransform[] keepInSafeArea = new RectTransform[0];

        CanvasScaler scaler;
        Vector2Int seen;
        Rect seenArea;

        void Awake()
        {
            scaler = GetComponent<CanvasScaler>();
            Apply();
        }

        void Update()
        {
            if (Screen.width != seen.x || Screen.height != seen.y || Screen.safeArea != seenArea) Apply();
        }

        void Apply()
        {
            seen = new Vector2Int(Screen.width, Screen.height);
            seenArea = Screen.safeArea;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = IsPhone() ? phoneReference : desktopReference;
            for (int i = 0; i < keepInSafeArea.Length; i++)
                if (keepInSafeArea[i] != null) Inset(keepInSafeArea[i], seenArea, seen);
        }

        bool IsPhone()
        {
            if (!Application.isMobilePlatform && SystemInfo.deviceType != DeviceType.Handheld) return false;
            float dpi = Screen.dpi;
            return dpi < 50f || Mathf.Min(Screen.width, Screen.height) / dpi < phoneInches;
        }

        /// <summary>Stretches a rect over the safe part of the screen.</summary>
        public static void Inset(RectTransform rt, Rect area, Vector2Int screen)
        {
            if (screen.x <= 0 || screen.y <= 0) return;
            rt.anchorMin = new Vector2(area.xMin / screen.x, area.yMin / screen.y);
            rt.anchorMax = new Vector2(area.xMax / screen.x, area.yMax / screen.y);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
