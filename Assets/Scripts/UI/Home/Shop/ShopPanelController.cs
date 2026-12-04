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
    /// Cửa hàng ở Home: lưới vật phẩm theo tab loại, chọn một món để xem chi tiết, chọn số lượng rồi mua.
    /// Danh mục và giá do server gửi (GetShop), tên/icon/mô tả lấy từ <see cref="ItemDatabase"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopPanelController : BaseBehaviour
    {
        // Tab 0 là tất cả, các tab sau lần lượt là các loại này.
        private static readonly ItemType[] TabTypes =
            { ItemType.Consumable, ItemType.Material, ItemType.Weapon, ItemType.Armor, ItemType.Accessory };

        [SerializeField] private GameObject root;
        [SerializeField] private Text currencyText;
        [SerializeField] private Button[] tabButtons;
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private ItemSlotView itemTemplate;
        [SerializeField] private GameObject emptyLabel;

        [Header("Chi tiết")]
        [SerializeField] private Image detailIcon;
        [SerializeField] private Text detailName;
        [SerializeField] private Text detailInfo;
        [SerializeField] private Text priceText;
        [SerializeField] private InputField quantityInput;
        [SerializeField] private Button minusButton;
        [SerializeField] private Button plusButton;
        [SerializeField] private Button buyButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Text statusText;

        private readonly List<ItemSlotView> _views = new List<ItemSlotView>();
        private readonly List<ShopEntryInfo> _viewEntries = new List<ShopEntryInfo>();
        private ShopEntryInfo[] _entries = Array.Empty<ShopEntryInfo>();
        private ShopEntryInfo _selected;
        private int _tab;
        private bool _buying;

        public event Action Closed;

        public bool IsOpen => root != null && root.activeSelf;

        private void Awake()
        {
            itemTemplate.gameObject.SetActive(false);
            for (var i = 0; i < tabButtons.Length; i++)
            {
                var tab = i;
                tabButtons[i].onClick.AddListener(() => SelectTab(tab));
            }

            minusButton.onClick.AddListener(() => ChangeQuantity(-1));
            plusButton.onClick.AddListener(() => ChangeQuantity(1));
            quantityInput.onEndEdit.AddListener(_ => ChangeQuantity(0));
            buyButton.onClick.AddListener(Buy);
            closeButton.onClick.AddListener(Close);
            PanelPopIn.Attach(root);
            root.SetActive(false);
        }

        private void OnEnable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnShopInfo += HandleShopInfo;
            NetworkManager.OnShopResult += HandleShopResult;
            NetworkManager.OnCharacterItemsChanged += RefreshCurrency;
        }

        private void OnDisable()
        {
            if (GameServices == null || NetworkManager == null)
                return;

            NetworkManager.OnShopInfo -= HandleShopInfo;
            NetworkManager.OnShopResult -= HandleShopResult;
            NetworkManager.OnCharacterItemsChanged -= RefreshCurrency;
        }

        public async void Open()
        {
            root.SetActive(true);
            _buying = false;
            SetStatus(Loc.Get("shop.loading"));
            RefreshCurrency();
            ShowDetail(null);
            if (!await ItemDatabase.LoadAsync())
            {
                SetStatus(Loc.Get("common.item_data_failed"));
                return;
            }

            if (!NetworkManager.GetShop())
                SetStatus(Loc.Get("common.not_connected"));
        }

        public void Close()
        {
            root.SetActive(false);
            Closed?.Invoke();
        }

        private void HandleShopInfo(ShopInfo info)
        {
            _entries = info.Entries ?? Array.Empty<ShopEntryInfo>();
            SetStatus(string.Empty);
            SelectTab(_tab);
        }

        private void SelectTab(int tab)
        {
            _tab = Mathf.Clamp(tab, 0, tabButtons.Length - 1);
            for (var i = 0; i < tabButtons.Length; i++)
                tabButtons[i].interactable = i != _tab;

            Render();
        }

        private void Render()
        {
            foreach (var view in _views)
                Destroy(view.gameObject);
            _views.Clear();
            _viewEntries.Clear();

            var entries = _entries.Where(x => ItemDatabase.TryGet(x.TemplateId, out var item) && InTab(item)).ToList();
            foreach (var entry in entries)
            {
                var item = ItemDatabase.Get(entry.TemplateId);
                var view = Instantiate(itemTemplate, gridContent);
                view.gameObject.SetActive(true);
                view.Bind(item, item.GetName(), PriceLine(entry), () => ShowDetail(entry));
                _views.Add(view);
                _viewEntries.Add(entry);
            }

            if (emptyLabel != null)
                emptyLabel.SetActive(entries.Count == 0);

            // Giữ món đang chọn (kể cả khi đổi tab) nếu nó còn trong danh mục.
            ShowDetail(_selected != null ? _entries.FirstOrDefault(x => x.Id == _selected.Id) : null);
        }

        private void ShowDetail(ShopEntryInfo entry)
        {
            _selected = entry;
            var item = entry != null ? ItemDatabase.Get(entry.TemplateId) : null;
            detailIcon.sprite = item != null ? item.Icon : null;
            detailIcon.enabled = detailIcon.sprite != null;
            detailName.text = item != null ? item.GetName() : Loc.Get("shop.pick_item");
            detailName.color = item != null ? ItemDisplay.RarityColor(item.Rarity) : Color.white;
            detailInfo.text = item != null ? ItemDisplay.Details(item) : string.Empty;
            quantityInput.text = "1";
            for (var i = 0; i < _views.Count; i++)
                _views[i].SetSelected(entry != null && _viewEntries[i].Id == entry.Id);

            UpdatePurchase();
        }

        private bool InTab(ItemDefinition item) => _tab == 0 || _tab - 1 < TabTypes.Length && item.Type == TabTypes[_tab - 1];

        private void ChangeQuantity(int delta)
        {
            if (_selected == null)
                return;

            int.TryParse(quantityInput.text, out var quantity);
            quantityInput.text = Mathf.Clamp(quantity + delta, 1, MaxQuantity(_selected)).ToString();
            UpdatePurchase();
        }

        private void UpdatePurchase()
        {
            var entry = _selected;
            int.TryParse(quantityInput.text, out var quantity);
            var canBuy = entry != null && !_buying && entry.Remaining > 0;
            var priceRow = CurrencyRow.Overlay(priceText);
            if (entry == null)
                priceRow.Clear();
            else
                priceRow.SetAmount(Loc.Get("shop.total"), entry.Price * Math.Max(1, quantity), entry.Currency,
                    entry.IsLimited ? $"  ({LimitText(entry)})" : string.Empty);
            buyButton.interactable = canBuy;
            minusButton.interactable = canBuy;
            plusButton.interactable = canBuy;
            quantityInput.interactable = canBuy;
        }

        private void Buy()
        {
            if (_selected == null || _buying)
                return;

            int.TryParse(quantityInput.text, out var quantity);
            quantity = Mathf.Clamp(quantity, 1, MaxQuantity(_selected));
            if (!NetworkManager.BuyItem(_selected.Id, quantity))
            {
                SetStatus(Loc.Get("common.not_connected"));
                return;
            }

            _buying = true;
            UpdatePurchase();
            SetStatus(Loc.Get("shop.buying"));
        }

        private void HandleShopResult(MessageTag tag, ShopResult result)
        {
            if (tag != MessageTag.BuyItem || !_buying)
                return;

            _buying = false;
            if (result.Success)
            {
                var entry = _entries.FirstOrDefault(x => x.Id == result.EntryId);
                if (entry != null)
                    entry.Bought = result.Bought;

                SetStatus(Loc.Get("shop.buy_ok"));
                Render();
            }
            else
            {
                SetStatus(result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : Loc.Get("shop.buy_failed"));
                UpdatePurchase();
            }
        }

        private void RefreshCurrency()
        {
            var character = NetworkManager != null ? NetworkManager.MyCharacter : null;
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

        private static int MaxQuantity(ShopEntryInfo entry) => Math.Min(99, Math.Max(1, entry.Remaining));

        private static string PriceLine(ShopEntryInfo entry)
        {
            var price = ItemDisplay.Price(entry.Price, entry.Currency);
            return entry.IsLimited ? $"{price}\n{entry.Remaining}/{entry.Limit}" : price;
        }

        private static string LimitText(ShopEntryInfo entry)
        {
            var daily = entry.LimitPeriod == ShopLimitPeriod.Daily;
            return entry.Remaining > 0
                ? Loc.Get(daily ? "shop.remaining_today" : "shop.remaining", entry.Remaining, entry.Limit)
                : Loc.Get(daily ? "shop.sold_out_today" : "shop.sold_out");
        }
    }
}
