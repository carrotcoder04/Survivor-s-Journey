using System;
using System.Collections.Generic;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Bridges gameplay movement/actions to the Animator and provides the state context.
    /// The state machine owns transitions; this class only exposes Unity data and playback.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAnimationController : MonoBehaviour, IPlayerAnimationContext
    {
        [Serializable]
        public sealed class AnimationBinding
        {
            public PlayerAnimationStateId state;
            public string animatorStateName;
            [Min(0f)] public float crossFadeDuration = 0.08f;
            public bool loops;
        }

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private Rigidbody2D body;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private SkillVisualController skillVisualController;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float movementThreshold = 0.05f;
        [SerializeField] private bool flipXWhenMovingLeft = true;

        [Header("Skill")]
        [SerializeField, Min(0.01f)] private float skillAttackDuration = 5f;

        [Header("State Bindings")]
        [SerializeField] private AnimationBinding[] stateBindings;

        private readonly Dictionary<PlayerAnimationStateId, AnimationBinding> _bindingLookup = new();
        private PlayerAnimationStateMachine _stateMachine;
        private SkillVisualController _skillVisualController;
        private Vector3 _lastPosition;
        private bool _isStateAuthority = true;
        private float _skillAttackElapsed;
        private Vector2 _movementInput;
        private bool _isSkillFacingLocked;
        private bool _skillFacingFlipX;

        public PlayerAnimationStateId CurrentState => _stateMachine != null
            ? _stateMachine.CurrentStateId
            : PlayerAnimationStateId.Idle;

        public bool IsDead => _stateMachine != null && _stateMachine.IsDead;

        public bool IsMoving { get; private set; }

        public bool IsSkillAttackHeld { get; private set; }

        public bool IsSkillAttackActive =>
            _stateMachine != null && IsSkillAttackState(_stateMachine.CurrentStateId);

        public bool IsSkillAttackDurationElapsed =>
            _skillAttackElapsed >= Mathf.Max(0.01f, skillAttackDuration);

        public bool IsStateAuthority => _isStateAuthority;

        public bool IsCurrentAnimationFinished
        {
            get
            {
                if (animator == null || _stateMachine == null)
                    return false;

                var binding = GetBinding(CurrentState);
                if (binding.loops)
                    return false;

                var info = animator.GetCurrentAnimatorStateInfo(0);
                int expectedHash = Animator.StringToHash($"Base Layer.{binding.animatorStateName}");

                return info.fullPathHash == expectedHash && info.normalizedTime >= 1f;
            }
        }

        public bool IsCurrentAnimationCycleFinished
        {
            get
            {
                if (animator == null || _stateMachine == null)
                    return false;

                var binding = GetBinding(CurrentState);
                var info = animator.GetCurrentAnimatorStateInfo(0);
                int expectedHash = Animator.StringToHash($"Base Layer.{binding.animatorStateName}");

                return info.fullPathHash == expectedHash && info.normalizedTime >= 1f;
            }
        }

        private void Reset()
        {
            animator = GetComponentInChildren<Animator>();
            body = GetComponentInParent<Rigidbody2D>();
            spriteRenderer = animator != null
                ? animator.GetComponent<SpriteRenderer>()
                : GetComponentInChildren<SpriteRenderer>();
            stateBindings = CreateDefaultBindings();
        }

        private void OnValidate()
        {
            if (stateBindings == null || stateBindings.Length == 0)
                stateBindings = CreateDefaultBindings();

            movementThreshold = Mathf.Max(0f, movementThreshold);
            skillAttackDuration = Mathf.Max(0.01f, skillAttackDuration);
        }

        private void Awake()
        {
            var playerController = GetComponentInParent<PlayerController>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (body == null)
                body = playerController != null
                    ? playerController.Body
                    : GetComponentInParent<Rigidbody2D>();
            if (spriteRenderer == null)
            {
                spriteRenderer = animator != null
                    ? animator.GetComponent<SpriteRenderer>()
                    : GetComponentInChildren<SpriteRenderer>();
            }

            if (skillVisualController == null && playerController != null)
                skillVisualController = playerController.SkillVisuals;

            _skillVisualController = skillVisualController;

            BuildBindingLookup();
            _stateMachine = new PlayerAnimationStateMachine(this);
            RegisterStates();
            _lastPosition = transform.position;
            _stateMachine.TryChangeState(PlayerAnimationStateId.Idle, true);
        }

        private void LateUpdate()
        {
            if (animator == null || _stateMachine == null)
                return;

            Vector2 visualVelocity = GetVisualVelocity();
            if (_movementInput.sqrMagnitude > movementThreshold * movementThreshold)
                visualVelocity = _movementInput;

            IsMoving = visualVelocity.sqrMagnitude > movementThreshold * movementThreshold;
            UpdateFacing(visualVelocity);
            _skillVisualController?.SetFacing(IsFacingLeft);

            // The state authority is the single source of truth for state transitions.
            // Proxies only render the state received through Fusion.
            if (_isStateAuthority)
            {
                if (IsSkillAttackState(CurrentState))
                    _skillAttackElapsed += Time.deltaTime;

                _stateMachine.Tick();
            }

            if (_isSkillFacingLocked && !IsSkillAttackState(CurrentState))
            {
                _isSkillFacingLocked = false;

                _skillVisualController?.StopSkillVisual();
            }

            _lastPosition = transform.position;
        }

        /// <summary>
        /// Starts the configured skill animation. Gameplay code can call this later.
        /// </summary>
        public bool TryPlaySkillAttack(bool whileMoving)
        {
            if (!_isStateAuthority)
                return false;

            var nextState = whileMoving
                ? PlayerAnimationStateId.HeroSkillAttackMove
                : PlayerAnimationStateId.HeroSkillAttackStand;
            bool wasSkillAttack = IsSkillAttackState(CurrentState);

            if (_stateMachine == null || !_stateMachine.TryChangeState(nextState))
                return false;

            if (!wasSkillAttack)
                LockFacingForSkill();

            _skillAttackElapsed = 0f;
            IsSkillAttackHeld = true;
            _skillVisualController?.PlayConfiguredSkill(IsFacingLeft);
            return true;
        }

        /// <summary>
        /// Updates whether the skill input is still being held. Releasing the
        /// key immediately returns to the current locomotion animation.
        /// </summary>
        public void SetSkillAttackHeld(bool isHeld)
        {
            if (!_isStateAuthority)
                return;

            IsSkillAttackHeld = isHeld;
        }

        /// <summary>
        /// Supplies the current local movement input so facing changes do not
        /// wait for Rigidbody2D or NetworkTransform interpolation.
        /// </summary>
        public void SetMovementInput(Vector2 movementInput)
        {
            if (!_isStateAuthority)
                return;

            _movementInput = movementInput;
        }

        /// <summary>
        /// Enters a terminal death animation until Revive is called.
        /// </summary>
        public bool TryPlayDeath()
        {
            if (!_isStateAuthority)
                return false;

            return _stateMachine != null && _stateMachine.TryChangeState(PlayerAnimationStateId.Death, true);
        }

        public bool TryRevive()
        {
            if (!_isStateAuthority || _stateMachine == null || !_stateMachine.IsDead)
                return false;

            return _stateMachine.TryChangeState(PlayerAnimationStateId.Idle, true);
        }

        /// <summary>
        /// Configures whether this instance is allowed to make state transitions locally.
        /// State authority evaluates the state machine; proxies render networked state.
        /// </summary>
        public void SetStateAuthority(bool isStateAuthority)
        {
            _isStateAuthority = isStateAuthority;
        }

        /// <summary>
        /// Applies a state received from the state authority on a proxy.
        /// </summary>
        public void ApplyNetworkState(PlayerAnimationStateId stateId)
        {
            if (_isStateAuthority || _stateMachine == null)
                return;

            bool wasSkillAttack = IsSkillAttackState(CurrentState);
            bool isSkillAttack = IsSkillAttackState(stateId);

            if (!wasSkillAttack && isSkillAttack)
                LockFacingForSkill();

            _stateMachine.TryChangeState(stateId, true);

            if (!wasSkillAttack && isSkillAttack)
            {
                _skillAttackElapsed = 0f;

                _skillVisualController?.PlayConfiguredSkill(IsFacingLeft);
            }
            else if (wasSkillAttack && !isSkillAttack)
            {
                _skillVisualController?.StopSkillVisual();
            }
        }

        public void PlayAnimation(PlayerAnimationStateId stateId)
        {
            if (animator == null)
                return;

            var binding = GetBinding(stateId);
            int stateHash = Animator.StringToHash($"Base Layer.{binding.animatorStateName}");
            animator.CrossFadeInFixedTime(stateHash, binding.crossFadeDuration, 0, 0f);
        }

        private void RegisterStates()
        {
            _stateMachine.RegisterState(new PlayerIdleAnimationState());
            _stateMachine.RegisterState(new PlayerRunAnimationState());
            _stateMachine.RegisterState(new PlayerSkillAttackStandAnimationState());
            _stateMachine.RegisterState(new PlayerSkillAttackMoveAnimationState());
            _stateMachine.RegisterState(new PlayerDeathAnimationState());
        }

        private void UpdateFacing(Vector2 velocity)
        {
            if (spriteRenderer == null)
                return;

            if (_isSkillFacingLocked)
            {
                spriteRenderer.flipX = _skillFacingFlipX;
                return;
            }

            if (Mathf.Abs(velocity.x) <= movementThreshold)
                return;

            bool movingLeft = velocity.x < 0f;
            spriteRenderer.flipX = movingLeft ? flipXWhenMovingLeft : !flipXWhenMovingLeft;
        }

        private void LockFacingForSkill()
        {
            _skillFacingFlipX = spriteRenderer != null && spriteRenderer.flipX;
            _isSkillFacingLocked = true;
        }

        private bool IsFacingLeft =>
            (_isSkillFacingLocked
                ? _skillFacingFlipX
                : spriteRenderer != null && spriteRenderer.flipX) == flipXWhenMovingLeft;

        private Vector2 GetVisualVelocity()
        {
            float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector2 transformVelocity = (transform.position - _lastPosition) / deltaTime;

            // Local Rigidbody2D velocity is more responsive. Remote players are driven
            // by NetworkTransform, so their interpolated transform delta is used instead.
            if (body != null && !body.isKinematic && body.velocity.sqrMagnitude > 0.0001f)
                return body.velocity;

            return transformVelocity;
        }

        private void BuildBindingLookup()
        {
            _bindingLookup.Clear();
            var bindings = stateBindings != null && stateBindings.Length > 0
                ? stateBindings
                : CreateDefaultBindings();

            foreach (var binding in bindings)
            {
                if (binding == null || string.IsNullOrWhiteSpace(binding.animatorStateName))
                    continue;

                _bindingLookup[binding.state] = binding;
            }
        }

        private static bool IsSkillAttackState(PlayerAnimationStateId stateId)
        {
            return stateId == PlayerAnimationStateId.HeroSkillAttackStand
                || stateId == PlayerAnimationStateId.HeroSkillAttackMove;
        }

        private AnimationBinding GetBinding(PlayerAnimationStateId stateId)
        {
            if (_bindingLookup.TryGetValue(stateId, out var binding))
                return binding;

            return new AnimationBinding
            {
                state = stateId,
                animatorStateName = stateId.ToString(),
                crossFadeDuration = 0.08f,
                loops = stateId == PlayerAnimationStateId.Idle || stateId == PlayerAnimationStateId.Run
            };
        }

        private static AnimationBinding[] CreateDefaultBindings()
        {
            return new[]
            {
                new AnimationBinding { state = PlayerAnimationStateId.Idle, animatorStateName = "Idle", loops = true },
                new AnimationBinding { state = PlayerAnimationStateId.Run, animatorStateName = "Run", loops = true },
                new AnimationBinding { state = PlayerAnimationStateId.HeroSkillAttackStand, animatorStateName = "HeroSkillAttackStand", loops = true },
                new AnimationBinding { state = PlayerAnimationStateId.HeroSkillAttackMove, animatorStateName = "HeroSkillAttackMove", loops = true },
                new AnimationBinding { state = PlayerAnimationStateId.Death, animatorStateName = "Death" }
            };
        }
    }
}
