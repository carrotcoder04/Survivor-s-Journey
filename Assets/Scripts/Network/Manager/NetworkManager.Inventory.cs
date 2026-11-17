using System;
using System.Collections.Generic;
using Data.Models;
using Network.Messages;
using Network.Session.States;

namespace Network
{
    /// <summary>
    /// Phần túi đồ và shop của NetworkManager. Server là nơi quyết định: client chỉ gửi Id và số lượng,
    /// rồi áp phần thay đổi server trả về vào <see cref="MyCharacter"/> trước khi gọi event (trên main thread).
    /// </summary>
    public partial class NetworkManager
    {
        /// <summary>Kết quả Move/Split/Discard/Equip/Unequip, kèm tag của request.</summary>
        public event Action<MessageTag, InventoryResult> OnInventoryResult;
        public event Action<CharacterStats> OnCombatStats;
        public event Action<ShopInfo> OnShopInfo;

        /// <summary>Kết quả BuyItem / SellItem, kèm tag của request.</summary>
        public event Action<MessageTag, ShopResult> OnShopResult;

        public event Action<FusionRulesInfo> OnFusionRules;
        public event Action<FuseResult> OnFuseResult;
        public event Action<UpgradeRulesInfo> OnUpgradeRules;
        public event Action<UpgradeResult> OnUpgradeResult;
        public event Action<WarehouseInfo> OnWarehouseInfo;
        public event Action<ExpandWarehouseResult> OnExpandWarehouseResult;

        /// <summary>Luật nâng cấp server gửi lần gần nhất (null khi chưa hỏi), dùng để tính chỉ số đồ đã nâng cấp.</summary>
        public UpgradeRulesInfo UpgradeRules { get; private set; }

        /// <summary>Backend đã cộng phần thưởng cuối trận vào <see cref="MyCharacter"/> (đã áp vào túi đồ trước khi gọi).</summary>
        public event Action<MatchRewardResult> OnMatchReward;

        /// <summary>Kết quả mở rương (đã áp vào túi đồ trước khi gọi).</summary>
        public event Action<OpenGiftBoxResult> OnOpenGiftBoxResult;

        /// <summary>Túi đồ, tiền của <see cref="MyCharacter"/> vừa đổi.</summary>
        public event Action OnCharacterItemsChanged;

        public bool GetCombatStats() => SendGame(MessageTag.GetCombatStats, new EmptyMessage());

        public bool MoveItem(uint itemId, ContainerType container, ushort slot)
            => SendGame(MessageTag.MoveItem, new MoveItemRequest { ItemId = itemId, Container = container, Slot = slot });

        public bool DiscardItem(uint itemId, int quantity)
            => SendGame(MessageTag.DiscardItem, new DiscardItemRequest { ItemId = itemId, Quantity = quantity });

        public bool EquipItem(uint itemId) => SendGame(MessageTag.EquipItem, new EquipItemRequest { ItemId = itemId });

        public bool UnequipItem(EquipSlot slot) => SendGame(MessageTag.UnequipItem, new UnequipItemRequest { Slot = slot });

        public bool GetShop() => SendGame(MessageTag.GetShop, new EmptyMessage());

        public bool BuyItem(ushort entryId, int quantity)
            => SendGame(MessageTag.BuyItem, new BuyItemRequest { EntryId = entryId, Quantity = quantity });

        public bool SellItem(uint itemId, int quantity)
            => SendGame(MessageTag.SellItem, new SellItemRequest { ItemId = itemId, Quantity = quantity });

        public bool GetFusionRules() => SendGame(MessageTag.GetFusionRules, new EmptyMessage());

        /// <summary>Ghép các trang bị trong túi (cùng loại, cùng độ hiếm) lấy một món độ hiếm cao hơn.</summary>
        public bool Fuse(uint[] itemIds) => SendGame(MessageTag.Fuse, new FuseRequest { ItemIds = itemIds });

        /// <summary>Mở <paramref name="count"/> rương của chồng <paramref name="itemId"/> trong túi. Kết quả về qua <see cref="OnOpenGiftBoxResult"/>.</summary>
        public bool OpenGiftBox(uint itemId, int count)
            => SendGame(MessageTag.OpenGiftBox, new OpenGiftBoxRequest { ItemId = itemId, Count = count });

        public bool GetUpgradeRules() => SendGame(MessageTag.GetUpgradeRules, new EmptyMessage());

        /// <summary>Nâng trang bị (trong túi hoặc đang mặc) lên một cấp.</summary>
        public bool UpgradeItem(uint itemId) => SendGame(MessageTag.UpgradeItem, new UpgradeItemRequest { ItemId = itemId });

