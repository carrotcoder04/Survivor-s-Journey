using System.Collections.Generic;
using Fusion;
using Gameplay;
using Gameplay.Combat;
using Gameplay.Data;
using UnityEngine;

namespace Network.Photon
{
    public enum PotionKind
    {
        Health = 0,
        Mana = 1
    }

    /// <summary>
    /// In-match health / mana potions of one player, brought from the real bag: before the player spawns the server
    /// copies the bag counts sent by the backend (<see cref="ServerSetStock"/>), one entry per potion item of
    /// MatchConfig.PotionItems. A press of UseHealthPotion / UseManaPotion drinks one when the player has stock, the
    /// cooldown is over, the player is alive and gameplay is running; what was drunk is reported at the end of the match
    /// (<see cref="GetUsed"/>) and taken off the bag by the backend. PlayerMovement drives <see cref="SimulateTick"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerPotions : NetworkBehaviour
    {
        private const int MaxPotionItems = 8;

        // Index = entry of MatchConfig.PotionItems.
        [Networked, Capacity(MaxPotionItems)] private NetworkArray<int> _stock => default;
        [Networked, Capacity(MaxPotionItems)] private NetworkArray<int> _used => default;
        [Networked] private TickTimer _healthCooldown { get; set; }
        [Networked] private TickTimer _manaCooldown { get; set; }
        [Networked] private NetworkButtons _previousButtons { get; set; }

        private CharacterVitals _vitals;
        // Bag counts by item id, written by the spawner before Spawned (server only).
        private Dictionary<int, int> _pendingStock;
        private static PlayerPotions _local;

        /// <summary>Potions of the player this peer controls (cached), or null.</summary>
        public static PlayerPotions FindLocal()
        {
            if (_local != null && _local.Object != null && _local.Object.IsValid && _local.Object.HasInputAuthority)
                return _local;

            PlayerProgression progression = PlayerProgression.FindLocal();
            _local = progression != null && progression.Controller != null
                ? progression.Controller.GetComponentInChildren<PlayerPotions>(true)
                : null;
            return _local;
        }

        public override void Spawned()
        {
            CacheReferences();
            if (!HasStateAuthority)
                return;

            // No backend data (local test): no potions, not a made-up default.
            IReadOnlyList<PotionItem> items = PotionItems;
            for (int index = 0; index < items.Count && index < MaxPotionItems; index++)
            {
                _stock.Set(index, _pendingStock != null && _pendingStock.TryGetValue(items[index].itemId, out int count) ? count : 0);
                _used.Set(index, 0);
            }
        }

        /// <summary>Server, before the object spawns: the potions this character has in the bag (item id, amount).</summary>
        public void ServerSetStock(IEnumerable<(int ItemId, int Quantity)> stock)
        {
            _pendingStock = new Dictionary<int, int>();
            foreach ((int itemId, int quantity) in stock)
            {
                if (quantity > 0)
                    _pendingStock[itemId] = _pendingStock.TryGetValue(itemId, out int existing) ? existing + quantity : quantity;
            }
        }

        /// <summary>Potions of <paramref name="kind"/> left (all items of that kind together).</summary>
        public int GetCount(PotionKind kind)
        {
            if (Object == null || !Object.IsValid)
                return 0;

            int total = 0;
            IReadOnlyList<PotionItem> items = PotionItems;
            for (int index = 0; index < items.Count && index < MaxPotionItems; index++)
            {
                if (items[index].kind == kind)
                    total += _stock[index];
            }

            return total;
        }

        /// <summary>Server, at the end of the match: potions drunk, by item id (to take off the bag).</summary>
        public List<(int ItemId, int Quantity)> GetUsed()
        {
            var used = new List<(int ItemId, int Quantity)>();
            if (Object == null || !Object.IsValid)
                return used;

            IReadOnlyList<PotionItem> items = PotionItems;
            for (int index = 0; index < items.Count && index < MaxPotionItems; index++)
            {
                if (_used[index] > 0)
                    used.Add((items[index].itemId, _used[index]));
            }

            return used;
        }

        private static IReadOnlyList<PotionItem> PotionItems
            => MatchDirector.Config != null ? MatchDirector.Config.PotionItems : System.Array.Empty<PotionItem>();

        public float GetCooldownRemaining(PotionKind kind)
        {
            if (Object == null || !Object.IsValid || Runner == null)
                return 0f;

            TickTimer timer = kind == PotionKind.Health ? _healthCooldown : _manaCooldown;
            return timer.ExpiredOrNotRunning(Runner) ? 0f : timer.RemainingTime(Runner) ?? 0f;
        }

        public float CooldownDuration => MatchDirector.Config != null ? MatchDirector.Config.PotionCooldownSeconds : 0f;

        /// <summary>Server only: drinks a potion on the tick its button goes down.</summary>
        public void SimulateTick(NetworkPlayerInput input, bool hasInput, bool gameplayAllowed)
        {
            if (!HasStateAuthority || !hasInput)
                return;

            NetworkButtons pressed = input.Buttons.GetPressed(_previousButtons);
            _previousButtons = input.Buttons;

            if (pressed.IsSet((int)PlayerInputButton.UseHealthPotion))
                TryDrink(PotionKind.Health, gameplayAllowed);
            if (pressed.IsSet((int)PlayerInputButton.UseManaPotion))
                TryDrink(PotionKind.Mana, gameplayAllowed);
        }

        private void TryDrink(PotionKind kind, bool gameplayAllowed)
        {
            MatchConfig config = MatchDirector.Config;
            CacheReferences();
            if (config == null || _vitals == null)
                return;

            bool health = kind == PotionKind.Health;
            bool ready = (health ? _healthCooldown : _manaCooldown).ExpiredOrNotRunning(Runner);
            int pick = PickPotion(kind, health ? _vitals.MaxHealth - _vitals.CurrentHealth : _vitals.MaxMana - _vitals.CurrentMana);
            if (pick < 0 || !PotionRules.CanUse(_stock[pick], ready, _vitals.IsDead, gameplayAllowed))
                return;

            float amount = PotionItems[pick].amount;
            _stock.Set(pick, _stock[pick] - 1);
            _used.Set(pick, _used[pick] + 1);

            TickTimer cooldown = config.PotionCooldownSeconds > 0f
                ? TickTimer.CreateFromSeconds(Runner, config.PotionCooldownSeconds)
                : TickTimer.None;
            if (health)
            {
                _vitals.HealVisible(amount);
                _healthCooldown = cooldown;
            }
            else
            {
                _vitals.RestoreMana(amount);
                _manaCooldown = cooldown;
            }
        }

        /// <summary>
        /// The potion of <paramref name="kind"/> to drink: the smallest one that still fills what is missing, otherwise
        /// the biggest one left (so big potions are kept for big drops). -1 when none is left.
        /// </summary>
        private int PickPotion(PotionKind kind, float missing)
        {
            int best = -1;
            IReadOnlyList<PotionItem> items = PotionItems;
            for (int index = 0; index < items.Count && index < MaxPotionItems; index++)
            {
                if (items[index].kind != kind || _stock[index] <= 0)
                    continue;

                if (best < 0)
                {
                    best = index;
                    continue;
                }

                float amount = items[index].amount;
                float bestAmount = items[best].amount;
                bool fills = amount >= missing;
                bool bestFills = bestAmount >= missing;
                if (fills && (!bestFills || amount < bestAmount) || !fills && !bestFills && amount > bestAmount)
                    best = index;
            }

            return best;
        }

        private void CacheReferences()
        {
            if (_vitals != null)
                return;

            PlayerController controller = GetComponentInParent<PlayerController>();
            _vitals = controller != null ? controller.Vitals : GetComponentInChildren<CharacterVitals>(true);
        }
    }
}
