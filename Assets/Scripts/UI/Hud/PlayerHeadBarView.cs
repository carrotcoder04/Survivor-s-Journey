using Gameplay;
using Network.Photon;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Drives the existing HeadBar on the Player prefab (name, HP, MP, team level) from replicated state.
    /// Works for every player, local or remote; it never changes gameplay values.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHeadBarView : MonoBehaviour
    {
        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private Image healthFill;
        [SerializeField] private Image manaFill;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text levelText;
        [Tooltip("Thanh máu chia khúc: mỗi khúc = chừng này máu (0 = không chia).")]
        [SerializeField] private float healthPerSegment = 100f;
        [Tooltip("Thanh mana chia khúc: mỗi khúc = chừng này mana (0 = không chia).")]
        [SerializeField] private float manaPerSegment = 100f;
        [SerializeField] private Color healthSegmentColor = new Color32(28, 105, 44, 255);
        [SerializeField] private Color manaSegmentColor = new Color32(25, 55, 190, 255);

        private const int MaxSegmentLines = 20;
        private readonly System.Collections.Generic.List<Image> _healthLines = new System.Collections.Generic.List<Image>();
        private readonly System.Collections.Generic.List<Image> _manaLines = new System.Collections.Generic.List<Image>();
        private float _healthSegmentedMax = -1f;
        private float _manaSegmentedMax = -1f;

        private PlayerProgression _progression;
        private string _renderedName;
        private bool _renderedDisconnected;
        private bool _nameDirty;

        private void Awake()
        {
            if (vitals == null)
                vitals = GetComponentInParent<PlayerController>()?.Vitals;
            _progression = GetComponentInParent<PlayerController>()?.GetComponentInChildren<PlayerProgression>(true);
        }

        private void LateUpdate()
        {
            if (vitals != null)
            {
                if (healthFill != null)
                {
                    healthFill.fillAmount = vitals.HealthRatio;
                    if (!Mathf.Approximately(_healthSegmentedMax, vitals.MaxHealth))
                        _healthSegmentedMax = RebuildSegments(healthFill, _healthLines, vitals.MaxHealth, healthPerSegment, healthSegmentColor);
                    ShowLinesInsideFill(_healthLines, healthFill.fillAmount);
                }
                if (manaFill != null)
                {
                    manaFill.fillAmount = vitals.ManaRatio;
                    if (!Mathf.Approximately(_manaSegmentedMax, vitals.MaxMana))
                        _manaSegmentedMax = RebuildSegments(manaFill, _manaLines, vitals.MaxMana, manaPerSegment, manaSegmentColor);
                    ShowLinesInsideFill(_manaLines, manaFill.fillAmount);
                }
            }

            MatchDirector director = MatchDirector.Active;
            if (levelText != null && director != null)
                levelText.text = director.TeamLevel.ToString();

            if (nameText != null && string.IsNullOrEmpty(_renderedName))
            {
                _renderedName = ResolveName();
                _nameDirty = !string.IsNullOrEmpty(_renderedName);
            }

            // The owner lost the connection: grey name with a note until they rejoin.
            bool disconnected = _progression != null && _progression.Object != null && _progression.Object.IsValid
                && _progression.IsDisconnected;
            if (nameText != null && !string.IsNullOrEmpty(_renderedName) && (_nameDirty || disconnected != _renderedDisconnected))
            {
                _nameDirty = false;
                _renderedDisconnected = disconnected;
                nameText.text = disconnected ? Loc.Get("common.name_disconnected", _renderedName) : _renderedName;
                nameText.alpha = disconnected ? 0.55f : 1f;
            }
        }

        /// <summary>Lobby use (no vitals): full bars split by the hero's base max HP/MP; the lobby draws its own name.</summary>
        public void ShowFull(float maxHealth, float maxMana)
        {
            // A head bar copied out of the player prefab still points at the prefab asset's vitals (ratio 0),
            // which would empty the bars every frame.
            vitals = null;
            if (nameText != null)
                nameText.gameObject.SetActive(false);
            if (healthFill != null)
            {
                healthFill.fillAmount = 1f;
                _healthSegmentedMax = RebuildSegments(healthFill, _healthLines, maxHealth, healthPerSegment, healthSegmentColor);
            }
            if (manaFill != null)
            {
                manaFill.fillAmount = 1f;
                _manaSegmentedMax = RebuildSegments(manaFill, _manaLines, maxMana, manaPerSegment, manaSegmentColor);
            }
        }

        /// <summary>Ticks only on the filled part: past the fill (lost HP/MP) the bar is plain empty.</summary>
        private static void ShowLinesInsideFill(System.Collections.Generic.List<Image> lines, float fill)
        {
            foreach (Image line in lines)
            {
                if (line.gameObject.activeSelf)
                    line.enabled = line.rectTransform.anchorMin.x < fill;
            }
        }

        /// <summary>Dark tick lines over a bar, one every perSegment points, so the bar reads as chunks. Returns max.</summary>
        private float RebuildSegments(Image fill, System.Collections.Generic.List<Image> segmentLines, float max, float perSegment, Color lineColor)
        {
            int lines = perSegment > 0f && max > 0f
                ? Mathf.Min(MaxSegmentLines, Mathf.CeilToInt(max / perSegment) - 1)
                : 0;
            // Children of the fill rect: anchors in 0..1 of its width, drawn on top of it.
            RectTransform bar = fill.rectTransform;
            while (segmentLines.Count < lines)
            {
                var go = new GameObject("Segment", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(bar, false);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                image.color = lineColor;
                segmentLines.Add(image);
            }

            for (int i = 0; i < segmentLines.Count; i++)
            {
                Image line = segmentLines[i];
                line.gameObject.SetActive(i < lines);
                if (i >= lines) continue;
                float ratio = (i + 1) * perSegment / max;
                RectTransform rt = line.rectTransform;
                rt.anchorMin = new Vector2(ratio, 0f);
                rt.anchorMax = new Vector2(ratio, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(1.5f, 0f);
                rt.anchoredPosition = Vector2.zero;
            }
            return max;
        }

        private string ResolveName()
        {
            LobbyManager lobby = FusionLauncher.Active != null ? FusionLauncher.Active.LobbyManager : null;
            if (_progression == null || _progression.Object == null || lobby == null)
                return null;

            int slot = lobby.FindSlot(_progression.Object.InputAuthority);
            // A disconnected owner has no connection: find the slot by character instead.
            if (slot < 0)
                slot = lobby.FindSlotByCharacterId(_progression.ServerCharacterId);
            return lobby.TryGetPlayer(slot, out LobbyPlayerData data) ? data.NickName.ToString() : null;
        }
    }
}
