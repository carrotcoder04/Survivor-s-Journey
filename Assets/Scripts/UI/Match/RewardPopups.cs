using Gameplay.Progression;
using Network.Photon;
using UnityEngine;

namespace Gameplay.UI
{
    /// <summary>
    /// Shows what the local player just received (drop pickups and chest rolls): a coloured "+15 vàng" / "+1 Mảnh Tím"
    /// rising over the head, stacked when several arrive together, with a sparkle on the body. Chest rewards are big.
    /// </summary>
    public sealed class RewardPopups : MonoBehaviour
    {
        // Clone effects under a Resources folder (prefabs/effects/Buff/...).
        private const string GoldEffectPath = "prefabs/effects/Buff/Gain_Gold";
        private const string ItemEffectPath = "prefabs/effects/Buff/Gain_Elem";
        private const float StackSpacing = 0.09f;
        private const float StackWindow = 0.35f;

        private GameObject _goldEffect;
        private GameObject _itemEffect;
        private float _lastPopupAt = -10f;
        private int _stacked;

        public static RewardPopups Ensure()
        {
            var existing = FindFirstObjectByType<RewardPopups>();
            return existing != null ? existing : new GameObject("RewardPopups").AddComponent<RewardPopups>();
        }

        private void OnEnable() => PlayerProgression.RewardReceived += OnRewardReceived;

        private void OnDisable() => PlayerProgression.RewardReceived -= OnRewardReceived;

        private void OnRewardReceived(PlayerProgression player, RewardEvent reward)
        {
            if (player == null || player.Object == null || !player.Object.HasInputAuthority || player.Controller == null)
                return;

            // Rewards arriving together stack upward instead of overlapping.
            _stacked = Time.time - _lastPopupAt < StackWindow ? _stacked + 1 : 0;
            _lastPopupAt = Time.time;

            var kind = (RewardKind)reward.Kind;
            var tier = (RewardTier)reward.Tier;
            Vector3 head = player.Controller.transform.position + new Vector3(0f, 0.32f + _stacked * StackSpacing, 0f);
            DamageNumbers.ShowText(head, RewardText.Describe(kind, tier, reward.Amount), RewardText.ColorOf(kind, tier), reward.FromChest);
            PlayEffect(kind == RewardKind.Gold, player.Controller.transform.position);
        }

        private void PlayEffect(bool gold, Vector3 position)
        {
            if (gold && _goldEffect == null)
                _goldEffect = UnityEngine.Resources.Load<GameObject>(GoldEffectPath);
            if (!gold && _itemEffect == null)
                _itemEffect = UnityEngine.Resources.Load<GameObject>(ItemEffectPath);

            GameObject prefab = gold ? _goldEffect : _itemEffect;
            if (prefab == null)
                return;

            GameObject effect = Instantiate(prefab, position, Quaternion.identity);
            DepthSort.SetEffectOrder(effect, DepthSort.HitEffectOrder);
            Destroy(effect, 2f);
        }
    }
}
