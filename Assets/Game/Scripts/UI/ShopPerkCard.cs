using UnityEngine;
using UnityEngine.UI;

namespace PotionGiant
{
    /// <summary>One perk card in the shop. Pure view: ShopScreen fills it in and reacts to its button.</summary>
    public class ShopPerkCard : MonoBehaviour
    {
        public PerkId perk;
        [Tooltip("Everything visible on the card; this is what shakes when a purchase or equip is refused.")] public RectTransform body;
        public Image icon;
        [Tooltip("First letter of the perk name, shown when there is no icon sprite.")] public Text monogram;
        public Text nameText;
        public Text descriptionText;
        [Tooltip("Price / Owned / how many coins are missing.")] public Text statusText;
        [Tooltip("One button per card: Buy, Equip or Unequip depending on the state.")] public Button actionButton;
        public Image actionImage;
        public Text actionLabel;
        public GameObject equippedBadge;

        const float ShakeTime = 0.35f;

        Vector2 bodyRest;
        bool restKnown;
        float shake;

        public void Shake()
        {
            if (body == null) return;
            if (!restKnown)
            {
                bodyRest = body.anchoredPosition;
                restKnown = true;
            }
            shake = ShakeTime;
        }

        /// <summary>Called by the shop every frame while it is open.</summary>
        public void Tick(float dt)
        {
            if (shake <= 0f) return;
            shake -= dt;
            if (shake <= 0f)
            {
                body.anchoredPosition = bodyRest;
                return;
            }
            float k = shake / ShakeTime;
            body.anchoredPosition = new Vector2(bodyRest.x + Mathf.Sin(shake * 70f) * 12f * k, bodyRest.y);
        }

        void OnDisable()
        {
            if (shake > 0f && body != null) body.anchoredPosition = bodyRest;
            shake = 0f;
        }
    }
}
