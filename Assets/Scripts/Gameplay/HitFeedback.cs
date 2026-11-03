using Fusion;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Hit feedback for players and enemies: the body flashes red and a hit effect pops on it each time
    /// <see cref="CharacterVitals.Hit"/> fires. Presentation only (nothing on a dedicated server). CharacterVitals adds it
    /// when missing, so every character gets the defaults; put it on a prefab to tune it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitFeedback : MonoBehaviour
    {
        // Under the Clone Resources folder: prefabs/effects/Common/Com_Hit.prefab.
        private const string DefaultEffectPath = "prefabs/effects/Common/Com_Hit";

        [Tooltip("Effect played on the body at each hit. Empty = Com_Hit from the Clone effects.")]
        [SerializeField] private GameObject hitEffect;
        [SerializeField] private Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.12f;

        private CharacterVitals _vitals;
        private SpriteRenderer[] _bodyRenderers;
        private Color[] _bodyColors;
        private GameObject _effect;
        private ParticleSystem[] _effectParticles;
        private float _flashUntil = -1f;

        private void Start()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            _vitals = GetComponent<CharacterVitals>();
            if (_vitals != null)
                _vitals.Hit += OnHit;

            // The body only: skill effects are pooled later, so they are not in this list.
            NetworkObject root = GetComponentInParent<NetworkObject>();
            _bodyRenderers = (root != null ? root.gameObject : gameObject).GetComponentsInChildren<SpriteRenderer>(true);
            _bodyColors = new Color[_bodyRenderers.Length];
            if (hitEffect == null)
                hitEffect = UnityEngine.Resources.Load<GameObject>(DefaultEffectPath);
        }

        private void OnDestroy()
        {
            if (_vitals != null)
                _vitals.Hit -= OnHit;
            if (_effect != null)
                Destroy(_effect);
        }

        private void LateUpdate()
        {
            if (_flashUntil >= 0f && Time.time >= _flashUntil)
                EndFlash();
        }

        private void OnHit()
        {
            if (!isActiveAndEnabled)
                return;

            StartFlash();
            PlayEffect();
        }

        private void StartFlash()
        {
            if (_flashUntil < 0f)
            {
                for (int index = 0; index < _bodyRenderers.Length; index++)
                {
                    if (_bodyRenderers[index] == null)
                        continue;

                    _bodyColors[index] = _bodyRenderers[index].color;
                    _bodyRenderers[index].color = _bodyColors[index] * flashColor;
                }
            }

            _flashUntil = Time.time + flashSeconds;
        }

        private void EndFlash()
        {
            _flashUntil = -1f;
            for (int index = 0; index < _bodyRenderers.Length; index++)
            {
                if (_bodyRenderers[index] != null)
                    _bodyRenderers[index].color = _bodyColors[index];
            }
        }

        /// <summary>One reused instance per character, placed on the body's center and restarted on every hit.</summary>
        private void PlayEffect()
        {
            if (hitEffect == null)
                return;

            if (_effect == null)
            {
                _effect = Instantiate(hitEffect);
                _effect.name = $"{hitEffect.name}_Hit";
                _effectParticles = _effect.GetComponentsInChildren<ParticleSystem>(true);
            }

            _effect.transform.position = BodyCenter();
            _effect.SetActive(true);
            foreach (ParticleSystem particles in _effectParticles)
            {
                particles.Clear(true);
                particles.Play(true);
            }
        }

        private Vector3 BodyCenter()
        {
            foreach (SpriteRenderer body in _bodyRenderers)
            {
                if (body != null && body.enabled && body.sprite != null)
                    return body.bounds.center;
            }

            return transform.position;
        }
    }
}
