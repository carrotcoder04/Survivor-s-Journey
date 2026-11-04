using System;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.Home
{
    /// <summary>
    /// Map Home: sinh nhân vật của người chơi, nhận chạm/click trên map (đi tới chỗ chạm, hoặc tới NPC rồi tương tác)
    /// và nút Tương tác (phím E/Space) khi đứng gần NPC. Mở tính năng nào là việc của <see cref="HomeController"/>
    /// qua <see cref="FeatureRequested"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeWorldController : MonoBehaviour
    {
        [SerializeField] private HomePlayer player;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private HomeNpc[] npcs = new HomeNpc[0];
        [SerializeField] private PlayerPrefabCatalog playerPrefabs;
        [SerializeField] private CameraFollow cameraFollow;
        [SerializeField] private Camera worldCamera;

        [Header("HUD")]
        [SerializeField] private Button interactButton;
        [SerializeField] private Text interactLabel;

        private HomeNpc _nearest;
        private bool _inputEnabled = true;

        public event Action<HomeFeature> FeatureRequested;

        /// <summary>Player prefabs by class (their "Visuals" are also used by UI previews).</summary>
        public PlayerPrefabCatalog PlayerPrefabs => playerPrefabs;

        public bool InputEnabled
        {
            get => _inputEnabled;
            set
            {
                _inputEnabled = value;
                if (player != null)
                    player.InputEnabled = value;
                RefreshNearest();
            }
        }

        private void Awake()
        {
            if (worldCamera == null)
                worldCamera = Camera.main;
            if (interactButton != null)
                interactButton.onClick.AddListener(InteractWithNearest);
        }

        private void OnDestroy()
        {
            if (interactButton != null)
                interactButton.onClick.RemoveListener(InteractWithNearest);
        }

        /// <summary>Gắn hình nhân vật theo hệ (Visuals của player prefab trong trận) và đặt ở điểm xuất hiện.</summary>
        public void SpawnPlayer(byte characterClass, string characterName)
        {
            var prefab = playerPrefabs != null ? playerPrefabs.Get(characterClass) : null;
            var visuals = prefab != null ? prefab.transform.Find("Visuals") : null;
            if (visuals == null)
                Debug.LogWarning("[HomeWorld] Player prefab has no 'Visuals' child; the home character has no sprite.", this);

            player.SetVisuals(visuals != null ? visuals.gameObject : null, characterName);
            if (spawnPoint != null)
                player.Teleport(spawnPoint.position);
            if (cameraFollow != null)
            {
                cameraFollow.SetTarget(player.transform);
                cameraFollow.SnapToTarget();
            }
        }

        private void Update()
        {
            if (!_inputEnabled)
                return;

            RefreshNearest();
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space))
                InteractWithNearest();

            if (TryGetTap(out Vector2 screenPoint))
                HandleTap(worldCamera.ScreenToWorldPoint(screenPoint));
        }

        private void HandleTap(Vector2 worldPoint)
        {
            HomeNpc tapped = FindNpcAt(worldPoint);
            if (tapped == null)
            {
                player.MoveTo(worldPoint);
                return;
            }

            if (!tapped.IsInteractable)
            {
                player.MoveTo(tapped.InteractPoint);
                return;
            }

            if (tapped.IsInRange(player.Position))
            {
                Interact(tapped);
                return;
            }

            player.MoveTo(tapped.InteractPoint, () =>
            {
                if (_inputEnabled && tapped.IsInRange(player.Position))
                    Interact(tapped);
            });
        }

        private HomeNpc FindNpcAt(Vector2 worldPoint)
        {
            foreach (var hit in Physics2D.OverlapPointAll(worldPoint))
            {
                var npc = hit.GetComponentInParent<HomeNpc>();
                if (npc != null)
                    return npc;
            }

            return null;
        }

        private void InteractWithNearest()
        {
            if (_inputEnabled && _nearest != null)
                Interact(_nearest);
        }

        private void Interact(HomeNpc npc)
        {
            player.Stop();
            FeatureRequested?.Invoke(npc.Feature);
        }

        private void RefreshNearest()
        {
            HomeNpc nearest = null;
            if (_inputEnabled && player != null)
            {
                float best = float.MaxValue;
                foreach (var npc in npcs)
                {
                    if (npc == null || !npc.IsInRange(player.Position))
                        continue;

                    float distance = (npc.InteractPoint - player.Position).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        nearest = npc;
                    }
                }
            }

            if (nearest == _nearest)
                return;

            if (_nearest != null)
                _nearest.SetHighlighted(false);
            _nearest = nearest;
            if (_nearest != null)
                _nearest.SetHighlighted(true);

            if (interactButton != null)
                interactButton.gameObject.SetActive(_nearest != null);
            if (interactLabel != null)
                interactLabel.text = _nearest != null ? _nearest.DisplayName : string.Empty;
        }

        /// <summary>Chạm/click mới trong frame này, bỏ qua khi chạm trúng UI.</summary>
        private static bool TryGetTap(out Vector2 screenPoint)
        {
            screenPoint = default;
            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase != TouchPhase.Began || IsOverUi(touch.fingerId))
                    return false;

                screenPoint = touch.position;
                return true;
            }

            if (!Input.GetMouseButtonDown(0) || IsOverUi(-1))
                return false;

            screenPoint = Input.mousePosition;
            return true;
        }

        private static bool IsOverUi(int pointerId)
            => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(pointerId);
    }
}
