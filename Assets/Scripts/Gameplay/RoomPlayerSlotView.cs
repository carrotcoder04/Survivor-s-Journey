using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// Displays one player slot in the room lobby: character name on one line, class and state on the other.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomPlayerSlotView : MonoBehaviour
    {
        [SerializeField] private Text contentText;
        [SerializeField] private Text playerNameText;
        [SerializeField] private Button removeButton;

        public void ShowEmpty()
        {
            SetText(contentText, "?");
            SetText(playerNameText, string.Empty);
            SetRemoveButtonVisible(false);
        }

        public void ShowPlayer(string playerName, string detail, bool canRemove)
        {
            SetText(contentText, detail);
            SetText(playerNameText, playerName);
            SetRemoveButtonVisible(canRemove);
        }

        private void SetRemoveButtonVisible(bool isVisible)
        {
            if (removeButton != null)
                removeButton.gameObject.SetActive(isVisible);
        }

        private static void SetText(Text target, string value)
        {
            if (target != null)
                target.text = value;
        }
    }
}
