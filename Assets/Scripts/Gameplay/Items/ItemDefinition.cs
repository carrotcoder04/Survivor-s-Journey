using System;
using System.Collections.Generic;
using Data.Models;
using Services;
using Sirenix.OdinInspector;
using UnityEngine;
using Localizations;

namespace Gameplay.Items
{
    /// <summary>Các hệ được trang bị một vật phẩm; bit trùng với (1 &lt;&lt; CharacterClass). Không chọn hệ nào là mọi hệ.</summary>
    [Flags]
    public enum CharacterClassMask : byte
    {
        Mage = 1 << (int)CharacterClass.Mage,
        Marksman = 1 << (int)CharacterClass.Marksman,
        Fighter = 1 << (int)CharacterClass.Fighter,
        Tank = 1 << (int)CharacterClass.Tank,
    }

    /// <summary>Chỉ số cộng thêm khi trang bị, cùng tên và đơn vị với CharacterStats. 0 là không cộng.</summary>
    [Serializable]
    public class ItemStats
    {
        public float maxHealth;
        public float maxMana;
        public float attack;
        public float defense;
        [Tooltip("0.05 = 5%")] public float critRate;
        [Tooltip("0.1 = +10% sát thương chí mạng")] public float critDamage;
        public float attackSpeed;
        public float moveSpeed;
        [Tooltip("0.05 = 5%")] public float cooldownReduction;
        [Tooltip("0.05 = +5% sát thương kỹ năng")] public float skillDamage;
        [Tooltip("Máu hồi mỗi giây")] public float healthRegen;
        [Tooltip("Mana hồi mỗi giây")] public float manaRegen;
        [Tooltip("0.05 = hồi 5% sát thương gây ra thành máu")] public float lifeSteal;
        [Tooltip("0.05 = 5% né đòn đánh của quái")] public float dodgeRate;

        /// <summary>Các chỉ số khác 0, theo thứ tự khai báo.</summary>
        public IEnumerable<(string Name, float Value, bool Percent)> NonZero()
        {
            if (maxHealth != 0) yield return (Loc.Get("stat.health"), maxHealth, false);
            if (maxMana != 0) yield return (Loc.Get("stat.mana"), maxMana, false);
            if (attack != 0) yield return (Loc.Get("stat.attack"), attack, false);
            if (defense != 0) yield return (Loc.Get("stat.defense"), defense, false);
            if (critRate != 0) yield return (Loc.Get("stat.crit_rate"), critRate, true);
            if (critDamage != 0) yield return (Loc.Get("stat.crit_damage"), critDamage, true);
            if (attackSpeed != 0) yield return (Loc.Get("stat.attack_speed"), attackSpeed, false);
            if (moveSpeed != 0) yield return (Loc.Get("stat.move_speed"), moveSpeed, false);
            if (cooldownReduction != 0) yield return (Loc.Get("stat.cooldown"), cooldownReduction, true);
            if (skillDamage != 0) yield return (Loc.Get("stat.skill_damage"), skillDamage, true);
            if (healthRegen != 0) yield return (Loc.Get("stat.health_regen"), healthRegen, false);
            if (manaRegen != 0) yield return (Loc.Get("stat.mana_regen"), manaRegen, false);
            if (lifeSteal != 0) yield return (Loc.Get("stat.life_steal"), lifeSteal, true);
            if (dodgeRate != 0) yield return (Loc.Get("stat.dodge"), dodgeRate, true);
        }
    }

    /// <summary>
    /// Một loại vật phẩm, nguồn dữ liệu gốc cho cả client lẫn server. Sửa trong Tools/Game Data/Item Editor:
    /// client nạp qua Addressables (label "item"), server nạp file items.json do editor xuất ra.
    /// Đổi Id của vật phẩm đã có người chơi sở hữu sẽ làm item của họ trỏ sai, chỉ đổi khi chưa phát hành.
    /// </summary>
    [CreateAssetMenu(fileName = "Item", menuName = "Game Data/Item")]
    public class ItemDefinition : ScriptableObject
    {
        public const string AddressableLabel = "item";

        [HorizontalGroup("Top", 80), PreviewField(76, ObjectFieldAlignment.Left), HideLabel]
        [SerializeField] private Sprite icon;

        [VerticalGroup("Top/Info"), LabelWidth(110), MinValue(1), MaxValue(ushort.MaxValue)]
        [SerializeField] private int id;

        [VerticalGroup("Top/Info"), LabelWidth(110), EnumToggleButtons]
        [SerializeField] private ItemType type;

        [VerticalGroup("Top/Info"), LabelWidth(110), EnumToggleButtons]
        [SerializeField] private ItemRarity rarity;

