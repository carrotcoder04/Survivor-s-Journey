using System;
using System.Collections.Generic;
using Data.Models;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Gameplay.Items
{
    /// <summary>Một món bán trong shop. Giá là của một cái.</summary>
    [Serializable]
    public class ShopEntryDefinition
    {
        [TableColumnWidth(50, false), MinValue(1)]
        public int id;

        [TableColumnWidth(220)]
        public ItemDefinition item;

        [TableColumnWidth(70, false)]
        public CurrencyType currency;

        [TableColumnWidth(90, false), MinValue(1)]
        public long price = 100;

        [TableColumnWidth(60, false), MinValue(0), Tooltip("Số lần mua tối đa mỗi kỳ, 0 là không giới hạn")]
        public int limit;

        [TableColumnWidth(80, false)]
        public ShopLimitPeriod limitPeriod;
    }

    /// <summary>
    /// Danh mục shop cố định. Server nạp từ shop.json do Item Editor xuất ra và gửi danh mục cho client,
    /// nên asset này chỉ dùng trong editor.
    /// </summary>
    [CreateAssetMenu(fileName = "ShopCatalog", menuName = "Game Data/Shop Catalog")]
    public class ShopCatalog : ScriptableObject
    {
        public const float SellRate = 0.3f;

        [TableList(AlwaysExpanded = true, ShowIndexLabels = false)]
        [SerializeField] private List<ShopEntryDefinition> entries = new List<ShopEntryDefinition>();

        public List<ShopEntryDefinition> Entries => entries;

        /// <summary>Giá bán lại của vật phẩm: tự tính theo giá vàng rẻ nhất trong shop, hoặc giá đặt tay.</summary>
        public long SellPriceOf(ItemDefinition item)
        {
            if (item == null)
                return 0;

            if (!item.AutoSellPrice)
                return item.SellPrice;

            long best = 0;
            foreach (var entry in entries)
            {
                if (entry?.item == item && entry.currency == CurrencyType.Gold && (best == 0 || entry.price < best))
                    best = entry.price;
            }

            return (long)Math.Floor(best * SellRate);
        }
    }
}
