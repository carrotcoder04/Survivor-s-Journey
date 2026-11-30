using Gameplay;
using Network.Photon;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

        private const string DisconnectedSuffix = " (mất kết nối)";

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
                    healthFill.fillAmount = vitals.HealthRatio;
                if (manaFill != null)
                    manaFill.fillAmount = vitals.ManaRatio;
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
                nameText.text = disconnected ? _renderedName + DisconnectedSuffix : _renderedName;
                nameText.alpha = disconnected ? 0.55f : 1f;
            }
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
