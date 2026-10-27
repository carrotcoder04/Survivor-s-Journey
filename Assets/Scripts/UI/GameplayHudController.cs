using System.Text;
using Fusion;
using Gameplay.Data;
using Gameplay.Progression;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Gameplay HUD. It only reads replicated state (MatchDirector, local PlayerProgression/vitals,
    /// boss vitals) and sends requests (level-up choice); it never changes HP, EXP, waves or rewards.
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

        [Header("Boss")]
        [SerializeField] private GameObject bossRoot;
        [SerializeField] private Text bossNameText;
        [SerializeField] private Image bossHealthFill;

        [Header("Level up")]
        [SerializeField] private GameObject levelUpRoot;
        [SerializeField] private Text levelUpTitleText;
        [SerializeField] private Text levelUpStatusText;
        [SerializeField] private Button[] levelUpOptionButtons = new Button[PlayerProgression.MaxOffers];
        [SerializeField] private Text[] levelUpOptionLabels = new Text[PlayerProgression.MaxOffers];

        [Header("Result")]
        [SerializeField] private GameObject resultRoot;
        [SerializeField] private Text resultTitleText;
        [SerializeField] private Text resultBodyText;

        private readonly StringBuilder _builder = new StringBuilder(256);

        private void Awake()
        {
            for (int index = 0; index < levelUpOptionButtons.Length; index++)
            {
                int optionIndex = index;
                levelUpOptionButtons[index]?.onClick.AddListener(() => PlayerProgression.FindLocal()?.RequestChoice(optionIndex));
            }

            SetActive(bossRoot, false);
            SetActive(levelUpRoot, false);
            SetActive(resultRoot, false);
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
            UpdateBoss(director);
            UpdateLevelUp(director, local);
            UpdateResult(director, local);
        }

        private void UpdateTopBar(MatchDirector director)
        {
            SetText(waveText, director.WaveNumber > 0 ? $"WAVE {director.WaveNumber}/{director.WaveCount}" : "WAVE -");
            SetText(teamLevelText, $"Lv {director.TeamLevel}");
            int toNext = director.ExperienceToNext;
            if (experienceFill != null)
                experienceFill.fillAmount = toNext > 0 ? Mathf.Clamp01((float)director.TeamExperience / toNext) : 1f;
            SetText(experienceText, toNext > 0 ? $"EXP {director.TeamExperience}/{toNext}" : "EXP MAX");

            switch (director.Phase)
            {
                case MatchPhase.WaitingForPlayers:
                    SetText(phaseText, "Đang chờ người chơi vào trận...");
                    break;
                case MatchPhase.Countdown:
                    SetText(phaseText, $"Wave 1 bắt đầu sau {Mathf.CeilToInt(director.PhaseSecondsRemaining)}s");
                    break;
                case MatchPhase.Intermission:
                    SetText(phaseText, $"Wave {director.WaveNumber + 1} sau {Mathf.CeilToInt(director.PhaseSecondsRemaining)}s");
                    break;
                case MatchPhase.WaveActive:
                    SetText(phaseText, $"Quái còn lại: {director.EnemiesAlive + director.EnemiesLeftToSpawn}");
                    break;
                case MatchPhase.LevelUpChoice:
                    SetText(phaseText, "Tạm dừng: chọn nâng cấp");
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
            SetText(healthText, vitals.IsDead ? "ĐÃ GỤC - hồi sinh ở wave sau" : $"HP {Mathf.CeilToInt(vitals.CurrentHealth)}/{Mathf.CeilToInt(vitals.MaxHealth)}");
            SetText(manaText, $"MP {Mathf.FloorToInt(vitals.CurrentMana)}/{Mathf.CeilToInt(vitals.MaxMana)}");
        }

        private void UpdateBoss(MatchDirector director)
        {
            EnemyController boss = null;
            NetworkRunner runner = director.Runner;
            if (runner != null && director.BossId.IsValid && runner.TryFindObject(director.BossId, out NetworkObject bossObject))
                boss = bossObject.GetComponent<EnemyController>();

            bool visible = boss != null && boss.IsAlive;
            SetActive(bossRoot, visible);
            if (!visible)
                return;

            EnemyDefinition definition = boss.Definition;
            string tier = definition != null && definition.Tier == EnemyTier.Boss ? "BOSS" : "MINI BOSS";
            SetText(bossNameText, $"{tier}: {(definition != null ? definition.DisplayName : "?")}");
            if (bossHealthFill != null)
                bossHealthFill.fillAmount = boss.Vitals != null ? boss.Vitals.HealthRatio : 0f;
        }

        private void UpdateLevelUp(MatchDirector director, PlayerProgression local)
        {
            bool visible = director.Phase == MatchPhase.LevelUpChoice;
            SetActive(levelUpRoot, visible);
            if (!visible)
                return;

            SetText(levelUpTitleText, $"LÊN CẤP {director.LevelUpRoundLevel}!");
            int chosen = director.ChoicesTotal - director.ChoicesPending;
            int seconds = Mathf.CeilToInt(director.LevelUpSecondsRemaining);
            bool waitingForMe = local != null && local.IsAwaitingChoice;
            SetText(levelUpStatusText, waitingForMe
                ? $"Chọn 1 nâng cấp ({seconds}s, hết giờ sẽ tự chọn mục đầu tiên). Đã chọn: {chosen}/{director.ChoicesTotal}"
                : $"Đang chờ đồng đội chọn... {chosen}/{director.ChoicesTotal} ({seconds}s)");

            for (int index = 0; index < levelUpOptionButtons.Length; index++)
            {
                Button optionButton = levelUpOptionButtons[index];
                bool hasOption = waitingForMe && index < local.OfferCount;
                if (optionButton != null)
                    optionButton.gameObject.SetActive(hasOption);
                if (hasOption && index < levelUpOptionLabels.Length)
                    SetText(levelUpOptionLabels[index], DescribeOption(local, local.GetOffer(index)));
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
            _builder.Append("Wave hoàn thành: ").Append(director.WavesCleared).Append('/').Append(director.WaveCount)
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

        private static string DescribeOption(PlayerProgression local, LevelUpOption option)
        {
            PlayerCombat combat = local.Controller != null ? local.Controller.GetComponentInChildren<PlayerCombat>(true) : null;
            switch (option.Kind)
            {
                case LevelUpOptionKind.UnlockSkill:
                    return $"MỞ KỸ NĂNG\n{SkillName(combat, option.Index)}";
                case LevelUpOptionKind.UpgradeSkill:
                    return $"NÂNG KỸ NĂNG\n{SkillName(combat, option.Index)} Lv{local.GetSkillLevel(option.Index) + 1}";
                case LevelUpOptionKind.StatBoost:
                    MatchConfig config = MatchDirector.Config;
                    StatBoostDefinition boost = config != null && option.Index < config.StatBoosts.Count
                        ? config.StatBoosts[option.Index]
                        : null;
                    return $"TĂNG CHỈ SỐ\n{(boost != null ? boost.displayName : "?")}";
                default:
                    return string.Empty;
            }
        }

        private static string SkillName(PlayerCombat combat, int skillIndex)
        {
            SkillDefinition skill = combat != null ? combat.GetSkill(skillIndex + 1) : null;
            string name = skill != null ? skill.DisplayName : $"Skill {skillIndex + 1}";
            return skillIndex == 3 ? name + " (Ultimate)" : name;
        }

        private static string TierName(RewardTier tier)
        {
            switch (tier)
            {
                case RewardTier.Gray: return "Xám";
                case RewardTier.Green: return "Xanh lá";
                case RewardTier.Blue: return "Xanh dương";
                case RewardTier.Purple: return "Tím";
                case RewardTier.Gold: return "Vàng";
                default: return "Đỏ";
            }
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
