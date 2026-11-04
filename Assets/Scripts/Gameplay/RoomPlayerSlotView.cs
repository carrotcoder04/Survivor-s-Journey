using Gameplay.UI;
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

        // The player's character, drawn behind the texts (created on first use).
        private CharacterPreview _preview;

        public void ShowEmpty()
        {
            SetText(contentText, "?");
            SetText(playerNameText, string.Empty);
            SetRemoveButtonVisible(false);
            _preview?.Clear();
        }

        /// <summary>Like <see cref="ShowPlayer(string, string, bool)"/>, with the character of <paramref name="characterClass"/>.</summary>
        public void ShowPlayer(string playerName, string detail, bool canRemove, byte characterClass)
        {
            ShowPlayer(playerName, detail, canRemove);
            if (_preview == null)
            {
                var host = new GameObject("PreviewArea", typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
                host.SetParent(transform, false);
                host.SetAsFirstSibling();
                host.GetComponent<LayoutElement>().ignoreLayout = true;
                // Between the name (top) and the class / ready lines (bottom).
                host.anchorMin = new Vector2(0.1f, 0.22f);
                host.anchorMax = new Vector2(0.9f, 0.82f);
                host.offsetMin = Vector2.zero;
                host.offsetMax = Vector2.zero;
                _preview = CharacterPreview.Create(host);
            }

            _preview.Show(characterClass);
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
