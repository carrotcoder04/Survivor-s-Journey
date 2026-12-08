using System;
using Gameplay.Items;
using Gameplay.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Shop
{
    /// <summary>Một ô vật phẩm dùng chung cho shop và túi đồ: icon, tên (màu theo độ hiếm), dòng phụ, bấm để chọn.</summary>
    [DisallowMultipleComponent]
    public sealed class ItemSlotView : MonoBehaviour
    {
        // Nền ô là sprite khung (HomeSceneSetup), nên giữ nguyên màu khi thường và nhuộm vàng khi chọn.
        private static readonly Color NormalColor = Color.white;
        private static readonly Color SelectedColor = new Color(1f, 0.8f, 0.3f);

        [SerializeField] private Image background;
        [SerializeField] private Image icon;
        [SerializeField] private Text nameText;
        [SerializeField] private Text infoText;
        [SerializeField] private Button button;

        private Action _clicked;

        public Image Icon => icon;

        private void Awake()
        {
            button?.onClick.AddListener(HandleClicked);
        }

        private void OnDestroy()
        {
            button?.onClick.RemoveListener(HandleClicked);
        }

        public void Bind(ItemDefinition item, string itemName, string info, Action clicked)
        {
            _clicked = clicked;
            if (icon != null)
            {
                icon.sprite = item != null ? item.Icon : null;
                icon.enabled = icon.sprite != null;
            }

            if (nameText != null)
            {
                nameText.text = itemName ?? string.Empty;
                nameText.color = item != null ? ItemDisplay.RarityColor(item.Rarity) : Color.white;
                // Empty rows leave the layout so the icon sits in the middle of the slot.
                nameText.gameObject.SetActive(nameText.text.Length > 0);
            }

            if (infoText != null)
            {
                infoText.text = info ?? string.Empty;
                infoText.gameObject.SetActive(infoText.text.Length > 0);
            }

            SetLevel(0);
        }

        /// <summary>Glow behind the icon for an upgraded item (+N); call after <see cref="Bind"/>, 0 for none.</summary>
        public void SetLevel(int level)
        {
            UpgradeGlow.Apply(icon, icon != null && icon.enabled ? level : 0);
        }

        public void Clear(Action clicked = null)
        {
            Bind(null, string.Empty, string.Empty, clicked);
        }

        public void SetSelected(bool selected)
        {
            if (background != null)
                background.color = selected ? SelectedColor : NormalColor;
        }

        private void HandleClicked()
        {
            _clicked?.Invoke();
        }
    }
}
