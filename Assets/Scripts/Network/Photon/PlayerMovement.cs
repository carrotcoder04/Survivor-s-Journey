using Fusion;
using Gameplay;
using UnityEngine;

namespace Network.Photon
{
    [RequireComponent(typeof(NetworkTransform), typeof(Rigidbody2D))]
    public class PlayerMovement : NetworkBehaviour
    {
        [SerializeField] private float moveSpeed = 5f;

        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private PlayerAnimationController animationController;

        [OnChangedRender(nameof(OnNetworkAnimationStateChanged))]
        [Networked] private int _networkAnimationState { get; set; }

        private PlayerAnimationStateId _publishedAnimationState;

        public override void Spawned()
        {
            rb = GetComponent<Rigidbody2D>();
            if (animationController == null)
                animationController = GetComponent<PlayerAnimationController>();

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
            var sprite = GetComponent<SpriteRenderer>();
            if (sprite != null)
                sprite.color = HasStateAuthority ? Color.green : Color.red;
            if (HasStateAuthority)
                FollowWithCamera();
        }

        private void Update()
        {
            if (!HasStateAuthority || animationController == null)
                return;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                bool whileMoving = rb != null && rb.velocity.sqrMagnitude > 0.01f;
                animationController.TryPlaySkillAttack(whileMoving);
            }
        }

        private void FollowWithCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;

            var follow = cam.GetComponent<CameraFollow>();
            if (follow == null)
                follow = cam.gameObject.AddComponent<CameraFollow>();

            follow.SetTarget(transform);
        }
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            Vector2 input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            rb.velocity = input.normalized * moveSpeed;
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
    }
}
