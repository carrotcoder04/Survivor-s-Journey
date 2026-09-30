using System;
using System.Collections.Generic;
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

        [Header("Movement")]
        [SerializeField, Min(0f)] private float movementThreshold = 0.05f;
        [SerializeField] private bool flipXWhenMovingLeft = true;

        [Header("State Bindings")]
        [SerializeField] private AnimationBinding[] stateBindings;

        private readonly Dictionary<PlayerAnimationStateId, AnimationBinding> _bindingLookup = new();
        private PlayerAnimationStateMachine _stateMachine;
        private Vector3 _lastPosition;
        private bool _isStateAuthority = true;

        public PlayerAnimationStateId CurrentState => _stateMachine != null
            ? _stateMachine.CurrentStateId
            : PlayerAnimationStateId.Idle;

        public bool IsDead => _stateMachine != null && _stateMachine.IsDead;

        public bool IsMoving { get; private set; }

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

        private void Reset()
        {
            animator = GetComponentInChildren<Animator>();
            body = GetComponent<Rigidbody2D>();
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
        }

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (body == null)
                body = GetComponent<Rigidbody2D>();
            if (spriteRenderer == null)
            {
                spriteRenderer = animator != null
                    ? animator.GetComponent<SpriteRenderer>()
                    : GetComponentInChildren<SpriteRenderer>();
            }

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
            IsMoving = visualVelocity.sqrMagnitude > movementThreshold * movementThreshold;
            UpdateFacing(visualVelocity);

            // The state authority is the single source of truth for state transitions.
            // Proxies only render the state received through Fusion.
            if (_isStateAuthority)
                _stateMachine.Tick();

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

            return _stateMachine != null && _stateMachine.TryChangeState(nextState);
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

            _stateMachine.TryChangeState(stateId, true);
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
            if (spriteRenderer == null || Mathf.Abs(velocity.x) <= movementThreshold)
                return;

            bool movingLeft = velocity.x < 0f;
            spriteRenderer.flipX = movingLeft ? flipXWhenMovingLeft : !flipXWhenMovingLeft;
        }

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
                new AnimationBinding { state = PlayerAnimationStateId.HeroSkillAttackStand, animatorStateName = "HeroSkillAttackStand" },
                new AnimationBinding { state = PlayerAnimationStateId.HeroSkillAttackMove, animatorStateName = "HeroSkillAttackMove" },
                new AnimationBinding { state = PlayerAnimationStateId.Death, animatorStateName = "Death" }
            };
        }
    }
}
