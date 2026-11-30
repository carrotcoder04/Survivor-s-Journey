using System;
using System.Collections.Generic;
using Fusion;
using Gameplay;
using Gameplay.Data;
using Gameplay.Progression;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>A reward the server granted a player (drop pickup or chest), replayed on peers as a popup.</summary>
    public struct RewardEvent : INetworkStruct
    {
        public byte Kind;
        public byte Tier;
        public int Amount;
        public NetworkBool FromChest;
    }

    /// <summary>
    /// Per-player run progression owned by the dedicated server: skill levels, unspent skill points,
    /// passives picked on level-up and the rewards collected this run. Everything resets with the player object
    /// at the start of every run. Clients only read this state and send skill level-up / passive choice requests.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerProgression : NetworkBehaviour
    {
        public const int RewardItemKinds = 4;
        public const int PassiveOfferSize = 3;
        public const byte NoPassive = byte.MaxValue;
        private const string PassiveStatSource = "run-passives";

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

        /// <summary>Stacks of every passive (index = id in the match's PassiveCatalog).</summary>
        [Networked, Capacity(PassiveCatalog.MaxPassives)]
        private NetworkArray<byte> _passiveStacks => default;

        /// <summary>The passives offered right now (<see cref="NoPassive"/> = empty card).</summary>
        [Networked, Capacity(PassiveOfferSize)]
        private NetworkArray<byte> _passiveOffer => default;

        /// <summary>Choices still owed (one per team level); a new offer is rolled after each pick.</summary>
        [Networked]
        private int _passivePicks { get; set; }

        [Networked, OnChangedRender(nameof(OnPassivesChanged))]
        private int _passiveVersion { get; set; }

        /// <summary>Ring of the latest rewards; <see cref="_rewardEventCount"/> counts every reward ever granted.</summary>
        [Networked, Capacity(RewardEventCapacity)]
        private NetworkArray<RewardEvent> _rewardEvents => default;

        [Networked]
        private int _rewardEventCount { get; set; }

        private const int RewardEventCapacity = 8;
        private int _renderedRewardEvents;

        /// <summary>Every peer (in Render): a reward this player received, for popups.</summary>
        public static event Action<PlayerProgression, RewardEvent> RewardReceived;

        /// <summary>Defend-core mode: running while this player is dead; written by MatchDirector (server).</summary>
        [Networked]
        public TickTimer RespawnTimer { get; set; }

        /// <summary>Defend-core mode: enemies ignore this player while it runs (set on respawn).</summary>
        [Networked]
        public TickTimer SpawnProtection { get; set; }

        /// <summary>
        /// The owner lost the connection mid-match. The character stays in the match (enemies ignore it) until the
        /// owner rejoins and gets it back; written by the server.
        /// </summary>
        [Networked]
        public NetworkBool IsDisconnected { get; set; }

        /// <summary>
        /// Backend CharacterId of the owner, set by the server right before the object spawns. It outlives the owner's
        /// Fusion connection, so a rejoining player finds their character and the final rewards reach a disconnected player.
        /// </summary>
        [Networked]
        public int ServerCharacterId { get; set; }

        // ------------------------------------------------ match summary (server writes, everybody reads)

        /// <summary>Damage dealt to enemies this match (skills, basic attacks, damage over time).</summary>
        [Networked] public int DamageDealt { get; private set; }

        /// <summary>Health restored this match, to self or teammates (heal skills, life steal).</summary>
        [Networked] public int HealingDone { get; private set; }

        /// <summary>Enemies this player landed the killing blow on.</summary>
        [Networked] public int Kills { get; private set; }

        /// <summary>"Khen" received from teammates on the result screen.</summary>
        [Networked] public int Praise { get; private set; }

        private float _damageExact;
        private float _healingExact;

        /// <summary>Score used to pick the match MVP: damage, healing (worth a bit more) and kills.</summary>
        public float SummaryScore => DamageDealt + HealingDone * 1.5f + Kills * 40f;

        /// <summary>Server: <paramref name="amount"/> damage this player dealt to an enemy; <paramref name="killed"/> when it died of it.</summary>
        public void ServerRecordDamage(float amount, bool killed)
        {
            if (!HasStateAuthority || amount <= 0f)
                return;

            _damageExact += amount;
            DamageDealt = Mathf.FloorToInt(_damageExact);
            if (killed)
                Kills++;
        }

        /// <summary>Server: health this player restored (to anyone).</summary>
        public void ServerRecordHealing(float amount)
        {
            if (!HasStateAuthority || amount <= 0f)
                return;

            _healingExact += amount;
            HealingDone = Mathf.FloorToInt(_healingExact);
        }

        /// <summary>Server: a teammate praised this player on the result screen.</summary>
        public void ServerAddPraise()
        {
            if (HasStateAuthority)
                Praise++;
        }

        /// <summary>The player character that <paramref name="component"/> belongs to (caster, projectile owner), or null.</summary>
        public static PlayerProgression FindOwner(Component component)
        {
            if (component == null)
                return null;

            Transform root = component.transform.root;
            foreach (PlayerProgression player in ActivePlayers)
            {
                if (player != null && player.transform.root == root)
                    return player;
            }

            return null;
        }

        /// <summary>The player character whose NetworkObject is <paramref name="id"/> (status effect source), or null.</summary>
        public static PlayerProgression FindByObject(NetworkId id)
        {
            if (!id.IsValid)
                return null;

            foreach (PlayerProgression player in ActivePlayers)
            {
                if (player != null && player.Object != null && player.Object.Id == id)
                    return player;
            }

            return null;
        }

        /// <summary>The character owned by <paramref name="characterId"/>, or null.</summary>
        public static PlayerProgression FindByCharacterId(int characterId)
        {
            if (characterId <= 0)
                return null;

            foreach (PlayerProgression player in ActivePlayers)
            {
                if (player != null && player.ServerCharacterId == characterId)
                    return player;
            }

            return null;
        }

        private SkillUnlockSchedule _schedule = SkillUnlockSchedule.Default;
        private readonly byte[] _skillLevelBuffer = new byte[SkillProgressionRules.SkillSlotCount];
        private readonly List<int> _passiveCandidates = new List<int>();
        private System.Random _passiveRandom;

        public static IReadOnlyList<PlayerProgression> All => ActivePlayers;
        public static event Action<PlayerProgression> PlayerSpawned;
        public static event Action<PlayerProgression> PlayerDespawned;

        public PlayerController Controller { get; private set; }
        public int SkillPoints => _skillPoints;
        public int Gold => _gold;
        public int ChestsOpened => _chestsOpened;
        public int PassivePicks => _passivePicks;
        public static PassiveCatalog Passives => MatchDirector.Config != null ? MatchDirector.Config.PassiveCatalog : null;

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
                for (int slot = 0; slot < PassiveOfferSize; slot++)
                    _passiveOffer.Set(slot, NoPassive);
            }

            // A peer joining mid-run starts with the passives already picked, and does not replay old rewards.
            ApplyPassives();
            _renderedRewardEvents = _rewardEventCount;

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

        public int GetPassiveStacks(int passiveId)
        {
            return passiveId >= 0 && passiveId < PassiveCatalog.MaxPassives ? _passiveStacks[passiveId] : 0;
        }

        /// <summary>Passive id on offer card <paramref name="slot"/>, or -1 when that card is empty.</summary>
        public int GetOfferedPassive(int slot)
        {
            if (slot < 0 || slot >= PassiveOfferSize)
                return -1;

            byte id = _passiveOffer[slot];
            return id == NoPassive ? -1 : id;
        }

        public bool HasPassiveOffer => GetOfferedPassive(0) >= 0 || GetOfferedPassive(1) >= 0 || GetOfferedPassive(2) >= 0;

        /// <summary>Server: <paramref name="amount"/> more passive choices (one per team level gained).</summary>
        public void ServerGrantPassivePicks(int amount)
        {
            if (!HasStateAuthority || amount <= 0 || Passives == null || Passives.Count == 0)
                return;

            _passivePicks += amount;
            if (!HasPassiveOffer)
                RollPassiveOffer();
        }

        /// <summary>Local client picks offer card <paramref name="slot"/>.</summary>
        public void RequestChoosePassive(int slot)
        {
            if (Object != null && Object.HasInputAuthority && GetOfferedPassive(slot) >= 0)
                RPC_ChoosePassive((byte)slot);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_ChoosePassive(byte slot)
        {
            int id = GetOfferedPassive(slot);
            PassiveDefinition passive = Passives != null ? Passives.Get(id) : null;
            if (passive == null || _passivePicks <= 0 || _passiveStacks[id] >= passive.maxStacks)
            {
                Debug.LogWarning($"[PROGRESSION] Rejected passive choice {slot} for {Object.InputAuthority}.");
                return;
            }

            _passiveStacks.Set(id, (byte)(_passiveStacks[id] + 1));
            _passivePicks--;
            _passiveVersion++;
            ApplyPassives();
            Debug.Log($"[PROGRESSION] Player {Object.InputAuthority} took passive {passive.displayName} ({_passiveStacks[id]}/{passive.maxStacks}).");

            for (int card = 0; card < PassiveOfferSize; card++)
                _passiveOffer.Set(card, NoPassive);
            if (_passivePicks > 0)
                RollPassiveOffer();
        }

        /// <summary>Server: up to three different passives that can still stack, at random.</summary>
        private void RollPassiveOffer()
        {
            PassiveCatalog catalog = Passives;
            _passiveCandidates.Clear();
            for (int id = 0; catalog != null && id < catalog.Count; id++)
            {
                PassiveDefinition passive = catalog.Get(id);
                if (passive != null && _passiveStacks[id] < passive.maxStacks)
                    _passiveCandidates.Add(id);
            }

            if (_passiveCandidates.Count == 0)
            {
                // Everything maxed: nothing left to offer.
                _passivePicks = 0;
                return;
            }

            _passiveRandom ??= new System.Random(unchecked(Object.InputAuthority.PlayerId * 7919 + Environment.TickCount));
            for (int card = 0; card < PassiveOfferSize; card++)
            {
                if (_passiveCandidates.Count == 0)
                {
                    _passiveOffer.Set(card, NoPassive);
                    continue;
                }

                int pick = _passiveRandom.Next(_passiveCandidates.Count);
                _passiveOffer.Set(card, (byte)_passiveCandidates[pick]);
                _passiveCandidates.RemoveAt(pick);
            }
        }

        public override void Render()
        {
            int count = _rewardEventCount;
            if (count == _renderedRewardEvents)
                return;

            for (int index = Mathf.Max(_renderedRewardEvents, count - RewardEventCapacity); index < count; index++)
                RewardReceived?.Invoke(this, _rewardEvents[index % RewardEventCapacity]);
            _renderedRewardEvents = count;
        }

        private void OnPassivesChanged()
        {
            ApplyPassives();
        }

        /// <summary>
        /// Every peer: rebuilds the passive stat modifiers from the replicated stacks, so the server (damage, health)
        /// and the clients (movement prediction, HUD) see the same stats.
        /// </summary>
        private void ApplyPassives()
        {
            CharacterStats stats = Controller != null ? Controller.Stats : null;
            PassiveCatalog catalog = Passives;
            if (stats == null || catalog == null || Object == null || !Object.IsValid)
                return;

            stats.RemoveModifiersFromSource(PassiveStatSource);
            for (int id = 0; id < catalog.Count; id++)
            {
                int stacks = _passiveStacks[id];
                PassiveDefinition passive = catalog.Get(id);
                if (stacks <= 0 || passive?.modifiers == null)
                    continue;

                foreach (PassiveModifier modifier in passive.modifiers)
                {
                    if (modifier == null)
                        continue;

                    // Multiplicative stacks compound; the others add up.
                    float value = modifier.operation == StatModifierOperation.Multiplicative
                        ? Mathf.Pow(modifier.value, stacks)
                        : modifier.value * stacks;
                    stats.AddModifier(modifier.stat, value, modifier.operation, PassiveStatSource);
                }
            }
        }

        public void ServerGrantReward(RewardRoll roll, bool fromChest = false)
        {
            if (!HasStateAuthority || roll.IsEmpty)
                return;

            _rewardEvents.Set(_rewardEventCount % RewardEventCapacity, new RewardEvent
            {
                Kind = (byte)roll.Kind, Tier = (byte)roll.Tier, Amount = roll.Amount, FromChest = fromChest
            });
            _rewardEventCount++;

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
                        amount = amount,
                        itemId = MatchDirector.Config != null && MatchDirector.Config.RewardItemMap != null
                            ? MatchDirector.Config.RewardItemMap.GetItemId((RewardKind)kind, (RewardTier)tier)
                            : 0
                    });
                }
            }

            List<MatchEndRewardItem> consumed = new List<MatchEndRewardItem>();
            PlayerPotions potions = Controller != null ? Controller.GetComponentInChildren<PlayerPotions>(true) : null;
            if (potions != null)
            {
                foreach ((int itemId, int quantity) in potions.GetUsed())
                    consumed.Add(new MatchEndRewardItem { kind = "Potion", itemId = itemId, amount = quantity });
            }

            return new MatchEndPlayerReward
            {
                userId = userId,
                gold = _gold,
                items = items.ToArray(),
                consumed = consumed.ToArray()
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
