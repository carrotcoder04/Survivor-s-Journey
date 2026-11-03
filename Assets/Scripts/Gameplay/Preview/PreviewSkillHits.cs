using System.Collections;
using System.Collections.Generic;
using Gameplay.Combat;
using UnityEngine;

namespace Gameplay.Preview
{
    /// <summary>
    /// Offline copy of the server's hit resolution (CharacterSkillCaster + hit shapes) against the
    /// <see cref="PreviewDummy"/> grid only: same centers, shapes, delays, projectiles, chains and bounces.
    /// Damage is a rough number (no stats, defence or crit), just so each hit is visible.
    /// Gizmos (Scene view, or Game view with Gizmos on): yellow = shape being aimed / held,
    /// red = a hit test that touched a dummy, cyan = a hit test that missed, faint = Target Range / Bounce Radius.
    /// </summary>
    public sealed class PreviewSkillHits : MonoBehaviour
    {
        private const float BounceJumpInterval = 0.1f;
        private const float HitGizmoSeconds = 0.5f;
        private const float TrailGizmoSeconds = 0.25f;
        private const int CircleSegments = 48;

        private static readonly Color AimColor = new Color(1f, 0.92f, 0.2f, 1f);
        private static readonly Color FaintColor = new Color(1f, 1f, 1f, 0.35f);
        private static readonly Color HitColor = new Color(1f, 0.2f, 0.2f, 1f);
        private static readonly Color MissColor = new Color(0.2f, 0.9f, 1f, 1f);

        private enum GizmoKind
        {
            Circle,
            Cone,
            Strip,
            Capsule
        }

        private struct GizmoShape
        {
            public GizmoKind Kind;
            public Vector2 A;
            public Vector2 B;
            public float Radius;
            public float Angle;
            public Color Color;
            public float Until;
        }

        private readonly List<PreviewDummy> _targets = new List<PreviewDummy>();
        private readonly List<GizmoShape> _gizmos = new List<GizmoShape>();
        private Transform _player;
        private Transform _skillPosition;
        private SkillVisualController _visuals;
        private float _attackPower;

        public void Setup(Transform player, Transform skillPosition, SkillVisualController visuals, float attackPower)
        {
            _player = player;
            _skillPosition = skillPosition;
            _visuals = visuals;
            _attackPower = attackPower;
        }

        /// <summary>Same dispatch as PlayerCombat.TryCastAuthoritative.</summary>
        public void Cast(SkillDefinition skill, Vector2 aim)
        {
            if (_player == null || skill == null)
                return;

            if (skill.UsesHitShape)
            {
                StartCoroutine(Shape(skill, aim));
            }
            else if (skill.IsProjectile)
            {
                Vector2 direction = Direction(aim);
                for (int index = 0; index < skill.ProjectileCount; index++)
                    StartCoroutine(Projectile(skill, Quaternion.Euler(0f, 0f, skill.GetProjectileAngleOffset(index)) * direction));
            }
            else if (skill.IsChain)
            {
                StartCoroutine(Chain(skill, aim));
            }
            else
            {
                HitOnce(skill, aim);
            }
        }

        /// <summary>Plain hit: also each channel tick (a fan / strip skill keeps its shape, turned to the aim).</summary>
        public void HitOnce(SkillDefinition skill, Vector2 aim)
        {
            if (skill.HitShape == SkillHitShape.Cone || skill.HitShape == SkillHitShape.Line)
            {
                HitConeOrLine(skill, Pivot(), Direction(aim));
                return;
            }

            Vector2 center = GetHitCenter(skill, aim);
            if (skill.Targeting == SkillTargeting.AllInRadius)
            {
                HitAll(skill, center, skill.HitRadius, skill.MaxTargets, HitGizmoSeconds);
                return;
            }

            PreviewDummy closest = Closest(center, skill.HitRadius, null);
            if (closest != null)
                Hit(skill, closest);
            AddCircle(center, skill.HitRadius, closest != null ? HitColor : MissColor, HitGizmoSeconds);
        }

