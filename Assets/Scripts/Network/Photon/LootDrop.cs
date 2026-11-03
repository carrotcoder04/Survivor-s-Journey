using System.Collections.Generic;
using Fusion;
using Gameplay;
using Gameplay.Data;
using Gameplay.Progression;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// A server-rolled reward lying in the world (gold, fragment, equipment) or a team chest.
    /// The roll happens on the server when the drop is spawned; the first living player who walks
    /// over it collects it exactly once (guarded by the networked Collected flag on the server).
    /// Reuses the existing Clone prefabs (Drop_Gold, Drop_Elem, TreausureBox*) for visuals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LootDrop : NetworkBehaviour
    {
        private const float CollectedDespawnSeconds = 0.2f;
        private const float ChestOpenDespawnSeconds = 1.5f;
        private static readonly int OpenStateHash = Animator.StringToHash("Open");
        // Clone effect under a Resources folder.
        private const string ChestBurstPath = "prefabs/effects/Buff/Gain_Gold";

        [Networked] private Vector2 _position { get; set; }
        [Networked] public byte Kind { get; private set; }
        [Networked] public byte Tier { get; private set; }
        [Networked] public int Amount { get; private set; }
        [Networked] public NetworkBool IsChest { get; private set; }
        [Networked] public NetworkBool Collected { get; private set; }
        [Networked] public PlayerRef CollectedBy { get; private set; }
        [Networked] private TickTimer _lifetime { get; set; }
        [Networked] private TickTimer _despawnTimer { get; set; }

        private RewardTable _chestTable;
        private System.Random _random;
        private bool _renderedCollected;
        private Animator _animator;
        private Renderer[] _renderers;
        private float _spawnedAt;
        private const float HopSeconds = 0.4f;
        private const float HopHeight = 0.14f;

        /// <summary>Server only, from OnBeforeSpawned.</summary>
        public void ServerInitializeReward(Vector2 position, RewardRoll roll, float lifetimeSeconds)
        {
            _position = position;
            Kind = (byte)roll.Kind;
            Tier = (byte)roll.Tier;
            Amount = roll.Amount;
            IsChest = false;
            _lifetime = TickTimer.CreateFromSeconds(Runner, lifetimeSeconds);
        }

        /// <summary>Server only. A team chest rolls its table once per player when opened.</summary>
        public void ServerInitializeChest(Vector2 position, RewardTable table, System.Random random, float lifetimeSeconds, bool alreadyOpened)
        {
            _position = position;
            IsChest = true;
            _chestTable = table;
            _random = random;
            Collected = alreadyOpened;
            _lifetime = TickTimer.CreateFromSeconds(Runner, lifetimeSeconds);
            if (alreadyOpened)
                _despawnTimer = TickTimer.CreateFromSeconds(Runner, ChestOpenDespawnSeconds * 2f);
        }

        public override void Spawned()
        {
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);
            _animator = GetComponentInChildren<Animator>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _renderedCollected = false;
            _spawnedAt = Time.time;
            DepthSort.Attach(gameObject, isStatic: true);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
                return;

            if (Collected)
            {
                if (_despawnTimer.ExpiredOrNotRunning(Runner))
                    Runner.Despawn(Object);
                return;
            }

            if (_lifetime.Expired(Runner))
            {
                Runner.Despawn(Object);
                return;
            }

            if (!MatchDirector.IsGameplayRunning || MatchDirector.Config == null)
                return;

            PlayerProgression collector = FindCollector(MatchDirector.Config.PickupRadius);
            if (collector != null)
                Collect(collector);
        }

        public override void Render()
        {
            // Rewards pop out with a little hop when they appear (chests just drop in place).
            float t = (Time.time - _spawnedAt) / HopSeconds;
            float hop = !IsChest && t < 1f ? Mathf.Sin(t * Mathf.PI) * HopHeight * (1f - t * 0.5f) : 0f;
            transform.position = new Vector3(_position.x, _position.y + hop, transform.position.z);
            if (!Collected || _renderedCollected)
                return;

            _renderedCollected = true;
            if (IsChest)
            {
                if (_animator != null && _animator.HasState(0, OpenStateHash))
                    _animator.CrossFadeInFixedTime(OpenStateHash, 0.05f, 0, 0f);

                // A burst of gold from the lid; each player's own roll pops over their head (RewardPopups).
                GameObject burst = Resources.Load<GameObject>(ChestBurstPath);
                if (burst != null)
                {
                    GameObject effect = Instantiate(burst, transform.position + new Vector3(0f, 0.1f, 0f), Quaternion.identity);
                    Gameplay.DepthSort.SetEffectOrder(effect, Gameplay.DepthSort.HitEffectOrder);
                    Destroy(effect, 2f);
                }

                Gameplay.CameraShake.Shake(0.03f, 0.2f);
                return;
            }

            // Picked up: hide immediately; the server despawns the object a moment later.
            foreach (Renderer drawn in _renderers)
            {
                if (drawn != null)
                    drawn.enabled = false;
            }
        }

        private void Collect(PlayerProgression collector)
        {
            Collected = true;
            CollectedBy = collector.Object.InputAuthority;
            _despawnTimer = TickTimer.CreateFromSeconds(Runner, IsChest ? ChestOpenDespawnSeconds : CollectedDespawnSeconds);

            if (!IsChest)
            {
                collector.ServerGrantReward(new RewardRoll((RewardKind)Kind, (RewardTier)Tier, Amount));
                return;
            }

            // A team chest gives every player in the match their own roll.
            System.Random random = _random ?? new System.Random();
            IReadOnlyList<PlayerProgression> players = PlayerProgression.All;
            for (int index = 0; index < players.Count; index++)
            {
                PlayerProgression player = players[index];
                if (player == null || _chestTable == null)
                    continue;

                player.ServerGrantReward(_chestTable.Roll(random), fromChest: true);
                player.ServerCountChest();
            }
        }

        private PlayerProgression FindCollector(float radius)
        {
            Vector2 position = _position;
            float radiusSqr = radius * radius;
            PlayerProgression closest = null;
            float closestDistance = float.PositiveInfinity;
            foreach (PlayerProgression player in PlayerProgression.All)
            {
                if (player == null || player.Controller == null || player.Controller.IsDead)
                    continue;

                float distance = ((Vector2)player.Controller.transform.position - position).sqrMagnitude;
                if (distance <= radiusSqr && distance < closestDistance)
                {
                    closest = player;
                    closestDistance = distance;
                }
            }

            return closest;
        }
    }
}
