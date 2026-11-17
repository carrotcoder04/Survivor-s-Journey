using Fusion;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Hit feedback for players and enemies each time <see cref="CharacterVitals.Hit"/> fires: the body flashes white
    /// (red tint when the flash shader is missing) and squashes, a hit effect pops, a damage number floats up, and enemies
    /// show a small health bar over the head once hurt (wider and red for elites and bosses). Presentation only
    /// (nothing on a dedicated server). CharacterVitals adds it when missing; put it on a prefab to tune it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitFeedback : MonoBehaviour
    {
        // Under the Clone Resources folder: prefabs/effects/Common/Com_Hit.prefab.
        private const string DefaultEffectPath = "prefabs/effects/Common/Com_Hit";

        [Tooltip("Effect played on the body at each hit. Empty = Com_Hit from the Clone effects.")]
        [SerializeField] private GameObject hitEffect;
        [SerializeField] private Color flashColor = new Color(1f, 0.35f, 0.35f, 1f);
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.1f;
        [Tooltip("Squash on hit: x grows, y shrinks by this much, then springs back.")]
        [SerializeField, Range(0f, 0.5f)] private float squash = 0.18f;
        [SerializeField] private Color enemyDamageColor = new Color(1f, 0.86f, 0.25f);
        [SerializeField] private Color playerDamageColor = new Color(1f, 0.3f, 0.3f);
        [SerializeField] private Color criticalDamageColor = new Color(1f, 0.5f, 0.1f);
        [Tooltip("Critical hits freeze the victim's animation this long (hit stop).")]
        [SerializeField, Range(0f, 0.2f)] private float criticalFreezeSeconds = 0.07f;

        // Solid-colour sprite shader for the white flash (keeps the sprite's alpha).
        private const string FlashShaderName = "GUI/Text Shader";
        private static Material _flashMaterial;
        private static Sprite _barSprite;

        private CharacterVitals _vitals;
        private SpriteRenderer[] _bodyRenderers;
        private Color[] _bodyColors;
        private Material[] _bodyMaterials;
        private GameObject _effect;
        private ParticleSystem[] _effectParticles;
        private float _flashUntil = -1f;
        private Transform _squashTarget;
        private Vector3 _squashBaseScale;
        private float _squashStart = -1f;
        private bool _isEnemy;
        private bool _isLocalPlayer;
        private Animator[] _animators;
        private float[] _animatorSpeeds;
        private float _freezeUntil = -1f;
        private bool _bigEnemy;
        private Transform _bar;
        private Transform _barFill;
        private float _barWidth;

        private void Start()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            _vitals = GetComponent<CharacterVitals>();
            if (_vitals != null)
            {
                _vitals.Hit += OnHit;
                _vitals.Healed += OnHealed;
            }

            // The body only: skill effects are pooled later, so they are not in this list.
            NetworkObject root = GetComponentInParent<NetworkObject>();
            _bodyRenderers = (root != null ? root.gameObject : gameObject).GetComponentsInChildren<SpriteRenderer>(true);
            _bodyColors = new Color[_bodyRenderers.Length];
            _bodyMaterials = new Material[_bodyRenderers.Length];
            SpriteRenderer main = MainBody();
            if (main != null)
            {
                _squashTarget = main.transform;
                _squashBaseScale = _squashTarget.localScale;
            }

            EnemyController enemy = GetComponentInParent<EnemyController>();
            _isEnemy = enemy != null;
            _isLocalPlayer = !_isEnemy && root != null && GetComponentInParent<PlayerController>() != null && root.HasInputAuthority;
            _animators = (root != null ? root.gameObject : gameObject).GetComponentsInChildren<Animator>(true);
            _animatorSpeeds = new float[_animators.Length];
            Gameplay.Data.EnemyTier tier = enemy != null && enemy.Definition != null ? enemy.Definition.Tier : Gameplay.Data.EnemyTier.Normal;
            _bigEnemy = tier != Gameplay.Data.EnemyTier.Normal;
            if (_flashMaterial == null)
            {
                Shader flashShader = Shader.Find(FlashShaderName);
                if (flashShader != null)
                    _flashMaterial = new Material(flashShader) { color = Color.white };
            }

            if (hitEffect == null)
                hitEffect = UnityEngine.Resources.Load<GameObject>(DefaultEffectPath);
        }

        private void OnDestroy()
        {
            if (_vitals != null)
            {
                _vitals.Hit -= OnHit;
                _vitals.Healed -= OnHealed;
            }
            if (_effect != null)
                Destroy(_effect);
            if (_freezeUntil >= 0f)
                EndFreeze();
        }

        private void LateUpdate()
        {
            if (_flashUntil >= 0f && Time.time >= _flashUntil)
                EndFlash();
            UpdateSquash();
            UpdateBar();
            if (_freezeUntil >= 0f && Time.unscaledTime >= _freezeUntil)
                EndFreeze();
        }

        /// <summary>Life steal and potions: a green "+N" over the head.</summary>
        private void OnHealed(float amount)
        {
            if (isActiveAndEnabled)
                DamageNumbers.ShowText(BodyTop(), $"+{Mathf.RoundToInt(amount)}", new Color(0.35f, 1f, 0.45f), false);
        }

        private void OnHit(float amount, bool critical)
        {
            if (!isActiveAndEnabled)
                return;

            StartFlash();
            _squashStart = Time.time;
            PlayEffect();
            Vector3 top = BodyTop();
            Color color = !_isEnemy ? playerDamageColor : critical ? criticalDamageColor : enemyDamageColor;
            DamageNumbers.Show(top, amount, color, _bigEnemy || critical);
            if (_isEnemy)
                EnsureBar(top);
            if (critical)
            {
                StartFreeze();
                CameraShake.Shake(0.02f, 0.1f);
            }

            // Our own character: the harder the hit (share of max health), the stronger the shake.
            if (_isLocalPlayer && _vitals != null && _vitals.MaxHealth > 0f)
            {
                float share = amount / _vitals.MaxHealth;
                if (share >= 0.03f)
                    CameraShake.Shake(Mathf.Lerp(0.02f, 0.1f, Mathf.InverseLerp(0.03f, 0.25f, share)), 0.25f);
            }
        }

        /// <summary>Hit stop: the victim's animation holds for a moment on a critical hit.</summary>
        private void StartFreeze()
        {
            if (criticalFreezeSeconds <= 0f)
                return;

            if (_freezeUntil < 0f)
            {
                for (int index = 0; index < _animators.Length; index++)
                {
                    if (_animators[index] == null)
                        continue;

                    _animatorSpeeds[index] = _animators[index].speed;
                    _animators[index].speed = 0f;
                }
            }

            _freezeUntil = Time.unscaledTime + criticalFreezeSeconds;
        }

        private void EndFreeze()
        {
            _freezeUntil = -1f;
            for (int index = 0; index < _animators.Length; index++)
            {
                if (_animators[index] != null)
                    _animators[index].speed = _animatorSpeeds[index];
            }
        }

        /// <summary>Quick squash-and-stretch that springs back over 0.15s.</summary>
        private void UpdateSquash()
        {
            if (_squashTarget == null || _squashStart < 0f)
                return;

            float t = (Time.time - _squashStart) / 0.15f;
            if (t >= 1f)
            {
                _squashTarget.localScale = _squashBaseScale;
                _squashStart = -1f;
                return;
            }

            float amount = squash * (1f - t);
            _squashTarget.localScale = Vector3.Scale(_squashBaseScale, new Vector3(1f + amount, 1f - amount, 1f));
        }

        /// <summary>Health bar over an enemy's head, created on its first hit and following its health ratio.</summary>
        private void EnsureBar(Vector3 top)
        {
            if (_bar != null)
                return;

            if (_barSprite == null)
                _barSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0f, 0.5f), 4f);

            _barWidth = _bigEnemy ? 0.42f : 0.22f;
            float height = _bigEnemy ? 0.04f : 0.025f;
            _bar = new GameObject("EnemyHpBar").transform;
            _bar.SetParent(transform, false);
            _bar.position = new Vector3(top.x, top.y + 0.03f, transform.position.z);
            CreateBarPart("Back", new Color(0f, 0f, 0f, 0.7f), _barWidth + 0.01f, height + 0.01f, -0.005f, 450);
            _barFill = CreateBarPart("Fill", _bigEnemy ? new Color(0.95f, 0.25f, 0.2f) : new Color(0.95f, 0.8f, 0.2f), _barWidth, height, 0f, 451);
        }

        private Transform CreateBarPart(string name, Color color, float width, float height, float x, int order)
        {
            var part = new GameObject(name).AddComponent<SpriteRenderer>();
            part.transform.SetParent(_bar, false);
            part.transform.localPosition = new Vector3(-_barWidth * 0.5f + x, 0f, 0f);
            part.transform.localScale = new Vector3(width, height, 1f);
            part.sprite = _barSprite;
            part.color = color;
            part.sortingOrder = order;
            return part.transform;
        }

        private void UpdateBar()
        {
            if (_bar == null || _vitals == null)
                return;

            bool show = !_vitals.IsDead && _vitals.HealthRatio < 1f;
            if (_bar.gameObject.activeSelf != show)
                _bar.gameObject.SetActive(show);
            if (show)
                _barFill.localScale = new Vector3(_barWidth * Mathf.Clamp01(_vitals.HealthRatio), _barFill.localScale.y, 1f);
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
                    if (_flashMaterial != null)
                    {
                        // Solid white silhouette for a frame or two, the classic hit flash.
                        _bodyMaterials[index] = _bodyRenderers[index].sharedMaterial;
                        _bodyRenderers[index].sharedMaterial = _flashMaterial;
                        _bodyRenderers[index].color = new Color(1f, 1f, 1f, _bodyColors[index].a);
                    }
                    else
                    {
                        _bodyRenderers[index].color = _bodyColors[index] * flashColor;
                    }
                }
            }

            _flashUntil = Time.time + flashSeconds;
        }

        private void EndFlash()
        {
            _flashUntil = -1f;
            for (int index = 0; index < _bodyRenderers.Length; index++)
            {
                if (_bodyRenderers[index] == null)
                    continue;

                _bodyRenderers[index].color = _bodyColors[index];
                if (_bodyMaterials[index] != null)
                {
                    _bodyRenderers[index].sharedMaterial = _bodyMaterials[index];
                    _bodyMaterials[index] = null;
                }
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
                DepthSort.SetEffectOrder(_effect, DepthSort.HitEffectOrder);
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

        private SpriteRenderer MainBody()
        {
            foreach (SpriteRenderer body in _bodyRenderers)
            {
                if (body != null && body.enabled && body.sprite != null)
                    return body;
            }

            return null;
        }

        private Vector3 BodyCenter()
        {
            SpriteRenderer body = MainBody();
            return body != null ? body.bounds.center : transform.position;
        }

        private Vector3 BodyTop()
        {
            SpriteRenderer body = MainBody();
            return body != null ? new Vector3(body.bounds.center.x, body.bounds.max.y, body.bounds.center.z) : transform.position;
        }
    }
}