        /// <summary>
        /// This frame only: the area the skill would cover if cast now with <paramref name="aim"/>
        /// (projectiles: the whole flight; dash: the whole path; chain: every explosion).
        /// </summary>
        public void ShowRange(SkillDefinition skill, Vector2 aim)
        {
            if (_player == null || skill == null)
                return;

            Vector2 direction = Direction(aim);
            Vector2 pivot = Pivot();
            Vector2 body = _player.position;
            if (skill.IsGroundTargeted)
                AddCircle(GroundPivot(), skill.TargetRange, FaintColor, 0f);

            if (skill.UsesHitShape)
            {
                switch (skill.HitShape)
                {
                    case SkillHitShape.Cone:
                        AddCone(pivot, direction, skill.HitRadius, skill.ConeAngle, AimColor, 0f);
                        break;
                    case SkillHitShape.Line:
                        AddStrip(pivot, direction, skill.LineLength, skill.LineWidth, AimColor, 0f);
                        break;
                    case SkillHitShape.Dash:
                        AddCapsule(pivot, pivot + direction * skill.DashDistance, skill.HitRadius, AimColor, 0f);
                        break;
                    case SkillHitShape.Zone:
                        AddCircle(GetShapeHitCenter(skill, aim), skill.HitRadius, AimColor, 0f);
                        break;
                    case SkillHitShape.Bounce:
                        Vector2 center = GetShapeHitCenter(skill, aim);
                        AddCircle(center, skill.HitRadius, AimColor, 0f);
                        AddCircle(center, skill.BounceRadius, FaintColor, 0f);
                        break;
                    case SkillHitShape.Self:
                        // Who the buff reaches (Ally Radius around the body, CharacterSkillCaster.ApplySelfEffects).
                        if (skill.AllyRadius > 0f)
                            AddCircle(body, skill.AllyRadius, AimColor, 0f);
                        break;
                }
            }
            else if (skill.IsProjectile)
            {
                for (int index = 0; index < skill.ProjectileCount; index++)
                {
                    Vector2 shot = Quaternion.Euler(0f, 0f, skill.GetProjectileAngleOffset(index)) * direction;
                    Vector2 start = pivot + shot * skill.OrbitRadius;
                    AddCapsule(start, start + shot * skill.ProjectileRange, skill.HitRadius, AimColor, 0f);
                }
            }
            else if (skill.IsChain)
            {
                for (int index = 0; index < skill.ChainCount; index++)
                {
                    Vector2 center = pivot + direction * (skill.ChainStartRadius + index * skill.ChainSpacing);
                    if (skill.ChainConeAngle < 360f)
                        AddCone(center, direction, skill.HitRadius, skill.ChainConeAngle, AimColor, 0f);
                    else
                        AddCircle(center, skill.HitRadius, AimColor, 0f);
                }
            }
            else if (skill.SummonPrefab != null && skill.GetSummonCount(1) > 1)
            {
                // One circle per summon piece, lined up across the aim (CharacterSkillCaster.TryCastAuthoritative).
                Vector2 center = GetHitCenter(skill, aim);
                int count = skill.GetSummonCount(1);
                for (int index = 0; index < count; index++)
                {
                    skill.GetSummonPiecePose(SummonPivot(skill), center, direction, index, count, out Vector2 spot, out _);
                    AddCircle(spot, skill.HitRadius, AimColor, 0f);
                }
            }
            else
            {
                AddCircle(GetHitCenter(skill, aim), skill.HitRadius, AimColor, 0f);
            }
        }

