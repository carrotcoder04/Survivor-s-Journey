using System;
using Data.Models;
using Network.Messages;

namespace Network
{
    /// <summary>
    /// Phần lệnh cheat cho admin của NetworkManager. Quyền do server quyết định (AdminOptions bên server);
    /// <see cref="IsAdmin"/> chỉ để client ẩn/hiện menu.
    /// </summary>
    public partial class NetworkManager
    {
        public event Action<AdminInfo> OnAdminInfo;
        public event Action<InventoryResult> OnCheatResult;

        /// <summary>Theo lần trả lời GetAdminInfo gần nhất; false khi chưa hỏi.</summary>
        public bool IsAdmin { get; private set; }

        public bool GetAdminInfo() => SendGame(MessageTag.GetAdminInfo, new EmptyMessage());

        public bool CheatItem(ushort templateId, int quantity)
            => SendGame(MessageTag.Cheat, new CheatRequest { Type = CheatType.Item, TemplateId = templateId, Amount = quantity });

        /// <summary>Số dương là cộng, số âm là trừ.</summary>
        public bool CheatCurrency(CurrencyType currency, long amount)
            => SendGame(MessageTag.Cheat, new CheatRequest { Type = CheatType.Currency, Currency = currency, Amount = amount });

        private void ResetAdminEvents()
        {
            OnAdminInfo = null;
            OnCheatResult = null;
            IsAdmin = false;
        }

        internal void RaiseAdminInfo(AdminInfo info)
        {
            IsAdmin = info.IsAdmin;
            OnAdminInfo?.Invoke(info);
        }

        internal void RaiseCheatResult(InventoryResult result)
        {
            ApplyInventory(result);
            OnCheatResult?.Invoke(result);
        }
    }
}
