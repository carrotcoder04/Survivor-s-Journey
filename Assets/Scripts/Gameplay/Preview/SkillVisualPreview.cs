using Gameplay.Data;
using Network.Photon;
using UnityEngine;

namespace Gameplay.Preview
{
    public sealed class SkillVisualPreview : MonoBehaviour
    {
        private static readonly KeyCode[][] SlotKeys =
        {
            new[] { KeyCode.J },
            new[] { KeyCode.Alpha1 },
            new[] { KeyCode.Q, KeyCode.Alpha2 },
            new[] { KeyCode.E, KeyCode.Alpha3 },
            new[] { KeyCode.R, KeyCode.Alpha4 }
        };

        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private HeroDefinition hero;
        [SerializeField, Min(0f)] private float moveSpeed = 3f;
        [SerializeField, Range(0f, 1f)] private float skillMoveSpeedMultiplier = 0.5f;

        [Header("Training dummies")]
        [Tooltip("Empty = Dummy from the Clone Resources (prefabs/avatar/Dummy).")]
        [SerializeField] private GameObject dummyPrefab;
        [SerializeField, Min(0)] private int dummyColumns = 10;
        [SerializeField, Min(0)] private int dummyRows = 2;
        [Tooltip("Bottom row center, from the player's start position (columns are centered on it).")]
        [SerializeField] private Vector2 dummyGridOffset = new Vector2(0f, 0.5f);
        [SerializeField] private Vector2 dummySpacing = new Vector2(0.5f, 0.5f);
        [Tooltip("Body size added to every hit test.")]
        [SerializeField, Min(0f)] private float dummyHitRadius = 0.08f;
        [SerializeField, Min(0.1f)] private float damagePopupSize = 1f;
        [Tooltip("Stands in for the Attack stat on Attack Power skills (basic attack).")]
        [SerializeField, Min(0f)] private float previewAttackPower = 100f;

        private const string DefaultDummyPath = "prefabs/avatar/Dummy";

        private Transform _player;
        private PreviewSkillHits _hits;
        private float _nextChannelTick;
        private PlayerAnimationController _animation;
        private SkillVisualController _visuals;
        private Transform _skillPosition;
        private Camera _camera;

        private int _activeSlot = -1;
        private float _activeUntil;
        private int _aimingSlot = -1;
        private int _cancelledSlot = -1;
        private Vector2 _dashVelocity;
        private float _dashUntil;

        private void Start()
        {
            _camera = Camera.main;
            if (playerPrefab == null || hero == null)
            {
                Debug.LogError("[SkillPreview] Assign Player Prefab and Hero.", this);
                enabled = false;
                return;
            }

            GameObject instance = Instantiate(playerPrefab, transform.position, Quaternion.identity);
            _player = instance.transform;
            var controller = instance.GetComponentInChildren<PlayerController>(true);
            _animation = controller != null ? controller.Animation : instance.GetComponentInChildren<PlayerAnimationController>(true);
            _visuals = controller != null ? controller.SkillVisuals : instance.GetComponentInChildren<SkillVisualController>(true);
            _skillPosition = controller != null ? controller.SkillPosition : null;

            _hits = gameObject.AddComponent<PreviewSkillHits>();
            _hits.Setup(_player, _skillPosition, _visuals, previewAttackPower);
            SpawnDummies();
        }

        private void SpawnDummies()
        {
            GameObject prefab = dummyPrefab != null ? dummyPrefab : UnityEngine.Resources.Load<GameObject>(DefaultDummyPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[SkillPreview] Dummy prefab not found ({DefaultDummyPath}).", this);
                return;
            }

            // Grid like the reference video: rows stacked above the player, columns centered on it.
            Vector2 origin = (Vector2)transform.position + dummyGridOffset;
            for (int row = 0; row < dummyRows; row++)
            {
                for (int column = 0; column < dummyColumns; column++)
                {
                    Vector2 position = origin + new Vector2(
                        (column - (dummyColumns - 1) * 0.5f) * dummySpacing.x,
                        row * dummySpacing.y);
                    GameObject dummy = Instantiate(prefab, position, Quaternion.identity);
                    dummy.name = $"{prefab.name}_{row + 1}_{column + 1}";
                    dummy.AddComponent<PreviewDummy>().Setup(dummyHitRadius, damagePopupSize);
                }
            }
        }

        private void Update()
        {
            if (_animation == null || _visuals == null)
                return;

            Vector2 move = Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
            bool slowed = _activeSlot >= 0 || _aimingSlot >= 0;
            // Dash skill: the body moves along the aim instead of following input (PlayerMovement on the server).
            Vector2 velocity = Time.time < _dashUntil ? _dashVelocity : move * moveSpeed * (slowed ? skillMoveSpeedMultiplier : 1f);
            _player.position += (Vector3)(velocity * Time.deltaTime);
            _animation.SetMovementInput(move);

            if (_cancelledSlot >= 0 && !IsHeld(_cancelledSlot))
                _cancelledSlot = -1;

            Vector2 aim = GetMouseAim();
            UpdateAiming(aim, move);
            UpdateActiveSkill(aim);
            if (_activeSlot < 0 && _aimingSlot < 0)
                TryStartSkill(aim, move);

            if (_activeSlot < 0 && _aimingSlot < 0)
                _animation.ApplyNetworkState(move.sqrMagnitude > 0.01f ? PlayerAnimationStateId.Run : PlayerAnimationStateId.Idle);

            if (_camera != null)
                _camera.transform.position = new Vector3(_player.position.x, _player.position.y, _camera.transform.position.z);
        }