        private IEnumerator Shape(SkillDefinition skill, Vector2 aim)
        {
            Vector2 direction = Direction(aim);
            Vector2 hitCenter = GetShapeHitCenter(skill, aim);
            if (skill.HitDelay > 0f)
            {
                yield return new WaitForSeconds(skill.HitDelay);
                // A ground-target spot stays where it was aimed; anything else leaves from where the caster is now.
                if (!skill.IsGroundTargeted)
                    hitCenter = GetShapeHitCenter(skill, aim);
            }

            Vector2 origin = Pivot();
            switch (skill.HitShape)
            {
                case SkillHitShape.Cone:
                case SkillHitShape.Line:
                    HitConeOrLine(skill, origin, direction);
                    break;

                case SkillHitShape.Dash:
                    var dashed = new HashSet<PreviewDummy>();
                    for (float elapsed = 0f; elapsed < skill.DashDuration; elapsed += Time.deltaTime)
                    {
                        foreach (PreviewDummy dummy in Snapshot())
                        {
                            if (!dashed.Contains(dummy) && Within(dummy, Pivot(), skill.HitRadius))
                            {
                                dashed.Add(dummy);
                                Hit(skill, dummy);
                            }
                        }

                        AddCircle(Pivot(), skill.HitRadius, dashed.Count > 0 ? HitColor : MissColor, TrailGizmoSeconds);
                        yield return null;
                    }
                    break;

                case SkillHitShape.Zone:
                    for (float at = 0f; at < skill.ZoneDuration; at += skill.ZoneTickInterval)
                    {
                        if (at > 0f)
                            yield return new WaitForSeconds(skill.ZoneTickInterval);
                        HitAll(skill, hitCenter, skill.HitRadius, 0, Mathf.Max(skill.ZoneTickInterval, TrailGizmoSeconds));
                    }
                    break;

                case SkillHitShape.Bounce:
                    var bounced = new HashSet<PreviewDummy>();
                    PreviewDummy current = Closest(hitCenter, skill.HitRadius, null);
                    AddCircle(hitCenter, skill.HitRadius, current != null ? HitColor : MissColor, HitGizmoSeconds);
                    if (current == null)
                        break;

                    bounced.Add(current);
                    Hit(skill, current);
                    for (int step = 0; step < skill.BounceCount; step++)
                    {
                        yield return new WaitForSeconds(BounceJumpInterval);
                        Vector2 from = current != null ? current.Position : hitCenter;
                        current = Closest(from, skill.BounceRadius, bounced);
                        AddCircle(from, skill.BounceRadius, current != null ? HitColor : MissColor, HitGizmoSeconds);
                        if (current == null)
                            break;

                        AddCapsule(from, current.Position, 0f, HitColor, HitGizmoSeconds);
                        bounced.Add(current);
                        Hit(skill, current);
                    }
                    break;

                case SkillHitShape.Self:
                    if (skill.AllyRadius > 0f)
                        AddCircle(_player.position, skill.AllyRadius, FaintColor, HitGizmoSeconds);
                    break;
            }
        }

        private void HitConeOrLine(SkillDefinition skill, Vector2 origin, Vector2 direction)
        {
            bool cone = skill.HitShape == SkillHitShape.Cone;
            int hits = 0;
            foreach (PreviewDummy dummy in Snapshot())
            {
                bool inside = cone
                    ? SkillShapeRules.IsInCone(origin, direction, dummy.Position, skill.HitRadius + dummy.HitRadius, skill.ConeAngle)
                    : SkillShapeRules.IsInLine(origin, direction, dummy.Position, skill.LineLength, skill.LineWidth + dummy.HitRadius * 2f);
                if (!inside)
                    continue;

                Hit(skill, dummy);
                hits++;
            }

            Color color = hits > 0 ? HitColor : MissColor;
            if (cone)
                AddCone(origin, direction, skill.HitRadius, skill.ConeAngle, color, HitGizmoSeconds);
            else
                AddStrip(origin, direction, skill.LineLength, skill.LineWidth, color, HitGizmoSeconds);
        }

