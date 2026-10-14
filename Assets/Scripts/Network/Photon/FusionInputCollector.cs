using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Samples local Unity input and converts it to the Fusion input contract.
    /// It owns no gameplay decisions and allocates no collections per sample.
    /// Keyboard: Space/1 = Skill 1 (unchanged), Q/2 = Skill 2, E/3 = Skill 3, R/4 = Ultimate,
    /// J = basic attack. HUD buttons call <see cref="PressFromUi"/>.
    /// </summary>
    public sealed class FusionInputCollector
    {
        // A UI click is a single frame; hold it briefly so at least one network tick samples it.
        private const float UiPressHoldSeconds = 0.15f;
        private const int ButtonCount = 5;

        private static readonly float[] UiPressedUntil = new float[ButtonCount];

        private static readonly KeyCode[][] ButtonKeys =
        {
            new[] { KeyCode.J },
            new[] { KeyCode.Space, KeyCode.Alpha1 },
            new[] { KeyCode.Q, KeyCode.Alpha2 },
            new[] { KeyCode.E, KeyCode.Alpha3 },
            new[] { KeyCode.R, KeyCode.Alpha4 }
        };

        private readonly bool[] _pressedSinceLastCollect = new bool[ButtonCount];

        /// <summary>Called by HUD buttons on the local client.</summary>
        public static void PressFromUi(PlayerInputButton button)
        {
            int index = (int)button;
            if (index >= 0 && index < ButtonCount)
                UiPressedUntil[index] = Time.unscaledTime + UiPressHoldSeconds;
        }

        public void CaptureFrameInput()
        {
            for (int index = 0; index < ButtonCount; index++)
            {
                foreach (KeyCode key in ButtonKeys[index])
                {
                    if (Input.GetKeyDown(key))
                        _pressedSinceLastCollect[index] = true;
                }
            }
        }

        /// <summary>Local smoke-test bot input. Null in normal play.</summary>
        public static System.Func<NetworkPlayerInput> InputOverride { get; set; }

        public NetworkPlayerInput Collect()
        {
            if (InputOverride != null)
                return InputOverride();

            NetworkButtons buttons = default;
            for (int index = 0; index < ButtonCount; index++)
            {
                bool held = _pressedSinceLastCollect[index] || Time.unscaledTime < UiPressedUntil[index];
                foreach (KeyCode key in ButtonKeys[index])
                    held |= Input.GetKey(key);

                buttons.Set(index, held);
                _pressedSinceLastCollect[index] = false;
            }

            return new NetworkPlayerInput
            {
                Move = new Vector2(
                    Input.GetAxisRaw("Horizontal"),
                    Input.GetAxisRaw("Vertical")),
                Buttons = buttons
            };
        }

        public void Reset()
        {
            for (int index = 0; index < ButtonCount; index++)
            {
                _pressedSinceLastCollect[index] = false;
                UiPressedUntil[index] = 0f;
            }
        }
    }
}
