using Fusion;
using Gameplay;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// The core the team defends (scene NetworkObject at the map centre). Enemies walk to it and the
    /// match is lost when its CharacterVitals die. It sits on the Players team so player skills skip it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterVitals))]
    public sealed class DefenseCore : NetworkBehaviour
    {
        [SerializeField] private CharacterVitals vitals;
        [Tooltip("Enemies stop this far from the centre to attack.")]
        [SerializeField, Min(0f)] private float radius = 0.35f;

        public static DefenseCore Current { get; private set; }

        public CharacterVitals Vitals => vitals;
        public Vector2 Position => transform.position;
        public float Radius => radius;
        public bool IsAlive => vitals != null && !vitals.IsDead;

        private void Awake()
        {
            if (vitals == null)
                vitals = GetComponent<CharacterVitals>();
        }

        public override void Spawned()
        {
            Current = this;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (Current == this)
                Current = null;
        }
    }
}
