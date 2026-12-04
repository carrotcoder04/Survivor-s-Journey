using System.Collections.Generic;
using Gameplay.Data;
using Gameplay.Items;
using Gameplay.Progression;
using Network.Photon;
using UnityEngine;
using UnityEngine.UI;
using Localizations;

namespace Gameplay.UI
{
    /// <summary>
    /// Rewards of the run on the result screen (victory or defeat): one slot per item, drawn like the bag outside the
    /// match (item slot frame, the item's icon, name coloured by rarity, amount). Run rewards become real items through
    /// MatchConfig's RunRewardItemMap; gold shows as coins. Slots pop in one after another when the screen opens.
    /// Built at runtime inside the result panel; presentation only.
    /// </summary>
    public sealed class MatchRewardView : MonoBehaviour
    {
        // Clone atlas sprites under a Resources folder.
        private const string SlotFramePath = "atlas/UI_EquipSlotOff";
        private const string CoinIconPath = "atlas/Icon_Coin";
        private const float SlotSize = 104f;
        private const float RowHeight = 140f;
        private const float Spacing = 14f;
        private const int Columns = 7;
        private const float PopSeconds = 0.25f;
        private const float PopStagger = 0.08f;

        private static readonly RewardKind[] ItemKinds =
        {
            RewardKind.Fragment, RewardKind.RareFragment, RewardKind.Equipment, RewardKind.BossEquipment
        };

        private RectTransform _grid;
        private Text _empty;
        private Text _hint;
        private Font _font;
        private Sprite _frame;
        private Sprite _coin;
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly List<Entry> _entries = new List<Entry>();
        private float _shownAt = -1f;
        private int _shownCount;

        /// <summary>Adds the reward grid to <paramref name="panel"/>, between <paramref name="top"/> and <paramref name="bottom"/> (offsets from its top).</summary>
        public static MatchRewardView Create(RectTransform panel, Font font, float top, float bottom)
        {
            var grid = new GameObject("Rewards", typeof(RectTransform)).GetComponent<RectTransform>();
            grid.SetParent(panel, false);
            grid.anchorMin = new Vector2(0f, 1f);
            grid.anchorMax = new Vector2(1f, 1f);
            grid.pivot = new Vector2(0.5f, 1f);
            grid.offsetMin = new Vector2(20f, -bottom);
            grid.offsetMax = new Vector2(-20f, -top);
            var view = grid.gameObject.AddComponent<MatchRewardView>();
            view._grid = grid;
            view._font = font;
            view._frame = UnityEngine.Resources.Load<Sprite>(SlotFramePath);
            view._coin = UnityEngine.Resources.Load<Sprite>(CoinIconPath);
            view._empty = view.CreateText(grid, "Empty", 26, TextAnchor.MiddleCenter, new Color(0.75f, 0.75f, 0.75f));
            Stretch(view._empty.rectTransform);
            view._empty.text = Loc.Get("reward.none");
            // The dedicated server reports the rewards to the backend when the result screen closes.
            Text hint = view.CreateText(grid, "Hint", 20, TextAnchor.LowerCenter, new Color(0.8f, 0.8f, 0.8f));
            Stretch(hint.rectTransform);
            view._hint = hint;
            hint.text = Loc.Get("reward.hint");
            if (!ItemDatabase.IsLoaded)
                _ = ItemDatabase.LoadAsync();
            return view;
        }

        /// <summary>Refreshes the slots from the local player's run rewards (called every frame while visible).</summary>
        public void Show(PlayerProgression local)
        {
            CollectEntries(local);
            Layout();
        }

        /// <summary>Shows a fixed reward list (opening a chest): gold first, then real items by template id.</summary>
        public void Show(long gold, IEnumerable<(int ItemId, int Amount)> items)
        {
            _entries.Clear();
            if (gold > 0)
                _entries.Add(new Entry { Gold = true, Amount = gold });
            foreach ((int itemId, int amount) in items)
            {
                if (amount > 0)
                    _entries.Add(new Entry { ItemId = itemId, Amount = amount });
            }

            Layout();
        }

        /// <summary>Hides the "rewards go to the bag" line (when the rewards are already there).</summary>
        public void HideHint()
        {
            if (_hint != null)
                _hint.gameObject.SetActive(false);
        }

        private void Layout()
        {
            if (_shownAt < 0f || _entries.Count != _shownCount)
            {
                _shownAt = Time.unscaledTime;
                _shownCount = _entries.Count;
            }

            float rowWidth = Mathf.Min(_entries.Count, Columns) * (SlotSize + Spacing) - Spacing;
            for (int index = 0; index < _entries.Count; index++)
            {
                Slot slot = GetSlot(index);
                Bind(slot, _entries[index]);
                int column = index % Columns;
                int row = index / Columns;
                slot.Root.anchoredPosition = new Vector2(-rowWidth * 0.5f + SlotSize * 0.5f + column * (SlotSize + Spacing), -row * RowHeight);
                float t = Mathf.Clamp01((Time.unscaledTime - _shownAt - index * PopStagger) / PopSeconds);
                slot.Root.localScale = Vector3.one * (t < 1f ? EaseOutBack(t) : 1f);
            }

            for (int index = _entries.Count; index < _slots.Count; index++)
                _slots[index].Root.gameObject.SetActive(false);
            _empty.gameObject.SetActive(_entries.Count == 0);
        }

