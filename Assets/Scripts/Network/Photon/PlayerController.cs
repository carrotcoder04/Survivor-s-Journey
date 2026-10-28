using Fusion;
using Gameplay;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Composition root for a player prefab.
    /// It owns references to child systems and exposes a small player-facing facade.
    /// Gameplay rules stay inside the child systems.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("Root References")]
        [SerializeField] private Rigidbody2D body;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Transform skillPosition;

        [Header("Child Systems")]
        [SerializeField] private PlayerMovement movement;
        [SerializeField] private PlayerAnimationController animationController;
        [SerializeField] private SkillVisualController skillVisuals;
        [SerializeField] private CharacterStats stats;
        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private CharacterSkillCaster skillCaster;

        public Rigidbody2D Body
        {
            get
            {
                CacheReferences();
                return body;
            }
        }

        public SpriteRenderer SpriteRenderer
        {
            get
            {
                CacheReferences();
                return spriteRenderer;
            }
        }

        public Transform SkillPosition
        {
            get
            {
                CacheReferences();
                return skillPosition;
            }
        }

        public PlayerMovement Movement
        {
            get
            {
                CacheReferences();
                return movement;
            }
        }

        public PlayerAnimationController Animation
        {
            get
            {
                CacheReferences();
                return animationController;
            }
        }

        public SkillVisualController SkillVisuals
        {
            get
            {
                CacheReferences();
                return skillVisuals;
            }
        }

        public CharacterStats Stats
        {
            get
            {
                CacheReferences();
                return stats;
            }
        }

        public CharacterVitals Vitals
        {
            get
            {
                CacheReferences();
                return vitals;
            }
        }

        public CharacterSkillCaster SkillCaster
        {
            get
            {
                CacheReferences();
                return skillCaster;
            }
        }

        public bool IsDead => vitals != null && vitals.IsDead;

        private void Reset()
        {
            CacheReferences();
        }

        private void Awake()
        {
            CacheReferences();
        }

        public float ApplyDamage(float amount)
        {
            CacheReferences();
            return vitals != null ? vitals.ApplyDamage(amount) : 0f;
        }

        /// <summary>Server: instant move (respawn); NetworkTransform snaps instead of interpolating.</summary>
        public void ServerTeleport(Vector2 position)
        {
            CacheReferences();
            Vector3 target = new Vector3(position.x, position.y, transform.position.z);
            if (body != null)
                body.position = position;
            transform.position = target;
            NetworkTransform networkTransform = GetComponent<NetworkTransform>();
            if (networkTransform != null)
                networkTransform.Teleport(target, null);
        }

        public float Heal(float amount)
        {
            CacheReferences();
            return vitals != null ? vitals.Heal(amount) : 0f;
        }

        private void CacheReferences()
        {
            if (body == null)
                body = GetComponent<Rigidbody2D>();
            if (spriteRenderer == null)
                spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
            if (skillPosition == null)
                skillPosition = FindChildByName("SkillPos");

            if (movement == null)
                movement = GetComponentInChildren<PlayerMovement>(true);
            if (animationController == null)
                animationController = GetComponentInChildren<PlayerAnimationController>(true);
            if (skillVisuals == null)
                skillVisuals = GetComponentInChildren<SkillVisualController>(true);
            if (stats == null)
                stats = GetComponentInChildren<CharacterStats>(true);
            if (vitals == null)
                vitals = GetComponentInChildren<CharacterVitals>(true);
            if (skillCaster == null)
                skillCaster = GetComponentInChildren<CharacterSkillCaster>(true);
        }

        private Transform FindChildByName(string childName)
        {
            foreach (var child in GetComponentsInChildren<Transform>(true))
            {
                if (child.name == childName)
                    return child;
            }

            return null;
        }
    }
}
