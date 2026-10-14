using System;
using System.Collections.Generic;

namespace Gameplay
{
    public enum PlayerAnimationStateId
    {
        Idle,
        Run,
        HeroSkillAttackStand,
        HeroSkillAttackMove,
        Death
    }

    public interface IPlayerAnimationContext
    {
        bool IsMoving { get; }
        bool IsSkillAttackHeld { get; }
        bool IsSkillAttackDurationElapsed { get; }
        bool IsCurrentAnimationFinished { get; }
        bool IsCurrentAnimationCycleFinished { get; }
        void PlayAnimation(PlayerAnimationStateId stateId);
    }

    /// <summary>
    /// Base class for every player animation state.
    /// Add a new state by deriving from this class and registering it in the controller.
    /// </summary>
    public abstract class PlayerAnimationState
    {
        public abstract PlayerAnimationStateId Id { get; }

        public virtual bool IsTerminal => false;

        public virtual bool CanExit(IPlayerAnimationContext context)
        {
            return true;
        }

        public virtual void OnEnter(IPlayerAnimationContext context)
        {
        }

        public virtual void OnUpdate(IPlayerAnimationContext context, PlayerAnimationStateMachine stateMachine)
        {
        }

        public virtual void OnExit(IPlayerAnimationContext context)
        {
        }
    }

    public sealed class PlayerAnimationStateMachine
    {
        private readonly IPlayerAnimationContext _context;
        private readonly Dictionary<PlayerAnimationStateId, PlayerAnimationState> _states = new();

        public PlayerAnimationState CurrentState { get; private set; }
        public PlayerAnimationStateId CurrentStateId => CurrentState != null
            ? CurrentState.Id
            : PlayerAnimationStateId.Idle;

        public bool IsDead => CurrentState != null && CurrentState.Id == PlayerAnimationStateId.Death;

        public PlayerAnimationStateMachine(IPlayerAnimationContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public void RegisterState(PlayerAnimationState state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            _states[state.Id] = state;
        }

        public bool TryChangeState(PlayerAnimationStateId nextStateId, bool force = false)
        {
            if (!_states.TryGetValue(nextStateId, out var nextState))
                return false;

            if (!force && CurrentState != null)
            {
                if (CurrentState.IsTerminal || !CurrentState.CanExit(_context))
                    return false;
            }

            if (!force && CurrentState == nextState)
                return false;

            CurrentState?.OnExit(_context);
            CurrentState = nextState;
            CurrentState.OnEnter(_context);
            return true;
        }

        public void Tick()
        {
            CurrentState?.OnUpdate(_context, this);
        }
    }

    public abstract class PlayerLocomotionAnimationState : PlayerAnimationState
    {
        public override void OnUpdate(IPlayerAnimationContext context, PlayerAnimationStateMachine stateMachine)
        {
            var nextState = context.IsMoving
                ? PlayerAnimationStateId.Run
                : PlayerAnimationStateId.Idle;

            if (nextState != Id)
                stateMachine.TryChangeState(nextState);
        }
    }

    public sealed class PlayerIdleAnimationState : PlayerLocomotionAnimationState
    {
        public override PlayerAnimationStateId Id => PlayerAnimationStateId.Idle;

        public override void OnEnter(IPlayerAnimationContext context)
        {
            context.PlayAnimation(Id);
        }
    }

    public sealed class PlayerRunAnimationState : PlayerLocomotionAnimationState
    {
        public override PlayerAnimationStateId Id => PlayerAnimationStateId.Run;

        public override void OnEnter(IPlayerAnimationContext context)
        {
            context.PlayAnimation(Id);
        }
    }

    public abstract class PlayerSkillAttackAnimationState : PlayerAnimationState
    {
        public override bool CanExit(IPlayerAnimationContext context)
        {
            return context.IsCurrentAnimationCycleFinished;
        }

        public override void OnEnter(IPlayerAnimationContext context)
        {
            context.PlayAnimation(Id);
        }

        public override void OnUpdate(IPlayerAnimationContext context, PlayerAnimationStateMachine stateMachine)
        {
            // The Animator loops the skill clip while Space is held. The
            // controller owns the five-second timer; the state only exits.
            if (!context.IsSkillAttackHeld || context.IsSkillAttackDurationElapsed)
            {
                stateMachine.TryChangeState(context.IsMoving
                    ? PlayerAnimationStateId.Run
                    : PlayerAnimationStateId.Idle, true);
                return;
            }

            var nextSkillState = context.IsMoving
                ? PlayerAnimationStateId.HeroSkillAttackMove
                : PlayerAnimationStateId.HeroSkillAttackStand;

            if (nextSkillState != Id)
            {
                stateMachine.TryChangeState(nextSkillState, true);
                return;
            }

            // The Animator keeps looping the skill clip until the key is
            // released or the five-second hold limit is reached.
        }
    }

    public sealed class PlayerSkillAttackStandAnimationState : PlayerSkillAttackAnimationState
    {
        public override PlayerAnimationStateId Id => PlayerAnimationStateId.HeroSkillAttackStand;
    }

    public sealed class PlayerSkillAttackMoveAnimationState : PlayerSkillAttackAnimationState
    {
        public override PlayerAnimationStateId Id => PlayerAnimationStateId.HeroSkillAttackMove;
    }

    public sealed class PlayerDeathAnimationState : PlayerAnimationState
    {
        public override PlayerAnimationStateId Id => PlayerAnimationStateId.Death;
        public override bool IsTerminal => true;

        public override void OnEnter(IPlayerAnimationContext context)
        {
            context.PlayAnimation(Id);
        }
    }
}
