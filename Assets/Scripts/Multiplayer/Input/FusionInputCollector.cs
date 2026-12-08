using Fusion;
using Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Network.Photon
{
    /// <summary>
    /// Samples local Unity input and converts it to the Fusion input contract.
    /// It owns no gameplay decisions and allocates no collections per sample.
    /// Keyboard: 1 = Skill 1, Q/2 = Skill 2, E/3 = Skill 3, R/4 = Ultimate, left mouse / J = basic attack, Z / X = health / mana potion.
    /// HUD buttons call <see cref="SetUiHeld"/> on pointer down/up (held while pressed).
    /// Aim: dragging from a held HUD button (<see cref="SetUiAim"/>), otherwise toward the mouse while a skill key is held.
    /// Cancel aim: releasing over the HUD cancel zone (<see cref="SetUiCancel"/>), or right mouse while a skill key is held.
    /// </summary>
    public sealed class FusionInputCollector
    {
        // A UI click is a single frame; hold it briefly so at least one network tick samples it.
        private const float UiPressHoldSeconds = 0.15f;
        // Every PlayerInputButton except CancelAim (index 5, sampled separately) has keys / HUD state here.
        private const int ButtonCount = 8;

        private static readonly float[] UiPressedUntil = new float[ButtonCount];
        private static readonly bool[] UiHeld = new bool[ButtonCount];
        private static Vector2 _uiAim;
        private static Vector2 _uiMove;
        private static float _uiCancelUntil;

        private static readonly KeyCode[][] ButtonKeys =
        {
            new[] { KeyCode.J },
            new[] { KeyCode.Alpha1 },
            new[] { KeyCode.Q, KeyCode.Alpha2 },
            new[] { KeyCode.E, KeyCode.Alpha3 },
            new[] { KeyCode.R, KeyCode.Alpha4 },
            new KeyCode[0],
            new[] { KeyCode.Z },
            new[] { KeyCode.X }
        };

        private readonly bool[] _pressedSinceLastCollect = new bool[ButtonCount];
        private bool _cancelPressedSinceLastCollect;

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
            {
                UiPressedUntil[index] = Time.unscaledTime + UiPressHoldSeconds;
                // A new press replaces a pending cancel, so it cannot cancel the aim it starts.
                _uiCancelUntil = 0f;
            }
        }

        /// <summary>
        /// Called by a held HUD button while dragging. Length 0..1 = how far the drag went (ground-target skills
        /// use it as the distance; other skills only use the direction). Zero clears the aim.
        /// </summary>
        public static void SetUiAim(Vector2 aim)
        {
            _uiAim = aim.sqrMagnitude > 0.0001f ? Vector2.ClampMagnitude(aim, 1f) : Vector2.zero;
        }

        /// <summary>On-screen movement joystick (MoveJoystickView): direction x strength, zero when released.</summary>
        public static void SetUiMove(Vector2 move)
        {
            _uiMove = Vector2.ClampMagnitude(move, 1f);
        }

        /// <summary>
        /// Called by a HUD button released over the cancel zone, before it reports the release, so the
        /// cancel and the release reach the server in the same tick.
        /// </summary>
        public static void SetUiCancel()
        {
            _uiCancelUntil = Time.unscaledTime + UiPressHoldSeconds;
        }

        /// <summary>
        /// Set while a text field has the keyboard (in-match chat): keys type text instead of moving or casting.
        /// Mouse, touch and HUD buttons keep working.
        /// </summary>
        public static bool KeyboardBlocked { get; set; }

        public void CaptureFrameInput()
        {
            if (KeyboardBlocked)
            {
                if (Input.GetMouseButtonDown(0) && IsMouseOverWorld())
                    _pressedSinceLastCollect[(int)PlayerInputButton.BasicAttack] = true;
                return;
            }

            if (Input.GetMouseButtonDown(1) && IsAnySkillKeyHeld())
                _cancelPressedSinceLastCollect = true;

            for (int index = 0; index < ButtonCount; index++)
            {
                foreach (KeyCode key in ButtonKeys[index])
                {
                    if (Input.GetKeyDown(key))
                        _pressedSinceLastCollect[index] = true;
                }
            }

            if (Input.GetMouseButtonDown(0) && IsMouseOverWorld())
                _pressedSinceLastCollect[(int)PlayerInputButton.BasicAttack] = true;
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
                if (!KeyboardBlocked)
                {
                    foreach (KeyCode key in ButtonKeys[index])
                        held |= Input.GetKey(key);
                }

                if (index == (int)PlayerInputButton.BasicAttack)
                    held |= Input.GetMouseButton(0) && IsMouseOverWorld();

                buttons.Set(index, held);
                _pressedSinceLastCollect[index] = false;
            }

            bool cancel = _cancelPressedSinceLastCollect
                || Time.unscaledTime < _uiCancelUntil
                || (Input.GetMouseButton(1) && IsAnySkillKeyHeld());
            buttons.Set((int)PlayerInputButton.CancelAim, cancel);
            _cancelPressedSinceLastCollect = false;

            // Auto battle (HUD toggle) adds its presses and walk on top; a hand aim / move always wins.
            Vector2 aim = ResolveAim();
            Vector2 move = ResolveMove();
            AutoBattle.Sample(ref buttons, ref aim, ref move, aim != Vector2.zero);

            return new NetworkPlayerInput
            {
                Move = move,
                Aim = aim,
                Buttons = buttons,
                Target = TargetSelection.SelectedId
            };
        }

        /// <summary>The on-screen joystick while it is dragged, otherwise the keyboard axes.</summary>
        private static Vector2 ResolveMove()
        {
            if (_uiMove != Vector2.zero)
                return _uiMove;

            if (KeyboardBlocked)
                return Vector2.zero;

            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        }

        private static Vector2 ResolveAim()
        {
            if (_uiAim != Vector2.zero)
                return _uiAim;

            return IsAnySkillKeyHeld() ? GetMouseAim() : Vector2.zero;
        }

        private static bool IsAnySkillKeyHeld()
        {
            if (KeyboardBlocked)
                return false;

            for (int index = (int)PlayerInputButton.Skill1; index <= (int)PlayerInputButton.Skill4; index++)
            {
                foreach (KeyCode key in ButtonKeys[index])
                {
                    if (Input.GetKey(key))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Left mouse = basic attack only on PC: touches (simulated as mouse) and clicks on the HUD don't count.
        /// </summary>
        private static bool IsMouseOverWorld()
        {
            if (Input.touchCount > 0)
                return false;

            EventSystem eventSystem = EventSystem.current;
            return eventSystem == null || !eventSystem.IsPointerOverGameObject();
        }

        private static Vector2 GetMouseAim()
        {
            Camera camera = Camera.main;
            Transform player = LocalPlayerCamera.Target;
            if (camera == null || player == null)
                return Vector2.zero;

            Vector3 playerScreen = camera.WorldToScreenPoint(player.position);
            Vector2 offset = (Vector2)Input.mousePosition - (Vector2)playerScreen;
            if (offset.sqrMagnitude <= 1f)
                return Vector2.zero;

            // Ground-target skills aim a spot: the mouse distance in world units / Target Range.
            SkillDefinition skill = GetLocalCombat(player)?.AimingSkill;
            if (skill == null || !skill.IsGroundTargeted)
                return offset.normalized;

            Vector3 mouseWorld = camera.ScreenToWorldPoint(new Vector3(Input.mousePosition.x, Input.mousePosition.y, playerScreen.z));
            return Vector2.ClampMagnitude((Vector2)(mouseWorld - player.position) / skill.TargetRange, 1f);
        }

        private static PlayerCombat _localCombat;
        private static Transform _localCombatOwner;

        private static PlayerCombat GetLocalCombat(Transform player)
        {
            if (_localCombatOwner != player || _localCombat == null)
            {
                _localCombatOwner = player;
                _localCombat = player.GetComponentInChildren<PlayerCombat>(true);
                if (_localCombat == null)
                    _localCombat = player.GetComponentInParent<PlayerCombat>();
            }

            return _localCombat;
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
            _uiCancelUntil = 0f;
            _cancelPressedSinceLastCollect = false;
        }
    }
}
