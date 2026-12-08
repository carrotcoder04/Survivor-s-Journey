using Gameplay.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay
{
    /// <summary>
    /// One player slot in the room lobby: a fixed-size card with the player's character large and centred inside it,
    /// the player's name above the card and the ready state under it. Empty: a big "?".
    /// The card keeps its size whoever joins, so the row of slots never reflows.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoomPlayerSlotView : MonoBehaviour
    {
        private const float CardWidth = 250f;
        private const float CardHeight = 300f;
        private const float SlotSpacing = 40f;
        private const float PreviewScale = 0.65f;
        // Row = card + the name line above + the state line below.
        private const float RowHeight = CardHeight + 2f * 46f;
        private const int EmptyMarkSize = 110;
        private const int StateSize = 22;

        [SerializeField] private Text contentText;
        [SerializeField] private Text playerNameText;
        [SerializeField] private Button removeButton;

        // The player's character, drawn behind the texts (created on first use).
        private CharacterPreview _preview;
        private bool _laidOut;

        private void Awake()
        {
            ApplyCardLayout();
        }

        public void ShowEmpty()
        {
            ApplyCardLayout();
            SetContent("?", EmptyMarkSize, fill: true);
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
                // The whole card: the texts sit outside it.
                host.anchorMin = new Vector2(0.06f, 0.05f);
                host.anchorMax = new Vector2(0.94f, 0.95f);
                host.offsetMin = Vector2.zero;
                host.offsetMax = Vector2.zero;
                host.localScale = Vector3.one * PreviewScale;
                _preview = CharacterPreview.Create(host);
                _preview.FramePadding = 1.12f; // a little room for the idle animation
                _preview.MinFrameSize = 0.05f;
            }

            _preview.Show(characterClass);
        }

        public void ShowPlayer(string playerName, string detail, bool canRemove)
        {
            ApplyCardLayout();
            SetContent(detail, StateSize, fill: false);
            SetText(playerNameText, playerName);
            SetRemoveButtonVisible(canRemove);
        }

        /// <summary>Fixed card size, name below the card, texts placed by anchors instead of the slot's layout group.</summary>
        private void ApplyCardLayout()
        {
            if (_laidOut)
                return;
            _laidOut = true;

            var element = GetComponent<LayoutElement>();
            if (element == null)
                element = gameObject.AddComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = CardWidth;
            element.minHeight = element.preferredHeight = CardHeight;
            element.flexibleWidth = element.flexibleHeight = 0f;

            var column = GetComponent<VerticalLayoutGroup>();
            if (column != null)
                column.enabled = false;

            // The row only centres the cards; it must not stretch them by their text.
            var row = transform.parent != null ? transform.parent.GetComponent<HorizontalLayoutGroup>() : null;
            if (row != null)
            {
                row.childControlWidth = row.childControlHeight = true;
                row.childForceExpandWidth = row.childForceExpandHeight = false;
                row.childAlignment = TextAnchor.MiddleCenter;
                row.spacing = SlotSpacing;
                var rowElement = row.GetComponent<LayoutElement>();
                if (rowElement != null)
                    rowElement.minHeight = rowElement.preferredHeight = RowHeight;
            }

            // Name above the card.
            if (playerNameText != null)
            {
                Place(playerNameText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 6f), new Vector2(40f, 40f));
                playerNameText.horizontalOverflow = HorizontalWrapMode.Overflow;
                playerNameText.alignment = TextAnchor.LowerCenter;
            }
        }

        private void SetContent(string value, int size, bool fill)
        {
            if (contentText == null)
                return;

            contentText.text = value;
            contentText.fontSize = size;
            // Empty "?" fills the card; the ready state sits under the card.
            if (fill)
                Place(contentText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            else
                Place(contentText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -6f), new Vector2(40f, 36f));
            contentText.horizontalOverflow = HorizontalWrapMode.Overflow;
            contentText.alignment = fill ? TextAnchor.MiddleCenter : TextAnchor.UpperCenter;
        }

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var element = rect.GetComponent<LayoutElement>();
            if (element != null)
                element.ignoreLayout = true;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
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
