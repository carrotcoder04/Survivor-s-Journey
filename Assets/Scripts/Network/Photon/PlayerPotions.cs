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
    /// In-match health / mana potions of one player. The server owns the counts and cooldowns: a press of
    /// UseHealthPotion / UseManaPotion drinks one when the player has stock, the cooldown is over, the player is
    /// alive and gameplay is running. Counts and amounts come from MatchConfig (temporary until the shop sells them).
    /// PlayerMovement drives <see cref="SimulateTick"/> together with combat.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerPotions : NetworkBehaviour
    {
        [Networked] private int _healthPotions { get; set; }
        [Networked] private int _manaPotions { get; set; }
        [Networked] private TickTimer _healthCooldown { get; set; }
        [Networked] private TickTimer _manaCooldown { get; set; }
        [Networked] private NetworkButtons _previousButtons { get; set; }

        private CharacterVitals _vitals;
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

            MatchConfig config = MatchDirector.Config;
            _healthPotions = config != null ? config.HealthPotionCount : 0;
            _manaPotions = config != null ? config.ManaPotionCount : 0;
        }

        public int GetCount(PotionKind kind)
        {
            if (Object == null || !Object.IsValid)
                return 0;

            return kind == PotionKind.Health ? _healthPotions : _manaPotions;
        }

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
            int count = health ? _healthPotions : _manaPotions;
            bool ready = (health ? _healthCooldown : _manaCooldown).ExpiredOrNotRunning(Runner);
            if (!PotionRules.CanUse(count, ready, _vitals.IsDead, gameplayAllowed))
                return;

            TickTimer cooldown = config.PotionCooldownSeconds > 0f
                ? TickTimer.CreateFromSeconds(Runner, config.PotionCooldownSeconds)
                : TickTimer.None;
            if (health)
            {
                _vitals.Heal(config.HealthPotionAmount);
                _healthPotions = count - 1;
                _healthCooldown = cooldown;
            }
            else
            {
                _vitals.RestoreMana(config.ManaPotionAmount);
                _manaPotions = count - 1;
                _manaCooldown = cooldown;
            }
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
