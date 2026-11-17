using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>Small HUD toggle for <see cref="AutoBattle"/>: the check mark shows while auto battle is on.</summary>
    [DisallowMultipleComponent]
    public sealed class AutoBattleToggleView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private GameObject checkMark;

        public void Configure(Button toggleButton, GameObject check)
        {
            button = toggleButton;
            checkMark = check;
        }

        private void Awake()
        {
            if (button == null)
                button = GetComponent<Button>();
        }

        private void OnEnable()
        {
            if (button != null)
                button.onClick.AddListener(Toggle);
            Refresh();
        }

        private void OnDisable()
        {
            if (button != null)
                button.onClick.RemoveListener(Toggle);
        }

        private void Toggle()
        {
            AutoBattle.Enabled = !AutoBattle.Enabled;
            Refresh();
        }

        private void Refresh()
        {
            if (checkMark != null)
                checkMark.SetActive(AutoBattle.Enabled);
        }
    }
}
