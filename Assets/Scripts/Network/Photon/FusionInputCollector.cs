using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Samples local Unity input and converts it to the Fusion input contract.
    /// It owns no gameplay decisions and allocates no collections per sample.
    /// Keyboard: 1 = Skill 1, Q/2 = Skill 2, E/3 = Skill 3, R/4 = Ultimate, J = basic attack.
    /// HUD buttons call <see cref="SetUiHeld"/> on pointer down/up (held while pressed).
    /// Aim: dragging from a held HUD button (<see cref="SetUiAim"/>), otherwise toward the mouse while a skill key is held.
    /// </summary>
    public sealed class FusionInputCollector
    {
        // A UI click is a single frame; hold it briefly so at least one network tick samples it.
        private const float UiPressHoldSeconds = 0.15f;
        private const int ButtonCount = 5;

        private static readonly float[] UiPressedUntil = new float[ButtonCount];
        private static readonly bool[] UiHeld = new bool[ButtonCount];
        private static Vector2 _uiAim;

        private static readonly KeyCode[][] ButtonKeys =
        {
            new[] { KeyCode.J },
            new[] { KeyCode.Alpha1 },
            new[] { KeyCode.Q, KeyCode.Alpha2 },
            new[] { KeyCode.E, KeyCode.Alpha3 },
            new[] { KeyCode.R, KeyCode.Alpha4 }
        };

        private readonly bool[] _pressedSinceLastCollect = new bool[ButtonCount];

        /// <summary>
        /// Called by HUD buttons on pointer down/up. A short tap still lasts at least
        /// <see cref="UiPressHoldSeconds"/> so a network tick samples it.
        /// </summary>
        public static void SetUiHeld(PlayerInputButton button, bool held)
        {
            int index = (int)button;
            if (index < 0 || index >= ButtonCount)
                return;

            UiHeld[index] = held;
            if (held)
                UiPressedUntil[index] = Time.unscaledTime + UiPressHoldSeconds;
        }

        /// <summary>Called by a held HUD button while dragging. Zero clears the aim.</summary>
        public static void SetUiAim(Vector2 direction)
        {
            _uiAim = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.zero;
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
                bool held = _pressedSinceLastCollect[index]
                    || UiHeld[index]
                    || Time.unscaledTime < UiPressedUntil[index];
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
                Aim = ResolveAim(),
                Buttons = buttons
            };
        }

        private static Vector2 ResolveAim()
        {
            if (_uiAim != Vector2.zero)
                return _uiAim;

            return IsAnySkillKeyHeld() ? GetMouseAim() : Vector2.zero;
        }

        private static bool IsAnySkillKeyHeld()
        {
            for (int index = (int)PlayerInputButton.Skill1; index < ButtonCount; index++)
            {
                foreach (KeyCode key in ButtonKeys[index])
                {
                    if (Input.GetKey(key))
                        return true;
                }
            }

            return false;
        }

        private static Vector2 GetMouseAim()
        {
            Camera camera = Camera.main;
            Transform player = LocalPlayerCamera.Target;
            if (camera == null || player == null)
                return Vector2.zero;

            Vector2 offset = (Vector2)Input.mousePosition - (Vector2)camera.WorldToScreenPoint(player.position);
            return offset.sqrMagnitude > 1f ? offset.normalized : Vector2.zero;
        }

        public void Reset()
        {
            for (int index = 0; index < ButtonCount; index++)
            {
                _pressedSinceLastCollect[index] = false;
                UiPressedUntil[index] = 0f;
                UiHeld[index] = false;
            }

            _uiAim = Vector2.zero;
        }
    }
}
