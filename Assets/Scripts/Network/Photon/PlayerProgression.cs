using System;
using System.Collections.Generic;
using Fusion;
using Gameplay.Data;
using Gameplay.Progression;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>One level-up option in network form.</summary>
    public struct LevelUpOfferData : INetworkStruct
    {
        public byte Kind;
        public byte Index;

        public LevelUpOption ToOption() => new LevelUpOption((LevelUpOptionKind)Kind, Index);

        public static LevelUpOfferData From(LevelUpOption option) => new LevelUpOfferData
        {
            Kind = (byte)option.Kind,
            Index = (byte)Mathf.Clamp(option.Index, 0, byte.MaxValue)
        };
    }

    /// <summary>
    /// Per-player run progression owned by the dedicated server: skill unlocks/levels, stat picks,
    /// the pending level-up choice and the rewards collected this run. Everything resets with the
    /// player object at the start of every run. Clients only read this state and send choice requests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerProgression : NetworkBehaviour
    {
        public const int MaxOffers = 3;
        public const int MaxStatBoosts = 8;
        public const int RewardItemKinds = 4;
        private const string StatModifierSource = "run-progression";

        private static readonly List<PlayerProgression> ActivePlayers = new List<PlayerProgression>();

        [SerializeField] private CharacterStats characterStats;

        [Networked, Capacity(SkillProgressionRules.SkillSlotCount)]
        private NetworkArray<byte> _skillLevels => default;

        [Networked, Capacity(MaxStatBoosts)]
        private NetworkArray<byte> _statBoostPicks => default;

        [Networked, Capacity(MaxOffers)]
        private NetworkArray<LevelUpOfferData> _offers => default;

        [Networked]
        private byte _offerCount { get; set; }

        [Networked]
        private int _offerLevel { get; set; }

        [Networked]
        private NetworkBool _awaitingChoice { get; set; }

        [Networked, OnChangedRender(nameof(OnStatPicksChanged))]
        private int _statVersion { get; set; }

        [Networked]
        private int _gold { get; set; }

        /// <summary>Index = (kind - 1) * 6 + tier for Fragment, RareFragment, Equipment, BossEquipment.</summary>
        [Networked, Capacity(RewardItemKinds * RewardRoller.TierCount)]
        private NetworkArray<short> _itemCounts => default;

        [Networked]
        private int _chestsOpened { get; set; }

        private IReadOnlyList<StatBoostDefinition> _statBoosts = Array.Empty<StatBoostDefinition>();
        private int _appliedStatVersion = -1;

        public static IReadOnlyList<PlayerProgression> All => ActivePlayers;
        public static event Action<PlayerProgression> PlayerSpawned;
        public static event Action<PlayerProgression> PlayerDespawned;

        public PlayerController Controller { get; private set; }
        public bool IsAwaitingChoice => _awaitingChoice;
        public int OfferCount => _offerCount;
        public int OfferLevel => _offerLevel;
        public int Gold => _gold;
        public int ChestsOpened => _chestsOpened;

        public static PlayerProgression FindLocal()
        {
            foreach (PlayerProgression player in ActivePlayers)
            {
                if (player != null && player.Object != null && player.Object.HasInputAuthority)
                    return player;
            }

            return null;
        }

        private void Awake()
        {
            CacheReferences();
        }

        public override void Spawned()
        {
            CacheReferences();
            if (!ActivePlayers.Contains(this))
                ActivePlayers.Add(this);

            if (HasStateAuthority)
            {
                byte[] initial = SkillProgressionRules.CreateInitialSkillLevels();
                for (int slot = 0; slot < initial.Length; slot++)
                    _skillLevels.Set(slot, initial[slot]);
            }

            ApplyStatModifiers();
            PlayerSpawned?.Invoke(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            ActivePlayers.Remove(this);
            PlayerDespawned?.Invoke(this);
        }

        /// <summary>Stat boost definitions come from the match config on every peer (same asset).</summary>
        public void BindStatBoosts(IReadOnlyList<StatBoostDefinition> statBoosts)
        {
            _statBoosts = statBoosts ?? Array.Empty<StatBoostDefinition>();
            _appliedStatVersion = -1;
            ApplyStatModifiers();
        }

        /// <summary>Testing: owns every skill at level 1 or higher (state authority only).</summary>
        public void UnlockAllSkills()
        {
            if (!HasStateAuthority)
                return;

            for (int slot = 0; slot < SkillProgressionRules.SkillSlotCount; slot++)
            {
                if (_skillLevels[slot] == 0)
                    _skillLevels.Set(slot, 1);
            }
        }

        public int GetSkillLevel(int skillIndex)
        {
            return skillIndex >= 0 && skillIndex < SkillProgressionRules.SkillSlotCount ? _skillLevels[skillIndex] : 0;
        }

        public int GetStatBoostPicks(int boostIndex)
        {
            return boostIndex >= 0 && boostIndex < MaxStatBoosts ? _statBoostPicks[boostIndex] : 0;
        }

        public LevelUpOption GetOffer(int index)
        {
            return index >= 0 && index < _offerCount ? _offers[index].ToOption() : default;
        }

        public int GetItemCount(RewardKind kind, RewardTier tier)
        {
            int index = GetItemIndex(kind, tier);
            return index >= 0 ? _itemCounts[index] : 0;
        }

        /// <summary>Local client asks the server to apply one of its offered options.</summary>
        public void RequestChoice(int optionIndex)
        {
            if (Object != null && Object.HasInputAuthority && _awaitingChoice)
                RPC_ChooseOption((byte)Mathf.Clamp(optionIndex, 0, MaxOffers - 1));
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_ChooseOption(byte optionIndex)
        {
            ServerApplyChoice(optionIndex);
        }

        /// <summary>
        /// Server: offers options for reaching <paramref name="teamLevel"/>. Returns false when the player
        /// has nothing left to pick (everything maxed), in which case no choice is awaited.
        /// </summary>
        public bool ServerPresentOffers(SkillUnlockSchedule schedule, int teamLevel, System.Random random)
        {
            if (!HasStateAuthority)
                return false;

            List<LevelUpOption> options = SkillProgressionRules.BuildOffers(
                schedule,
                ReadSkillLevels(),
                teamLevel,
                Mathf.Min(_statBoosts.Count, MaxStatBoosts),
                random);

            int count = Mathf.Min(options.Count, MaxOffers);
            for (int index = 0; index < MaxOffers; index++)
                _offers.Set(index, index < count ? LevelUpOfferData.From(options[index]) : default);

            _offerCount = (byte)count;
            _offerLevel = teamLevel;
            _awaitingChoice = count > 0;
            _schedule = schedule;
            return _awaitingChoice;
        }

        /// <summary>
        /// Server fallback when the choice timer runs out: the first option is applied. Offers always put
        /// mandatory skill unlocks first, so a timeout never skips a skill milestone.
        /// </summary>
        public void ServerAutoChoose()
        {
            if (HasStateAuthority && _awaitingChoice)
                ServerApplyChoice(0);
        }

        public void ServerCancelChoice()
        {
            if (!HasStateAuthority)
                return;

            _awaitingChoice = false;
            _offerCount = 0;
        }

        public void ServerGrantReward(RewardRoll roll)
        {
            if (!HasStateAuthority || roll.IsEmpty)
                return;

            if (roll.Kind == RewardKind.Gold)
            {
                _gold += roll.Amount;
                return;
            }

            int index = GetItemIndex(roll.Kind, roll.Tier);
            if (index >= 0)
                _itemCounts.Set(index, (short)Mathf.Min(short.MaxValue, _itemCounts[index] + roll.Amount));
        }

        public void ServerCountChest()
        {
            if (HasStateAuthority)
                _chestsOpened++;
        }

        public MatchEndPlayerReward BuildRewardReport(string userId)
        {
            List<MatchEndRewardItem> items = new List<MatchEndRewardItem>();
            for (int kind = 1; kind <= RewardItemKinds; kind++)
            {
                for (int tier = 0; tier < RewardRoller.TierCount; tier++)
                {
                    int amount = GetItemCount((RewardKind)kind, (RewardTier)tier);
                    if (amount <= 0)
                        continue;

                    items.Add(new MatchEndRewardItem
                    {
                        kind = ((RewardKind)kind).ToString(),
                        tier = ((RewardTier)tier).ToString(),
                        amount = amount
                    });
                }
            }

            return new MatchEndPlayerReward
            {
                userId = userId,
                gold = _gold,
                items = items.ToArray()
            };
        }

        private SkillUnlockSchedule _schedule = SkillUnlockSchedule.Default;

        private void ServerApplyChoice(int optionIndex)
        {
            if (!HasStateAuthority || !_awaitingChoice || optionIndex < 0 || optionIndex >= _offerCount)
                return;

            LevelUpOption option = _offers[optionIndex].ToOption();
            int statBoostCount = Mathf.Min(_statBoosts.Count, MaxStatBoosts);
            if (!SkillProgressionRules.CanApply(_schedule, ReadSkillLevels(), _offerLevel, statBoostCount, option))
            {
                Debug.LogWarning($"[PROGRESSION] Rejected invalid level-up option {option} for {Object.InputAuthority}.");
                return;
            }

            switch (option.Kind)
            {
                case LevelUpOptionKind.UnlockSkill:
                    _skillLevels.Set(option.Index, 1);
                    break;
                case LevelUpOptionKind.UpgradeSkill:
                    _skillLevels.Set(option.Index, (byte)(_skillLevels[option.Index] + 1));
                    break;
                case LevelUpOptionKind.StatBoost:
                    _statBoostPicks.Set(option.Index, (byte)Mathf.Min(byte.MaxValue, _statBoostPicks[option.Index] + 1));
                    _statVersion++;
                    ApplyStatModifiers();
                    break;
            }

            _awaitingChoice = false;
            Debug.Log($"[PROGRESSION] Player {Object.InputAuthority} chose {option} at team level {_offerLevel}.");
        }

        private byte[] ReadSkillLevels()
        {
            byte[] levels = new byte[SkillProgressionRules.SkillSlotCount];
            for (int slot = 0; slot < levels.Length; slot++)
                levels[slot] = _skillLevels[slot];
            return levels;
        }

        private void OnStatPicksChanged()
        {
            ApplyStatModifiers();
        }

        /// <summary>
        /// Rebuilds run stat modifiers from networked pick counts. Server and clients run the same code
        /// on the same data, so derived stats (move speed for prediction, cooldowns) match the server.
        /// HP/MP maximums are additionally published by CharacterVitals.
        /// </summary>
        private void ApplyStatModifiers()
        {
            if (characterStats == null || Object == null || !Object.IsValid || _appliedStatVersion == _statVersion)
                return;

            characterStats.RemoveModifiersFromSource(StatModifierSource);
            for (int index = 0; index < Mathf.Min(_statBoosts.Count, MaxStatBoosts); index++)
            {
                StatBoostDefinition boost = _statBoosts[index];
                int picks = _statBoostPicks[index];
                if (boost == null || picks <= 0)
                    continue;

                float value = boost.operation == StatModifierOperation.Multiplicative
                    ? Mathf.Pow(boost.valuePerPick, picks)
                    : boost.valuePerPick * picks;
                characterStats.AddModifier(boost.stat, value, boost.operation, StatModifierSource);
            }

            _appliedStatVersion = _statVersion;
        }

        private static int GetItemIndex(RewardKind kind, RewardTier tier)
        {
            int kindIndex = (int)kind - 1;
            if (kindIndex < 0 || kindIndex >= RewardItemKinds || (int)tier < 0 || (int)tier >= RewardRoller.TierCount)
                return -1;

            return kindIndex * RewardRoller.TierCount + (int)tier;
        }

        private void CacheReferences()
        {
            if (Controller == null)
                Controller = GetComponentInParent<PlayerController>();
            if (characterStats == null)
                characterStats = Controller != null ? Controller.Stats : GetComponentInChildren<CharacterStats>(true);
        }
    }
}
