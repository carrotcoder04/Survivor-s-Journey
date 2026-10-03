using Fusion;
using Gameplay;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    [DisallowMultipleComponent]
    public sealed class PlayerMovement : NetworkBehaviour
    {
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField, Range(0f, 1f)] private float skillMoveSpeedMultiplier = 0.5f;

        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private PlayerAnimationController animationController;
        [SerializeField] private CharacterStats characterStats;
        [SerializeField] private CharacterSkillCaster skillCaster;
        [SerializeField] private SpriteRenderer playerSprite;
        [SerializeField] private PlayerController playerController;

        [OnChangedRender(nameof(OnNetworkAnimationStateChanged))]
        [Networked] private int _networkAnimationState { get; set; }

        private PlayerAnimationStateId _publishedAnimationState;
        private bool _spaceHeldLastFrame;

        public override void Spawned()
        {
            CacheReferences();

            if (animationController == null || rb == null)
                return;

            animationController.SetStateAuthority(HasStateAuthority);

            if (!HasStateAuthority)
            {
                rb.isKinematic = true;
                ApplyNetworkAnimationState();
            }
            else
            {
                _networkAnimationState = (int)animationController.CurrentState;
                _publishedAnimationState = animationController.CurrentState;
            }
            if (playerSprite != null)
                playerSprite.color = HasStateAuthority ? Color.green : Color.red;
            if (HasStateAuthority)
                FollowWithCamera();
        }

        private void Update()
        {
            if (!HasStateAuthority || animationController == null)
                return;

            skillCaster?.TickCooldown(Time.deltaTime);

            Vector2 movementInput = new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical"));
            animationController.SetMovementInput(movementInput);

            bool isSpaceHeld = Input.GetKey(KeyCode.Space);
            animationController.SetSkillAttackHeld(isSpaceHeld);

            if (isSpaceHeld && !_spaceHeldLastFrame)
            {
                bool whileMoving = movementInput.sqrMagnitude > 0.01f
                    || (rb != null && rb.velocity.sqrMagnitude > 0.01f);
                if (skillCaster != null)
                    skillCaster.TryCast(whileMoving);
                else
                    animationController.TryPlaySkillAttack(whileMoving);
            }

            _spaceHeldLastFrame = isSpaceHeld;
        }

        private void FollowWithCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;

            var follow = cam.GetComponent<CameraFollow>();
            if (follow == null)
                follow = cam.gameObject.AddComponent<CameraFollow>();

            follow.SetTarget(playerController != null ? playerController.transform : transform.root);
        }
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || rb == null) return;
            Vector2 input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            float currentMoveSpeed = characterStats != null
                ? CharacterStatRules.GetMoveSpeed(characterStats)
                : moveSpeed;
            if (animationController != null
                && animationController.IsSkillAttackActive
                && animationController.IsSkillAttackHeld)
            {
                currentMoveSpeed *= skillMoveSpeedMultiplier;
            }

            rb.velocity = input.normalized * currentMoveSpeed;
            PublishAnimationState();
        }

        private void PublishAnimationState()
        {
            if (animationController == null)
                return;

            var currentState = animationController.CurrentState;
            if (currentState == _publishedAnimationState)
                return;

            _networkAnimationState = (int)currentState;
            _publishedAnimationState = currentState;
        }

        private void OnNetworkAnimationStateChanged()
        {
            if (HasStateAuthority)
                return;

            ApplyNetworkAnimationState();
        }

        private void ApplyNetworkAnimationState()
        {
            if (animationController == null || !System.Enum.IsDefined(typeof(PlayerAnimationStateId), _networkAnimationState))
                return;

            animationController.ApplyNetworkState((PlayerAnimationStateId)_networkAnimationState);
        }

        private void Awake()
        {
            CacheReferences();
        }

        private void CacheReferences()
        {
            if (playerController == null)
                playerController = GetComponentInParent<PlayerController>();

            if (rb == null)
                rb = playerController != null
                    ? playerController.Body
                    : GetComponentInParent<Rigidbody2D>();
            if (animationController == null)
                animationController = playerController != null
                    ? playerController.Animation
                    : GetComponentInChildren<PlayerAnimationController>(true);
            if (characterStats == null)
                characterStats = playerController != null
                    ? playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            if (skillCaster == null)
                skillCaster = playerController != null
                    ? playerController.SkillCaster
                    : GetComponentInChildren<CharacterSkillCaster>(true);
            if (playerSprite == null)
                playerSprite = playerController != null
                    ? playerController.SpriteRenderer
                    : GetComponentInChildren<SpriteRenderer>(true);
        }
    }
}
