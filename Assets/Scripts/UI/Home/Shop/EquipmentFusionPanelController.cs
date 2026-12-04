using System;
using System.Collections.Generic;
using System.Linq;
using Base;
using Data.Models;
using Gameplay.Items;
using Gameplay.UI;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.Shop
{
    /// <summary>
    /// Ghép trang bị ở Home: chọn N trang bị trong túi cùng loại, cùng độ hiếm (chưa nâng cấp) rồi ghép lấy
    /// một món ngẫu nhiên độ hiếm kế tiếp. N, chi phí và tỉ lệ thành công do server gửi (GetFusionRules).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EquipmentFusionPanelController : BaseBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Text currencyText;
        [SerializeField, Min(1)] private int bagSize = 40;
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private ItemSlotView slotTemplate;
        [SerializeField] private ItemSlotView[] selectedSlots = new ItemSlotView[5];
        [SerializeField] private Text infoText;
        [SerializeField] private Button fuseButton;
        [SerializeField] private Button clearButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text statusText;

        private readonly List<ItemSlotView> _bagViews = new List<ItemSlotView>();
        private readonly List<uint> _selected = new List<uint>();
        private List<(RectTransform Rect, Sprite Sprite)> _fuseIcons = new List<(RectTransform Rect, Sprite Sprite)>();
        private FusionTierInfo[] _tiers = Array.Empty<FusionTierInfo>();
        private bool _busy;

        public event Action Closed;

        private void Awake()
        {
            slotTemplate.gameObject.SetActive(false);
            fuseButton.onClick.AddListener(Fuse);
            clearButton.onClick.AddListener(ClearSelection);
            closeButton.onClick.AddListener(Close);
            PanelPopIn.Attach(root);
            root.SetActive(false);
        }

        private void OnEnable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnFusionRules += HandleRules;
            NetworkManager.OnFuseResult += HandleFuseResult;
            NetworkManager.OnCharacterItemsChanged += Render;
        }

        private void OnDisable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnFusionRules -= HandleRules;
            NetworkManager.OnFuseResult -= HandleFuseResult;
            NetworkManager.OnCharacterItemsChanged -= Render;
        }

        public async void Open()
        {
            root.SetActive(true);
            _busy = false;
            _selected.Clear();
            SetStatus(string.Empty);
            while (_bagViews.Count < bagSize)
            {
                var view = Instantiate(slotTemplate, gridContent);
                view.gameObject.SetActive(true);
                _bagViews.Add(view);
            }

            if (!await ItemDatabase.LoadAsync())
                SetStatus(Loc.Get("common.item_data_failed"));

            if (!NetworkManager.GetFusionRules())
                SetStatus(Loc.Get("common.not_connected"));

            Render();
        }

        public void Close()
        {
            root.SetActive(false);
            Closed?.Invoke();
        }

        private void HandleRules(FusionRulesInfo info)
        {
            _tiers = info.Tiers ?? Array.Empty<FusionTierInfo>();
            Render();
        }

        private void Render()
        {
            if (!root.activeSelf)
                return;

            var items = Bag();
            _selected.RemoveAll(id => items.All(x => x.Id != id));
            var first = SelectedDefinition();
            // Chỉ hiện trang bị, xếp liền nhau theo thứ tự ô trong túi.
            items = items.OrderBy(x => x.Slot).ToList();
            for (var i = 0; i < _bagViews.Count; i++)
            {
                var view = _bagViews[i];
                var item = i < items.Count ? items[i] : null;
                var definition = item != null ? ItemDatabase.Get(item.TemplateId) : null;
                if (definition == null)
                {
                    view.Bind(null, string.Empty, string.Empty, null);
                    view.SetSelected(false);
                    continue;
                }

                var id = item.Id;
                view.Bind(definition, definition.Icon == null ? definition.GetName() : string.Empty,
                    ItemDisplay.RarityName(definition.Rarity), () => Toggle(id));
                view.SetSelected(_selected.Contains(id));
            }

            var tier = first != null ? TierOf(first.Rarity) : null;
            var count = tier?.Count ?? 0;
            for (var i = 0; i < selectedSlots.Length; i++)
            {
                var view = selectedSlots[i];
                view.gameObject.SetActive(i < Math.Max(count, 3));
                var definition = i < _selected.Count ? DefinitionOf(_selected[i]) : null;
                view.Bind(definition, definition != null ? definition.GetName() : string.Empty, string.Empty, null);
            }

            infoText.text = Info(first, tier);
            fuseButton.interactable = !_busy && tier != null && _selected.Count == tier.Count && Results(first).Count > 0;
            clearButton.interactable = !_busy && _selected.Count > 0;
            RefreshCurrency();
        }

        private void Toggle(uint itemId)
        {
            if (_busy)
                return;

            if (_selected.Remove(itemId))
            {
                SetStatus(string.Empty);
                Render();
                return;
            }

            var definition = DefinitionOf(itemId);
            if (definition == null)
                return;

            var first = SelectedDefinition();
            if (first != null && (definition.Type != first.Type || definition.Rarity != first.Rarity))
            {
                SetStatus(Loc.Get("fusion.same_kind"));
                return;
            }

            var tier = TierOf(definition.Rarity);
            if (tier == null)
            {
                SetStatus(Loc.Get("fusion.cannot_higher"));
                return;
            }

            if (_selected.Count >= tier.Count)
            {
                SetStatus(Loc.Get("fusion.selected_full", tier.Count));
                return;
            }

            _selected.Add(itemId);
            SetStatus(string.Empty);
            Render();
        }

        private void ClearSelection()
        {
            _selected.Clear();
            SetStatus(string.Empty);
            Render();
        }

        private void Fuse()
        {
            if (_busy || _selected.Count == 0)
                return;

            if (!NetworkManager.Fuse(_selected.ToArray()))
            {
                SetStatus(Loc.Get("common.not_connected"));
                return;
            }

            _fuseIcons = selectedSlots
                .Take(_selected.Count)
                .Where(x => x != null && x.Icon != null && x.Icon.enabled && x.Icon.sprite != null)
                .Select(x => (x.Icon.rectTransform, x.Icon.sprite))
                .ToList();
            _busy = true;
            SetStatus(Loc.Get("fusion.fusing"));
            Render();
        }

        private void HandleFuseResult(FuseResult result)
        {
            if (!_busy)
                return;

            _busy = false;
            // The bag was already re-rendered by the result, so the effect uses the icons captured when Fuse was pressed.
            var icons = _fuseIcons;
            _selected.Clear();
            if (!result.Success)
            {
                SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("fusion.failed"));
            }
            else if (result.Fused)
            {
                var item = ItemDatabase.Get(result.ResultTemplateId);
                SetStatus(Loc.Get("fusion.success", item != null ? item.GetName() : $"#{result.ResultTemplateId}"));
                var color = item != null ? ItemDisplay.RarityColor(item.Rarity) : Color.white;
                UiFx.Fuse(icons, true, item != null ? item.Icon : null, color);
            }
            else
            {
                SetStatus(Loc.Get("fusion.failed_lost"));
                UiFx.Fuse(icons, false, null, Color.white,
                    () => UiFx.FloatText(statusText.rectTransform, Loc.Get("common.failed"), new Color(1f, 0.35f, 0.3f), statusText.font));
            }

            Render();
        }

        /// <summary>Trang bị trong túi, chưa nâng cấp: những món đem ghép được.</summary>
        private List<Item> Bag()
        {
            var items = NetworkManager.MyCharacter?.Items;
            if (items == null)
                return new List<Item>();

            return items.Where(x => x.Container == ContainerType.Bag && x.Attrs == null
                                    && DefinitionOfTemplate(x.TemplateId) is ItemDefinition d && d.IsEquipment)
                .ToList();
        }

        private ItemDefinition SelectedDefinition() => _selected.Count > 0 ? DefinitionOf(_selected[0]) : null;

        private ItemDefinition DefinitionOf(uint itemId)
        {
            var item = NetworkManager.MyCharacter?.Items?.FirstOrDefault(x => x.Id == itemId);
            return item != null ? DefinitionOfTemplate(item.TemplateId) : null;
        }

        private static ItemDefinition DefinitionOfTemplate(ushort templateId) => ItemDatabase.Get(templateId);

        private FusionTierInfo TierOf(ItemRarity rarity) => _tiers.FirstOrDefault(x => x.From == rarity);

        /// <summary>Giống server: món cùng loại ở độ hiếm kế tiếp, ưu tiên món hệ của nhân vật dùng được.</summary>
        private List<ItemDefinition> Results(ItemDefinition first)
        {
            if (first == null)
                return new List<ItemDefinition>();

            var next = first.Rarity + 1;
            var all = ItemDatabase.All.Where(x => x.Type == first.Type && x.Rarity == next).ToList();
            var character = NetworkManager.MyCharacter;
            var usable = character != null ? all.Where(x => x.AllowsClass(character.Class)).ToList() : all;
            return usable.Count > 0 ? usable : all;
        }

        private string Info(ItemDefinition first, FusionTierInfo tier)
        {
            if (first == null)
                return Loc.Get("fusion.help");

            if (tier == null)
                return Loc.Get("fusion.max_rarity", ItemDisplay.RarityName(first.Rarity));

            var results = Results(first);
            var lines = $"{tier.Count} {ItemDisplay.TypeName(first.Type)} {ItemDisplay.RarityName(first.Rarity)} → "
                        + $"1 {ItemDisplay.TypeName(first.Type)} {ItemDisplay.RarityName(first.Rarity + 1)}\n"
                        + Loc.Get("common.cost_value", ItemDisplay.Price(tier.Cost, tier.Currency)) + "\n"
                        + Loc.Get("common.success_rate", (tier.SuccessRate * 100f).ToString("0.#"))
                        + (tier.SuccessRate < 1f ? Loc.Get("fusion.lose_note") : string.Empty) + "\n";
            return results.Count == 0
                ? lines + Loc.Get("fusion.no_higher")
                : lines + Loc.Get("fusion.can_get", string.Join(", ", results.Select(x => x.GetName())));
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
