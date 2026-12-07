using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.Home
{
    /// <summary>
    /// Nhân vật của người chơi trên map Home (chỉ chạy ở máy này, không qua Fusion).
    /// Di chuyển bằng WASD/phím mũi tên hoặc đi theo đường do <see cref="MoveTo"/> tìm; hình lấy từ phần Visuals
    /// của player prefab trong trận nên Animator có sẵn state Idle và Run.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomePlayer : MonoBehaviour
    {
        private const string IdleState = "Idle";
        private const string RunState = "Run";

        [SerializeField] private HomeWalkArea walkArea;
        [SerializeField, Min(0.1f)] private float moveSpeed = 1.6f;
        [SerializeField] private Transform visualsRoot;
        [SerializeField] private Text nameLabel;

        private readonly List<Vector2> _path = new List<Vector2>();
        private Animator _animator;
        private SpriteRenderer _spriteRenderer;
        private Action _onArrived;
        private bool _isRunning;
        private bool _hasAnimation;

        /// <summary>Tắt khi đang mở panel: không nhận phím, dừng đường đang đi.</summary>
        public bool InputEnabled { get; set; } = true;

        public Vector2 Position => transform.position;

        /// <summary>Đang chạy (để báo cho người khác ở sảnh).</summary>
        public bool IsRunning => _isRunning;

        /// <summary>Hình đang quay sang trái.</summary>
        public bool FacingLeft => _spriteRenderer != null && _spriteRenderer.flipX;

        /// <summary>Gắn hình nhân vật (bản sao Visuals của player prefab theo hệ).</summary>
        public void SetVisuals(GameObject visualsPrefab, string characterName)
        {
            if (visualsRoot == null)
                visualsRoot = transform;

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
            if (nameLabel != null)
                nameLabel.text = characterName ?? string.Empty;
            _isRunning = true;
            SetRunning(false);
        }

        public void Teleport(Vector2 position)
        {
            Stop();
            transform.position = position;
        }

        /// <summary>Đi tới <paramref name="target"/> (vòng qua tường), tới nơi thì gọi <paramref name="onArrived"/>.</summary>
        public bool MoveTo(Vector2 target, Action onArrived = null)
        {
            _onArrived = null;
            if (walkArea != null && !walkArea.FindPath(Position, target, _path))
                return false;

            if (walkArea == null)
            {
                _path.Clear();
                _path.Add(target);
            }

            _onArrived = onArrived;
            return true;
        }

        public void Stop()
        {
            _path.Clear();
            _onArrived = null;
            SetRunning(false);
        }

        private void Update()
        {
            if (!InputEnabled)
            {
                if (_path.Count > 0 || _isRunning)
                    Stop();
                return;
            }

            Vector2 input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (input.sqrMagnitude > 0.01f)
            {
                // Bấm phím thì bỏ đường đang đi theo chạm.
                _path.Clear();
                _onArrived = null;
                Step(input.normalized * (moveSpeed * Time.deltaTime));
                return;
            }

            if (_path.Count == 0)
            {
                SetRunning(false);
                return;
            }

            Vector2 position = Position;
            Vector2 toNext = _path[0] - position;
            float step = moveSpeed * Time.deltaTime;
            if (toNext.magnitude <= step)
            {
                transform.position = _path[0];
                Face(toNext.x);
                _path.RemoveAt(0);
                if (_path.Count == 0)
                {
                    SetRunning(false);
                    var arrived = _onArrived;
                    _onArrived = null;
                    arrived?.Invoke();
                }

                return;
            }

            transform.position = position + toNext.normalized * step;
            Face(toNext.x);
            SetRunning(true);
        }

        private void Step(Vector2 delta)
        {
            Vector2 from = Position;
            Vector2 to = walkArea != null ? walkArea.Move(from, delta) : from + delta;
            transform.position = to;
            Face(delta.x);
            SetRunning((to - from).sqrMagnitude > 0f);
        }

        private void Face(float directionX)
        {
            if (_spriteRenderer != null && Mathf.Abs(directionX) > 0.001f)
                _spriteRenderer.flipX = directionX < 0f;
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
