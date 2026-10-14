using System.Collections.Generic;
using Gameplay.Progression;
using UnityEngine;

namespace Gameplay.Data
{
    /// <summary>
    /// Weighted reward table rolled only on the dedicated server. Kind weights follow the design
    /// reference; amounts and per-tier weights are placeholders until balancing data exists.
    /// </summary>
    [CreateAssetMenu(fileName = "RewardTable", menuName = "Gameplay/Rewards/Reward Table")]
    public sealed class RewardTable : ScriptableObject
    {
        [SerializeField] private List<RewardTableEntry> entries = new List<RewardTableEntry>();

        public IReadOnlyList<RewardTableEntry> Entries => entries;

        public RewardRoll Roll(System.Random random)
        {
            return RewardRoller.Roll(entries, random);
        }

        public void SetEntries(IEnumerable<RewardTableEntry> newEntries)
        {
            entries = new List<RewardTableEntry>(newEntries);
        }
    }
}
