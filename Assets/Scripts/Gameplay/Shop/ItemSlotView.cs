using System;
using Gameplay.Items;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Shop
{
    /// <summary>Một ô vật phẩm dùng chung cho shop và túi đồ: icon, tên (màu theo độ hiếm), dòng phụ, bấm để chọn.</summary>
    [DisallowMultipleComponent]
    public sealed class ItemSlotView : MonoBehaviour
    {
        private static readonly Color NormalColor = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color SelectedColor = new Color(1f, 0.75f, 0.2f, 0.45f);

        [SerializeField] private Image background;
        [SerializeField] private Image icon;
        [SerializeField] private Text nameText;
        [SerializeField] private Text infoText;
        [SerializeField] private Button button;

        private Action _clicked;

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
            }

            if (infoText != null)
                infoText.text = info ?? string.Empty;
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