        private void TryStartSkill(Vector2 aim, Vector2 move)
        {
            for (int slot = SlotKeys.Length - 1; slot >= 0; slot--)
            {
                SkillDefinition skill = hero.GetSkillForSlot(slot);
                if (skill == null || slot == _cancelledSlot || !IsHeld(slot))
                    continue;

                if (skill.ReleaseToCast)
                    _aimingSlot = slot;
                else
                    Cast(slot, skill, aim, move);
                return;
            }
        }

        private void UpdateAiming(Vector2 aim, Vector2 move)
        {
            if (_aimingSlot < 0)
                return;

            SkillDefinition skill = hero.GetSkillForSlot(_aimingSlot);
            if (Input.GetMouseButtonDown(1))
            {
                // Cancel: drop the aim without casting; the key must be released before it aims again.
                _visuals.HideAimIndicator();
                _animation.SetSkillAim(Vector2.zero);
                _cancelledSlot = _aimingSlot;
                _aimingSlot = -1;
                return;
            }

            if (IsHeld(_aimingSlot))
            {
                // Same attack pose as holding a channeled skill; the body faces the aim.
                _animation.SetSkillAim(aim);
                _animation.ApplyNetworkState(move.sqrMagnitude > 0.01f
                    ? PlayerAnimationStateId.HeroSkillAttackMove
                    : PlayerAnimationStateId.HeroSkillAttackStand);
                _visuals.ShowAimIndicator(skill, aim);
                _hits.ShowRange(skill, aim);
                return;
            }

            _visuals.HideAimIndicator();
            int slot = _aimingSlot;
            _aimingSlot = -1;
            Cast(slot, skill, aim, move);
        }

        private void Cast(int slot, SkillDefinition skill, Vector2 aim, Vector2 move)
        {
            if (skill.SummonPrefab != null)
                SpawnPreviewSummon(skill, aim);

            _hits.Cast(skill, aim);
            _nextChannelTick = Time.time + skill.ChannelTickInterval;

            if (!skill.PlaysCastAnimation)
            {
                _animation.PlaySkillVisualOnly(skill);
                return;
            }

            _activeSlot = slot;
            _activeUntil = skill.Channeled ? float.PositiveInfinity : Time.time + skill.CastDuration;
            _animation.SetSkillAim(skill.Aimable ? aim : Vector2.zero);
            _animation.TryPlaySkillAttack(move.sqrMagnitude > 0.01f, skill);

            if (skill.HitShape == SkillHitShape.Dash)
            {
                Vector2 direction = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;
                _dashVelocity = direction * (skill.DashDistance / skill.DashDuration);
                _dashUntil = Time.time + skill.DashDuration;
            }
        }

        /// <summary>
        /// Offline there is no server to spawn the summons, so local copies stand where CharacterSkillCaster puts them:
        /// (SkillDefinition.GetSummonPiecePose: a line across the aim or a curve around the caster), for Summon Duration.
        /// </summary>
        private void SpawnPreviewSummon(SkillDefinition skill, Vector2 aim)
        {
            Vector2 center = _hits.HitCenter(skill, aim);
            Vector2 pivot = _hits.SummonPivot(skill);
            int count = skill.GetSummonCount(1);
            for (int index = 0; index < count; index++)
            {
                skill.GetSummonPiecePose(pivot, center, aim, index, count, out Vector2 spot, out float angle);
                GameObject summon = Instantiate(skill.SummonPrefab.gameObject, spot, Quaternion.Euler(0f, 0f, angle));
                if (skill.SummonDuration > 0f)
                    Destroy(summon, skill.SummonDuration);
            }
        }

        private void UpdateActiveSkill(Vector2 aim)
        {
            if (_activeSlot < 0)
                return;

            SkillDefinition skill = hero.GetSkillForSlot(_activeSlot);
            bool finished = skill.Channeled ? !IsHeld(_activeSlot) : Time.time >= _activeUntil;
            if (finished)
            {
                _activeSlot = -1;
                _animation.SetSkillAim(Vector2.zero);
                _animation.EndSkillPresentation();
                return;
            }

            if (skill.Aimable && skill.Channeled)
                _animation.SetSkillAim(aim);
            if (skill.Channeled)
                _hits.ShowRange(skill, aim);

            // The press was the first tick (Cast); then one plain hit every Channel Tick Interval, like the server.
            if (skill.Channeled && Time.time >= _nextChannelTick)
            {
                _hits.HitOnce(skill, aim);
                _nextChannelTick += skill.ChannelTickInterval;
            }
        }

        private Vector2 GetMouseAim()
        {
            if (_camera == null)
                return Vector2.zero;

            Vector3 playerScreen = _camera.WorldToScreenPoint(_player.position);
            Vector2 offset = (Vector2)Input.mousePosition - (Vector2)playerScreen;
            if (offset.sqrMagnitude <= 1f)
                return Vector2.zero;

            // Ground-target skills aim a spot: the mouse distance in world units / Target Range.
            SkillDefinition skill = _aimingSlot >= 0 ? hero.GetSkillForSlot(_aimingSlot) : null;
            if (skill == null || !skill.IsGroundTargeted)
                return offset.normalized;

            Vector3 mouseWorld = _camera.ScreenToWorldPoint(new Vector3(Input.mousePosition.x, Input.mousePosition.y, playerScreen.z));
            return Vector2.ClampMagnitude((Vector2)(mouseWorld - _player.position) / skill.TargetRange, 1f);
        }

        private static bool IsHeld(int slot)
        {
            foreach (KeyCode key in SlotKeys[slot])
            {
                if (Input.GetKey(key))
                    return true;
            }

            return false;
        }
    }
}
