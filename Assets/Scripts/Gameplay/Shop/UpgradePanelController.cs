using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Base;
using Data.Models;
using Gameplay.Items;
using Gameplay.UI;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Shop
{
    /// <summary>
    /// Nâng cấp trang bị ở Home: chọn một trang bị đang mặc hoặc trong túi, xem chỉ số hiện tại và cấp sau,
    /// số Đá cường hóa, vàng và tỉ lệ thành công rồi nâng lên +1. Luật do server gửi (GetUpgradeRules).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UpgradePanelController : BaseBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Text currencyText;
        [SerializeField, Min(1)] private int slotCount = 43;
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private ItemSlotView slotTemplate;

        [Header("Chi tiết")]
        [SerializeField] private Image detailIcon;
        [SerializeField] private Text detailName;
        [SerializeField] private Text detailInfo;
        [SerializeField] private Button upgradeButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text statusText;

        private readonly List<ItemSlotView> _views = new List<ItemSlotView>();
        private uint _selectedId;
        private bool _busy;

        public event Action Closed;

        private void Awake()
        {
            slotTemplate.gameObject.SetActive(false);
            upgradeButton.onClick.AddListener(Upgrade);
            closeButton.onClick.AddListener(Close);
            PanelPopIn.Attach(root);
            root.SetActive(false);
        }

        private void OnEnable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnUpgradeRules += HandleRules;
            NetworkManager.OnUpgradeResult += HandleUpgradeResult;
            NetworkManager.OnCharacterItemsChanged += Render;
        }

        private void OnDisable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnUpgradeRules -= HandleRules;
            NetworkManager.OnUpgradeResult -= HandleUpgradeResult;
            NetworkManager.OnCharacterItemsChanged -= Render;
        }

        public async void Open()
        {
            root.SetActive(true);
            _busy = false;
            _selectedId = 0;
            SetStatus(string.Empty);
            while (_views.Count < slotCount)
            {
                var view = Instantiate(slotTemplate, gridContent);
                view.gameObject.SetActive(true);
                _views.Add(view);
            }

            if (!await ItemDatabase.LoadAsync())
                SetStatus("Không tải được dữ liệu vật phẩm.");

            if (!NetworkManager.GetUpgradeRules())
                SetStatus("Chưa kết nối tới server.");

            Render();
        }

        public void Close()
        {
            root.SetActive(false);
            Closed?.Invoke();
        }

        private void HandleRules(UpgradeRulesInfo info) => Render();

        private void Render()
        {
            if (!root.activeSelf)
                return;

            var items = Equipment();
            for (var i = 0; i < _views.Count; i++)
            {
                var view = _views[i];
                var item = i < items.Count ? items[i] : null;
                var definition = item != null ? ItemDatabase.Get(item.TemplateId) : null;
                if (definition == null)
                {
                    view.Bind(null, string.Empty, string.Empty, null);
                    view.SetSelected(false);
                    continue;
                }

                var id = item.Id;
                view.Bind(definition, ItemDisplay.Name(definition, item),
                    item.Container == ContainerType.Equipped ? "Đang mặc" : string.Empty, () => Select(id));
                view.SetLevel(ItemDisplay.Level(item));
                view.SetSelected(id == _selectedId);
            }

            ShowDetail(items.FirstOrDefault(x => x.Id == _selectedId));
            RefreshCurrency();
        }

        private void Select(uint itemId)
        {
            if (_busy)
                return;

            _selectedId = itemId;
            SetStatus(string.Empty);
            Render();
        }

        private void ShowDetail(Item item)
        {
            var definition = item != null ? ItemDatabase.Get(item.TemplateId) : null;
            if (definition == null)
            {
                _selectedId = 0;
                item = null;
            }

            detailIcon.sprite = definition != null ? definition.Icon : null;
            detailIcon.enabled = detailIcon.sprite != null;
            UpgradeGlow.Apply(detailIcon, item != null && detailIcon.enabled ? ItemDisplay.Level(item) : 0);
            detailName.color = definition != null ? ItemDisplay.RarityColor(definition.Rarity) : Color.white;
            var rules = NetworkManager.UpgradeRules;
            if (item == null)
            {
                detailName.text = "Chọn một trang bị";
                detailInfo.text = "Nâng cấp tốn Đá cường hóa và vàng. Mỗi cấp tăng chỉ số gốc của món đồ. "
                                  + "Thất bại sẽ mất nguyên liệu, từ cấp cao có thể bị tụt cấp; đồ không bao giờ bị vỡ.";
                upgradeButton.interactable = false;
                return;
            }

            var level = ItemDisplay.Level(item);
            var step = rules?.StepTo(level + 1);
            detailName.text = step != null
                ? $"{ItemDisplay.Name(definition, item)}  →  +{level + 1}"
                : ItemDisplay.Name(definition, item);
            detailInfo.text = rules == null ? "Đang tải luật nâng cấp..." : Info(definition, level, step, rules);
            upgradeButton.interactable = !_busy && step != null;
        }

        private string Info(ItemDefinition definition, int level, UpgradeStepInfo step, UpgradeRulesInfo rules)
        {
            var builder = new StringBuilder();
            var current = rules.Multiplier(level);
            if (step == null)
            {
                builder.AppendLine($"Đã đạt cấp tối đa +{rules.MaxLevel}.").AppendLine();
                foreach (var (name, value, percent) in definition.Stats.NonZero())
                    builder.Append(name).Append(' ').Append(ItemDisplay.StatValue(value * current, percent)).AppendLine();
                return builder.ToString().TrimEnd();
            }

            var next = rules.Multiplier(step.Level);
            foreach (var (name, value, percent) in definition.Stats.NonZero())
            {
                builder.Append(name).Append(' ').Append(ItemDisplay.StatValue(value * current, percent))
                    .Append("  →  ").Append(ItemDisplay.StatValue(value * next, percent)).AppendLine();
            }

            var material = ItemDatabase.Get(rules.MaterialTemplateId);
            var have = CountInBag(rules.MaterialTemplateId);
            var gold = NetworkManager.MyCharacter?.Gold ?? 0;
            builder.AppendLine()
                .Append(material != null ? material.GetName() : "Đá cường hóa").Append(": ")
                .Append(have).Append(" / ").Append(step.Materials)
                .Append(have < step.Materials ? "  (không đủ)" : string.Empty).AppendLine()
                .Append("Chi phí: ").Append(ItemDisplay.Price(step.Gold, CurrencyType.Gold))
                .Append(gold < step.Gold ? "  (không đủ)" : string.Empty).AppendLine()
                .Append($"Tỉ lệ thành công: {step.SuccessRate * 100f:0.#}%").AppendLine();
            if (step.SuccessRate < 1f)
            {
                builder.Append(step.DropOnFail
                    ? $"Thất bại: mất nguyên liệu, vàng và tụt về +{Math.Max(0, level - 1)}."
                    : "Thất bại: mất nguyên liệu và vàng, giữ nguyên cấp.");
            }

            return builder.ToString().TrimEnd();
        }

        private void Upgrade()
        {
            if (_busy || _selectedId == 0)
                return;

            if (!NetworkManager.UpgradeItem(_selectedId))
            {
                SetStatus("Chưa kết nối tới server.");
                return;
            }

            _busy = true;
            SetStatus("Đang nâng cấp...");
            Render();
        }

        private void HandleUpgradeResult(UpgradeResult result)
        {
            if (!_busy)
                return;

            _busy = false;
            if (!result.Success)
                SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Nâng cấp thất bại.");
            else if (result.Upgraded)
                SetStatus($"Nâng cấp thành công! Trang bị đạt +{result.Level}.");
            else
                SetStatus($"Nâng cấp thất bại, trang bị hiện ở +{result.Level}.");

            Render();
            if (!result.Success)
                return;

            var icon = detailIcon.rectTransform;
            if (result.Upgraded)
            {
                var color = UpgradeGlow.LevelColor(result.Level);
                UiFx.Burst(icon, color, 1.2f);
                UiFx.Punch(icon);
                UiFx.FloatText(icon, $"+{result.Level}", color, statusText.font, 56);
            }
            else
            {
                UiFx.Fail(icon);
                UiFx.FloatText(icon, "Thất bại", new Color(1f, 0.35f, 0.3f), statusText.font);
            }
        }

        /// <summary>Đồ đang mặc trước, rồi trang bị trong túi theo thứ tự ô.</summary>
        private List<Item> Equipment()
        {
            var items = NetworkManager.MyCharacter?.Items;
            if (items == null)
                return new List<Item>();

            return items
                .Where(x => x.Container != ContainerType.Warehouse
                            && ItemDatabase.Get(x.TemplateId) is ItemDefinition d && d.IsEquipment)
                .OrderBy(x => x.Container == ContainerType.Equipped ? 0 : 1)
                .ThenBy(x => x.Slot)
                .ToList();
        }

        private int CountInBag(ushort templateId)
        {
            var items = NetworkManager.MyCharacter?.Items;
            return items?.Where(x => x.Container == ContainerType.Bag && x.TemplateId == templateId).Sum(x => x.Quantity) ?? 0;
        }

        private void RefreshCurrency()
        {
            var character = NetworkManager.MyCharacter;
            // Coin and diamond icons instead of the words "Vàng" / "Kim cương".
            var currencyRow = CurrencyRow.Overlay(currencyText);
            if (character != null)
                currencyRow.SetBalance(character.Gold, character.Gem);
            else
                currencyRow.Clear();
        }

        private void SetStatus(string message)
        {
            statusText.text = message ?? string.Empty;
        }
    }
}
