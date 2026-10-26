using System.Collections.Generic;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Plays and pools visual skill prefabs. One active visual is supported per player
    /// for now; the pool is already keyed by skill so it can grow with the skill system.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillVisualController : MonoBehaviour
    {
        [SerializeField] private SkillDefinition skillDefinition;
        [SerializeField] private Transform skillPosition;
        [SerializeField] private Transform effectContainer;
        [SerializeField, Min(1)] private int initialPoolSize = 1;

        private readonly Dictionary<SkillDefinition, List<PooledVisual>> _pool = new();
        private PooledVisual _activeVisual;
        private Vector3 _skillPositionBaseLocalPosition;
        private Quaternion _skillPositionBaseLocalRotation;
        private bool _hasSkillPositionBasePosition;

        public SkillDefinition ConfiguredSkill => skillDefinition;

        private void Awake()
        {
            if (DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            var playerController = GetComponentInParent<PlayerController>();

            if (skillPosition == null && playerController != null)
                skillPosition = playerController.SkillPosition;
            if (skillPosition == null)
                skillPosition = transform.Find("SkillPos");

            if (skillPosition != null)
            {
                // Author SkillPos for the character's default/right-facing direction.
                // Its X coordinate and rotation are updated at runtime when the
                // character faces left, so the complete effect pivot changes direction.
                _skillPositionBaseLocalPosition = skillPosition.localPosition;
                _skillPositionBaseLocalRotation = skillPosition.localRotation;
                _hasSkillPositionBasePosition = true;
            }

            if (effectContainer == null)
            {
                var containerObject = new GameObject("SkillEffects");
                effectContainer = containerObject.transform;
                effectContainer.SetParent(transform, false);
            }

            WarmPool();
        }

        private void OnDisable()
        {
            StopAllSkillVisuals();
        }

        private void OnDestroy()
        {
            StopAllSkillVisuals();
        }

        public bool PlayConfiguredSkill(bool facingLeft)
        {
            return Play(skillDefinition, facingLeft);
        }

        public bool Play(SkillDefinition definition, bool facingLeft)
        {
            if (definition == null || definition.VisualPrefab == null)
                return false;

            StopSkillVisual();
            SetFacing(facingLeft);

            var anchor = ResolveAnchor(definition.Anchor);
            var visual = GetAvailableVisual(definition);
            var visualTransform = visual.GameObject.transform;

            if (definition.Space == SkillVisualSpace.FollowAnchor)
            {
                visualTransform.SetParent(anchor, false);
                visualTransform.localPosition = definition.LocalPosition;
                visualTransform.localRotation = GetVisualLocalRotation(
                    definition,
                    facingLeft,
                    anchor == skillPosition);
            }
            else
            {
                Vector3 worldPosition = anchor.TransformPoint(definition.LocalPosition);
                Quaternion worldRotation = anchor.rotation * GetVisualLocalRotation(
                    definition,
                    facingLeft,
                    anchor == skillPosition);
                visualTransform.SetParent(null, true);
                visualTransform.SetPositionAndRotation(worldPosition, worldRotation);
            }

            visual.Play();
            _activeVisual = visual;
            return true;
        }

        /// <summary>
        /// Moves and rotates SkillPos around the character root so its authored
        /// offset and the effect direction follow the character's facing.
        /// </summary>
        public void SetFacing(bool facingLeft)
        {
            if (!_hasSkillPositionBasePosition || skillPosition == null)
                return;

            var localPosition = _skillPositionBaseLocalPosition;
            localPosition.x = Mathf.Abs(localPosition.x) * (facingLeft ? -1f : 1f);
            skillPosition.localPosition = localPosition;

            skillPosition.localRotation = _skillPositionBaseLocalRotation;
            if (facingLeft)
                skillPosition.localRotation *= Quaternion.Euler(0f, 0f, 180f);
        }

        /// <summary>
        /// Orbits SkillPos around its parent toward <paramref name="aim"/> (authored facing right),
        /// so an aimed skill's effect points where the player aims.
        /// </summary>
        public void SetAim(Vector2 aim)
        {
            if (!_hasSkillPositionBasePosition || skillPosition == null || aim.sqrMagnitude < 0.0001f)
                return;

            Quaternion rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg);
            Vector3 basePosition = _skillPositionBaseLocalPosition;
            basePosition.x = Mathf.Abs(basePosition.x);
            skillPosition.localPosition = rotation * basePosition;
            skillPosition.localRotation = rotation * _skillPositionBaseLocalRotation;
        }

        private static Quaternion GetVisualLocalRotation(
            SkillDefinition definition,
            bool facingLeft,
            bool anchorAlreadyFaces)
        {
            var rotation = Quaternion.Euler(definition.LocalEulerAngles);
            if (definition.RotateWithFacing && facingLeft && !anchorAlreadyFaces)
                rotation *= Quaternion.Euler(0f, 0f, 180f);

            return rotation;
        }

        public void StopSkillVisual()
        {
            if (_activeVisual == null)
                return;

            _activeVisual.Stop();
            if (effectContainer != null && _activeVisual.GameObject != null)
                _activeVisual.GameObject.transform.SetParent(effectContainer, false);
            _activeVisual = null;
        }

        private void StopAllSkillVisuals()
        {
            if (_activeVisual != null)
                StopSkillVisual();

            foreach (var visuals in _pool.Values)
            {
                foreach (var visual in visuals)
                {
                    if (visual.GameObject != null && visual.GameObject.activeSelf)
                        visual.Stop();
                }
            }
        }

        private Transform ResolveAnchor(SkillVisualAnchor anchor)
        {
            if (anchor == SkillVisualAnchor.SkillPosition && skillPosition != null)
                return skillPosition;

            return transform;
        }

        private PooledVisual GetAvailableVisual(SkillDefinition definition)
        {
            if (!_pool.TryGetValue(definition, out var visuals))
            {
                visuals = new List<PooledVisual>();
                _pool.Add(definition, visuals);
            }

            foreach (var visual in visuals)
            {
                if (!visual.GameObject.activeSelf)
                    return visual;
            }

            PooledVisual pooledVisual = CreateVisual(definition);
            visuals.Add(pooledVisual);
            return pooledVisual;
        }

        private void WarmPool()
        {
            if (skillDefinition == null || skillDefinition.VisualPrefab == null)
                return;

            if (!_pool.TryGetValue(skillDefinition, out List<PooledVisual> visuals))
            {
                visuals = new List<PooledVisual>();
                _pool.Add(skillDefinition, visuals);
            }

            while (visuals.Count < Mathf.Max(1, initialPoolSize))
            {
                PooledVisual visual = CreateVisual(skillDefinition);
                visual.Stop();
                visuals.Add(visual);
            }
        }

        private PooledVisual CreateVisual(SkillDefinition definition)
        {
            var instance = Instantiate(definition.VisualPrefab);
            instance.name = $"{definition.VisualPrefab.name}_Pooled";
            instance.SetActive(false);
            instance.transform.SetParent(effectContainer, false);
            return new PooledVisual(instance);
        }

        private sealed class PooledVisual
        {
            private readonly ParticleSystem[] _particleSystems;
            private readonly Vector3 _initialLocalScale;

            public GameObject GameObject { get; }

            public PooledVisual(GameObject gameObject)
            {
                GameObject = gameObject;
                _particleSystems = gameObject.GetComponentsInChildren<ParticleSystem>(true);
                _initialLocalScale = gameObject.transform.localScale;
            }

            public void Play()
            {
                GameObject.transform.localScale = _initialLocalScale;
                GameObject.SetActive(true);

                foreach (var particleSystem in _particleSystems)
                {
                    particleSystem.Clear(true);
                    particleSystem.Play(true);
                }
            }

            public void Stop()
            {
                foreach (var particleSystem in _particleSystems)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }

                GameObject.SetActive(false);
            }
        }
    }
}
