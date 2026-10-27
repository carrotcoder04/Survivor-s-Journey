using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Gameplay.Items
{
    /// <summary>
    /// Mọi <see cref="ItemDefinition"/> của game, nạp một lần qua Addressables (label "item") rồi tra theo Id.
    /// Gọi <see cref="LoadAsync"/> trước khi mở shop hay túi đồ; gọi nhiều lần cũng chỉ nạp một lần.
    /// </summary>
    public static class ItemDatabase
    {
        private static readonly Dictionary<ushort, ItemDefinition> Items = new Dictionary<ushort, ItemDefinition>();
        private static Task<bool> _loading;

        public static bool IsLoaded { get; private set; }

        public static IReadOnlyCollection<ItemDefinition> All => Items.Values;

        public static Task<bool> LoadAsync()
        {
            return _loading ??= Load();
        }

        public static bool TryGet(ushort id, out ItemDefinition item) => Items.TryGetValue(id, out item);

        public static ItemDefinition Get(ushort id) => Items.TryGetValue(id, out var item) ? item : null;

        private static async Task<bool> Load()
        {
            AsyncOperationHandle<IList<ItemDefinition>> handle =
                Addressables.LoadAssetsAsync<ItemDefinition>(ItemDefinition.AddressableLabel, null);
            await handle.Task;
            if (handle.Status != AsyncOperationStatus.Succeeded)
            {
                Debug.LogError($"[ItemDatabase] Không nạp được vật phẩm (label '{ItemDefinition.AddressableLabel}'): {handle.OperationException}");
                Addressables.Release(handle);
                // Cho phép thử lại lần sau.
                _loading = null;
                return false;
            }

            // Giữ handle suốt game: vật phẩm và icon dùng ở mọi scene.
            Items.Clear();
            foreach (var item in handle.Result)
            {
                if (item == null)
                    continue;

                if (!Items.TryAdd(item.Id, item))
                    Debug.LogError($"[ItemDatabase] Trùng Id {item.Id}: {Items[item.Id].name} và {item.name}", item);
            }

            IsLoaded = true;
            Debug.Log($"[ItemDatabase] Đã nạp {Items.Count} vật phẩm");
            return true;
        }
    }
}
