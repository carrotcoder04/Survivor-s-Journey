using System.Text;
using Fusion;
using Gameplay.Data;
using Gameplay.Progression;
using Network.Photon;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Gameplay HUD. It only reads replicated state (MatchDirector, local PlayerProgression/vitals,
    /// the locally selected enemy); it never changes HP, EXP, waves or rewards. Skill level-ups live on the skill buttons.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameplayHudController : MonoBehaviour
    {
        [Header("Top bar")]
        [SerializeField] private Text waveText;
        [SerializeField] private Text phaseText;
        [SerializeField] private Text teamLevelText;
        [SerializeField] private Image experienceFill;
        [SerializeField] private Text experienceText;

        [Header("Local vitals")]
        [SerializeField] private Image healthFill;
        [SerializeField] private Text healthText;
        [SerializeField] private Image manaFill;
        [SerializeField] private Text manaText;

        [Header("Selected target (top right, local only)")]
        [FormerlySerializedAs("bossRoot")]
        [SerializeField] private GameObject targetRoot;
        [FormerlySerializedAs("bossNameText")]
        [SerializeField] private Text targetNameText;
        [FormerlySerializedAs("bossHealthFill")]
        [SerializeField] private Image targetHealthFill;

        [Header("Result")]
        [SerializeField] private GameObject resultRoot;
        [SerializeField] private Text resultTitleText;
        [SerializeField] private Text resultBodyText;

        private readonly StringBuilder _builder = new StringBuilder(256);

        private void Awake()
        {
            SetActive(targetRoot, false);
            SetActive(resultRoot, false);
            // Arrows at the screen edge toward the enemy gates and off-screen enemies.
            ThreatIndicators.Ensure(phaseText != null ? phaseText.font : null);
            // Cards to pick a passive each time the team levels up.
            PassiveChoicePanel.Ensure(phaseText != null ? phaseText.font : null);
            // "+15 vàng" popups for pickups and chests, and the in-match stats / passives sheet.
            RewardPopups.Ensure();
            MatchStatsPanel.Ensure(phaseText != null ? phaseText.font : null);
        }

        private void LateUpdate()
        {
            MatchDirector director = MatchDirector.Active;
            PlayerProgression local = PlayerProgression.FindLocal();
            UpdateLocalVitals(local);

            if (director == null || director.Object == null || !director.Object.IsValid)
            {
                SetText(phaseText, "Đang chờ máy chủ...");
                return;
            }

            UpdateTopBar(director);
            UpdateTarget();
            UpdateResult(director, local);
        }

        private void UpdateTopBar(MatchDirector director)
        {
            SetText(waveText, director.WaveNumber > 0 ? $"ĐỢT {director.WaveNumber}/{director.WaveCount}" : "ĐỢT -");
            SetText(teamLevelText, $"Cấp {director.TeamLevel}");
            int toNext = director.ExperienceToNext;
            if (experienceFill != null)
                experienceFill.fillAmount = toNext > 0 ? Mathf.Clamp01((float)director.TeamExperience / toNext) : 1f;
            SetText(experienceText, toNext > 0 ? $"KN {director.TeamExperience}/{toNext}" : "KN TỐI ĐA");

            switch (director.Phase)
            {
                case MatchPhase.WaitingForPlayers:
                    SetText(phaseText, "Đang chờ người chơi vào trận...");
                    break;
                case MatchPhase.Countdown:
                    SetText(phaseText, $"Đợt 1 bắt đầu sau {Mathf.CeilToInt(director.PhaseSecondsRemaining)}s");
                    break;
                case MatchPhase.Intermission:
                    SetText(phaseText, $"Đợt {director.WaveNumber + 1} sau {Mathf.CeilToInt(director.PhaseSecondsRemaining)}s");
                    break;
                case MatchPhase.WaveActive:
                    SetText(phaseText, $"Quái còn lại: {director.EnemiesAlive + director.EnemiesLeftToSpawn}");
                    break;
                default:
                    SetText(phaseText, string.Empty);
                    break;
            }
        }

        private void UpdateLocalVitals(PlayerProgression local)
        {
            CharacterVitals vitals = local != null && local.Controller != null ? local.Controller.Vitals : null;
            if (vitals == null)
                return;

            if (healthFill != null)
                healthFill.fillAmount = vitals.HealthRatio;
            if (manaFill != null)
                manaFill.fillAmount = vitals.ManaRatio;
            SetText(healthText, vitals.IsDead ? DeadText(local) : $"Máu {Mathf.CeilToInt(vitals.CurrentHealth)}/{Mathf.CeilToInt(vitals.MaxHealth)}");
            SetText(manaText, $"Mana {Mathf.FloorToInt(vitals.CurrentMana)}/{Mathf.CeilToInt(vitals.MaxMana)}");
        }

        private static string DeadText(PlayerProgression local)
        {
            NetworkRunner runner = local.Runner;
            if (runner == null || !local.RespawnTimer.IsRunning)
                return "ĐÃ GỤC - hồi sinh ở đợt sau";

            float remaining = local.RespawnTimer.RemainingTime(runner) ?? 0f;
            return $"ĐÃ GỤC - hồi sinh sau {Mathf.CeilToInt(remaining)}s";
        }

        private void UpdateTarget()
        {
            EnemyController target = TargetSelection.Selected;
            bool visible = target != null && target.Object != null && target.Object.IsValid && target.IsAlive;
            SetActive(targetRoot, visible);
            if (!visible)
                return;

            EnemyDefinition definition = target.Definition;
            SetText(targetNameText, TierPrefix(definition) + (definition != null ? definition.DisplayName : "?"));
            if (targetHealthFill != null)
                targetHealthFill.fillAmount = target.Vitals != null ? target.Vitals.HealthRatio : 0f;
        }

        private static string TierPrefix(EnemyDefinition definition)
        {
            switch (definition != null ? definition.Tier : EnemyTier.Normal)
            {
                case EnemyTier.Boss: return "TRÙM: ";
                case EnemyTier.MiniBoss: return "TIỂU TRÙM: ";
                case EnemyTier.Elite: return "TINH ANH: ";
                default: return string.Empty;
            }
        }

        private void UpdateResult(MatchDirector director, PlayerProgression local)
        {
            bool visible = director.IsFinished;
            SetActive(resultRoot, visible);
            if (!visible)
                return;

            bool victory = director.Phase == MatchPhase.Victory;
            SetText(resultTitleText, victory ? "CHIẾN THẮNG" : "THẤT BẠI");
            _builder.Clear();
            _builder.Append("Đợt hoàn thành: ").Append(director.WavesCleared).Append('/').Append(director.WaveCount)
                .Append("   Cấp đội: ").Append(director.TeamLevel).Append('\n');
            if (local != null)
            {
                _builder.Append("Vàng: ").Append(local.Gold).Append("   Rương: ").Append(local.ChestsOpened).Append('\n');
                AppendItems(local, RewardKind.Fragment, "Mảnh");
                AppendItems(local, RewardKind.RareFragment, "Mảnh hiếm");
                AppendItems(local, RewardKind.Equipment, "Trang bị");
                AppendItems(local, RewardKind.BossEquipment, "Đồ boss");
            }

            _builder.Append('\n').Append("Về sảnh sau ").Append(Mathf.CeilToInt(director.ResultSecondsRemaining)).Append("s...");
            SetText(resultBodyText, _builder.ToString());
        }

        private void AppendItems(PlayerProgression local, RewardKind kind, string label)
        {
            bool any = false;
            for (int tier = 0; tier < RewardRoller.TierCount; tier++)
            {
                int amount = local.GetItemCount(kind, (RewardTier)tier);
                if (amount <= 0)
                    continue;

                _builder.Append(any ? ", " : label + ": ").Append(TierName((RewardTier)tier)).Append(" x").Append(amount);
                any = true;
            }

            if (any)
                _builder.Append('\n');
        }

        private static string TierName(RewardTier tier) => RewardText.TierName(tier);

        private static void SetText(Text target, string value)
        {
            if (target != null && target.text != value)
                target.text = value;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
                target.SetActive(active);
        }
    }
}
