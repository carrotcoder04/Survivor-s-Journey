using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// A springy press on a button: it shrinks while held and bounces back past its size on release. Added to every
    /// button after a scene loads (<see cref="Initialize"/>), so screens need no editing; the on-screen skill and potion
    /// buttons keep their own handling. Clones of an item slot template inherit it. Unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float PressedScale = 0.92f;
        private const float Stiffness = 700f;
        private const float Damping = 26f;

        private Button _button;
        private float _target = 1f;
        private float _scale = 1f;
        private float _velocity;
        private bool _moving;

        private void Awake()
        {
            _button = GetComponent<Button>();
        }

        private void OnDisable()
        {
            _scale = _target = 1f;
            _velocity = 0f;
            _moving = false;
            transform.localScale = Vector3.one;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_button != null && _button.IsInteractable())
                SetTarget(PressedScale);
        }

        public void OnPointerUp(PointerEventData eventData) => SetTarget(1f);

        public void OnPointerExit(PointerEventData eventData) => SetTarget(1f);

        private void SetTarget(float target)
        {
            _target = target;
            _moving = true;
        }

        private void Update()
        {
            if (!_moving)
                return;

            // A damped spring: it overshoots a little when released, then settles.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.033f);
            _velocity += (-Stiffness * (_scale - _target) - Damping * _velocity) * dt;
            _scale += _velocity * dt;
            if (Mathf.Abs(_scale - _target) < 0.001f && Mathf.Abs(_velocity) < 0.01f)
            {
                _scale = _target;
                _velocity = 0f;
                _moving = false;
            }

            transform.localScale = Vector3.one * _scale;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int index = 0; index < SceneManager.sceneCount; index++)
                ApplyToScene(SceneManager.GetSceneAt(index));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyToScene(scene);

        private static void ApplyToScene(Scene scene)
        {
            if (!scene.isLoaded)
                return;

            var buttons = new List<Button>();
            foreach (GameObject root in scene.GetRootGameObjects())
                root.GetComponentsInChildren(true, buttons);

            foreach (Button button in buttons)
                Attach(button);
        }

        /// <summary>Adds the feedback to <paramref name="button"/> unless it is a skill / potion button or already has it.</summary>
        public static void Attach(Button button)
        {
            if (button == null || button.TryGetComponent(out ButtonFeedback _)
                || button.TryGetComponent(out SkillButtonView _) || button.TryGetComponent(out PotionButtonView _))
            {
                return;
            }

            button.gameObject.AddComponent<ButtonFeedback>();
        }
    }

    /// <summary>
    /// A panel eases in each time it is shown: it grows from 92% and fades in. Add it to the panel's root
    /// (<see cref="Attach"/>); it needs no calls. Unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PanelPopIn : MonoBehaviour
    {
        private const float Seconds = 0.2f;

        private CanvasGroup _group;
        private float _startedAt;
        private bool _done;

        public static void Attach(GameObject panel)
        {
            if (panel != null && !panel.TryGetComponent(out PanelPopIn _))
                panel.AddComponent<PanelPopIn>();
        }

        private void OnEnable()
        {
            if (_group == null && !TryGetComponent(out _group))
                _group = gameObject.AddComponent<CanvasGroup>();

            _startedAt = Time.unscaledTime;
            _done = false;
            Apply(0f);
        }

        private void OnDisable()
        {
            transform.localScale = Vector3.one;
            if (_group != null)
                _group.alpha = 1f;
        }

        private void Update()
        {
            if (_done)
                return;

            float k = Mathf.Clamp01((Time.unscaledTime - _startedAt) / Seconds);
            Apply(k);
            _done = k >= 1f;
        }

        private void Apply(float k)
        {
            float eased = 1f - (1f - k) * (1f - k);
            transform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, eased);
            _group.alpha = eased;
        }
    }
}
