using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Juice for any Selectable (button, toggle, slider): scales up while hovered or selected, squashes on press, can
    /// light an outline / row highlight, and plays the UI hover and click sounds through G.Audio. Hovering with the
    /// mouse also selects the control, so mouse, keyboard and gamepad always share ONE highlight.
    /// Runs on unscaled time (works while the game is paused).
    /// </summary>
    [DisallowMultipleComponent]
    public class UiButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler,
        IPointerClickHandler, ISubmitHandler
    {
        [Tooltip("What scales. Defaults to this object.")] public RectTransform target;
        [Tooltip("Scale while hovered or selected. 1 = no scaling (use a selection frame instead).")] public float hoverScale = 1.05f;
        [Tooltip("How far the control squashes when pressed (fraction of its size).")] public float pressPunch = 0.07f;
        [Tooltip("Optional outline or row highlight shown while hovered or selected.")] public Graphic selectionFrame;
        public bool selectOnHover = true;
        public bool hoverSound = true;
        public bool clickSound = true;

        Selectable selectable;
        bool hovered, selected;
        float current = 1f, punch;

        static int silent;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { silent = 0; }

        /// <summary>Moves keyboard / gamepad focus without the hover blip (used when a screen opens).</summary>
        public static void SelectSilently(GameObject go)
        {
            EventSystem es = EventSystem.current;
            if (es == null || go == null || es.alreadySelecting) return;
            if (es.currentSelectedGameObject == go) return;
            silent++;
            try { es.SetSelectedGameObject(go); }
            finally { silent--; }
        }

        bool Interactable { get { return selectable == null || selectable.IsInteractable(); } }

        void Awake()
        {
            selectable = GetComponent<Selectable>();
            if (target == null) target = transform as RectTransform;
        }

        void OnEnable()
        {
            hovered = false;
            punch = 0f;
            current = 1f;
            EventSystem es = EventSystem.current;
            selected = es != null && es.currentSelectedGameObject == gameObject;
            if (target != null) target.localScale = Vector3.one;
            SetFrame(selected);
        }

        void OnDisable()
        {
            hovered = false;
            selected = false;
            punch = 0f;
            current = 1f;
            if (target != null) target.localScale = Vector3.one;
            SetFrame(false);
        }

        void Update()
        {
            float goal = (hovered || selected) && Interactable ? hoverScale : 1f;
            if (punch <= 0f && Mathf.Abs(current - goal) < 0.0005f) return;   // at rest: nothing to do

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            current = Mathf.Lerp(current, goal, 1f - Mathf.Exp(-22f * dt));
            if (Mathf.Abs(current - goal) < 0.0005f) current = goal;
            if (punch > 0f) punch = Mathf.Max(0f, punch - dt * 7f);
            if (target != null)
            {
                float s = current * (1f - pressPunch * punch);
                target.localScale = new Vector3(s, s, 1f);
            }
        }

        void SetFrame(bool on)
        {
            if (selectionFrame != null && selectionFrame.enabled != on) selectionFrame.enabled = on;
        }

        void PlayHover()
        {
            if (hoverSound && Interactable) G.Audio.Play(Sfx.UiHover, 0.6f);
        }

        void Click()
        {
            if (!Interactable) return;
            punch = 1f;
            if (clickSound) G.Audio.Play(Sfx.UiClick);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            if (selected) return;
            if (selectOnHover && Interactable)
            {
                EventSystem es = EventSystem.current;
                if (es != null && !es.alreadySelecting)
                {
                    es.SetSelectedGameObject(gameObject);   // OnSelect lights the frame and plays the sound
                    return;
                }
            }
            SetFrame(true);
            PlayHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            if (!selected) SetFrame(false);
        }

        public void OnSelect(BaseEventData eventData)
        {
            selected = true;
            SetFrame(true);
            if (silent == 0) PlayHover();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            if (!hovered) SetFrame(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Click();
        }

        public void OnSubmit(BaseEventData eventData) { Click(); }
    }
}
