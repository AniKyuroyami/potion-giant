using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// One full-screen UI screen (child of the canvas): shown and hidden with SetActive plus a CanvasGroup fade and a
    /// small slide, all on unscaled time. While open it owns keyboard / gamepad focus: it selects firstSelected when it
    /// opens and takes the selection back if it is lost (a click on empty space) or wanders outside the screen.
    /// </summary>
    [DisallowMultipleComponent]
    public class MenuScreen : MonoBehaviour
    {
        public CanvasGroup group;
        [Tooltip("Optional panel that slides into place while the screen fades in.")] public RectTransform slideTarget;
        public Vector2 slideOffset = new Vector2(0f, -40f);
        public float fadeInTime = 0.22f;
        public float fadeOutTime = 0.12f;
        [Tooltip("Gets keyboard / gamepad focus when the screen opens.")] public Selectable firstSelected;

        enum State { Closed, Opening, Open, Closing }

        State state = State.Closed;
        float progress;
        Vector2 restPosition;
        bool restKnown;
        GameObject lastSelected;

        /// <summary>Opening or fully open (takes input).</summary>
        public bool IsOpen { get { return state == State.Opening || state == State.Open; } }
        /// <summary>Anything but closed (includes the fade-out).</summary>
        public bool IsVisible { get { return state != State.Closed; } }

        /// <summary>Activates the screen and fades it in. restoreSelection puts focus back where it was last time.</summary>
        public void Show(bool restoreSelection = false)
        {
            CacheRest();
            if (state == State.Closed) progress = 0f;
            state = State.Opening;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (group != null)
            {
                group.interactable = true;
                group.blocksRaycasts = true;
            }
            Apply();

            GameObject focus = null;
            if (restoreSelection && lastSelected != null && lastSelected.activeInHierarchy) focus = lastSelected;
            else if (firstSelected != null) focus = firstSelected.gameObject;
            lastSelected = focus;
            if (focus != null) UiButtonFx.SelectSilently(focus);
        }

        /// <summary>Fades out, then deactivates the object. Input is released immediately.</summary>
        public void Hide()
        {
            if (state == State.Closed || !gameObject.activeInHierarchy)
            {
                HideInstant();
                return;
            }
            state = State.Closing;
            if (group != null)
            {
                group.interactable = false;
                group.blocksRaycasts = false;
            }
        }

        public void HideInstant()
        {
            state = State.Closed;
            progress = 0f;
            if (group != null)
            {
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
            }
            if (restKnown && slideTarget != null) slideTarget.anchoredPosition = restPosition;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void OnDisable()
        {
            // Deactivated from outside (scene unload, parent hidden): do not come back half-faded.
            if (state != State.Closed)
            {
                state = State.Closed;
                progress = 0f;
            }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (state == State.Opening)
            {
                progress += dt / Mathf.Max(0.01f, fadeInTime);
                if (progress >= 1f)
                {
                    progress = 1f;
                    state = State.Open;
                }
                Apply();
            }
            else if (state == State.Closing)
            {
                progress -= dt / Mathf.Max(0.01f, fadeOutTime);
                if (progress <= 0f)
                {
                    HideInstant();
                    return;
                }
                Apply();
            }

            if (state == State.Opening || state == State.Open) KeepSelection();
        }

        void CacheRest()
        {
            if (restKnown) return;
            if (slideTarget != null) restPosition = slideTarget.anchoredPosition;
            restKnown = true;
        }

        void Apply()
        {
            if (group != null) group.alpha = progress;
            if (slideTarget != null && restKnown)
            {
                float k = 1f - progress;
                k = k * k * k;   // ease out
                slideTarget.anchoredPosition = restPosition + slideOffset * k;
            }
        }

        void KeepSelection()
        {
            EventSystem es = EventSystem.current;
            if (es == null) return;
            GameObject cur = es.currentSelectedGameObject;
            if (cur != null && cur.activeInHierarchy && cur.transform.IsChildOf(transform))
            {
                lastSelected = cur;
                return;
            }
            GameObject focus = lastSelected != null && lastSelected.activeInHierarchy ? lastSelected
                : (firstSelected != null && firstSelected.gameObject.activeInHierarchy ? firstSelected.gameObject : null);
            if (focus != null) UiButtonFx.SelectSilently(focus);
        }
    }
}