        public bool GetWarehouse() => SendGame(MessageTag.GetWarehouse, new EmptyMessage());

        /// <summary>Trả Gem để thêm ô kho (số ô và giá do server quyết định).</summary>
        public bool ExpandWarehouse() => SendGame(MessageTag.ExpandWarehouse, new EmptyMessage());

        private bool SendGame<T>(MessageTag tag, T request)
        {
            return IsReady && Client.State is GameState state && state.Send(tag, request);
        }

        private void ResetInventoryEvents()
        {
            OnInventoryResult = null;
            OnCombatStats = null;
            OnShopInfo = null;
            OnShopResult = null;
            OnFusionRules = null;
            OnFuseResult = null;
            OnUpgradeRules = null;
            OnUpgradeResult = null;
            OnWarehouseInfo = null;
            OnExpandWarehouseResult = null;
            OnCharacterItemsChanged = null;
            OnMatchReward = null;
            OnOpenGiftBoxResult = null;
        }

        internal void RaiseCombatStats(CharacterStats stats)
        {
            OnCombatStats?.Invoke(stats);
        }

        internal void RaiseInventoryResult(MessageTag tag, InventoryResult result)
        {
            ApplyInventory(result);
            OnInventoryResult?.Invoke(tag, result);
        }

        internal void RaiseMatchReward(MatchRewardResult result)
        {
            ApplyInventory(result);
            if (MyCharacter != null && result.Level > 0)
            {
                MyCharacter.Level = result.Level;
                MyCharacter.Exp = result.Exp;
            }

            OnMatchReward?.Invoke(result);
        }

        internal void RaiseOpenGiftBoxResult(OpenGiftBoxResult result)
        {
            ApplyInventory(result);
            OnOpenGiftBoxResult?.Invoke(result);
        }

        internal void RaiseShopInfo(ShopInfo info)
        {
            OnShopInfo?.Invoke(info);
        }

        internal void RaiseShopResult(MessageTag tag, ShopResult result)
        {
            ApplyInventory(result);
            OnShopResult?.Invoke(tag, result);
        }

        internal void RaiseFusionRules(FusionRulesInfo info)
        {
            OnFusionRules?.Invoke(info);
        }

        internal void RaiseFuseResult(FuseResult result)
        {
            ApplyInventory(result);
            OnFuseResult?.Invoke(result);
        }

        internal void RaiseUpgradeRules(UpgradeRulesInfo info)
        {
            UpgradeRules = info;
            OnUpgradeRules?.Invoke(info);
        }

        internal void RaiseUpgradeResult(UpgradeResult result)
        {
            ApplyInventory(result);
            OnUpgradeResult?.Invoke(result);
        }

        internal void RaiseWarehouseInfo(WarehouseInfo info)
        {
            if (MyCharacter != null && info.Slots > 0)
            {
                MyCharacter.WarehouseSlots = info.Slots;
            }

            OnWarehouseInfo?.Invoke(info);
        }

        internal void RaiseExpandWarehouseResult(ExpandWarehouseResult result)
        {
            // Đặt số ô trước khi ApplyInventory gọi OnCharacterItemsChanged để UI vẽ đủ ô mới.
            if (result.Success && MyCharacter != null && result.Warehouse != null && result.Warehouse.Slots > 0)
            {
                MyCharacter.WarehouseSlots = result.Warehouse.Slots;
            }

            ApplyInventory(result);
            OnExpandWarehouseResult?.Invoke(result);
        }

        /// <summary>Thay item theo Id, xóa item đã mất và cập nhật tiền. Kết quả lỗi thì không đổi gì.</summary>
        private void ApplyInventory(InventoryResult result)
        {
            var character = MyCharacter;
            if (character == null || !result.Success)
            {
                return;
            }

            character.Items ??= new List<Item>();
            if (result.Removed != null)
            {
                foreach (var id in result.Removed)
                {
                    character.Items.RemoveAll(x => x.Id == id);
                }
            }

            if (result.Items != null)
            {
                foreach (var item in result.Items)
                {
                    var index = character.Items.FindIndex(x => x.Id == item.Id);
                    if (index >= 0)
                    {
                        character.Items[index] = item;
                    }
                    else
                    {
                        character.Items.Add(item);
                    }
                }
            }

            character.Gold = result.Gold;
            character.Gem = result.Gem;
            OnCharacterItemsChanged?.Invoke();
        }
    }
}
