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

        public override void Spawned()
        {
            rb = GetComponent<Rigidbody2D>();
            if (!HasStateAuthority)
                rb.isKinematic = true;
            var sprite = GetComponent<SpriteRenderer>();
            if (sprite != null)
                sprite.color = HasStateAuthority ? Color.green : Color.red;
            if (HasStateAuthority)
                FollowWithCamera();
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
        }
    }
}
