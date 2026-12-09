using System;
using System.Collections.Generic;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Renders animation and VFX state supplied by the network simulation.
    /// It never advances cooldowns, skill timers, or gameplay state.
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

        [Header("Presentation")]
        [SerializeField, Min(0f)] private float movementThreshold = 0.05f;
        [SerializeField] private bool flipXWhenMovingLeft = true;
        [Tooltip("After an aimed cast or attack the body keeps facing its aim this long, so kiting (attack, back off, attack) walks backward instead of flipping on every shot.")]
        [SerializeField, Min(0f)] private float combatFacingHoldSeconds = 0.6f;
        [Tooltip("Movement turns the body only when its horizontal part is at least this share of the speed; walking almost straight up/down keeps the facing.")]
        [SerializeField, Range(0f, 1f)] private float turnMinHorizontalShare = 0.3f;

        [Header("State Bindings")]
        [SerializeField] private AnimationBinding[] stateBindings;

        private readonly Dictionary<PlayerAnimationStateId, AnimationBinding> _bindingLookup = new();
        private PlayerAnimationStateMachine _stateMachine;
        private SkillVisualController _skillVisualController;
        private Vector3 _lastPosition;
        private Vector2 _movementInput;
        private bool _isStateAuthority = true;
        private bool _isSkillFacingLocked;
        private bool _skillFacingFlipX;
        private Vector2 _skillAim;
        // Skill being presented; its Cast Animation (when the controller has it) replaces the default cast state.
        private SkillDefinition _presentedSkill;
        private int _playedStateHash;
        // A visual-only cast (basic attack) that played its own body animation returns to the current state then.
        private float _bodyOverrideUntil = -1f;
        // A visual-only cast keeps the body turned toward its aim until then.
        private float _visualOnlyFacingUntil = -1f;
        // Movement may turn the body again from then (see combatFacingHoldSeconds).
        private float _combatFacingUntil = -1f;
        // The current facing lock turned the body toward an aim (not just froze it).
        private bool _lockFacesAim;

        public PlayerAnimationStateId CurrentState => _stateMachine != null
            ? _stateMachine.CurrentStateId
            : PlayerAnimationStateId.Idle;

        public bool IsDead => _stateMachine != null && _stateMachine.IsDead;
        public bool IsMoving { get; private set; }
        public bool IsSkillAttackHeld { get; private set; }
        public bool IsSkillAttackActive => IsSkillAttackState(CurrentState);
        public bool IsStateAuthority => _isStateAuthority;
        public bool IsFacingLeft =>
            (_isSkillFacingLocked ? _skillFacingFlipX : spriteRenderer != null && spriteRenderer.flipX)
            == flipXWhenMovingLeft;

        public bool IsCurrentAnimationFinished => IsAnimationFinished(false);
        public bool IsCurrentAnimationCycleFinished => IsAnimationFinished(true);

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
        }

        private void Awake()
        {
            PlayerController playerController = GetComponentInParent<PlayerController>();
            animator ??= GetComponentInChildren<Animator>();
            body ??= playerController != null ? playerController.Body : GetComponentInParent<Rigidbody2D>();
            spriteRenderer ??= animator != null
                ? animator.GetComponent<SpriteRenderer>()
                : GetComponentInChildren<SpriteRenderer>();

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
            if (_bodyOverrideUntil >= 0f && Time.time >= _bodyOverrideUntil)
            {
                _bodyOverrideUntil = -1f;
                PlayAnimation(CurrentState);
            }

            if (_visualOnlyFacingUntil >= 0f && Time.time >= _visualOnlyFacingUntil)
            {
                _visualOnlyFacingUntil = -1f;
                if (_presentedSkill == null && !IsSkillAttackState(CurrentState))
                    _isSkillFacingLocked = false;
            }

            Vector2 visualVelocity = GetVisualVelocity();
            if (_movementInput.sqrMagnitude > movementThreshold * movementThreshold)
                visualVelocity = _movementInput;

            IsMoving = visualVelocity.sqrMagnitude > movementThreshold * movementThreshold;
            ApplyAimFacing();
            UpdateFacing(visualVelocity);
            if (_skillAim != Vector2.zero)
                _skillVisualController?.SetAim(_skillAim);
            else
                _skillVisualController?.SetFacing(IsFacingLeft);
            _lastPosition = transform.position;
        }

        /// <summary>
        /// Compatibility entry point for local previews. Network gameplay uses
        /// ApplyNetworkState and the authoritative PlayerMovement simulation.
        /// </summary>
        public bool TryPlaySkillAttack(bool whileMoving)
        {
            return TryPlaySkillAttack(whileMoving, null);
        }

        /// <summary>
        /// Predicted presentation of a cast. All four hero skills reuse the existing cast animations
        /// (HeroSkillAttackStand/Move); each skill brings its own VFX through its SkillDefinition.
        /// </summary>
        public bool TryPlaySkillAttack(bool whileMoving, SkillDefinition skill)
        {
            PlayerAnimationStateId state = whileMoving
                ? PlayerAnimationStateId.HeroSkillAttackMove
                : PlayerAnimationStateId.HeroSkillAttackStand;
            ApplyNetworkState(state);
            BeginSkillPresentation(skill);
            return true;
        }

        /// <summary>Aim of the skill being presented; zero when the skill is not aimed.</summary>
        public void SetSkillAim(Vector2 aim)
        {
            _skillAim = aim;
            ApplyAimFacing();
            // Apply now (not only in LateUpdate) so a projectile launched this frame uses the new aim.
            if (aim != Vector2.zero)
                _skillVisualController?.SetAim(aim);
        }

        public void SetSkillAttackHeld(bool isHeld)
        {
            IsSkillAttackHeld = isHeld;
        }

        public void SetMovementInput(Vector2 movementInput)
        {
            _movementInput = movementInput;
        }

        public bool TryPlayDeath()
        {
            ApplyNetworkState(PlayerAnimationStateId.Death);
            return IsDead;
        }

        public bool TryRevive()
        {
            if (!IsDead)
                return false;

            ApplyNetworkState(PlayerAnimationStateId.Idle);
            return true;
        }

        public void SetStateAuthority(bool isStateAuthority)
        {
            _isStateAuthority = isStateAuthority;
        }

        public void ApplyNetworkState(PlayerAnimationStateId stateId)
        {
            if (_stateMachine == null || !Enum.IsDefined(typeof(PlayerAnimationStateId), stateId))
                return;

            bool wasSkillAttack = IsSkillAttackState(CurrentState);
            bool isSkillAttack = IsSkillAttackState(stateId);
            if (!wasSkillAttack && isSkillAttack)
                LockFacingForSkill();

            if (CurrentState != stateId)
                _stateMachine.TryChangeState(stateId, true);
            IsSkillAttackHeld = isSkillAttack;

            if (wasSkillAttack && !isSkillAttack)
                EndSkillPresentation();
        }

        public void BeginSkillPresentation()
        {
            BeginSkillPresentation(null);
        }

        public void BeginSkillPresentation(SkillDefinition skill)
        {
            if (!IsSkillAttackState(CurrentState))
                return;

            _presentedSkill = skill;
            if (TryGetCastAnimation(skill, CurrentState, out _))
                PlayAnimation(CurrentState);

            LockFacingForSkill();
            if (skill != null)
                _skillVisualController?.Play(skill, IsFacingLeft);
            else
                _skillVisualController?.PlayConfiguredSkill(IsFacingLeft);
        }

        /// <summary>
        /// Plays a skill's VFX without changing the body animation. Used by the basic attack: Hero 1 has
        /// no basic-attack clip, so the body keeps its locomotion animation (temporary until art exists).
        /// </summary>
        public void PlaySkillVisualOnly(SkillDefinition skill)
        {
            if (skill == null)
                return;

            // Face the shot's direction (set through SetSkillAim) for as long as the cast lasts, even while running the other way.
            if (Mathf.Abs(_skillAim.x) > 0.01f)
            {
                _isSkillFacingLocked = true;
                ApplyAimFacing();
                _visualOnlyFacingUntil = Time.time + Mathf.Max(0.2f, skill.CastDuration);
            }

            // A basic attack with its own Cast Animation (e.g. a shoot clip) plays it once on the body.
            if (animator != null && TryGetCastAnimation(skill, PlayerAnimationStateId.HeroSkillAttackStand, out int hash))
            {
                animator.CrossFadeInFixedTime(hash, 0.05f, 0, 0f);
                _playedStateHash = hash;
                _bodyOverrideUntil = Time.time + Mathf.Max(0.2f, skill.CastDuration);
            }

            _skillVisualController?.Play(skill, IsFacingLeft);
        }

        public void EndSkillPresentation()
        {
            _presentedSkill = null;
            IsSkillAttackHeld = false;
            _isSkillFacingLocked = false;
            _skillVisualController?.StopSkillVisual();
        }

        public void PlayAnimation(PlayerAnimationStateId stateId)
        {
            if (animator == null)
                return;

            AnimationBinding binding = GetBinding(stateId);
            int stateHash = Animator.StringToHash($"Base Layer.{binding.animatorStateName}");
            if (IsSkillAttackState(stateId) && TryGetCastAnimation(_presentedSkill, stateId, out int castHash))
                stateHash = castHash;

            _bodyOverrideUntil = -1f;
            _playedStateHash = stateHash;
            animator.CrossFadeInFixedTime(stateHash, binding.crossFadeDuration, 0, 0f);
        }

        /// <summary>
        /// The skill's own cast state for <paramref name="stateId"/> (Move falls back to Stand) when the controller
        /// has it; false keeps the default binding.
        /// </summary>
        private bool TryGetCastAnimation(SkillDefinition skill, PlayerAnimationStateId stateId, out int hash)
        {
            hash = 0;
            if (skill == null || animator == null)
                return false;

            string stateName = stateId == PlayerAnimationStateId.HeroSkillAttackMove && skill.CastAnimationMove.Length > 0
                ? skill.CastAnimationMove
                : skill.CastAnimationStand;
            if (stateName.Length == 0)
                return false;

            hash = Animator.StringToHash($"Base Layer.{stateName}");
            return animator.HasState(0, hash);
        }

        private void OnDisable()
        {
            _skillVisualController?.StopSkillVisual();
        }

        private bool IsAnimationFinished(bool allowLoopCycle)
        {
            if (animator == null || _stateMachine == null)
                return false;

            AnimationBinding binding = GetBinding(CurrentState);
            if (binding.loops && !allowLoopCycle)
                return false;

            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            int expectedHash = _playedStateHash != 0
                ? _playedStateHash
                : Animator.StringToHash($"Base Layer.{binding.animatorStateName}");
            return info.fullPathHash == expectedHash && info.normalizedTime >= 1f;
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
                SetFlipX(_skillFacingFlipX);
                // Also bridges the frames between a predicted cast and the server's confirmation.
                if (_lockFacesAim)
                    _combatFacingUntil = Time.time + combatFacingHoldSeconds;
                return;
            }

            // A body on the ground does not turn with the joystick; a revive starts with no hold.
            if (IsDead)
            {
                _combatFacingUntil = -1f;
                return;
            }

            if (Time.time < _combatFacingUntil
                || Mathf.Abs(velocity.x) <= movementThreshold
                || Mathf.Abs(velocity.x) < velocity.magnitude * turnMinHorizontalShare)
                return;

            bool movingLeft = velocity.x < 0f;
            SetFlipX(movingLeft ? flipXWhenMovingLeft : !flipXWhenMovingLeft);
        }

        private void SetFlipX(bool flipX)
        {
            if (spriteRenderer.flipX == flipX)
                return;

            spriteRenderer.flipX = flipX;
        }

        private void LockFacingForSkill()
        {
            _skillFacingFlipX = spriteRenderer != null && spriteRenderer.flipX;
            _isSkillFacingLocked = true;
            _lockFacesAim = false;
            ApplyAimFacing();
        }

        /// <summary>While an aimed skill is active the body faces the aim side.</summary>
        private void ApplyAimFacing()
        {
            if (!_isSkillFacingLocked || Mathf.Abs(_skillAim.x) <= 0.01f)
                return;

            _lockFacesAim = true;
            // An aim close to straight up/down keeps the side, so a sweep or a shaky drag there does not flip the body.
            if (Mathf.Abs(_skillAim.x) < _skillAim.magnitude * turnMinHorizontalShare)
                return;

            bool aimLeft = _skillAim.x < 0f;
            _skillFacingFlipX = aimLeft ? flipXWhenMovingLeft : !flipXWhenMovingLeft;
        }

        private Vector2 GetVisualVelocity()
        {
            float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector2 transformVelocity = (transform.position - _lastPosition) / deltaTime;
            if (body != null && !body.isKinematic && body.velocity.sqrMagnitude > 0.0001f)
                return body.velocity;

            return transformVelocity;
        }

        private void BuildBindingLookup()
        {
            _bindingLookup.Clear();
            AnimationBinding[] bindings = stateBindings != null && stateBindings.Length > 0
                ? stateBindings
                : CreateDefaultBindings();

            foreach (AnimationBinding binding in bindings)
            {
                if (binding != null && !string.IsNullOrWhiteSpace(binding.animatorStateName))
                    _bindingLookup[binding.state] = binding;
            }
        }

        private AnimationBinding GetBinding(PlayerAnimationStateId stateId)
        {
            if (_bindingLookup.TryGetValue(stateId, out AnimationBinding binding))
                return binding;

            return new AnimationBinding
            {
                state = stateId,
                animatorStateName = stateId.ToString(),
                crossFadeDuration = 0.08f,
                loops = stateId == PlayerAnimationStateId.Idle || stateId == PlayerAnimationStateId.Run
            };
        }

        private static bool IsSkillAttackState(PlayerAnimationStateId stateId)
        {
            return stateId == PlayerAnimationStateId.HeroSkillAttackStand
                || stateId == PlayerAnimationStateId.HeroSkillAttackMove;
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
