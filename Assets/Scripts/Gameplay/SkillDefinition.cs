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
    /// Data-only description of the visual part of a skill.
    /// Gameplay stats and damage can be added later without changing the VFX system.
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

        public GameObject VisualPrefab => visualPrefab;
        public SkillVisualAnchor Anchor => anchor;
        public SkillVisualSpace Space => space;
        public Vector3 LocalPosition => localPosition;
        public Vector3 LocalEulerAngles => localEulerAngles;
        public bool RotateWithFacing => rotateWithFacing;
    }
}
