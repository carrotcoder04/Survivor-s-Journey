using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Something a player skill leaves on the field (e.g. the Marksman's BatterySum turret). The server spawns it
    /// on the skill's hit center with the caster as input authority and despawns it when its lifetime ends, so
    /// every peer sees the same one. For now it only plays its appear animation, then idles.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Summon : NetworkBehaviour
    {
        // Static object: the position is sent once instead of a NetworkTransform.
        [Networked] private Vector2 _position { get; set; }
        [Networked] private TickTimer _lifetime { get; set; }

        /// <summary>Server only, from OnBeforeSpawned.</summary>
        public void ServerInitialize(Vector2 position, float lifetimeSeconds)
        {
            _position = position;
            _lifetime = lifetimeSeconds > 0f ? TickTimer.CreateFromSeconds(Runner, lifetimeSeconds) : TickTimer.None;
        }

        public override void Spawned()
        {
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);
        }

        public override void FixedUpdateNetwork()
        {
            if (HasStateAuthority && _lifetime.Expired(Runner))
                Runner.Despawn(Object);
        }
    }
}
