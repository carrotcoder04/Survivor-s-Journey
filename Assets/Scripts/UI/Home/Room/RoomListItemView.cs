using System;
using Network.Messages;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay
{
    /// <summary>
    /// One row of the open-room list in the Home lobby.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomListItemView : MonoBehaviour
    {
        [SerializeField] private Text label;
        [SerializeField] private Button joinButton;

        private string _code;
        private Action<string> _join;

        private void Awake()
        {
            joinButton?.onClick.AddListener(HandleJoinClicked);
        }

        private void OnDestroy()
        {
            joinButton?.onClick.RemoveListener(HandleJoinClicked);
        }

        public void Bind(RoomInfo room, Action<string> join)
        {
            _code = room.Code;
            _join = join;
            if (label != null)
                label.text = Loc.Get("room.list_item", room.Code, room.LeaderName, room.Players, room.MaxPlayers);
            if (joinButton != null)
                joinButton.interactable = room.Players < room.MaxPlayers;
        }

        private void HandleJoinClicked()
        {
            _join?.Invoke(_code);
        }
    }
}
