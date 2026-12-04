using System.Text;
using Data.Models;
using UnityEngine;
using Localizations;

namespace Gameplay.Items
{
    /// <summary>Chuỗi và màu hiển thị chung cho shop và túi đồ.</summary>
    public static class ItemDisplay
    {
        public static Color RarityColor(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Rare: return new Color(0.35f, 0.65f, 1f);
                case ItemRarity.Epic: return new Color(0.75f, 0.45f, 1f);
                case ItemRarity.Legendary: return new Color(1f, 0.7f, 0.2f);
                default: return Color.white;
            }
        }

        public static string RarityName(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Rare: return Loc.Get("rarity.rare");
                case ItemRarity.Epic: return Loc.Get("rarity.epic");
                case ItemRarity.Legendary: return Loc.Get("rarity.legendary");
                default: return Loc.Get("rarity.common");
            }
        }

        public static string TypeName(ItemType type)
        {
            switch (type)
            {
                case ItemType.Consumable: return Loc.Get("itemtype.consumable");
                case ItemType.Material: return Loc.Get("itemtype.material");
                case ItemType.Weapon: return Loc.Get("itemtype.weapon");
                case ItemType.Armor: return Loc.Get("itemtype.armor");
                case ItemType.Accessory: return Loc.Get("itemtype.accessory");
                case ItemType.GiftBox: return Loc.Get("itemtype.giftbox");
                default: return type.ToString();
            }
        }

        public static string CurrencyName(CurrencyType currency) => Loc.Get(currency == CurrencyType.Gem ? "currency.gem" : "currency.gold");

        public static string Price(long amount, CurrencyType currency) => $"{amount:N0} {CurrencyName(currency)}";

        /// <summary>Cấp nâng cấp của item (0 khi chưa nâng).</summary>
        public static int Level(Item item) => item?.Attrs?.Level ?? 0;

        /// <summary>Tên kèm "+N" khi đã nâng cấp.</summary>
        public static string Name(ItemDefinition definition, Item item)
        {
            var name = definition != null ? definition.GetName() : item != null ? $"#{item.TemplateId}" : string.Empty;
            var level = Level(item);
            return level > 0 ? $"{name} +{level}" : name;
        }

        public static string StatValue(float value, bool percent)
            => percent ? $"{value * 100f:0.#}%" : $"{value:0.##}";

        /// <summary>
        /// Loại, độ hiếm, yêu cầu, chỉ số và mô tả, mỗi phần một dòng. Chỉ số nhân <paramref name="multiplier"/>
        /// (đồ đã nâng cấp, xem UpgradeRulesInfo.Multiplier).
        /// </summary>
        public static string Details(ItemDefinition item, float multiplier = 1f)
        {
            var builder = new StringBuilder();
            builder.Append(TypeName(item.Type)).Append(" - ").Append(RarityName(item.Rarity)).AppendLine();
            if (item.IsEquipment)
            {
                if (item.RequiredLevel > 1)
                    builder.Append(Loc.Get("item.required_level", item.RequiredLevel)).AppendLine();

                if (item.AllowedClasses != 0)
                {
                    builder.Append(Loc.Get("item.classes"));
                    var first = true;
                    for (var i = 0; i < 4; i++)
                    {
                        if (((int)item.AllowedClasses & (1 << i)) == 0)
                            continue;

                        if (!first)
                            builder.Append(", ");
                        builder.Append(CharacterClassText.Get((CharacterClass)i));
                        first = false;
                    }

                    builder.AppendLine();
                }

                foreach (var (name, value, percent) in item.Stats.NonZero())
                {
                    var scaled = value * multiplier;
                    builder.Append(name).Append(scaled > 0 ? " +" : " ").Append(StatValue(scaled, percent)).AppendLine();
                }
            }

            var description = item.GetDescription();
            if (!string.IsNullOrEmpty(description))
                builder.AppendLine().Append(description);

            return builder.ToString().TrimEnd();
        }
    }
}
