using UnityEngine;
using UnityEngine.UI;

namespace Network.Photon
{
    /// <summary>
    /// Displays a lightweight loading message while Fusion changes network scenes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingSceneController : MonoBehaviour
    {
        [SerializeField] private Text loadingText;
        [SerializeField] private string loadingMessage = "ĐANG TẢI";
        [SerializeField, Min(0.1f)] private float dotInterval = 0.5f;

        private float _elapsed;
        private int _dotCount;

        private void Awake()
        {
            RefreshText();
        }

        private void Update()
        {
            if (loadingText == null)
                return;

            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < dotInterval)
                return;

            _elapsed = 0f;
            _dotCount = (_dotCount + 1) % 4;
            RefreshText();
        }

        private void RefreshText()
        {
            if (loadingText != null)
                loadingText.text = Localizations.Loc.GetOr("loading.title", loadingMessage) + new string('.', _dotCount);
        }
    }
}
