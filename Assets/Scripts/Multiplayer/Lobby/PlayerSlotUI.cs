using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Network.Photon
{
    /// <summary>
    /// Displays one fixed lobby slot. It never decides network state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerSlotUI : MonoBehaviour
    {
        [SerializeField] private Image avatarImage;
        [SerializeField] private Text playerNameText;
        [SerializeField] private GameObject emptyIcon;
        [SerializeField] private GameObject playerRoot;

        public void SetEmpty()
        {
            if (emptyIcon != null)
                emptyIcon.SetActive(true);
            if (avatarImage != null)
                avatarImage.gameObject.SetActive(false);
            if (playerNameText != null)
                playerNameText.text = string.Empty;
            if (playerRoot != null)
                playerRoot.SetActive(true);
        }

        public void SetPlayer(string playerName, Sprite avatar = null)
        {
            if (emptyIcon != null)
                emptyIcon.SetActive(false);
            if (avatarImage != null)
            {
                avatarImage.sprite = avatar;
                avatarImage.gameObject.SetActive(avatar != null);
            }
            if (playerNameText != null)
                playerNameText.text = string.IsNullOrWhiteSpace(playerName) ? Loc.Get("common.player") : playerName;
            if (playerRoot != null)
                playerRoot.SetActive(true);
        }
    }
}
