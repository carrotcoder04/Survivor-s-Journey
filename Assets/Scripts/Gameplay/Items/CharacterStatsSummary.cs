using System.Collections.Generic;
using System.Text;
using Data.Models;
using Network.Messages;
using Localizations;

namespace Gameplay.Items
{
    /// <summary>
    /// Full stat sheet of the character for the UI: base stats from the server plus every equipped item (scaled by its
    /// upgrade level, like the server does), one line per stat with the equipment share in brackets. The match also
    /// multiplies some stats by the class (e.g. Tank max health), which is not included here.
    /// </summary>
    public static class CharacterStatsSummary
    {
        public static string Build(Character character, UpgradeRulesInfo upgradeRules)
        {
            if (character == null)
                return string.Empty;

            var bonus = new ItemStats();
            foreach (var item in character.Items ?? new List<Item>())
            {
                if (item.Container != ContainerType.Equipped)
                    continue;

                var definition = ItemDatabase.Get(item.TemplateId);
                if (definition == null || !definition.IsEquipment)
                    continue;

                var level = ItemDisplay.Level(item);
                Add(bonus, definition.Stats, level > 0 && upgradeRules != null ? upgradeRules.Multiplier(level) : 1f);
            }

            var stats = character.Stats ?? new CharacterStats();
            var builder = new StringBuilder();
            builder.Append(Loc.Get("common.level", character.Level)).AppendLine().AppendLine();
            Line(builder, Loc.Get("stat.health"), stats.MaxHealth, bonus.maxHealth, false);
            Line(builder, Loc.Get("stat.mana"), stats.MaxMana, bonus.maxMana, false);
            Line(builder, Loc.Get("stat.attack"), stats.Attack, bonus.attack, false);
            Line(builder, Loc.Get("stat.defense"), stats.Defense, bonus.defense, false);
            Line(builder, Loc.Get("stat.crit_rate"), stats.CritRate, bonus.critRate, true);
            Line(builder, Loc.Get("stat.crit_damage"), stats.CritDamage, bonus.critDamage, true);
            Line(builder, Loc.Get("stat.attack_speed"), stats.AttackSpeed, bonus.attackSpeed, false);
            Line(builder, Loc.Get("stat.move_speed"), stats.MoveSpeed, bonus.moveSpeed, false);
            Line(builder, Loc.Get("stat.cooldown"), stats.CooldownReduction, bonus.cooldownReduction, true);
            Line(builder, Loc.Get("stat.skill_damage"), stats.SkillDamage, bonus.skillDamage, true);
            Line(builder, Loc.Get("stat.health_regen"), stats.HealthRegen, bonus.healthRegen, false);
            Line(builder, Loc.Get("stat.mana_regen"), stats.ManaRegen, bonus.manaRegen, false);
            Line(builder, Loc.Get("stat.life_steal"), stats.LifeSteal, bonus.lifeSteal, true);
            Line(builder, Loc.Get("stat.dodge"), stats.DodgeRate, bonus.dodgeRate, true);
            builder.AppendLine().Append(Loc.Get("stat.equipment_note"));
            return builder.ToString();
        }

        private static void Line(StringBuilder builder, string name, float baseValue, float equipment, bool percent)
        {
            builder.Append(name).Append(": ").Append(ItemDisplay.StatValue(baseValue + equipment, percent));
            if (equipment != 0f)
                builder.Append(" (").Append(equipment > 0f ? "+" : string.Empty).Append(ItemDisplay.StatValue(equipment, percent)).Append(')');
            builder.AppendLine();
        }

        private static void Add(ItemStats total, ItemStats item, float multiplier)
        {
            total.maxHealth += item.maxHealth * multiplier;
            total.maxMana += item.maxMana * multiplier;
            total.attack += item.attack * multiplier;
            total.defense += item.defense * multiplier;
            total.critRate += item.critRate * multiplier;
            total.critDamage += item.critDamage * multiplier;
            total.attackSpeed += item.attackSpeed * multiplier;
            total.moveSpeed += item.moveSpeed * multiplier;
            total.cooldownReduction += item.cooldownReduction * multiplier;
            total.skillDamage += item.skillDamage * multiplier;
            total.healthRegen += item.healthRegen * multiplier;
            total.manaRegen += item.manaRegen * multiplier;
            total.lifeSteal += item.lifeSteal * multiplier;
            total.dodgeRate += item.dodgeRate * multiplier;
        }
    }
}
