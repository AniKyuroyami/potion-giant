using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>
    /// Perk shop (main menu). Six cards, one action button each: Buy when not owned (disabled when too expensive),
    /// then Equip / Unequip. Two perks can be equipped; a third is refused with a shake and a message.
    /// Talks to G.Progress only and redraws on GameEvents.ProfileChanged.
    /// </summary>
    public class ShopScreen : MenuSubScreen
    {
        public const int PerkCount = 6;
        public const int MaxEquipped = 2;

        [Tooltip("One card per perk, indexed by (int)PerkId.")] public ShopPerkCard[] cards = new ShopPerkCard[0];
        [Tooltip("Indexed by (int)PerkId. Entries may be null: the card then shows the perk's initial instead.")] public Sprite[] perkIcons = new Sprite[0];
        public Text coinsText;
        public Text equippedText;
        public Text messageText;

        [Header("Colours")]
        public Color goldColor = new Color(1.00f, 0.80f, 0.25f, 1f);
        public Color goodColor = new Color(0.35f, 0.85f, 0.45f, 1f);
        public Color badColor = new Color(0.95f, 0.30f, 0.28f, 1f);
        public Color dimColor = new Color(0.72f, 0.72f, 0.78f, 1f);
        public Color buyButtonColor = new Color(0.55f, 0.40f, 0.10f, 1f);
        public Color equipButtonColor = new Color(0.46f, 0.20f, 0.66f, 1f);
        public Color unequipButtonColor = new Color(0.20f, 0.17f, 0.28f, 0.96f);

        const float MessageTime = 3.2f;
        const float CounterShakeTime = 0.35f;

        float messageLeft;
        float counterShake;
        Vector2 counterRest;
        bool counterRestKnown;
        int equippedCount;

        protected override void Awake()
        {
            base.Awake();
            for (int i = 0; i < cards.Length; i++)
            {
                ShopPerkCard card = cards[i];
                if (card == null || card.actionButton == null) continue;
                card.actionButton.onClick.AddListener(() => OnCardAction(card));
            }
        }

        void OnEnable()
        {
            GameEvents.ProfileChanged += Refresh;
            GameEvents.SettingsChanged += Refresh;
            messageLeft = 0f;
            if (messageText != null) messageText.text = "";
            Refresh();
        }

        void OnDisable()
        {
            GameEvents.ProfileChanged -= Refresh;
            GameEvents.SettingsChanged -= Refresh;
            if (counterShake > 0f && equippedText != null) equippedText.rectTransform.anchoredPosition = counterRest;
            counterShake = 0f;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            for (int i = 0; i < cards.Length; i++)
                if (cards[i] != null) cards[i].Tick(dt);

            if (messageLeft > 0f && messageText != null)
            {
                messageLeft -= dt;
                if (messageLeft <= 0f) messageText.text = "";
                else if (messageLeft < 0.5f)
                {
                    Color c = messageText.color;
                    c.a = messageLeft / 0.5f;
                    messageText.color = c;
                }
            }

            if (counterShake > 0f && equippedText != null)
            {
                counterShake -= dt;
                RectTransform rt = equippedText.rectTransform;
                if (counterShake <= 0f) rt.anchoredPosition = counterRest;
                else rt.anchoredPosition = new Vector2(counterRest.x + Mathf.Sin(counterShake * 70f) * 10f * (counterShake / CounterShakeTime), counterRest.y);
            }
        }

        // ------------------------------------------------ actions ------------------------------------------------

        void OnCardAction(ShopPerkCard card)
        {
            IProgression p = G.Progress;
            PerkId perk = card.perk;
            string perkName = p.PerkName(perk);

            if (!p.Owns(perk))
            {
                int price = p.Price(perk);
                if (p.Buy(perk))
                {
                    G.Audio.Play(Sfx.Coin);
                    // A free slot? Put it on straight away: one click less before the next run.
                    bool equipped = CountEquipped() < MaxEquipped && p.SetEquipped(perk, true);
                    Say(equipped ? perkName + " bought and equipped." : perkName + " bought. Unequip another perk to use it.", goldColor);
                }
                else
                {
                    card.Shake();
                    G.Audio.Play(Sfx.Warning, 0.5f);
                    Say(p.Coins < price ? "Not enough coins for " + perkName + "." : "Could not buy " + perkName + ".", badColor);
                }
            }
            else
            {
                bool want = !p.HasPerk(perk);
                if (p.SetEquipped(perk, want))
                {
                    Say(want ? perkName + " equipped." : perkName + " unequipped.", want ? goodColor : dimColor);
                }
                else
                {
                    card.Shake();
                    ShakeCounter();
                    G.Audio.Play(Sfx.Warning, 0.5f);
                    Say(want ? "Only two perks can be equipped (2/2). Unequip one first." : "Could not change " + perkName + ".", badColor);
                }
            }
            Refresh();
        }

        int CountEquipped()
        {
            IProgression p = G.Progress;
            int n = 0;
            for (int i = 0; i < PerkCount; i++)
                if (p.HasPerk((PerkId)i)) n++;
            return n;
        }

        void Say(string text, Color color)
        {
            if (messageText == null) return;
            messageText.text = text;
            messageText.color = color;
            messageLeft = MessageTime;
        }

        void ShakeCounter()
        {
            if (equippedText == null) return;
            if (!counterRestKnown)
            {
                counterRest = equippedText.rectTransform.anchoredPosition;
                counterRestKnown = true;
            }
            counterShake = CounterShakeTime;
        }

        // ------------------------------------------------ view ------------------------------------------------

        void Refresh()
        {
            IProgression p = G.Progress;
            int coins = p.Coins;
            equippedCount = CountEquipped();

            if (coinsText != null) coinsText.text = coins.ToString("N0");
            if (equippedText != null)
            {
                equippedText.text = equippedCount + "/" + MaxEquipped + " equipped";
                equippedText.color = equippedCount >= MaxEquipped ? goldColor : dimColor;
            }

            for (int i = 0; i < cards.Length; i++)
            {
                ShopPerkCard card = cards[i];
                if (card == null) continue;
                PerkId perk = card.perk;
                string perkName = p.PerkName(perk);
                bool owned = p.Owns(perk);
                bool on = owned && p.HasPerk(perk);
                int price = p.Price(perk);

                if (card.nameText != null) card.nameText.text = perkName;
                if (card.descriptionText != null) card.descriptionText.text = p.PerkDescription(perk);

                Sprite sprite = perkIcons != null && (int)perk < perkIcons.Length ? perkIcons[(int)perk] : null;
                if (card.icon != null)
                {
                    card.icon.sprite = sprite;
                    card.icon.enabled = sprite != null;
                }
                if (card.monogram != null)
                {
                    card.monogram.enabled = sprite == null;
                    if (sprite == null) card.monogram.text = string.IsNullOrEmpty(perkName) ? "?" : perkName.Substring(0, 1).ToUpperInvariant();
                }

                if (card.equippedBadge != null && card.equippedBadge.activeSelf != on) card.equippedBadge.SetActive(on);

                if (!owned)
                {
                    bool canAfford = coins >= price;
                    if (card.statusText != null)
                    {
                        card.statusText.text = canAfford ? price.ToString("N0") + " coins" : price.ToString("N0") + " coins  (" + (price - coins).ToString("N0") + " short)";
                        card.statusText.color = canAfford ? goldColor : badColor;
                    }
                    if (card.actionLabel != null) card.actionLabel.text = "BUY";
                    if (card.actionImage != null) card.actionImage.color = buyButtonColor;
                    if (card.actionButton != null) card.actionButton.interactable = canAfford;
                }
                else
                {
                    if (card.statusText != null)
                    {
                        card.statusText.text = on ? "Owned - equipped" : "Owned";
                        card.statusText.color = goodColor;
                    }
                    if (card.actionLabel != null) card.actionLabel.text = on ? "UNEQUIP" : "EQUIP";
                    if (card.actionImage != null) card.actionImage.color = on ? unequipButtonColor : equipButtonColor;
                    if (card.actionButton != null) card.actionButton.interactable = true;
                }
            }
        }
    }
}
