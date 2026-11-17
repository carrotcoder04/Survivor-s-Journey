using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Data.Models;
using Localizations;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Gameplay.Items.Editor
{
    /// <summary>
    /// Phần xử lý dữ liệu của Item Editor: tạo/xóa asset, kiểm tra, đăng ký Addressables,
    /// xuất items.json + shop.json cho server và nhập ngược lại từ JSON.
    /// Định dạng JSON phải khớp SurvivalsJourneyServer.Data.GameData.GameDataFiles.
    /// </summary>
    public static class ItemDataEditor
    {
        public const string ItemsFolder = "Assets/GameData/Items";
        public const string CatalogPath = "Assets/GameData/Shop/ShopCatalog.asset";
        public const string AddressableGroup = "Items";
        public const string ItemsFile = "items.json";
        public const string ShopFile = "shop.json";

        // Mỗi project (kể cả bản clone ParrelSync) nhớ thư mục xuất riêng.
        private static string ExportFolderKey => "SJ.ItemEditor.ExportFolder." + Application.dataPath.GetHashCode();

        public static string ExportFolder
        {
            get => EditorPrefs.GetString(ExportFolderKey, string.Empty);
            set => EditorPrefs.SetString(ExportFolderKey, value ?? string.Empty);
        }

        public static List<ItemDefinition> LoadItems()
        {
            if (!AssetDatabase.IsValidFolder(ItemsFolder))
                return new List<ItemDefinition>();

            return AssetDatabase.FindAssets($"t:{nameof(ItemDefinition)}", new[] { ItemsFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(x => x != null)
                .OrderBy(x => x.Id)
                .ToList();
        }

        public static ShopCatalog LoadOrCreateCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ShopCatalog>(CatalogPath);
            if (catalog != null)
                return catalog;

            EnsureFolder(Path.GetDirectoryName(CatalogPath));
            catalog = ScriptableObject.CreateInstance<ShopCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        public static ItemDefinition CreateItem()
        {
            var id = LoadItems().Select(x => (int)x.Id).DefaultIfEmpty(0).Max() + 1;
            var item = CreateAsset(id);
            AssetDatabase.SaveAssets();
            return item;
        }

        /// <summary>Xóa asset và các món shop đang bán nó.</summary>
        public static void DeleteItem(ItemDefinition item)
        {
            var catalog = LoadOrCreateCatalog();
            if (catalog.Entries.RemoveAll(x => x.item == item) > 0)
                EditorUtility.SetDirty(catalog);

            AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(item));
            AssetDatabase.SaveAssets();
        }

        public static ShopEntryDefinition AddShopEntry(ShopCatalog catalog, ItemDefinition item)
        {
            var entry = new ShopEntryDefinition
            {
                id = catalog.Entries.Select(x => x.id).DefaultIfEmpty(0).Max() + 1,
                item = item,
            };
            catalog.Entries.Add(entry);
            EditorUtility.SetDirty(catalog);
            return entry;
        }

        /// <summary>Lỗi khiến server từ chối dữ liệu; danh sách rỗng là hợp lệ.</summary>
        public static List<string> Validate(IReadOnlyList<ItemDefinition> items, ShopCatalog catalog)
        {
            var errors = new List<string>();
            foreach (var group in items.GroupBy(x => x.Id).Where(x => x.Count() > 1))
                errors.Add($"Trùng Id {group.Key}: {string.Join(", ", group.Select(x => x.name))}");

            foreach (var item in items)
            {
                if (item.Id == 0)
                    errors.Add($"{item.name}: Id phải từ 1");
                if (item.IsEquipment && item.MaxStack > 1)
                    errors.Add($"{item.name}: trang bị chỉ chồng được 1");
            }

            foreach (var group in catalog.Entries.GroupBy(x => x.id).Where(x => x.Count() > 1))
                errors.Add($"Shop: trùng Id món {group.Key}");

            foreach (var entry in catalog.Entries)
            {
                if (entry.id < 1 || entry.id > ushort.MaxValue)
                    errors.Add($"Shop: Id món {entry.id} không hợp lệ");
                if (entry.item == null)
                    errors.Add($"Shop: món {entry.id} chưa chọn vật phẩm");
                else if (!items.Contains(entry.item))
                    errors.Add($"Shop: món {entry.id} dùng vật phẩm nằm ngoài {ItemsFolder}");
                if (entry.price <= 0)
                    errors.Add($"Shop: món {entry.id} phải có giá lớn hơn 0");
                if (entry.limit > 0 && entry.limitPeriod == ShopLimitPeriod.None)
                    errors.Add($"Shop: món {entry.id} có giới hạn nhưng chưa chọn kỳ (Daily/Lifetime)");
            }

            return errors;
        }

        /// <summary>Key tên/mô tả chưa có bản dịch trong asset Language (không chặn xuất).</summary>
        public static List<string> MissingTexts(IEnumerable<ItemDefinition> items)
        {
            var missing = new List<string>();
            foreach (var language in LoadLanguages())
            {
                foreach (var item in items)
                {
                    if (string.IsNullOrEmpty(language.GetText(item.NameKey)))
                        missing.Add($"{language.Type}: {item.NameKey}");
                    if (string.IsNullOrEmpty(language.GetText(item.DescriptionKey)))
                        missing.Add($"{language.Type}: {item.DescriptionKey}");
                }
            }

            return missing;
        }

        /// <summary>Tên tiếng Việt từ asset Language (dùng trong editor, khi GameServices chưa chạy); chưa dịch thì trả key.</summary>
        public static string VietnameseName(ItemDefinition item)
        {
            var language = LoadLanguages().FirstOrDefault(x => x.Type == LanguageType.Vietnamese);
            var text = language != null ? language.GetText(item.NameKey) : null;
            return string.IsNullOrEmpty(text) ? item.NameKey : text;
        }

        private static List<Language> LoadLanguages()
        {
            return AssetDatabase.FindAssets($"t:{nameof(Language)}")
                .Select(guid => AssetDatabase.LoadAssetAtPath<Language>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(x => x != null)
                .ToList();
        }

        /// <summary>Kiểm tra, đăng ký Addressables rồi ghi items.json và shop.json vào <paramref name="folder"/>.</summary>
        public static void Export(string folder)
        {
            var items = LoadItems();
            var catalog = LoadOrCreateCatalog();
            var errors = Validate(items, catalog);
            if (errors.Count > 0)
                throw new InvalidOperationException("Dữ liệu chưa hợp lệ:\n" + string.Join("\n", errors));

            SyncAddressables(items);
            foreach (var item in items)
            {
                var price = catalog.SellPriceOf(item);
                if (item.ExportedSellPrice == price)
                    continue;

                item.EditorSetExportedSellPrice(price);
                EditorUtility.SetDirty(item);
            }

            AssetDatabase.SaveAssets();

            var itemFile = new ItemFileDto
            {
                items = items.Select(x => new ItemRowDto
                {
                    id = x.Id,
                    name = VietnameseName(x),
                    nameKey = x.NameKey,
                    descriptionKey = x.DescriptionKey,
                    type = (int)x.Type,
                    maxStack = x.MaxStack,
                    rarity = (int)x.Rarity,
                    requiredLevel = x.RequiredLevel,
                    allowedClasses = (int)x.AllowedClasses,
                    autoSellPrice = x.AutoSellPrice,
                    sellPrice = catalog.SellPriceOf(x),
                    stats = x.IsEquipment ? x.Stats : new ItemStats(),
                }).ToList(),
            };
            var shopFile = new ShopFileDto
            {
                entries = catalog.Entries.Select(x => new ShopRowDto
                {
                    id = x.id,
                    templateId = x.item.Id,
                    currency = (int)x.currency,
                    price = x.price,
                    limit = x.limit,
                    limitPeriod = x.limit > 0 ? (int)x.limitPeriod : (int)ShopLimitPeriod.None,
                }).ToList(),
            };

            Directory.CreateDirectory(folder);
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(folder, ItemsFile), JsonUtility.ToJson(itemFile, true), utf8);
            File.WriteAllText(Path.Combine(folder, ShopFile), JsonUtility.ToJson(shopFile, true), utf8);
            Debug.Log($"[Item Editor] Đã xuất {items.Count} vật phẩm, {catalog.Entries.Count} món shop vào {folder}");
            var missing = MissingTexts(items);
            if (missing.Count > 0)
                Debug.LogWarning($"[Item Editor] {missing.Count} key chưa có bản dịch:\n{string.Join("\n", missing)}");
        }

        /// <summary>Tạo/cập nhật asset theo items.json và thay danh mục shop theo shop.json (nếu có).</summary>
        public static void Import(string folder)
        {
            var itemPath = Path.Combine(folder, ItemsFile);
            if (!File.Exists(itemPath))
                throw new FileNotFoundException($"Không có {ItemsFile} trong {folder}");

            var itemFile = JsonUtility.FromJson<ItemFileDto>(File.ReadAllText(itemPath));
            var byId = LoadItems().GroupBy(x => (int)x.Id).ToDictionary(x => x.Key, x => x.First());
            foreach (var row in itemFile.items)
            {
                if (!byId.TryGetValue(row.id, out var item))
                {
                    item = CreateAsset(row.id);
                    byId[row.id] = item;
                }

                item.EditorSet(row.id, (ItemType)row.type, (ItemRarity)row.rarity, row.maxStack, row.requiredLevel,
                    (CharacterClassMask)row.allowedClasses, row.stats, row.autoSellPrice, row.sellPrice,
                    DefaultToEmpty(row.nameKey, $"item.{row.id}.name"), DefaultToEmpty(row.descriptionKey, $"item.{row.id}.desc"));
                item.EditorSetExportedSellPrice(row.sellPrice);
                EditorUtility.SetDirty(item);
                RenameAsset(item);
            }

            var shopPath = Path.Combine(folder, ShopFile);
            if (File.Exists(shopPath))
            {
                var shopFile = JsonUtility.FromJson<ShopFileDto>(File.ReadAllText(shopPath));
                var catalog = LoadOrCreateCatalog();
                catalog.Entries.Clear();
                foreach (var row in shopFile.entries)
                {
                    byId.TryGetValue(row.templateId, out var item);
                    catalog.Entries.Add(new ShopEntryDefinition
                    {
                        id = row.id,
                        item = item,
                        currency = (CurrencyType)row.currency,
                        price = row.price,
                        limit = row.limit,
                        limitPeriod = (ShopLimitPeriod)row.limitPeriod,
                    });
                }

                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            SyncAddressables(LoadItems());
            Debug.Log($"[Item Editor] Đã nhập {itemFile.items.Count} vật phẩm từ {folder}");
        }

        /// <summary>Đưa mọi vật phẩm vào group Addressables "Items" với label "item", địa chỉ Items/{Id}.</summary>
        public static void SyncAddressables(IEnumerable<ItemDefinition> items)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var group = settings.FindGroup(AddressableGroup)
                        ?? settings.CreateGroup(AddressableGroup, false, false, true, null,
                            typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            settings.AddLabel(ItemDefinition.AddressableLabel);
            foreach (var item in items)
            {
                var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(item));
                var entry = settings.CreateOrMoveEntry(guid, group, false, false);
                entry.address = $"Items/{item.Id}";
                entry.SetLabel(ItemDefinition.AddressableLabel, true, false, false);
            }

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Tên file theo Id để dễ tìm: Item_0012.</summary>
        public static void RenameAsset(ItemDefinition item)
        {
            var wanted = $"Item_{item.Id:D4}";
            if (item.name != wanted)
                AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(item), wanted);
        }

        /// <summary>Key mặc định thì để trống trong asset, để đổi Id thì key đi theo.</summary>
        private static string DefaultToEmpty(string key, string defaultKey)
            => string.IsNullOrWhiteSpace(key) || key == defaultKey ? string.Empty : key;

        private static ItemDefinition CreateAsset(int id)
        {
            EnsureFolder(ItemsFolder);
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.EditorSetId(id);
            AssetDatabase.CreateAsset(item, AssetDatabase.GenerateUniqueAssetPath($"{ItemsFolder}/Item_{id:D4}.asset"));
            SyncAddressables(new[] { item });
            return item;
        }

        private static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path))
                return;

            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // Định dạng JSON (JsonUtility: tên field giữ nguyên, enum ghi bằng số).

        [Serializable]
        private class ItemFileDto
        {
            public List<ItemRowDto> items = new List<ItemRowDto>();
        }

        [Serializable]
        private class ItemRowDto
        {
            public int id;
            public string name;
            public int type;
            public int maxStack = 1;
            public int rarity;
            public int requiredLevel;
            public int allowedClasses;
            public bool autoSellPrice = true;
            public long sellPrice;
            public ItemStats stats = new ItemStats();

            /// <summary>Server bỏ qua; giữ để nhập ngược lại không mất key.</summary>
            public string nameKey;
            public string descriptionKey;
        }

        [Serializable]
        private class ShopFileDto
        {
            public List<ShopRowDto> entries = new List<ShopRowDto>();
        }

        [Serializable]
        private class ShopRowDto
        {
            public int id;
            public int templateId;
            public int currency;
            public long price;
            public int limit;
            public int limitPeriod;
        }
    }
}
