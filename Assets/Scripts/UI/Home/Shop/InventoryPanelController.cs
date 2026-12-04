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
    /// Túi đồ ở Home: 3 ô trang bị và lưới túi. Chọn một item để xem chi tiết, mặc/tháo, mở rương hoặc bán lấy vàng.
    /// Mọi thay đổi do server trả về và đã được NetworkManager áp vào MyCharacter.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryPanelController : BaseBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Text currencyText;
        [SerializeField, Min(1)] private int bagSize = 40;
        [SerializeField] private ItemSlotView[] equipSlots = new ItemSlotView[3];
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private ItemSlotView slotTemplate;

        [Header("Chi tiết")]
        [SerializeField] private Image detailIcon;
        [SerializeField] private Text detailName;
        [SerializeField] private Text detailInfo;
        [SerializeField] private InputField quantityInput;
        [SerializeField] private Button equipButton;
        [SerializeField] private Text equipButtonLabel;
        [SerializeField] private Button sellButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text statusText;

        private readonly List<ItemSlotView> _bagViews = new List<ItemSlotView>();
        // Nothing selected: the character itself is shown where the item icon goes.
        private CharacterPreview _characterPreview;
        private uint _selectedId;
        private bool _busy;

        public event Action Closed;

        private void Awake()
        {
            slotTemplate.gameObject.SetActive(false);
            equipButton.onClick.AddListener(EquipOrUnequip);
            sellButton.onClick.AddListener(Sell);
            closeButton.onClick.AddListener(Close);
            quantityInput.onEndEdit.AddListener(_ => ClampQuantity());
            PanelPopIn.Attach(root);
            root.SetActive(false);
        }

        private void OnEnable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnCharacterItemsChanged += Render;
            NetworkManager.OnInventoryResult += HandleInventoryResult;
            NetworkManager.OnShopResult += HandleShopResult;
            NetworkManager.OnUpgradeRules += HandleUpgradeRules;
            NetworkManager.OnOpenGiftBoxResult += HandleOpenGiftBoxResult;
        }

        private void OnDisable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnCharacterItemsChanged -= Render;
            NetworkManager.OnInventoryResult -= HandleInventoryResult;
            NetworkManager.OnShopResult -= HandleShopResult;
            NetworkManager.OnUpgradeRules -= HandleUpgradeRules;
            NetworkManager.OnOpenGiftBoxResult -= HandleOpenGiftBoxResult;
        }

        public async void Open()
        {
            root.SetActive(true);
            _busy = false;
            _selectedId = 0;
            SetStatus(string.Empty);
            EnsureBagViews();
            if (!await ItemDatabase.LoadAsync())
                SetStatus(Loc.Get("common.item_data_failed"));

            // Cần hệ số nâng cấp để hiện đúng chỉ số đồ +N.
            if (NetworkManager.UpgradeRules == null)
                NetworkManager.GetUpgradeRules();

            Render();
        }

        private void HandleUpgradeRules(UpgradeRulesInfo info) => Render();

        public void Close()
        {
            root.SetActive(false);
            Closed?.Invoke();
        }

        private void EnsureBagViews()
        {
            while (_bagViews.Count < bagSize)
            {
                var view = Instantiate(slotTemplate, gridContent);
                view.gameObject.SetActive(true);
                _bagViews.Add(view);
            }
        }

        private void Render()
        {
            if (!root.activeSelf)
                return;

            var items = NetworkManager.MyCharacter?.Items ?? new List<Item>();
            for (var slot = 0; slot < _bagViews.Count; slot++)
                BindSlot(_bagViews[slot], items.FirstOrDefault(x => x.Container == ContainerType.Bag && x.Slot == slot), false);

            for (var slot = 0; slot < equipSlots.Length; slot++)
                BindSlot(equipSlots[slot], items.FirstOrDefault(x => x.Container == ContainerType.Equipped && x.Slot == slot), true,
                    EquipSlotName((EquipSlot)slot));

            RefreshCurrency();
            ShowDetail(items.FirstOrDefault(x => x.Id == _selectedId));
        }

        private void BindSlot(ItemSlotView view, Item item, bool showName, string emptyName = "")
        {
            if (view == null)
                return;

            if (item == null)
            {
                view.Bind(null, emptyName, string.Empty, null);
                view.SetSelected(false);
                return;
            }

            var definition = ItemDatabase.Get(item.TemplateId);
            var itemName = ItemDisplay.Name(definition, item);
            view.Bind(definition, showName || definition == null || definition.Icon == null ? itemName : string.Empty,
                item.Quantity > 1 ? $"x{item.Quantity}" : string.Empty, () => Select(item.Id));
            view.SetLevel(ItemDisplay.Level(item));
            view.SetSelected(item.Id == _selectedId);
        }

        /// <summary>Tapping the selected item again deselects it and the detail goes back to the character's stats.</summary>
        private void Select(uint itemId)
        {
            _selectedId = _selectedId == itemId ? 0 : itemId;
            Render();
        }

        private void ShowDetail(Item item)
        {
            var definition = item != null ? ItemDatabase.Get(item.TemplateId) : null;
            if (item == null)
                _selectedId = 0;

            detailIcon.sprite = definition != null ? definition.Icon : null;
            detailIcon.enabled = detailIcon.sprite != null;
            UpgradeGlow.Apply(detailIcon, detailIcon.enabled ? ItemDisplay.Level(item) : 0);
            ShowCharacterPreview(item == null);
            // Nothing selected: the detail area shows the character's full stat sheet.
            detailName.text = item == null ? Loc.Get("inv.character_stats") : ItemDisplay.Name(definition, item);
            detailName.color = definition != null ? ItemDisplay.RarityColor(definition.Rarity) : Color.white;
            detailInfo.text = item == null
                ? CharacterStatsSummary.Build(NetworkManager.MyCharacter, NetworkManager.UpgradeRules)
                  + "\n\n" + Loc.Get("inv.tap_hint")
                : definition != null ? ItemDisplay.Details(definition, Multiplier(item)) + SellLine(definition) : string.Empty;

            var equipped = item != null && item.Container == ContainerType.Equipped;
            // The same button opens a chest (the amount comes from the quantity field).
            var isChest = IsChest(definition);
            equipButton.gameObject.SetActive(definition != null && (definition.IsEquipment || isChest));
            equipButtonLabel.text = Loc.Get(isChest ? "inv.open_chest" : equipped ? "inv.unequip" : "inv.equip");
            equipButton.interactable = !_busy;

            var canSell = item != null && !equipped && definition != null && definition.ExportedSellPrice > 0;
            sellButton.gameObject.SetActive(canSell);
            sellButton.interactable = !_busy;
            quantityInput.gameObject.SetActive((canSell || isChest) && item.Quantity > 1);
            if (item == null || !quantityInput.gameObject.activeSelf)
                quantityInput.text = "1";
            ClampQuantity();
        }

        private void ShowCharacterPreview(bool show)
        {
            var character = NetworkManager.MyCharacter;
            if (show && character != null)
            {
                if (_characterPreview == null)
                    _characterPreview = CharacterPreview.Create(detailIcon.rectTransform);
                _characterPreview.gameObject.SetActive(true);
                _characterPreview.Show((byte)character.Class);
            }
            else if (_characterPreview != null)
            {
                _characterPreview.gameObject.SetActive(false);
            }
        }

        private void EquipOrUnequip()
        {
            var item = SelectedItem();
            if (item == null || _busy)
                return;

            if (IsChest(ItemDatabase.Get(item.TemplateId)))
            {
                int.TryParse(quantityInput.text, out var count);
                Send(NetworkManager.OpenGiftBox(item.Id, Mathf.Clamp(count, 1, item.Quantity)));
                return;
            }

            var sent = item.Container == ContainerType.Equipped
                ? NetworkManager.UnequipItem((EquipSlot)item.Slot)
                : NetworkManager.EquipItem(item.Id);
            Send(sent);
        }

        private void Sell()
        {
            var item = SelectedItem();
            if (item == null || _busy)
                return;

            int.TryParse(quantityInput.text, out var quantity);
            Send(NetworkManager.SellItem(item.Id, Mathf.Clamp(quantity, 1, item.Quantity)));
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
            ShowDetail(SelectedItem());
        }

        private void HandleInventoryResult(MessageTag tag, InventoryResult result)
        {
            if (tag == MessageTag.EquipItem || tag == MessageTag.UnequipItem)
                Finish(result, Loc.Get(tag == MessageTag.EquipItem ? "inv.equipped" : "inv.unequipped"));
        }

        private void HandleShopResult(MessageTag tag, ShopResult result)
        {
            if (tag == MessageTag.SellItem)
                Finish(result, Loc.Get("inv.sold"));
        }

        private void HandleOpenGiftBoxResult(OpenGiftBoxResult result)
        {
            var wasBusy = _busy;
            Finish(result, Loc.Get("inv.opened", result.Opened));
            if (!wasBusy || !result.Success)
                return;

            var box = ItemDatabase.Get(result.BoxTemplateId);
            var title = result.Opened > 1 ? Loc.Get("inv.open_many", result.Opened, ItemDisplay.Name(box, null)) : ItemDisplay.Name(box, null);
            var rewards = (result.Rewards ?? Array.Empty<RewardItem>()).Select(x => ((int)x.TemplateId, x.Quantity)).ToList();
            var color = box != null ? ItemDisplay.RarityColor(box.Rarity) : Color.white;
            // The chest shakes and bursts open, then the rewards appear under the flash.
            UiFx.OpenChest((RectTransform)root.transform, box != null ? box.Icon : null, color,
                () => RewardPopup.Show(root.GetComponentInParent<Canvas>(), statusText.font, title, result.RewardGold, rewards));
        }

        private static bool IsChest(ItemDefinition definition) => definition != null && definition.Type == ItemType.GiftBox;

        private void Finish(InventoryResult result, string success)
        {
            if (!_busy)
                return;

            _busy = false;
            SetStatus(result.Success
                ? success
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("common.action_failed"));
            Render();
        }

        private float Multiplier(Item item)
        {
            var level = ItemDisplay.Level(item);
            var rules = NetworkManager.UpgradeRules;
            return level > 0 && rules != null ? rules.Multiplier(level) : 1f;
        }

        private Item SelectedItem() => NetworkManager.MyCharacter?.Items?.FirstOrDefault(x => x.Id == _selectedId);

        private void ClampQuantity()
        {
            var item = SelectedItem();
            int.TryParse(quantityInput.text, out var quantity);
            quantityInput.text = Mathf.Clamp(quantity, 1, item != null ? Math.Max(1, item.Quantity) : 1).ToString();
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

        private static string SellLine(ItemDefinition definition)
        {
            var price = definition.ExportedSellPrice;
            return price > 0 ? "\n\n" + Loc.Get("inv.sell_price", ItemDisplay.Price(price, CurrencyType.Gold)) : string.Empty;
        }

        private static string EquipSlotName(EquipSlot slot)
        {
            switch (slot)
            {
                case EquipSlot.Weapon: return Loc.Get("itemtype.weapon");
                case EquipSlot.Armor: return Loc.Get("itemtype.armor");
                default: return Loc.Get("itemtype.accessory");
            }
        }
    }
}
