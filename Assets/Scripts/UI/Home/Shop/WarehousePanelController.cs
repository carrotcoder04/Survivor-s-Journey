using System;
using System.Collections.Generic;
using System.Linq;
using Base;
using Data.Models;
using Gameplay.Items;
using Gameplay.UI;
using Network;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.Shop
{
    /// <summary>
    /// Kho đồ ở Home: lưới túi bên trái, lưới kho bên phải. Chọn một item rồi bấm Chuyển để đưa sang bên kia
    /// (gộp vào chồng cùng loại còn chỗ, không thì vào ô trống đầu tiên). Mở rộng kho bằng Gem.
    /// Mọi thay đổi do server trả về và đã được NetworkManager áp vào MyCharacter.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WarehousePanelController : BaseBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Text currencyText;
        [SerializeField, Min(1)] private int bagSize = 40;
        [SerializeField] private RectTransform bagContent;
        [SerializeField] private RectTransform warehouseContent;
        [SerializeField] private ItemSlotView slotTemplate;
        [SerializeField] private Text warehouseTitle;

        [Header("Thao tác")]
        [SerializeField] private Text selectedText;
        [SerializeField] private Button transferButton;
        [SerializeField] private Text transferButtonLabel;
        [SerializeField] private Button expandButton;
        [SerializeField] private Text expandButtonLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text statusText;

        private readonly List<ItemSlotView> _bagViews = new List<ItemSlotView>();
        private readonly List<ItemSlotView> _warehouseViews = new List<ItemSlotView>();
        private WarehouseInfo _info;
        private uint _selectedId;
        private bool _busy;

        public event Action Closed;

        private void Awake()
        {
            slotTemplate.gameObject.SetActive(false);
            transferButton.onClick.AddListener(Transfer);
            expandButton.onClick.AddListener(Expand);
            closeButton.onClick.AddListener(Close);
            PanelPopIn.Attach(root);
            root.SetActive(false);
        }

        private void OnEnable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnCharacterItemsChanged += Render;
            NetworkManager.OnInventoryResult += HandleInventoryResult;
            NetworkManager.OnWarehouseInfo += HandleWarehouseInfo;
            NetworkManager.OnExpandWarehouseResult += HandleExpandResult;
        }

        private void OnDisable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnCharacterItemsChanged -= Render;
            NetworkManager.OnInventoryResult -= HandleInventoryResult;
            NetworkManager.OnWarehouseInfo -= HandleWarehouseInfo;
            NetworkManager.OnExpandWarehouseResult -= HandleExpandResult;
        }

        public async void Open()
        {
            root.SetActive(true);
            _busy = false;
            _selectedId = 0;
            SetStatus(string.Empty);
            EnsureViews(_bagViews, bagContent, bagSize);
            if (!NetworkManager.GetWarehouse())
                SetStatus(Loc.Get("common.not_connected"));
            if (!await ItemDatabase.LoadAsync())
                SetStatus(Loc.Get("common.item_data_failed"));

            Render();
        }

        public void Close()
        {
            root.SetActive(false);
            Closed?.Invoke();
        }

        private int WarehouseSlots
        {
            get
            {
                var slots = NetworkManager.MyCharacter?.WarehouseSlots ?? 0;
                return slots > 0 ? slots : _info?.Slots ?? 0;
            }
        }

        private void EnsureViews(List<ItemSlotView> views, RectTransform content, int count)
        {
            while (views.Count < count)
            {
                var view = Instantiate(slotTemplate, content);
                view.gameObject.SetActive(true);
                views.Add(view);
            }

            for (var i = 0; i < views.Count; i++)
                views[i].gameObject.SetActive(i < count);
        }

        private void Render()
        {
            if (!root.activeSelf)
                return;

            var slots = WarehouseSlots;
            EnsureViews(_warehouseViews, warehouseContent, slots);
            var items = NetworkManager.MyCharacter?.Items ?? new List<Item>();
            for (var slot = 0; slot < _bagViews.Count; slot++)
                BindSlot(_bagViews[slot], FindAt(items, ContainerType.Bag, slot));
            for (var slot = 0; slot < slots; slot++)
                BindSlot(_warehouseViews[slot], FindAt(items, ContainerType.Warehouse, slot));

            var used = items.Count(x => x.Container == ContainerType.Warehouse);
            warehouseTitle.text = slots > 0 ? $"Kho ({used}/{slots})" : "Kho";
            RefreshCurrency();
            RefreshActions(SelectedItem());
        }

        private static Item FindAt(List<Item> items, ContainerType container, int slot)
            => items.FirstOrDefault(x => x.Container == container && x.Slot == slot);

        private void BindSlot(ItemSlotView view, Item item)
        {
            if (item == null)
            {
                view.Bind(null, string.Empty, string.Empty, null);
                view.SetSelected(false);
                return;
            }

            var definition = ItemDatabase.Get(item.TemplateId);
            view.Bind(definition, definition == null || definition.Icon == null ? ItemDisplay.Name(definition, item) : string.Empty,
                item.Quantity > 1 ? $"x{item.Quantity}" : string.Empty, () => Select(item.Id));
            view.SetLevel(ItemDisplay.Level(item));
            view.SetSelected(item.Id == _selectedId);
        }

        private void Select(uint itemId)
        {
            _selectedId = _selectedId == itemId ? 0 : itemId;
            Render();
        }

        private void RefreshActions(Item item)
        {
            if (item == null)
                _selectedId = 0;

            var definition = item != null ? ItemDatabase.Get(item.TemplateId) : null;
            selectedText.text = item == null
                ? Loc.Get("wh.pick_item")
                : ItemDisplay.Name(definition, item) + (item.Quantity > 1 ? $" x{item.Quantity}" : string.Empty);
            selectedText.color = definition != null ? ItemDisplay.RarityColor(definition.Rarity) : Color.white;

            transferButtonLabel.text = item != null && item.Container == ContainerType.Warehouse ? Loc.Get("wh.take") : Loc.Get("wh.store");
            transferButton.interactable = !_busy && item != null;

            var cost = _info?.NextExpandCost ?? 0;
            var canExpand = _info != null && cost > 0 && _info.Slots < _info.MaxSlots;
            expandButtonLabel.text = _info == null
                ? Loc.Get("wh.expand")
                : canExpand
                    ? Loc.Get("wh.expand_cost", _info.SlotsPerExpand, ItemDisplay.Price(cost, CurrencyType.Gem))
                    : Loc.Get("wh.max");
            expandButton.interactable = !_busy && canExpand;
        }

        private void Transfer()
        {
            var item = SelectedItem();
            if (item == null || _busy)
                return;

            var target = item.Container == ContainerType.Warehouse ? ContainerType.Bag : ContainerType.Warehouse;
            var capacity = target == ContainerType.Bag ? bagSize : WarehouseSlots;
            var slot = TargetSlot(item, target, capacity);
            if (slot < 0)
            {
                SetStatus(Loc.Get(target == ContainerType.Bag ? "wh.bag_full" : "wh.full"));
                return;
            }

            Send(NetworkManager.MoveItem(item.Id, target, (ushort)slot));
        }

        /// <summary>Ô đích: chồng cùng loại còn chỗ (server tự gộp), không thì ô trống đầu tiên; -1 khi đầy.</summary>
        private int TargetSlot(Item item, ContainerType target, int capacity)
        {
            var items = NetworkManager.MyCharacter?.Items ?? new List<Item>();
            var definition = ItemDatabase.Get(item.TemplateId);
            if (definition != null && definition.MaxStack > 1)
            {
                var stack = items.FirstOrDefault(x => x.Container == target && x.TemplateId == item.TemplateId
                                                      && x.Slot < capacity && x.Quantity < definition.MaxStack);
                if (stack != null)
                    return stack.Slot;
            }

            for (var slot = 0; slot < capacity; slot++)
            {
                if (FindAt(items, target, slot) == null)
                    return slot;
            }

            return -1;
        }

        private void Expand()
        {
            if (_busy)
                return;

            Send(NetworkManager.ExpandWarehouse());
        }

        private void Send(bool sent)
        {
            if (!sent)
            {
                SetStatus(Loc.Get("common.not_connected"));
                return;
            }

            _busy = true;
            SetStatus(Loc.Get("common.processing"));
            RefreshActions(SelectedItem());
        }

        private void HandleWarehouseInfo(WarehouseInfo info)
        {
            _info = info;
            Render();
        }

        private void HandleInventoryResult(MessageTag tag, InventoryResult result)
        {
            if (tag == MessageTag.MoveItem)
                Finish(result, Loc.Get("wh.moved"));
        }

        private void HandleExpandResult(ExpandWarehouseResult result)
        {
            if (result.Success && result.Warehouse != null)
                _info = result.Warehouse;
            Finish(result, Loc.Get("wh.expanded"));
        }

        private void Finish(InventoryResult result, string success)
        {
            if (!_busy)
                return;

            _busy = false;
            if (result.Success)
                _selectedId = 0;
            SetStatus(result.Success
                ? success
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("common.action_failed"));
            Render();
        }

        private Item SelectedItem() => NetworkManager.MyCharacter?.Items?
            .FirstOrDefault(x => x.Id == _selectedId && x.Container != ContainerType.Equipped);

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
