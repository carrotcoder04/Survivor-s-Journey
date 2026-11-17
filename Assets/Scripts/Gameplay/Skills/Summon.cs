using Fusion;
using Gameplay;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Something a player skill leaves on the field (e.g. the Marksman's BatterySum turret). The server spawns it
    /// on the skill's hit center with the caster as input authority and despawns it when its lifetime ends, so
    /// every peer sees the same one. When the skill has a Turret Shot Prefab, the server makes it shoot the closest enemy
    /// in Turret Range every Zone Tick Interval; the caster deals the damage and replicates each shot for the visuals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Summon : NetworkBehaviour
    {
        // Static object: the position is sent once instead of a NetworkTransform.
        [Tooltip("Turn to the cast aim (a wall standing across it). Off: keeps the prefab's own orientation (a turret, a pet).")]
        [SerializeField] private bool faceAim;

        [Networked] private Vector2 _position { get; set; }
        /// <summary>Degrees around Z: the summon faces the cast aim (a wall stands across it).</summary>
        [Networked] private float _angle { get; set; }
        [Networked] private TickTimer _lifetime { get; set; }

        // Server only: who the shots belong to.
        private CharacterSkillCaster _caster;
        private SkillDefinition _skill;
        private float _levelMultiplier = 1f;
        private TickTimer _shotTimer;

        /// <summary>Server only, from OnBeforeSpawned.</summary>
        public void ServerInitialize(Vector2 position, float angle, float lifetimeSeconds, CharacterSkillCaster caster, SkillDefinition skill, float levelMultiplier)
        {
            _position = position;
            _angle = angle;
            _lifetime = lifetimeSeconds > 0f ? TickTimer.CreateFromSeconds(Runner, lifetimeSeconds) : TickTimer.None;
            _caster = caster;
            _skill = skill;
            _levelMultiplier = levelMultiplier;
        }

        public override void Spawned()
        {
            Quaternion rotation = faceAim ? Quaternion.Euler(0f, 0f, _angle) : Quaternion.identity;
            transform.SetPositionAndRotation(new Vector3(_position.x, _position.y, transform.position.z), rotation);
            DepthSort.Attach(gameObject, isStatic: true);
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
                return;

            if (_lifetime.Expired(Runner))
            {
                Runner.Despawn(Object);
                return;
            }

            Shoot();
        }

        /// <summary>Server: with nobody in range it stays ready and fires as soon as an enemy comes close.</summary>
        private void Shoot()
        {
            if (_caster == null || _skill == null || _skill.TurretShotPrefab == null || !_shotTimer.ExpiredOrNotRunning(Runner))
                return;

            if (_caster.TryFireTurretShot(_skill, _levelMultiplier, _position))
                _shotTimer = TickTimer.CreateFromSeconds(Runner, _skill.ZoneTickInterval);
        }
    }
}
