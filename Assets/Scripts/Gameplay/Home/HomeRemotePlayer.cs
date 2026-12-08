using Network.Messages;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Home
{
    /// <summary>
    /// Nhân vật của người chơi khác trên map Home, đi theo vị trí server gửi (<see cref="HomeLobbySync"/>).
    /// Dựng bằng cách nhân bản nhân vật của mình (khung tên, sắp lớp theo y) rồi thay hình theo hệ của người đó;
    /// không nhận input. Giữa hai gói vị trí thì đi dần tới điểm mới cho mượt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeRemotePlayer : MonoBehaviour
    {
        private const string IdleState = "Idle";
        private const string RunState = "Run";
        private const float WalkSpeed = 1.6f;
        /// <summary>Lệch xa hơn thế này (mới vào, mạng giật) thì đặt thẳng tới nơi.</summary>
        private const float SnapDistance = 3f;
        private const float TapRadius = 0.4f;

        private Animator _animator;
        private SpriteRenderer _spriteRenderer;
        private Text _nameLabel;
        private bool _hasAnimation;
        private bool _isRunning = true;
        private Vector2 _target;
        private bool _moving;
        private bool _flipX;

        public LobbyPlayerInfo Info { get; private set; }

        public static HomeRemotePlayer Create(HomePlayer template, GameObject visualsPrefab, LobbyPlayerInfo info)
        {
            var go = Instantiate(template.gameObject, template.transform.parent);
            go.name = "RemotePlayer_" + info.Id;

            // Bỏ phần điều khiển, vật lý và hình hệ của mình; giữ khung tên, SortingGroup, HomeYSort.
            var local = go.GetComponent<HomePlayer>();
            local.enabled = false;
            DestroyImmediate(local);
            foreach (var collider in go.GetComponentsInChildren<Collider2D>(true))
                DestroyImmediate(collider);
            foreach (var body in go.GetComponentsInChildren<Rigidbody2D>(true))
                DestroyImmediate(body);
            foreach (var listener in go.GetComponentsInChildren<AudioListener>(true))
                DestroyImmediate(listener);
            // Only my own character shows the HP/MP bar in the lobby; others show just their name.
            Transform headBar = go.transform.Find("HeadBar");
            if (headBar != null)
                DestroyImmediate(headBar.gameObject);

            Transform visualsRoot = go.transform;
            foreach (var child in go.GetComponentsInChildren<Transform>(true))
            {
                if (child == go.transform || child.name != "Visuals")
                    continue;
                visualsRoot = child.parent;
                DestroyImmediate(child.gameObject);
                break;
            }

            var remote = go.AddComponent<HomeRemotePlayer>();
            remote.Setup(visualsPrefab, visualsRoot, info);
            return remote;
        }

        private void Setup(GameObject visualsPrefab, Transform visualsRoot, LobbyPlayerInfo info)
        {
            if (visualsPrefab != null)
            {
                var visuals = Instantiate(visualsPrefab, visualsRoot, false);
                visuals.name = "Visuals";
                visuals.transform.localPosition = Vector3.zero;
                _animator = visuals.GetComponentInChildren<Animator>();
                _spriteRenderer = _animator != null
                    ? _animator.GetComponent<SpriteRenderer>()
                    : visuals.GetComponentInChildren<SpriteRenderer>();
            }

            _hasAnimation = _animator != null && _animator.runtimeAnimatorController != null;
            _nameLabel = GetComponentInChildren<Text>(true);
            SetRunning(false);
            Apply(info, true);
        }

        /// <summary>Thông tin đầy đủ (mới vào kênh, hoặc danh sách lúc vào sảnh).</summary>
        public void Apply(LobbyPlayerInfo info, bool snap = false)
        {
            Info = info;
            if (_nameLabel != null)
                _nameLabel.text = info.Name ?? string.Empty;
            SetTarget(new Vector2(info.X, info.Y), info.Moving, info.FlipX, snap);
        }

        public void Apply(LobbyPlayerMove move)
        {
            if (Info != null)
            {
                Info.X = move.X;
                Info.Y = move.Y;
                Info.Moving = move.Moving;
                Info.FlipX = move.FlipX;
            }

            SetTarget(new Vector2(move.X, move.Y), move.Moving, move.FlipX, false);
        }

        /// <summary>Điểm chạm/click có trúng người này không.</summary>
        public bool HitTest(Vector2 worldPoint)
        {
            if (_spriteRenderer != null)
            {
                Bounds bounds = _spriteRenderer.bounds;
                bounds.Expand(new Vector3(0.1f, 0.1f, 0f));
                if (bounds.Contains(new Vector3(worldPoint.x, worldPoint.y, bounds.center.z)))
                    return true;
            }

            return ((Vector2)transform.position - worldPoint).sqrMagnitude <= TapRadius * TapRadius;
        }

        private void SetTarget(Vector2 target, bool moving, bool flipX, bool snap)
        {
            _target = target;
            _moving = moving;
            _flipX = flipX;
            if (snap || ((Vector2)transform.position - target).sqrMagnitude > SnapDistance * SnapDistance)
                transform.position = new Vector3(target.x, target.y, transform.position.z);
            if (_spriteRenderer != null)
                _spriteRenderer.flipX = flipX;
        }

        private void Update()
        {
            Vector2 position = transform.position;
            float distance = Vector2.Distance(position, _target);
            if (distance > 0.001f)
            {
                // Bị bỏ lại xa thì đi nhanh hơn để bắt kịp.
                float speed = Mathf.Max(WalkSpeed, distance * 5f);
                Vector2 next = Vector2.MoveTowards(position, _target, speed * Time.deltaTime);
                transform.position = new Vector3(next.x, next.y, transform.position.z);
            }

            SetRunning(_moving || distance > 0.03f);
        }

        private void SetRunning(bool running)
        {
            if (_isRunning == running)
                return;

            _isRunning = running;
            if (!_hasAnimation)
                return;

            string state = running ? RunState : IdleState;
            if (_animator.HasState(0, Animator.StringToHash(state)))
                _animator.CrossFade(state, 0.08f);
        }
    }
}