        /// <summary>The next time the result opens, the slots pop in again.</summary>
        public void ResetAnimation()
        {
            _shownAt = -1f;
        }

        /// <summary>Gold first, then one entry per real item (several rewards can become the same item).</summary>
        private void CollectEntries(PlayerProgression local)
        {
            _entries.Clear();
            if (local == null)
                return;

            if (local.Gold > 0)
                _entries.Add(new Entry { Gold = true, Amount = local.Gold });

            RunRewardItemMap map = MatchDirector.Config != null ? MatchDirector.Config.RewardItemMap : null;
            foreach (RewardKind kind in ItemKinds)
            {
                for (int tier = 0; tier < RewardRoller.TierCount; tier++)
                {
                    int amount = local.GetItemCount(kind, (RewardTier)tier);
                    if (amount <= 0)
                        continue;

                    int itemId = map != null ? map.GetItemId(kind, (RewardTier)tier) : 0;
                    Entry existing = itemId > 0 ? _entries.Find(entry => entry.ItemId == itemId) : null;
                    if (existing != null)
                    {
                        existing.Amount += amount;
                        continue;
                    }

                    _entries.Add(new Entry { ItemId = itemId, Kind = kind, Tier = (RewardTier)tier, Amount = amount });
                }
            }
        }

        private void Bind(Slot slot, Entry entry)
        {
            ItemDefinition item = entry.ItemId > 0 ? ItemDatabase.Get((ushort)entry.ItemId) : null;
            if (entry.Gold)
            {
                slot.Icon.sprite = _coin;
                slot.Name.text = Loc.Get("currency.gold");
                slot.Name.color = new Color(1f, 0.85f, 0.25f);
            }
            else if (item != null)
            {
                // Same look as the bag: the item's icon and its name in the rarity colour.
                slot.Icon.sprite = item.Icon;
                slot.Name.text = item.GetName();
                slot.Name.color = ItemDisplay.RarityColor(item.Rarity);
            }
            else
            {
                // Unmapped reward (or items not loaded yet): describe it with the run reward's own words.
                slot.Icon.sprite = null;
                slot.Name.text = $"{RewardText.KindName(entry.Kind)} {RewardText.TierName(entry.Tier)}";
                slot.Name.color = RewardText.TierColor(entry.Tier);
            }

            slot.Icon.enabled = slot.Icon.sprite != null;
            slot.Amount.text = $"x{entry.Amount:N0}";
        }

        private Slot GetSlot(int index)
        {
            while (_slots.Count <= index)
            {
                var root = new GameObject("Reward", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                root.SetParent(_grid, false);
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
                root.pivot = new Vector2(0.5f, 1f);
                root.sizeDelta = new Vector2(SlotSize, SlotSize);
                var frame = root.GetComponent<Image>();
                frame.sprite = _frame;
                frame.color = _frame != null ? Color.white : new Color(0.15f, 0.13f, 0.18f, 1f);
                frame.raycastTarget = false;

                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.rectTransform.SetParent(root, false);
                icon.rectTransform.anchorMin = Vector2.zero;
                icon.rectTransform.anchorMax = Vector2.one;
                icon.rectTransform.offsetMin = new Vector2(14f, 14f);
                icon.rectTransform.offsetMax = new Vector2(-14f, -14f);
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                Text amount = CreateText(root, "Amount", 22, TextAnchor.LowerRight, Color.white);
                amount.rectTransform.anchorMin = Vector2.zero;
                amount.rectTransform.anchorMax = Vector2.one;
                amount.rectTransform.offsetMin = new Vector2(4f, 2f);
                amount.rectTransform.offsetMax = new Vector2(-6f, -4f);

                Text name = CreateText(root, "Name", 18, TextAnchor.UpperCenter, Color.white);
                name.rectTransform.anchorMin = new Vector2(0.5f, 0f);
                name.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                name.rectTransform.pivot = new Vector2(0.5f, 1f);
                name.rectTransform.sizeDelta = new Vector2(SlotSize + Spacing, 32f);
                name.rectTransform.anchoredPosition = new Vector2(0f, -2f);
                name.horizontalOverflow = HorizontalWrapMode.Wrap;
                _slots.Add(new Slot { Root = root, Icon = icon, Amount = amount, Name = name });
            }

            Slot slot = _slots[index];
            slot.Root.gameObject.SetActive(true);
            return slot;
        }

        private Text CreateText(Transform parent, string name, int size, TextAnchor alignment, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.rectTransform.SetParent(parent, false);
            text.font = _font != null ? _font : UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            float x = t - 1f;
            return 1f + x * x * ((overshoot + 1f) * x + overshoot);
        }

        private sealed class Entry
        {
            public bool Gold;
            public int ItemId;
            public RewardKind Kind;
            public RewardTier Tier;
            public long Amount;
        }

        private sealed class Slot
        {
            public RectTransform Root;
            public Image Icon;
            public Text Amount;
            public Text Name;
        }
    }
}
