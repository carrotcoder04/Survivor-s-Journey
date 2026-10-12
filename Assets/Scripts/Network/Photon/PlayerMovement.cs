using Fusion;
using Gameplay;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Runs authoritative movement, skill timing, and simulation state publication.
    /// Presentation is applied from the networked state in Render.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerMovement : NetworkPlayerController
    {
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField, Range(0f, 1f)] private float skillMoveSpeedMultiplier = 0.5f;

        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private PlayerAnimationController animationController;
        [SerializeField] private CharacterStats characterStats;
        [SerializeField] private CharacterVitals characterVitals;
        [SerializeField] private CharacterSkillCaster skillCaster;
        [SerializeField] private SpriteRenderer playerSprite;
        [SerializeField] private PlayerController playerController;

        [Networked, OnChangedRender(nameof(OnNetworkAnimationStateChanged))]
        private int _networkAnimationState { get; set; }

        [Networked, OnChangedRender(nameof(OnNetworkSkillStateChanged))]
        private NetworkBool _networkSkillActive { get; set; }

        [Networked]
        private TickTimer _skillCooldown { get; set; }

        [Networked]
        private TickTimer _skillDuration { get; set; }

        [Networked]
        private int _networkSkillSequence { get; set; }

        private const float MovingSqrThreshold = 0.01f;
        private const float PredictionWindowSeconds = 0.5f;

        private PlayerAnimationStateId _publishedAnimationState;
        private int _renderedSkillSequence = -1;
        private bool _renderedSkillActive;
        private float _localSkillPresentationUntil;
        private Vector2 _moveVelocity;
        private bool _presentingPrediction;

        private void Awake()
        {
            CacheReferences();
        }

        public override void Spawned()
        {
            CacheReferences();
            if (animationController == null || rb == null)
            {
                Debug.LogError("[PlayerMovement] Required movement or animation references are missing.", this);
                return;
            }

            animationController.SetStateAuthority(HasStateAuthority);
            // Movement is integrated per Fusion tick (see FixedUpdateNetwork). A dynamic body would be
            // moved by Unity's own FixedUpdate between ticks, so prediction and server corrections
            // would fight each other and the local player would jitter.
            rb.isKinematic = true;
            rb.velocity = Vector2.zero;

            if (HasStateAuthority)
                _publishedAnimationState = animationController.CurrentState;

            if (playerSprite != null)
                playerSprite.color = HasStateAuthority ? Color.green : Color.red;
            ApplyNetworkAnimationState();
        }

        public override void FixedUpdateNetwork()
        {
            if ((!HasStateAuthority && !Object.HasInputAuthority) || rb == null || Runner == null)
                return;

            TryGetPlayerInput(out NetworkPlayerInput playerInput);
            Vector2 input = Vector2.ClampMagnitude(playerInput.Move, 1f);

            if (animationController != null)
            {
                animationController.SetMovementInput(input);
                animationController.SetSkillAttackHeld(playerInput.SkillHeld);
            }

            if (characterVitals != null && characterVitals.IsDead)
            {
                if (HasStateAuthority)
                {
                    EndSkillSimulation();
                    PublishAnimationState(PlayerAnimationStateId.Death);
                }

                _moveVelocity = Vector2.zero;
                return;
            }

            if (HasStateAuthority)
                SimulateSkill(playerInput);

            // Integrate inside the tick so resimulation reproduces the same position;
            // NetworkTransform then interpolates the result for rendering.
            _moveVelocity = input.normalized * GetCurrentMoveSpeed();
            rb.transform.position += (Vector3)(_moveVelocity * Runner.DeltaTime);

            if (HasStateAuthority)
                PublishAnimationState(ResolveLocomotionState(input));

            if (Object.HasInputAuthority && Runner.IsForward && WantsToCast(playerInput))
                RequestLocalSkillPresentation();
        }

        private void SimulateSkill(NetworkPlayerInput playerInput)
        {
            if (_networkSkillActive
                && (!_skillDuration.IsRunning || _skillDuration.ExpiredOrNotRunning(Runner)))
            {
                EndSkillSimulation();
            }

            if (!_networkSkillActive
                && WantsToCast(playerInput)
                && _skillCooldown.ExpiredOrNotRunning(Runner)
                && skillCaster != null
                && skillCaster.SkillDefinition != null
                && skillCaster.TryCastAuthoritative(Random.value, out _))
            {
                BeginSkillSimulation();
            }
        }

        /// <summary>
        /// Holding the key is a level signal, so a press that lands in a dropped or late input tick is
        /// not lost, and holding keeps casting whenever the skill becomes ready again.
        /// </summary>
        private static bool WantsToCast(NetworkPlayerInput playerInput)
        {
            return playerInput.SkillPressed || playerInput.SkillHeld;
        }

        private float GetCurrentMoveSpeed()
        {
            float speed = characterStats != null
                ? CharacterStatRules.GetMoveSpeed(characterStats)
                : moveSpeed;
            return _networkSkillActive ? speed * skillMoveSpeedMultiplier : speed;
        }

        private PlayerAnimationStateId ResolveLocomotionState(Vector2 input)
        {
            bool isMoving = input.sqrMagnitude > MovingSqrThreshold;
            if (_networkSkillActive)
            {
                return isMoving
                    ? PlayerAnimationStateId.HeroSkillAttackMove
                    : PlayerAnimationStateId.HeroSkillAttackStand;
            }

            return isMoving ? PlayerAnimationStateId.Run : PlayerAnimationStateId.Idle;
        }

        public override void Render()
        {
            if (animationController == null || DedicatedServerLaunchOptions.IsDedicatedServerProcess)
                return;

            animationController.SetStateAuthority(HasStateAuthority);

            bool isSkillActive = _networkSkillActive;
            if (isSkillActive)
                _localSkillPresentationUntil = 0f; // The server confirmed; stop predicting.

            bool isPredictingSkill = IsPredictingSkill();
            ApplyNetworkAnimationState();

            bool shouldPresentSkill = isSkillActive || isPredictingSkill;
            bool newCast = isSkillActive && _renderedSkillSequence != _networkSkillSequence;

            if (shouldPresentSkill && !_renderedSkillActive)
            {
                if (isSkillActive)
                    animationController.BeginSkillPresentation();
                else
                    animationController.TryPlaySkillAttack(IsBodyMoving());

                _presentingPrediction = !isSkillActive;
                if (isSkillActive)
                    _renderedSkillSequence = _networkSkillSequence;
            }
            else if (newCast)
            {
                // The predicted cast was confirmed: keep the running VFX instead of restarting it.
                // Otherwise this is a back-to-back authoritative cast and gets a fresh presentation.
                if (!_presentingPrediction)
                    animationController.BeginSkillPresentation();

                _presentingPrediction = false;
                _renderedSkillSequence = _networkSkillSequence;
            }
            else if (!shouldPresentSkill && _renderedSkillActive)
            {
                animationController.EndSkillPresentation();
                _presentingPrediction = false;
            }

            if (!shouldPresentSkill && Object.HasInputAuthority)
            {
                animationController.ApplyNetworkState(IsBodyMoving()
                    ? PlayerAnimationStateId.Run
                    : PlayerAnimationStateId.Idle);
            }

            _renderedSkillActive = shouldPresentSkill;
        }

        private bool IsPredictingSkill()
        {
            return Object.HasInputAuthority
                && !_networkSkillActive
                && Time.time < _localSkillPresentationUntil;
        }

        private bool IsBodyMoving()
        {
            return _moveVelocity.sqrMagnitude > MovingSqrThreshold;
        }

        /// <summary>
        /// Starts a short predicted presentation only when the cast would pass the same checks the
        /// server runs, so a rejected cast (cooldown, mana, death) never plays and then gets cut off.
        /// </summary>
        private void RequestLocalSkillPresentation()
        {
            if (HasStateAuthority || _networkSkillActive || Time.time < _localSkillPresentationUntil)
                return;

            SkillDefinition skill = skillCaster != null ? skillCaster.SkillDefinition : null;
            if (skill == null
                || (characterVitals != null
                    && (characterVitals.IsDead || characterVitals.CurrentMana < skill.ManaCost))
                || !_skillCooldown.ExpiredOrNotRunning(Runner))
            {
                return;
            }

            // Covers the round trip until the authoritative state arrives; if the server rejects
            // the cast anyway the prediction ends quickly instead of running the full cast.
            _localSkillPresentationUntil = Time.time + Mathf.Min(skill.CastDuration, PredictionWindowSeconds);
        }

        private void BeginSkillSimulation()
        {
            _networkSkillActive = true;
            _networkSkillSequence++;
            _skillDuration = TickTimer.CreateFromSeconds(Runner, skillCaster.SkillDefinition.CastDuration);

            float cooldown = characterStats != null
                ? CharacterStatRules.GetCooldownDuration(characterStats, skillCaster.SkillDefinition.Cooldown)
                : skillCaster.SkillDefinition.Cooldown;
            _skillCooldown = cooldown > 0f
                ? TickTimer.CreateFromSeconds(Runner, cooldown)
                : TickTimer.None;
        }

        private void EndSkillSimulation()
        {
            _networkSkillActive = false;
            _skillDuration = TickTimer.None;
        }

        private void PublishAnimationState(PlayerAnimationStateId state)
        {
            if (_publishedAnimationState == state)
                return;

            _networkAnimationState = (int)state;
            _publishedAnimationState = state;
        }

        private void OnNetworkAnimationStateChanged()
        {
            ApplyNetworkAnimationState();
        }

        private void OnNetworkSkillStateChanged()
        {
            // Render consumes both networked skill state and sequence so that
            // VFX starts exactly once per authoritative cast.
        }

        private void ApplyNetworkAnimationState()
        {
            // While a cast is predicted locally the server still reports Run/Idle; applying that
            // would cancel the predicted skill animation and VFX mid-way.
            if (IsPredictingSkill())
                return;

            if (animationController == null
                || !System.Enum.IsDefined(typeof(PlayerAnimationStateId), _networkAnimationState))
            {
                return;
            }

            animationController.ApplyNetworkState((PlayerAnimationStateId)_networkAnimationState);
        }

        private void CacheReferences()
        {
            if (playerController == null)
                playerController = GetComponentInParent<PlayerController>();

            bool hasController = playerController != null;
            if (rb == null)
                rb = hasController ? playerController.Body : GetComponentInParent<Rigidbody2D>();
            if (animationController == null)
                animationController = hasController
                    ? playerController.Animation
                    : GetComponentInChildren<PlayerAnimationController>(true);
            if (characterStats == null)
                characterStats = hasController
                    ? playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            if (characterVitals == null)
                characterVitals = hasController
                    ? playerController.Vitals
                    : GetComponentInChildren<CharacterVitals>(true);
            if (skillCaster == null)
                skillCaster = hasController
                    ? playerController.SkillCaster
                    : GetComponentInChildren<CharacterSkillCaster>(true);
            if (playerSprite == null)
                playerSprite = hasController
                    ? playerController.SpriteRenderer
                    : GetComponentInChildren<SpriteRenderer>(true);
        }
    }
}
