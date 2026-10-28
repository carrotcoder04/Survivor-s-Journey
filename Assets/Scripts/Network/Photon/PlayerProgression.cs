using System;
using System.Collections.Generic;
using Fusion;
using Gameplay.Data;
using Gameplay.Progression;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Per-player run progression owned by the dedicated server: skill levels, unspent skill points
    /// and the rewards collected this run. Everything resets with the player object at the start of
    /// every run. Clients only read this state and send skill level-up requests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerProgression : NetworkBehaviour
    {
        public const int RewardItemKinds = 4;

        private static readonly List<PlayerProgression> ActivePlayers = new List<PlayerProgression>();

        [Networked, Capacity(SkillProgressionRules.SkillSlotCount)]
        private NetworkArray<byte> _skillLevels => default;

        [Networked]
        private int _skillPoints { get; set; }

        [Networked]
        private int _gold { get; set; }

        /// <summary>Index = (kind - 1) * 6 + tier for Fragment, RareFragment, Equipment, BossEquipment.</summary>
        [Networked, Capacity(RewardItemKinds * RewardRoller.TierCount)]
        private NetworkArray<short> _itemCounts => default;

        [Networked]
        private int _chestsOpened { get; set; }

        /// <summary>Defend-core mode: running while this player is dead; written by MatchDirector (server).</summary>
        [Networked]
        public TickTimer RespawnTimer { get; set; }

        private SkillUnlockSchedule _schedule = SkillUnlockSchedule.Default;
        private readonly byte[] _skillLevelBuffer = new byte[SkillProgressionRules.SkillSlotCount];

        public static IReadOnlyList<PlayerProgression> All => ActivePlayers;
        public static event Action<PlayerProgression> PlayerSpawned;
        public static event Action<PlayerProgression> PlayerDespawned;

        public PlayerController Controller { get; private set; }
        public int SkillPoints => _skillPoints;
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

            PlayerSpawned?.Invoke(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            ActivePlayers.Remove(this);
            PlayerDespawned?.Invoke(this);
        }

        /// <summary>The unlock schedule comes from the match config on every peer (same asset).</summary>
        public void BindSchedule(SkillUnlockSchedule schedule)
        {
            _schedule = schedule;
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

        /// <summary>True when one skill point may be spent on this skill now (same check the server runs).</summary>
        public bool CanLevelUpSkill(int skillIndex)
        {
            if (Object == null || !Object.IsValid)
                return false;

            MatchDirector director = MatchDirector.Active;
            int teamLevel = director != null && director.Object != null && director.Object.IsValid ? director.TeamLevel : 0;
            return SkillProgressionRules.CanLevelUp(_schedule, ReadSkillLevels(), teamLevel, _skillPoints, skillIndex);
        }

        public int GetItemCount(RewardKind kind, RewardTier tier)
        {
            int index = GetItemIndex(kind, tier);
            return index >= 0 ? _itemCounts[index] : 0;
        }

        /// <summary>Local client asks the server to spend one skill point on a skill.</summary>
        public void RequestSkillLevelUp(int skillIndex)
        {
            if (Object != null && Object.HasInputAuthority && CanLevelUpSkill(skillIndex))
                RPC_LevelUpSkill((byte)skillIndex);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_LevelUpSkill(byte skillIndex)
        {
            if (!CanLevelUpSkill(skillIndex))
            {
                Debug.LogWarning($"[PROGRESSION] Rejected skill level-up {skillIndex} for {Object.InputAuthority} ({_skillPoints} point(s)).");
                return;
            }

            _skillLevels.Set(skillIndex, (byte)(_skillLevels[skillIndex] + 1));
            _skillPoints--;
            Debug.Log($"[PROGRESSION] Player {Object.InputAuthority} raised skill {skillIndex} to Lv{_skillLevels[skillIndex]} ({_skillPoints} point(s) left).");
        }

        /// <summary>
        /// Testing: asks the server for one team level. The RPC exists in every build so client and server
        /// RPC tables match; the server decides whether to honour it (MatchDirector.ServerDebugAddLevel).
        /// </summary>
        public void RequestDebugLevelUp()
        {
            if (Object != null && Object.HasInputAuthority)
                RPC_DebugLevelUp();
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_DebugLevelUp()
        {
            MatchDirector.Active?.ServerDebugAddLevel();
        }

        public void ServerGrantSkillPoints(int amount)
        {
            if (HasStateAuthority && amount > 0)
                _skillPoints += amount;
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

        /// <summary>Copies the networked levels into a reused buffer (read every frame by the HUD).</summary>
        private byte[] ReadSkillLevels()
        {
            for (int slot = 0; slot < _skillLevelBuffer.Length; slot++)
                _skillLevelBuffer[slot] = _skillLevels[slot];
            return _skillLevelBuffer;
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
        }
    }
}
