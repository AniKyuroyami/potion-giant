using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Keeps one canvas readable from a 6 inch phone to a desktop monitor. The canvas never shows less than its reference
    /// size (Expand), so nothing is cut off or overlaps on any aspect ratio. Phones get a lower reference, which makes
    /// everything about a fifth larger there. Corner panels are pulled in from the notch. Added to every canvas by TouchPart.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    [RequireComponent(typeof(CanvasScaler))]
    public class CanvasFit : MonoBehaviour
    {
        [Tooltip("Smallest size in canvas units that must be visible on a phone. The other devices use the size set on the CanvasScaler.")]
        public Vector2 phoneReference = new Vector2(1700f, 900f);
        [Tooltip("Hand-held screens with a shorter side below this many inches count as phones.")] public float phoneInches = 4f;
        [Tooltip("Panels that must stay clear of the notch: moved inwards by the width of the unsafe strip on their side.")]
        public RectTransform[] keepInSafeArea = new RectTransform[0];

        CanvasScaler scaler;
        Canvas canvas;
        Vector2 normalReference;
        Vector2[] restMin, restMax;          // offsets as built
        Vector2Int seenScreen;
        Rect seenArea;

        void Awake()
        {
            scaler = GetComponent<CanvasScaler>();
            canvas = GetComponent<Canvas>();
            normalReference = scaler.referenceResolution;
            restMin = new Vector2[keepInSafeArea.Length];
            restMax = new Vector2[keepInSafeArea.Length];
            for (int i = 0; i < keepInSafeArea.Length; i++)
            {
                if (keepInSafeArea[i] == null) continue;
                restMin[i] = keepInSafeArea[i].offsetMin;
                restMax[i] = keepInSafeArea[i].offsetMax;
            }
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            Fit();
        }

        void Update()
        {
            if (Screen.width != seenScreen.x || Screen.height != seenScreen.y || Screen.safeArea != seenArea) Fit();
        }

        void Fit()
        {
            seenScreen = new Vector2Int(Screen.width, Screen.height);
            seenArea = Screen.safeArea;
            if (seenScreen.x <= 0 || seenScreen.y <= 0) return;
            Vector2 reference = IsPhone() ? phoneReference : normalReference;
            scaler.referenceResolution = reference;

            // Same formula as the scaler in Expand mode; its own value only arrives later in the frame.
            float scale = Mathf.Max(0.01f, Mathf.Min(seenScreen.x / reference.x, seenScreen.y / reference.y));
            float left = seenArea.xMin / scale, right = (seenScreen.x - seenArea.xMax) / scale;
            float bottom = seenArea.yMin / scale, top = (seenScreen.y - seenArea.yMax) / scale;
            for (int i = 0; i < keepInSafeArea.Length; i++)
            {
                RectTransform rt = keepInSafeArea[i];
                if (rt == null) continue;
                // An edge that hangs on the side of the screen moves with that side; centred panels stay.
                rt.offsetMin = restMin[i] + new Vector2(Shift(rt.anchorMin.x, left, right), Shift(rt.anchorMin.y, bottom, top));
                rt.offsetMax = restMax[i] + new Vector2(Shift(rt.anchorMax.x, left, right), Shift(rt.anchorMax.y, bottom, top));
            }
        }

        static float Shift(float anchor, float low, float high)
        {
            return anchor < 0.01f ? low : anchor > 0.99f ? -high : 0f;
        }

        bool IsPhone()
        {
            if (!Application.isMobilePlatform && SystemInfo.deviceType != DeviceType.Handheld) return false;
            float dpi = Screen.dpi;
            return dpi < 50f || Mathf.Min(Screen.width, Screen.height) / dpi < phoneInches;
        }
    }
}