        [VerticalGroup("Top/Info"), LabelWidth(110), MinValue(1)]
        [InfoBox("Trang bị chỉ chồng được 1.", InfoMessageType.Warning, nameof(IsInvalidEquipStack))]
        [SerializeField] private int maxStack = 1;

        [Title("Tên và mô tả (key localization)")]
        [Tooltip("Key trong Google Sheet localization. Để trống: item.{Id}.name")]
        [SerializeField] private string nameKey;

        [Tooltip("Để trống: item.{Id}.desc")]
        [SerializeField] private string descriptionKey;

        [Title("Yêu cầu khi trang bị"), ShowIf(nameof(IsEquipment)), MinValue(0)]
        [SerializeField] private int requiredLevel = 1;

        [ShowIf(nameof(IsEquipment)), EnumToggleButtons, Tooltip("Không chọn hệ nào: hệ nào cũng dùng được")]
        [SerializeField] private CharacterClassMask allowedClasses;

        [Title("Chỉ số"), ShowIf(nameof(IsEquipment)), HideLabel, InlineProperty]
        [SerializeField] private ItemStats stats = new ItemStats();

        [Title("Bán lại")]
        [Tooltip("Bật: giá bán = 30% giá vàng trong shop (0 nếu shop không bán bằng vàng)")]
        [SerializeField] private bool autoSellPrice = true;

        [HideIf(nameof(autoSellPrice)), MinValue(0), Tooltip("Vàng nhận được khi bán một cái, 0 là không bán được")]
        [SerializeField] private long sellPrice;

        [ReadOnly, Tooltip("Giá bán đã ghi vào items.json ở lần xuất gần nhất, client dùng để hiển thị")]
        [SerializeField] private long exportedSellPrice;

        public ushort Id => (ushort)id;
        public Sprite Icon => icon;
        public ItemType Type => type;
        public ItemRarity Rarity => rarity;
        public int MaxStack => Mathf.Max(1, maxStack);
        public int RequiredLevel => IsEquipment ? requiredLevel : 0;
        public CharacterClassMask AllowedClasses => IsEquipment ? allowedClasses : 0;
        public ItemStats Stats => stats;
        public bool AutoSellPrice => autoSellPrice;
        public long SellPrice => sellPrice;
        public long ExportedSellPrice => exportedSellPrice;
        public string NameKey => string.IsNullOrWhiteSpace(nameKey) ? $"item.{id}.name" : nameKey.Trim();
        public string DescriptionKey => string.IsNullOrWhiteSpace(descriptionKey) ? $"item.{id}.desc" : descriptionKey.Trim();

        public bool IsEquipment => type == ItemType.Weapon || type == ItemType.Armor || type == ItemType.Accessory;

        private bool IsInvalidEquipStack => IsEquipment && maxStack > 1;

        public bool AllowsClass(CharacterClass characterClass)
            => allowedClasses == 0 || !IsEquipment || ((int)allowedClasses & (1 << (int)characterClass)) != 0;

        /// <summary>Tên theo ngôn ngữ hiện tại; chưa có bản dịch thì hiện key để dễ phát hiện.</summary>
        public string GetName()
        {
            var text = Lookup(NameKey);
            return string.IsNullOrEmpty(text) ? NameKey : text;
        }

        public string GetDescription() => Lookup(DescriptionKey);

#if UNITY_EDITOR
        /// <summary>Chỉ dùng trong editor (nhập JSON, tạo mới).</summary>
        public void EditorSet(int newId, ItemType newType, ItemRarity newRarity, int newMaxStack, int newRequiredLevel,
            CharacterClassMask newClasses, ItemStats newStats, bool newAutoSellPrice, long newSellPrice, string newNameKey, string newDescriptionKey)
        {
            id = newId;
            type = newType;
            rarity = newRarity;
            maxStack = newMaxStack;
            requiredLevel = newRequiredLevel;
            allowedClasses = newClasses;
            stats = newStats ?? new ItemStats();
            autoSellPrice = newAutoSellPrice;
            sellPrice = newSellPrice;
            nameKey = newNameKey;
            descriptionKey = newDescriptionKey;
        }

        public void EditorSetId(int newId) => id = newId;

        public void EditorSetExportedSellPrice(long value) => exportedSellPrice = value;
#endif

        private static string Lookup(string key)
        {
            var manager = GameServices.Instance != null ? GameServices.Instance.LanguageManager : null;
            var language = manager != null ? manager.Current : null;
            return language != null ? language.GetText(key) : string.Empty;
        }
    }
}
