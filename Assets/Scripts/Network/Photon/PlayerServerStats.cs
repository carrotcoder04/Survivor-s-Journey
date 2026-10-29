using System.Collections.Generic;
using Fusion;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Gắn lên player prefab. Dedicated Server ghi chỉ số backend vào đây trước khi spawn (onBeforeSpawned trong
    /// GamePlayerSpawner); Fusion đồng bộ xuống client, rồi mọi máy áp vào CharacterStats trong Spawned().
    /// Client cũng cần số này vì PlayerMovement đọc MoveSpeed khi dự đoán di chuyển.
    /// Không có số (backend lỗi, chạy thử không có backend) thì nhân vật giữ chỉ số của prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerServerStats : NetworkBehaviour
    {
        [SerializeField] private CharacterStats characterStats;

        [Networked] private NetworkBool HasValue { get; set; }
        [Networked] private float MaxHealth { get; set; }
        [Networked] private float MaxMana { get; set; }
        [Networked] private float Attack { get; set; }
        [Networked] private float Defense { get; set; }
        [Networked] private float CritRate { get; set; }
        [Networked] private float CritDamage { get; set; }
        [Networked] private float AttackSpeed { get; set; }
        [Networked] private float MoveSpeed { get; set; }
        [Networked] private float CooldownReduction { get; set; }
        [Networked] private float SkillDamage { get; set; }
        [Networked] private float HealthRegen { get; set; }
        [Networked] private float ManaRegen { get; set; }
        [Networked] private float LifeSteal { get; set; }
        [Networked] private float DodgeRate { get; set; }

        /// <summary>Chỉ gọi trên server (StateAuthority), trong onBeforeSpawned để Spawned() đã thấy số.</summary>
        public void ServerApply(global::Data.Models.CharacterStats stats)
        {
            if (stats == null)
                return;

            MaxHealth = stats.MaxHealth;
            MaxMana = stats.MaxMana;
            Attack = stats.Attack;
            Defense = stats.Defense;
            CritRate = stats.CritRate;
            CritDamage = stats.CritDamage;
            AttackSpeed = stats.AttackSpeed;
            MoveSpeed = stats.MoveSpeed;
            CooldownReduction = stats.CooldownReduction;
            SkillDamage = stats.SkillDamage;
            HealthRegen = stats.HealthRegen;
            ManaRegen = stats.ManaRegen;
            LifeSteal = stats.LifeSteal;
            DodgeRate = stats.DodgeRate;
            HasValue = true;
        }

        public override void Spawned()
        {
            if (!HasValue)
                return;

            if (characterStats == null)
                characterStats = GetComponentInChildren<CharacterStats>(true);

            if (characterStats == null)
            {
                Debug.LogWarning("[PlayerServerStats] CharacterStats is missing on the player prefab.", this);
                return;
            }

            characterStats.SetBaseValues(ToBaseValues());
        }

        /// <summary>
        /// Chỉ số backend cùng tên, cùng đơn vị với CharacterStatId (CritRate 0.05 = 5%, CritDamage 1.5 = 150%,
        /// SkillDamage là hệ số nhân, HealthRegen/ManaRegen là lượng hồi mỗi giây) nên gán 1:1.
        /// </summary>
        private Dictionary<CharacterStatId, float> ToBaseValues()
        {
            return new Dictionary<CharacterStatId, float>
            {
                [CharacterStatId.MaxHealth] = MaxHealth,
                [CharacterStatId.MaxMana] = MaxMana,
                [CharacterStatId.Attack] = Attack,
                [CharacterStatId.Defense] = Defense,
                [CharacterStatId.CritRate] = CritRate,
                [CharacterStatId.CritDamage] = CritDamage,
                [CharacterStatId.AttackSpeed] = AttackSpeed,
                [CharacterStatId.MoveSpeed] = MoveSpeed,
                [CharacterStatId.CooldownReduction] = CooldownReduction,
                [CharacterStatId.SkillDamage] = SkillDamage,
                [CharacterStatId.HealthRegen] = HealthRegen,
                [CharacterStatId.ManaRegen] = ManaRegen,
                [CharacterStatId.LifeSteal] = LifeSteal,
                [CharacterStatId.DodgeRate] = DodgeRate,
            };
        }
    }
}
