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

        public GameObject VisualPrefab => visualPrefab;
        public SkillVisualAnchor Anchor => anchor;
        public SkillVisualSpace Space => space;
        public Vector3 LocalPosition => localPosition;
        public Vector3 LocalEulerAngles => localEulerAngles;
        public bool RotateWithFacing => rotateWithFacing;
        public float ManaCost => Mathf.Max(0f, manaCost);
        public float Cooldown => Mathf.Max(0f, cooldown);
        public float BaseDamage => Mathf.Max(0f, baseDamage);
    }
}
