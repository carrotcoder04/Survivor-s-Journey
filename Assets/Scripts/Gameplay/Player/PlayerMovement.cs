using Fusion;
using Gameplay;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Runs authoritative movement, drives the combat tick, and publishes the animation state.
    /// Presentation is applied from the networked state in Render.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerMovement : NetworkPlayerController
    {
        private const float MovingSqrThreshold = 0.01f;
        private const float CollisionSkin = 0.01f;
        private const int MaxSlideIterations = 2;
        // About 40 ms to catch up with the networked aim.
        private const float AimEaseSharpness = 25f;

        [SerializeField] private float moveSpeed = 5f;
        [SerializeField, Range(0f, 1f)] private float skillMoveSpeedMultiplier = 0.5f;
        [Tooltip("Static colliders on these layers block movement. Other networked actors never block.")]
        [SerializeField] private LayerMask obstacleLayers = ~0;

        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private PlayerAnimationController animationController;
        [SerializeField] private CharacterStats characterStats;
        [SerializeField] private CharacterVitals characterVitals;
        [SerializeField] private PlayerCombat combat;
        [SerializeField] private PlayerController playerController;

        [Networked, OnChangedRender(nameof(OnNetworkAnimationStateChanged))]
        private int _networkAnimationState { get; set; }

        /// <summary>Dash skill in progress: the body moves at DashVelocity instead of following input.</summary>
        [Networked]
        private TickTimer _dashTimer { get; set; }

        [Networked]
        private Vector2 _dashVelocity { get; set; }

        public bool IsDashing => Object != null && Object.IsValid && _dashTimer.IsRunning && !_dashTimer.Expired(Runner);

        private readonly RaycastHit2D[] _castHits = new RaycastHit2D[8];
        private ContactFilter2D _obstacleFilter;
        private PlayerAnimationStateId _publishedAnimationState;
        private int _renderedCastSequence;
        private bool _renderedSkillActive;
        private Vector2 _moveVelocity;
        private bool _presentingPrediction;
        private bool _isServerProcess;
        private CharacterStatus _status;
        private PlayerPotions _potions;
        private Vector2 _shownAim;
        private bool _showingAim;
        private Vector2 _sweepAim;
        private bool _sweeping;

        private void Awake()
        {
            CacheReferences();
        }

        public override void Spawned()
        {
            CacheReferences();
            _isServerProcess = DedicatedServerLaunchOptions.IsDedicatedServerProcess;
            _obstacleFilter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = obstacleLayers
            };

            if (animationController == null || rb == null)
            {
                Debug.LogError("[PlayerMovement] Required movement or animation references are missing.", this);
                return;
            }

            animationController.SetStateAuthority(HasStateAuthority);
            // Movement is integrated per Fusion tick (see FixedUpdateNetwork). A dynamic body would be
            // moved by Unity's own FixedUpdate between ticks, so prediction and server corrections
            // would fight each other and the local player would jitter. Collisions are resolved by
            // casting the kinematic body inside the tick instead.
            rb.isKinematic = true;
            rb.velocity = Vector2.zero;

            if (HasStateAuthority)
                _publishedAnimationState = animationController.CurrentState;

            _renderedCastSequence = combat != null ? combat.CastSequence : 0;
            ApplyNetworkAnimationState();

            if (Object.HasInputAuthority && !_isServerProcess)
                LocalPlayerCamera.Follow(transform.root);
        }

        public override void FixedUpdateNetwork()
        {
            if ((!HasStateAuthority && !Object.HasInputAuthority) || rb == null || Runner == null)
                return;

            bool hasInput = TryGetPlayerInput(out NetworkPlayerInput playerInput);
            bool gameplayAllowed = MatchDirector.IsGameplayRunning;
            Vector2 input = gameplayAllowed ? Vector2.ClampMagnitude(playerInput.Move, 1f) : Vector2.zero;
            _status ??= CharacterStatus.Find(this);
            if (_status != null && _status.IsStunned)
                input = Vector2.zero;

            if (animationController != null)
                animationController.SetMovementInput(input);

            combat?.SimulateTick(playerInput, hasInput, gameplayAllowed);
            _potions ??= Object.GetComponentInChildren<PlayerPotions>(true);
            _potions?.SimulateTick(playerInput, hasInput, gameplayAllowed);

            if (characterVitals != null && characterVitals.IsDead)
            {
                if (HasStateAuthority)
                    PublishAnimationState(PlayerAnimationStateId.Death);

                _moveVelocity = Vector2.zero;
                return;
            }

            if (IsDashing)
            {
                // A stun cuts the dash short; otherwise the dash replaces input movement (walls still block it).
                if (_status != null && _status.IsStunned)
                {
                    if (HasStateAuthority)
                        _dashTimer = TickTimer.None;
                }
                else
                {
                    _moveVelocity = _dashVelocity;
                    MoveWithCollisions(_dashVelocity * Runner.DeltaTime);
                    return;
                }
            }

            // Integrate inside the tick so resimulation reproduces the same position;
            // NetworkTransform then interpolates the result for rendering.
            _moveVelocity = input.normalized * GetCurrentMoveSpeed();
            Vector2 delta = _moveVelocity * Runner.DeltaTime;
            if (delta.sqrMagnitude > 0f)
                MoveWithCollisions(delta);

            if (HasStateAuthority)
                PublishAnimationState(ResolveLocomotionState(input));
        }

        /// <summary>
        /// Server: dashes <paramref name="distance"/> along <paramref name="direction"/> over <paramref name="duration"/>
        /// seconds. The predicting client runs the same movement once the dash state reaches it.
        /// </summary>
        public void ServerStartDash(Vector2 direction, float distance, float duration)
        {
            if (!HasStateAuthority || distance <= 0f || duration <= 0f)
                return;

            Vector2 axis = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            _dashVelocity = axis * (distance / duration);
            _dashTimer = TickTimer.CreateFromSeconds(Runner, duration);
        }

        /// <summary>
        /// Moves the kinematic body and slides along static obstacles. The server's result is
        /// authoritative; the predicting client runs the same code and is corrected by NetworkTransform.
        /// </summary>
        private void MoveWithCollisions(Vector2 delta)
        {
            // This component lives on a child ("Movement"); the body/root is what NetworkTransform syncs.
            Transform body = rb.transform;
            Vector2 position = body.position;
            rb.position = position;

            for (int iteration = 0; iteration < MaxSlideIterations && delta.sqrMagnitude > 0f; iteration++)
            {
                float distance = delta.magnitude;
                Vector2 direction = delta / distance;
                if (!TryFindBlockingHit(direction, distance + CollisionSkin, out RaycastHit2D hit))
                {
                    position += delta;
                    break;
                }

                float allowed = Mathf.Max(0f, hit.distance - CollisionSkin);
                position += direction * allowed;
                rb.position = position;

                Vector2 remaining = delta - direction * allowed;
                Vector2 tangent = new Vector2(-hit.normal.y, hit.normal.x);
                delta = tangent * Vector2.Dot(remaining, tangent);
            }

            rb.position = position;
            body.position = new Vector3(position.x, position.y, body.position.z);
        }

        private bool TryFindBlockingHit(Vector2 direction, float distance, out RaycastHit2D blockingHit)
        {
            blockingHit = default;
            int hitCount = rb.Cast(direction, _obstacleFilter, _castHits, distance);
            float closest = float.PositiveInfinity;
            for (int index = 0; index < hitCount; index++)
            {
                RaycastHit2D hit = _castHits[index];
                // Players and enemies are networked and never block movement (no client-decided pushes).
                if (hit.collider == null || hit.collider.GetComponentInParent<NetworkObject>() != null)
                    continue;

                // A surface we are moving away from (or already overlap and leave) never blocks, so a body pushed
                // into a wall can always walk back out.
                if (Vector2.Dot(hit.normal, direction) >= 0f)
                    continue;

                if (hit.distance < closest)
                {
                    closest = hit.distance;
                    blockingHit = hit;
                }
            }

            return closest < float.PositiveInfinity;
        }

        private float GetCurrentMoveSpeed()
        {
            float speed = characterStats != null
                ? CharacterStatRules.GetMoveSpeed(characterStats)
                : moveSpeed;
            if (_status != null)
                speed *= _status.MoveSpeedMultiplier;
            bool slowed = combat != null && (combat.IsCastAnimationActive || combat.IsAiming);
            return slowed ? speed * skillMoveSpeedMultiplier : speed;
        }

        private PlayerAnimationStateId ResolveLocomotionState(Vector2 input)
        {
            bool isMoving = input.sqrMagnitude > MovingSqrThreshold;
            // Aiming a release-to-cast skill uses the attack pose too, like holding a channeled skill.
            if (combat != null && (combat.IsCastAnimationActive || combat.IsAiming))
            {
                return isMoving
                    ? PlayerAnimationStateId.HeroSkillAttackMove
                    : PlayerAnimationStateId.HeroSkillAttackStand;
            }

            return isMoving ? PlayerAnimationStateId.Run : PlayerAnimationStateId.Idle;
        }

        public override void Render()
        {
            if (animationController == null || combat == null || _isServerProcess)
                return;

            animationController.SetStateAuthority(HasStateAuthority);

            bool isCastActive = combat.IsCastAnimationActive;
            if (isCastActive)
                combat.ClearPrediction(); // The server confirmed; stop predicting.

            bool isPredictingSkill = combat.IsPredictingCast;
            ApplyNetworkAnimationState();

            int castSequence = combat.CastSequence;
            bool newCast = castSequence != _renderedCastSequence;
            if (newCast)
            {
                // Casts without a cast animation (basic attack) only play their VFX.
                SkillDefinition lastCast = combat.LastCastSkill;
                if (lastCast != null && !lastCast.PlaysCastAnimation)
                {
                    // The body turns and the shot flies where the server aimed it.
                    animationController.SetSkillAim(combat.LastCastAim);
                    animationController.PlaySkillVisualOnly(lastCast);
                }
            }

            bool shouldPresentSkill = isCastActive || isPredictingSkill;
            bool isAiming = !shouldPresentSkill && combat.AimingSkill != null;
            SkillDefinition presentedSkill = isCastActive ? combat.ActiveSkill : combat.PredictedSkill;
            bool autoAimed = shouldPresentSkill && presentedSkill != null && presentedSkill.AutoAimRange > 0f;
            bool aimsBody = isAiming || autoAimed || (shouldPresentSkill && presentedSkill != null && presentedSkill.Aimable);
            // A confirmed cast faces the aim the server used; a channel keeps following the live aim.
            bool useCastAim = isCastActive && presentedSkill != null && !presentedSkill.Channeled;
            Vector2 skillAim = useCastAim ? combat.LastCastAim : combat.AimDirection;
            // A predicted auto-aim cast turns toward the enemy the server will pick, not the last hand aim.
            if (autoAimed && !isCastActive && combat.TryPredictAutoAim(presentedSkill, out Vector2 predictedAim))
                skillAim = predictedAim;
            // A channel (flamethrower) sweeps its emitter smoothly every frame; its world-space particles then trail
            // naturally. One-shot casts keep the exact cast aim so the shot leaves where the server fired it.
            bool sweeping = shouldPresentSkill && aimsBody && presentedSkill != null && presentedSkill.Channeled;
            if (sweeping)
                skillAim = EaseAim(ref _sweepAim, ref _sweeping, skillAim);
            else
                _sweeping = false;
            animationController.SetSkillAim(aimsBody ? skillAim : Vector2.zero);
            if (shouldPresentSkill && !_renderedSkillActive)
            {
                if (isCastActive)
                    animationController.BeginSkillPresentation(presentedSkill);
                else
                    animationController.TryPlaySkillAttack(IsBodyMoving(), presentedSkill);

                _presentingPrediction = !isCastActive;
            }
            else if (newCast && isCastActive)
            {
                // The predicted cast was confirmed: keep the running VFX instead of restarting it.
                // Otherwise this is a back-to-back authoritative cast and gets a fresh presentation.
                if (!_presentingPrediction)
                    animationController.BeginSkillPresentation(presentedSkill);

                _presentingPrediction = false;
            }
            else if (!shouldPresentSkill && _renderedSkillActive)
            {
                animationController.EndSkillPresentation();
                _presentingPrediction = false;
            }

            if (!shouldPresentSkill && Object.HasInputAuthority && (characterVitals == null || !characterVitals.IsDead))
            {
                // The local player enters the aim pose at once, before the server confirms aiming.
                if (isAiming)
                {
                    animationController.ApplyNetworkState(IsBodyMoving()
                        ? PlayerAnimationStateId.HeroSkillAttackMove
                        : PlayerAnimationStateId.HeroSkillAttackStand);
                }
                else
                {
                    animationController.ApplyNetworkState(IsBodyMoving()
                        ? PlayerAnimationStateId.Run
                        : PlayerAnimationStateId.Idle);
                }
            }

            UpdateAimIndicator();

            _renderedCastSequence = castSequence;
            _renderedSkillActive = shouldPresentSkill;
        }

        private void UpdateAimIndicator()
        {
            SkillVisualController visuals = playerController != null ? playerController.SkillVisuals : null;
            if (visuals == null)
                return;

            // Everyone sees the aim zone: the owner at once (predicted), teammates from the networked aiming slot and direction.
            SkillDefinition aimingSkill = combat.AimingSkill;
            if (aimingSkill != null)
            {
                Vector2 aim = EaseAim(ref _shownAim, ref _showingAim, combat.AimDirection);
                visuals.ShowAimIndicator(aimingSkill, aim, Mathf.Max(1, combat.GetSkillLevel(combat.AimingSlot)));
            }
            else
            {
                _showingAim = false;
                visuals.HideAimIndicator();
            }
        }

        /// <summary>
        /// The aim arrives once per network tick; this eases <paramref name="shown"/> toward <paramref name="target"/>
        /// every frame (snapping on the first frame) so turning looks continuous.
        /// </summary>
        private static Vector2 EaseAim(ref Vector2 shown, ref bool active, Vector2 target)
        {
            float follow = 1f - Mathf.Exp(-AimEaseSharpness * Time.deltaTime);
            shown = active
                ? Gameplay.Combat.AutoBattleRules.TurnToward(shown, target, Vector2.Angle(shown, target) * follow)
                : target;
            active = true;
            return shown;
        }

        private bool IsBodyMoving()
        {
            return _moveVelocity.sqrMagnitude > MovingSqrThreshold;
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

        private void ApplyNetworkAnimationState()
        {
            // While a cast is predicted locally the server still reports Run/Idle; applying that
            // would cancel the predicted skill animation and VFX mid-way.
            if (combat != null && combat.IsPredictingCast)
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
            if (combat == null)
                combat = hasController
                    ? playerController.GetComponentInChildren<PlayerCombat>(true)
                    : GetComponentInChildren<PlayerCombat>(true);
        }
    }
}
