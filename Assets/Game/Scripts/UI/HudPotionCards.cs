using System.Collections.Generic;
using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The row of potion cards under the compass, one per active throw (up to the number of cards built into the
    /// scene, normally 3). Follows G.Flow.ActiveThrows: a card appears on the tell, its ring drains over tell + flight
    /// until impact and then over the disaster's remaining time, and it fades out when the disaster ends.
    /// While fog hides the bottle colour the card shows the unknown icon and "???" until the potion lands.
    /// </summary>
    [DisallowMultipleComponent]
    public class HudPotionCards : MonoBehaviour
    {
        public HudPotionCard[] cards = new HudPotionCard[0];
        [Tooltip("Shown while throw.colourHidden and the potion has not landed yet.")] public Sprite unknownIcon;
        [Tooltip("Plain white flask, tinted with the potion colour when a potion definition has no icon.")] public Sprite fallbackIcon;
        public float cardWidth = 372f;
        public float gap = 10f;
        public Color unknownColor = new Color(0.78f, 0.78f, 0.86f, 1f);
        public Color incomingRingColor = new Color(1f, 0.95f, 0.80f, 1f);
        public Color hereColor = new Color(1f, 0.55f, 0.45f, 1f);
        public Color urgentColor = new Color(0.95f, 0.30f, 0.28f, 1f);

        const string UnknownTitle = "???";
        const string UnknownAdvice = "Colour hidden by the fog. Watch where it lands.";
        const string ImpactIn = "IMPACT IN", EndsIn = "ENDS IN";

        readonly string[] disasterNames = new string[PotionCatalog.Count];
        readonly string[] targetLines = new string[RegionMap.RegionCount];
        readonly string[] targetLinesHere = new string[RegionMap.RegionCount];
        readonly Color[] regionColors = new Color[RegionMap.RegionCount];
        bool ready;
        int liveOrFading;

        void Awake()
        {
            ready = cards != null && cards.Length > 0;
            for (int i = 0; ready && i < cards.Length; i++)
                if (cards[i] == null || !cards[i].HasAllReferences) ready = false;
            if (!ready)
            {
                Debug.LogWarning("[PG] HudPotionCards: missing references, component disabled.");
                enabled = false;
                return;
            }
            for (int i = 0; i < PotionCatalog.Count; i++)
                disasterNames[i] = PotionCatalog.DisasterName((PotionType)i).ToUpperInvariant();
            for (int r = 0; r < RegionMap.RegionCount; r++)
            {
                string regionName = RegionMap.DisplayName((Region)r);
                targetLines[r] = "Target: " + regionName;
                targetLinesHere[r] = "Target: " + regionName + " (HERE)";
                regionColors[r] = Color.Lerp(RegionMap.Tint((Region)r), Color.white, 0.3f);
            }
            for (int i = 0; i < cards.Length; i++) HideNow(cards[i]);
        }

        void Start()
        {
            // Potion definitions (if a database is loaded) may rename the disasters.
            for (int i = 0; i < PotionCatalog.Count; i++)
            {
                PotionDefinition def = PotionCatalog.Definition((PotionType)i);
                if (def != null && !string.IsNullOrEmpty(def.disasterName)) disasterNames[i] = def.disasterName.ToUpperInvariant();
            }
        }

        void OnEnable()
        {
            GameEvents.PotionTell += HandleTell;
            GameEvents.PotionLanded += HandleLanded;
            GameEvents.RunReset += HandleReset;
        }

        void OnDisable()
        {
            GameEvents.PotionTell -= HandleTell;
            GameEvents.PotionLanded -= HandleLanded;
            GameEvents.RunReset -= HandleReset;
        }

        void HandleTell(PotionThrow t)
        {
            if (!ready || t == null || t.ended) return;
            if (Find(t) == null) Bind(t, Time.time);
        }

        void HandleLanded(PotionThrow t)
        {
            if (!ready || t == null) return;
            HudPotionCard card = Find(t);
            if (card != null) card.popTime = Time.time;
        }

        void HandleReset()
        {
            if (!ready) return;
            for (int i = 0; i < cards.Length; i++) HideNow(cards[i]);
            liveOrFading = 0;
        }

        static void HideNow(HudPotionCard card)
        {
            card.bound = null;
            card.alpha = 0f;
            card.group.alpha = 0f;
            HudUtil.SetActive(card.gameObject, false);
        }

        HudPotionCard Find(PotionThrow t)
        {
            for (int i = 0; i < cards.Length; i++)
                if (ReferenceEquals(cards[i].bound, t)) return cards[i];
            return null;
        }

        HudPotionCard Bind(PotionThrow t, float now)
        {
            HudPotionCard best = null;
            for (int i = 0; i < cards.Length; i++)
            {
                HudPotionCard c = cards[i];
                if (c.bound != null) continue;
                if (best == null || c.alpha < best.alpha) best = c;
            }
            if (best == null) return null;   // more throws than cards: the extra ones are not shown
            best.bound = t;
            best.boundTime = now;
            best.startTime = now;
            best.popTime = -10f;
            best.stateKey = -1;
            best.shownSeconds = -1;
            best.snap = true;
            HudUtil.SetActive(best.gameObject, true);
            liveOrFading++;   // keeps Update running even if the throw is not in ActiveThrows yet
            return best;
        }

        void Update()
        {
            IReadOnlyList<PotionThrow> list = G.Flow.ActiveThrows;
            int n = list != null ? list.Count : 0;
            if (n == 0 && liveOrFading == 0) return;

            float now = Time.time;
            float dt = Time.deltaTime;

            for (int c = 0; c < cards.Length; c++) cards[c].seen = false;
            for (int i = 0; i < n; i++)
            {
                PotionThrow t = list[i];
                if (t == null || t.ended) continue;
                HudPotionCard card = Find(t);
                if (card == null) card = Bind(t, now);
                if (card != null) card.seen = true;
            }

            int live = 0;
            for (int c = 0; c < cards.Length; c++)
            {
                HudPotionCard card = cards[c];
                if (card.bound == null) continue;
                // A card bound by the tell event gets a short grace period in case the throw joins the list a moment later.
                if (card.bound.ended || (!card.seen && now - card.boundTime > 0.5f)) card.bound = null;
                else live++;
            }

            Region here = G.Player.Region;
            int showing = 0;
            for (int c = 0; c < cards.Length; c++)
            {
                HudPotionCard card = cards[c];
                if (card.bound != null)
                {
                    int rank = 0;
                    for (int o = 0; o < cards.Length; o++)
                    {
                        PotionThrow other = cards[o].bound;
                        if (o == c || other == null) continue;
                        if (other.id < card.bound.id || (other.id == card.bound.id && o < c)) rank++;
                    }
                    card.targetX = (rank - (live - 1) * 0.5f) * (cardWidth + gap);
                    if (card.snap)
                    {
                        card.x = card.targetX;
                        card.snap = false;
                    }
                    UpdateContent(card, here, now);
                }
                if (Animate(card, now, dt)) showing++;
            }
            liveOrFading = showing;
        }

        void UpdateContent(HudPotionCard card, Region here, float now)
        {
            PotionThrow t = card.bound;
            bool known = HudUtil.ColourKnown(t);
            bool isHere = t.region == here;
            int key = (known ? 1 : 0) | (t.landed ? 2 : 0) | (isHere ? 4 : 0);
            if (key != card.stateKey)
            {
                card.stateKey = key;
                ApplyLook(card, t, known, isHere);
            }

            float fill;
            int secs;
            bool urgent = false;
            if (!t.landed)
            {
                float total = Mathf.Max(0.1f, t.tellDuration + t.flightDuration);
                float left = Mathf.Max(0f, total - (now - card.startTime));
                fill = left / total;
                secs = Mathf.CeilToInt(left);
                urgent = left < 1.2f;
            }
            else
            {
                Disaster d = t.disaster;
                if (d != null && d.Running && ReferenceEquals(d.Throw, t))
                {
                    float remaining = d.Remaining;
                    fill = remaining / Mathf.Max(0.1f, d.Duration);
                    secs = Mathf.CeilToInt(remaining);
                }
                else
                {
                    fill = 0f;
                    secs = 0;
                }
            }
            card.ring.fillAmount = Mathf.Clamp01(fill);
            card.ring.color = urgent && Mathf.Repeat(now * 5f, 1f) < 0.5f ? urgentColor : card.ringColor;
            if (secs != card.shownSeconds)
            {
                card.shownSeconds = secs;
                card.timer.text = HudText.Seconds(secs);
            }
        }

        void ApplyLook(HudPotionCard card, PotionThrow t, bool known, bool isHere)
        {
            int type = Mathf.Clamp((int)t.type, 0, PotionCatalog.Count - 1);
            int region = Mathf.Clamp((int)t.region, 0, RegionMap.RegionCount - 1);
            Color colour = known ? PotionCatalog.Color(t.type) : unknownColor;

            Sprite sprite;
            Color iconTint = Color.white;
            if (known)
            {
                sprite = PotionCatalog.Icon(t.type);
                if (sprite == null)
                {
                    sprite = fallbackIcon;
                    iconTint = colour;
                }
            }
            else
            {
                sprite = unknownIcon != null ? unknownIcon : fallbackIcon;
                if (unknownIcon == null) iconTint = colour;
            }
            card.icon.sprite = sprite;
            card.icon.color = iconTint;
            card.icon.enabled = sprite != null;

            card.accent.color = colour;
            card.ringColor = t.landed ? colour : incomingRingColor;
            card.title.text = known ? disasterNames[type] : UnknownTitle;
            card.title.color = Color.Lerp(colour, Color.white, 0.35f);
            card.target.text = isHere ? targetLinesHere[region] : targetLines[region];
            card.target.color = isHere ? hereColor : regionColors[region];
            card.phase.text = t.landed ? EndsIn : ImpactIn;
            card.advice.text = known ? Refuge.Advice(t.type) : UnknownAdvice;
        }

        /// <summary>Fade, slide and pop. Returns true while the card is still on screen.</summary>
        bool Animate(HudPotionCard card, float now, float dt)
        {
            bool on = card.bound != null;
            if (!on && card.alpha <= 0f) return false;

            float a = Mathf.MoveTowards(card.alpha, on ? 1f : 0f, (on ? 6f : 3.5f) * dt);
            if (a != card.alpha)
            {
                card.alpha = a;
                card.group.alpha = a;
            }
            if (!on && a <= 0f)
            {
                HudUtil.SetActive(card.gameObject, false);
                return false;
            }

            if (on) card.x = HudUtil.Smooth(card.x, card.targetX, 14f, dt);
            Vector2 pos = new Vector2(card.x, (1f - a) * 16f);
            if ((pos - card.appliedPosition).sqrMagnitude > 0.01f)
            {
                card.appliedPosition = pos;
                card.root.anchoredPosition = pos;
            }
            HudUtil.SetScale(card.root, ref card.appliedScale, 1f + 0.10f * HudUtil.Pop(now - card.popTime, 0.3f));
            return true;
        }
    }
}
