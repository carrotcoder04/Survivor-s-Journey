using System.Text;
using Fusion;
using Gameplay.Data;
using Gameplay.Progression;
using Network.Photon;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Localizations;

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
        private MatchRewardView _rewardView;
        private MatchSummaryView _summaryView;

        /// <summary>The summary table goes under the result panel, which moves up by this much to make room.</summary>
        private const float SummaryHeight = 8f + 40f + 4 * 52f + 12f;
        private const float SummaryGap = 10f;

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
            // Pings and quick-chat lines between teammates.
            TeamCommsHud.Ensure(phaseText != null ? phaseText.font : null);
        }

        private void LateUpdate()
        {
            MatchDirector director = MatchDirector.Active;
            PlayerProgression local = PlayerProgression.FindLocal();
            UpdateLocalVitals(local);

            if (director == null || director.Object == null || !director.Object.IsValid)
            {
                SetText(phaseText, Loc.Get("hud.waiting_server"));
                return;
            }

            UpdateTopBar(director);
            UpdateTarget();
            UpdateResult(director, local);
        }

        private void UpdateTopBar(MatchDirector director)
        {
            SetText(waveText, director.WaveNumber > 0 ? Loc.Get("hud.wave", director.WaveNumber, director.WaveCount) : Loc.Get("hud.wave_none"));
            SetText(teamLevelText, Loc.Get("common.level", director.TeamLevel));
            int toNext = director.ExperienceToNext;
            if (experienceFill != null)
                experienceFill.fillAmount = toNext > 0 ? Mathf.Clamp01((float)director.TeamExperience / toNext) : 1f;
            SetText(experienceText, toNext > 0 ? Loc.Get("hud.xp", director.TeamExperience, toNext) : Loc.Get("hud.xp_max"));

            switch (director.Phase)
            {
                case MatchPhase.WaitingForPlayers:
                    SetText(phaseText, Loc.Get("hud.waiting_players"));
                    break;
                case MatchPhase.Countdown:
                    SetText(phaseText, Loc.Get("hud.first_wave", Mathf.CeilToInt(director.PhaseSecondsRemaining)));
                    break;
                case MatchPhase.Intermission:
                    SetText(phaseText, Loc.Get("hud.next_wave", director.WaveNumber + 1, Mathf.CeilToInt(director.PhaseSecondsRemaining)));
                    break;
                case MatchPhase.WaveActive:
                    SetText(phaseText, Loc.Get("hud.enemies_left", director.EnemiesAlive + director.EnemiesLeftToSpawn));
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
            SetText(healthText, vitals.IsDead ? DeadText(local) : Loc.Get("hud.health", Mathf.CeilToInt(vitals.CurrentHealth), Mathf.CeilToInt(vitals.MaxHealth)));
            SetText(manaText, $"Mana {Mathf.FloorToInt(vitals.CurrentMana)}/{Mathf.CeilToInt(vitals.MaxMana)}");
        }

        private static string DeadText(PlayerProgression local)
        {
            NetworkRunner runner = local.Runner;
            if (runner == null || !local.RespawnTimer.IsRunning)
                return Loc.Get("hud.down_next_wave");

            float remaining = local.RespawnTimer.RemainingTime(runner) ?? 0f;
            return Loc.Get("hud.down_timer", Mathf.CeilToInt(remaining));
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
                case EnemyTier.Boss: return Loc.Get("hud.boss");
                case EnemyTier.MiniBoss: return Loc.Get("hud.miniboss");
                case EnemyTier.Elite: return Loc.Get("hud.elite");
                default: return string.Empty;
            }
        }

        private void UpdateResult(MatchDirector director, PlayerProgression local)
        {
            bool visible = director.IsFinished;
            SetActive(resultRoot, visible);
            if (!visible)
            {
                _rewardView?.ResetAnimation();
                _summaryView?.Hide();
                return;
            }

            EnsureSummaryView();
            _summaryView?.Show(director);

            bool victory = director.Phase == MatchPhase.Victory;
            SetText(resultTitleText, Loc.Get(victory ? "hud.victory" : "hud.defeat"));
            _builder.Clear();
            _builder.Append(Loc.Get("hud.result_line", director.WavesCleared, director.WaveCount, director.TeamLevel));
            if (local != null)
                _builder.Append("   ·   ").Append(Loc.Get("hud.chests", local.ChestsOpened));
            _builder.Append("   ·   ").Append(Loc.Get("hud.back_in", Mathf.CeilToInt(director.ResultSecondsRemaining)));
            SetText(resultBodyText, _builder.ToString());

            // Rewards as item slots (icon, name, amount) like the bag outside the match, win or lose.
            if (_rewardView == null && resultRoot != null)
                _rewardView = MatchRewardView.Create((RectTransform)resultRoot.transform, resultBodyText != null ? resultBodyText.font : null, 200f, 500f);
            _rewardView?.Show(local);
        }

        /// <summary>
        /// Builds the summary table once, centred under the result panel; the panel moves up by half the table's
        /// height so both stay centred on screen together.
        /// </summary>
        private void EnsureSummaryView()
        {
            if (_summaryView != null || resultRoot == null)
                return;

            var result = (RectTransform)resultRoot.transform;
            var parent = result.parent as RectTransform;
            if (parent == null)
                return;

            float shift = (SummaryHeight + SummaryGap) * 0.5f;
            result.anchoredPosition += new Vector2(0f, shift);
            Vector2 resultBottom = result.anchoredPosition - new Vector2(0f, result.rect.height * result.pivot.y);
            _summaryView = MatchSummaryView.Create(parent, resultBodyText != null ? resultBodyText.font : null,
                new Vector2(result.anchoredPosition.x, resultBottom.y - SummaryGap),
                new Vector2(Mathf.Max(900f, result.rect.width), SummaryHeight));
        }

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
