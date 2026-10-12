using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Samples local Unity input and converts it to the Fusion input contract.
    /// It owns no gameplay decisions and allocates no collections per sample.
    /// </summary>
    public sealed class FusionInputCollector
    {
        private bool _skillPressed;

        public void CaptureFrameInput()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                _skillPressed = true;
        }

        public NetworkPlayerInput Collect()
        {
            NetworkPlayerInput input = new NetworkPlayerInput
            {
                Move = new Vector2(
                    Input.GetAxisRaw("Horizontal"),
                    Input.GetAxisRaw("Vertical")),
                SkillHeld = Input.GetKey(KeyCode.Space),
                SkillPressed = _skillPressed
            };

            _skillPressed = false;
            return input;
        }

        public void Reset()
        {
            _skillPressed = false;
        }
    }
}
