using System.Collections.Generic;
using Network;
using Network.Messages;
using UnityEngine;

namespace Gameplay.Home
{
    /// <summary>
    /// Nối map Home với kênh sảnh trên server: vào sảnh khi mở Home, báo vị trí của mình (tối đa 5 lần/giây, chỉ khi đổi)
    /// và hiện / di chuyển / xóa nhân vật của người khác theo gói server gửi. Rời sảnh khi Home bị hủy (vào trận, đăng xuất).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeLobbySync : MonoBehaviour
    {
        private const float SendInterval = 0.2f;
        private const float MinMoveDistance = 0.02f;
        private const float RetryEnterSeconds = 2f;

        private NetworkManager _network;
        private HomeWorldController _world;
        private int _myId;
        private bool _entered;
        private float _retryEnterAt = -1f;
        private float _nextSendAt;
        private Vector2 _sentPosition;
        private bool _sentMoving;
        private bool _sentFlip;

        public void Init(NetworkManager network, HomeWorldController world, int myId)
        {
            _network = network;
            _world = world;
            _myId = myId;
            _network.OnLobbySnapshot += HandleSnapshot;
            _network.OnLobbyUpdate += HandleUpdate;
            _network.OnReconnected += HandleReconnected;
            Enter();
        }

        private void Enter()
        {
            var player = _world != null ? _world.LocalPlayer : null;
            if (_network == null || player == null)
                return;

            Vector2 position = player.Position;
            _entered = _network.EnterLobby(position.x, position.y);
            _retryEnterAt = _entered ? -1f : Time.unscaledTime + RetryEnterSeconds;
            _sentPosition = position;
            _sentMoving = player.IsRunning;
            _sentFlip = player.FacingLeft;
            _nextSendAt = Time.unscaledTime + SendInterval;
        }

        private void Update()
        {
            if (_network == null || _world == null || _world.LocalPlayer == null)
                return;

            if (!_entered)
            {
                if (_retryEnterAt >= 0f && Time.unscaledTime >= _retryEnterAt)
                    Enter();
                return;
            }

            if (Time.unscaledTime < _nextSendAt)
                return;

            var player = _world.LocalPlayer;
            Vector2 position = player.Position;
            bool moving = player.IsRunning;
            bool flip = player.FacingLeft;
            bool changed = (position - _sentPosition).sqrMagnitude > MinMoveDistance * MinMoveDistance
                           || moving != _sentMoving
                           || flip != _sentFlip;
            if (!changed || !_network.SendLobbyMove(position.x, position.y, moving, flip))
                return;

            _sentPosition = position;
            _sentMoving = moving;
            _sentFlip = flip;
            _nextSendAt = Time.unscaledTime + SendInterval;
        }

        private void HandleSnapshot(LobbySnapshot snapshot)
        {
            var present = new HashSet<int>();
            foreach (var info in snapshot.Players ?? System.Array.Empty<LobbyPlayerInfo>())
            {
                if (info == null || info.Id == _myId)
                    continue;
                present.Add(info.Id);
                _world.ShowRemote(info);
            }

            foreach (int id in _world.RemoteIds)
            {
                if (!present.Contains(id))
                    _world.RemoveRemote(id);
            }
        }

        private void HandleUpdate(LobbyUpdate update)
        {
            foreach (int id in update.Left ?? System.Array.Empty<int>())
            {
                if (id != _myId)
                    _world.RemoveRemote(id);
            }

            foreach (var info in update.Joined ?? System.Array.Empty<LobbyPlayerInfo>())
            {
                if (info != null && info.Id != _myId)
                    _world.ShowRemote(info);
            }

            foreach (var move in update.Moved ?? System.Array.Empty<LobbyPlayerMove>())
            {
                if (move != null && move.Id != _myId)
                    _world.MoveRemote(move);
            }
        }

        /// <summary>Rớt mạng thì server đã cho mình rời sảnh: vào lại để nhận danh sách mới.</summary>
        private void HandleReconnected(bool resumed)
        {
            if (resumed)
                Enter();
        }

        private void OnDestroy()
        {
            if (_network == null)
                return;

            _network.OnLobbySnapshot -= HandleSnapshot;
            _network.OnLobbyUpdate -= HandleUpdate;
            _network.OnReconnected -= HandleReconnected;
            if (_entered)
                _network.LeaveLobby();
        }
    }
}