        private IEnumerator Projectile(SkillDefinition skill, Vector2 direction)
        {
            // Still on the bow during Release Delay: it leaves from where the caster stands then.
            if (skill.ReleaseDelay > 0f)
                yield return new WaitForSeconds(skill.ReleaseDelay);

            Vector2 position = Pivot() + direction * skill.OrbitRadius;
            Vector2 previous = position;
            float distanceLeft = skill.ProjectileRange;
            var hit = new HashSet<PreviewDummy>();
            while (true)
            {
                // Sweep the segment flown this frame so a fast projectile cannot skip a dummy.
                int before = hit.Count;
                bool spent = false;
                foreach (PreviewDummy dummy in Snapshot())
                {
                    if (hit.Contains(dummy) || DistanceToSegment(dummy.Position, previous, position) > skill.HitRadius + dummy.HitRadius)
                        continue;

                    hit.Add(dummy);
                    Hit(skill, dummy);
                    if (skill.MaxTargets > 0 && hit.Count >= skill.MaxTargets)
                    {
                        spent = true;
                        break;
                    }
                }

                bool touched = hit.Count > before;
                AddCapsule(previous, position, skill.HitRadius, touched ? HitColor : MissColor, touched ? HitGizmoSeconds : TrailGizmoSeconds);
                if (spent || distanceLeft <= 0f)
                    yield break;

                yield return null;
                float step = Mathf.Min(skill.ProjectileSpeed * Time.deltaTime, distanceLeft);
                previous = position;
                position += direction * step;
                distanceLeft -= step;
            }
        }

        private IEnumerator Chain(SkillDefinition skill, Vector2 aim)
        {
            Vector2 origin = Pivot();
            Vector2 direction = Direction(aim);
            for (int index = 0; index < skill.ChainCount; index++)
            {
                if (index > 0 && skill.ChainInterval > 0f)
                    yield return new WaitForSeconds(skill.ChainInterval);

                float distance = skill.ChainStartRadius + index * skill.ChainSpacing;
                Vector2 center = origin + direction * distance;
                if (skill.ChainConeAngle >= 360f)
                {
                    HitAll(skill, center, skill.HitRadius, skill.MaxTargets, HitGizmoSeconds);
                    continue;
                }

                // Fan facing the aim, apex on the explosion (CharacterSkillCaster.Detonate).
                int hits = 0;
                foreach (PreviewDummy dummy in Snapshot())
                {
                    if (skill.MaxTargets > 0 && hits >= skill.MaxTargets)
                        break;
                    if (!SkillShapeRules.IsInCone(center, direction, dummy.Position, skill.HitRadius + dummy.HitRadius, skill.ChainConeAngle))
                        continue;

                    Hit(skill, dummy);
                    hits++;
                }

                AddCone(center, direction, skill.HitRadius, skill.ChainConeAngle, hits > 0 ? HitColor : MissColor, HitGizmoSeconds);
            }
        }

        private void HitAll(SkillDefinition skill, Vector2 center, float radius, int maxTargets, float gizmoSeconds)
        {
            _targets.Clear();
            foreach (PreviewDummy dummy in PreviewDummy.All)
            {
                if (Within(dummy, center, radius))
                    _targets.Add(dummy);
            }

            _targets.Sort((a, b) => (a.Position - center).sqrMagnitude.CompareTo((b.Position - center).sqrMagnitude));
            int count = maxTargets > 0 ? Mathf.Min(maxTargets, _targets.Count) : _targets.Count;
            for (int index = 0; index < count; index++)
                Hit(skill, _targets[index]);

            AddCircle(center, radius, count > 0 ? HitColor : MissColor, gizmoSeconds);
        }

        private void Hit(SkillDefinition skill, PreviewDummy dummy)
        {
            float damage = skill.DamageSource == SkillDamageSource.AttackPower
                ? _attackPower * skill.AttackPowerMultiplier
                : skill.BaseDamage;
            dummy.TakeHit(damage * skill.GetDamageMultiplierForLevel(1));
        }

