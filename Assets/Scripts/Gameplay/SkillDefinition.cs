using UnityEngine;
using UnityEngine.Serialization;

namespace Gameplay
{
    public enum SkillVisualAnchor
    {
        SkillPosition,
        CharacterRoot
    }

    public enum SkillVisualSpace
    {
        FollowAnchor,
        WorldSpace
    }

    /// <summary>
    /// Data-only description of a skill. Visual systems read only the visual fields;
    /// gameplay systems read mana, cooldown, and base damage independently.
    /// </summary>
    [CreateAssetMenu(fileName = "SkillDefinition", menuName = "Gameplay/Skills/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        [Header("Visual")]
        [SerializeField] private GameObject visualPrefab;
        [SerializeField] private SkillVisualAnchor anchor = SkillVisualAnchor.SkillPosition;
        [SerializeField] private SkillVisualSpace space = SkillVisualSpace.FollowAnchor;
        [SerializeField] private Vector3 localPosition;
        [SerializeField] private Vector3 localEulerAngles;
        [Tooltip("Rotate the visual 180 degrees around Z when facing left.")]
        [FormerlySerializedAs("mirrorXWithFacing")]
        [SerializeField] private bool rotateWithFacing = true;

        [Header("Gameplay")]
        [Tooltip("Mana consumed each time the skill is cast.")]
        [SerializeField, Min(0f)] private float manaCost = 20f;
        [Tooltip("Base cooldown in seconds before Cooldown Reduction is applied.")]
        [SerializeField, Min(0f)] private float cooldown = 2f;
        [Tooltip("Base damage before Skill Damage and critical modifiers are applied.")]
        [SerializeField, Min(0f)] private float baseDamage = 30f;
        [Tooltip("Authoritative duration of the skill state in seconds.")]
        [SerializeField, Min(0.01f)] private float castDuration = 1f;
        [Tooltip("Radius of the authoritative 2D hitbox around the skill anchor.")]
        [SerializeField, Min(0.01f)] private float hitRadius = 1.25f;
        [Tooltip("Only colliders on these layers can receive this skill.")]
        [SerializeField] private LayerMask targetLayers = ~0;
        [Tooltip("Offset from the selected skill anchor used for hit detection.")]
        [SerializeField] private Vector2 hitOffset;

        public GameObject VisualPrefab => visualPrefab;
        public SkillVisualAnchor Anchor => anchor;
        public SkillVisualSpace Space => space;
        public Vector3 LocalPosition => localPosition;
        public Vector3 LocalEulerAngles => localEulerAngles;
        public bool RotateWithFacing => rotateWithFacing;
        public float ManaCost => Mathf.Max(0f, manaCost);
        public float Cooldown => Mathf.Max(0f, cooldown);
        public float BaseDamage => Mathf.Max(0f, baseDamage);
        public float CastDuration => Mathf.Max(0.01f, castDuration);
        public float HitRadius => Mathf.Max(0.01f, hitRadius);
        public LayerMask TargetLayers => targetLayers;
        public Vector2 HitOffset => hitOffset;
    }
}