        private static PreviewDummy Closest(Vector2 center, float radius, HashSet<PreviewDummy> skip)
        {
            PreviewDummy best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (PreviewDummy dummy in PreviewDummy.All)
            {
                if ((skip != null && skip.Contains(dummy)) || !Within(dummy, center, radius))
                    continue;

                float distance = (dummy.Position - center).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = dummy;
                }
            }

            return best;
        }

        private static bool Within(PreviewDummy dummy, Vector2 center, float radius)
        {
            float reach = radius + dummy.HitRadius;
            return (dummy.Position - center).sqrMagnitude <= reach * reach;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSqr = segment.sqrMagnitude;
            float t = lengthSqr > 0.000001f ? Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSqr) : 0f;
            return Vector2.Distance(point, start + segment * t);
        }

        /// <summary>Copy, so a dummy toggled during a hit cannot break the loop.</summary>
        private static List<PreviewDummy> Snapshot() => new List<PreviewDummy>(PreviewDummy.All);

        private static Vector2 Direction(Vector2 aim) => aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector2.right;

        /// <summary>Orbit center the aim indicator is drawn from, like CharacterSkillCaster.GetOrbitPivot.</summary>
        private Vector2 Pivot()
        {
            if (_skillPosition == null || _skillPosition.parent == null)
                return _player.position;

            Vector2 center = _visuals != null ? _visuals.OrbitCenterLocal : Vector2.zero;
            return _skillPosition.parent.TransformPoint(center);
        }

        /// <summary>Ground-target spots: SkillPos's parent itself, like the range indicator.</summary>
        private Vector2 GroundPivot()
        {
            return _skillPosition != null && _skillPosition.parent != null ? _skillPosition.parent.position : _player.position;
        }

        private Vector2 GetShapeHitCenter(SkillDefinition skill, Vector2 aim)
        {
            return skill.IsGroundTargeted || skill.Aimable ? GetHitCenter(skill, aim) : Pivot() + skill.HitOffset;
        }

        /// <summary>What a curved summon row bends around (CharacterSkillCaster.TryCastAuthoritative).</summary>
        public Vector2 SummonPivot(SkillDefinition skill) => skill.IsGroundTargeted ? GroundPivot() : Pivot();

        /// <summary>Where the server centers the skill (and its summons): CharacterSkillCaster.GetHitCenter.</summary>
        public Vector2 HitCenter(SkillDefinition skill, Vector2 aim) => GetHitCenter(skill, aim);

        private Vector2 GetHitCenter(SkillDefinition skill, Vector2 aim)
        {
            if (skill.IsGroundTargeted)
                return GroundPivot() + skill.GetGroundTargetOffset(aim) + skill.HitOffset;

            if (skill.Aimable && aim.sqrMagnitude > 0.0001f)
                return Pivot() + aim.normalized * skill.AimHitDistance + skill.HitOffset;

            Transform origin = _skillPosition != null ? _skillPosition : _player;
            return (Vector2)origin.position + skill.HitOffset;
        }

        // ---- Gizmos ------------------------------------------------------------------------------------------

        private void AddCircle(Vector2 center, float radius, Color color, float seconds) =>
            AddGizmo(new GizmoShape { Kind = GizmoKind.Circle, A = center, Radius = radius, Color = color }, seconds);

        private void AddCone(Vector2 origin, Vector2 direction, float radius, float angle, Color color, float seconds) =>
            AddGizmo(new GizmoShape { Kind = GizmoKind.Cone, A = origin, B = direction, Radius = radius, Angle = angle, Color = color }, seconds);

        /// <summary>Line shape: strip of <paramref name="width"/> from origin along direction.</summary>
        private void AddStrip(Vector2 origin, Vector2 direction, float length, float width, Color color, float seconds) =>
            AddGizmo(new GizmoShape { Kind = GizmoKind.Strip, A = origin, B = origin + direction * length, Radius = width * 0.5f, Color = color }, seconds);

        /// <summary>Circle of <paramref name="radius"/> swept from start to end (radius 0 = plain line).</summary>
        private void AddCapsule(Vector2 start, Vector2 end, float radius, Color color, float seconds) =>
            AddGizmo(new GizmoShape { Kind = GizmoKind.Capsule, A = start, B = end, Radius = radius, Color = color }, seconds);

        /// <summary>0 seconds = drawn this frame only (live aim).</summary>
        private void AddGizmo(GizmoShape shape, float seconds)
        {
            shape.Until = Time.time + seconds;
            _gizmos.Add(shape);
        }

        private void LateUpdate()
        {
            _gizmos.RemoveAll(shape => shape.Until < Time.time);
        }

        private void OnDrawGizmos()
        {
            foreach (GizmoShape shape in _gizmos)
            {
                if (shape.Until < Time.time)
                    continue;

                Gizmos.color = shape.Color;
                switch (shape.Kind)
                {
                    case GizmoKind.Circle:
                        DrawCircle(shape.A, shape.Radius);
                        break;
                    case GizmoKind.Cone:
                        DrawCone(shape.A, shape.B, shape.Radius, shape.Angle);
                        break;
                    case GizmoKind.Strip:
                        DrawStrip(shape.A, shape.B, shape.Radius);
                        break;
                    case GizmoKind.Capsule:
                        DrawCapsule(shape.A, shape.B, shape.Radius);
                        break;
                }
            }
        }

        public static void DrawCircle(Vector2 center, float radius)
        {
            DrawArc(center, radius, 0f, 360f);
        }

        private static void DrawArc(Vector2 center, float radius, float fromDegrees, float spanDegrees)
        {
            int segments = Mathf.Max(2, Mathf.CeilToInt(CircleSegments * spanDegrees / 360f));
            Vector2 previous = center + Polar(fromDegrees, radius);
            for (int index = 1; index <= segments; index++)
            {
                Vector2 next = center + Polar(fromDegrees + spanDegrees * index / segments, radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        private static void DrawCone(Vector2 origin, Vector2 direction, float radius, float angle)
        {
            if (angle >= 359.9f)
            {
                DrawCircle(origin, radius);
                return;
            }

            float facing = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            float from = facing - angle * 0.5f;
            DrawArc(origin, radius, from, angle);
            Gizmos.DrawLine(origin, origin + Polar(from, radius));
            Gizmos.DrawLine(origin, origin + Polar(from + angle, radius));
        }

        private static void DrawStrip(Vector2 start, Vector2 end, float halfWidth)
        {
            Vector2 axis = end - start;
            Vector2 across = axis.sqrMagnitude > 0.000001f ? new Vector2(-axis.y, axis.x).normalized * halfWidth : Vector2.zero;
            Gizmos.DrawLine(start + across, end + across);
            Gizmos.DrawLine(start - across, end - across);
            Gizmos.DrawLine(start + across, start - across);
            Gizmos.DrawLine(end + across, end - across);
        }

        private static void DrawCapsule(Vector2 start, Vector2 end, float radius)
        {
            if (radius <= 0f)
            {
                Gizmos.DrawLine(start, end);
                return;
            }

            Vector2 axis = end - start;
            if (axis.sqrMagnitude < 0.000001f)
            {
                DrawCircle(start, radius);
                return;
            }

            float facing = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
            Vector2 across = new Vector2(-axis.y, axis.x).normalized * radius;
            Gizmos.DrawLine(start + across, end + across);
            Gizmos.DrawLine(start - across, end - across);
            DrawArc(end, radius, facing - 90f, 180f);
            DrawArc(start, radius, facing + 90f, 180f);
        }

        private static Vector2 Polar(float degrees, float radius)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
        }
    }
}
