using System;
using System.Collections.Generic;
using System.Linq;
using Data.Models;
using Network;
using Network.Messages;
using Services;
using UnityEditor;
using UnityEngine;

namespace Gameplay.Items.Editor
{
    /// <summary>
    /// Menu: Tools > Game Data > Admin Cheat
    /// Lệnh cheat cho admin khi đang Play trong Editor (đã đăng nhập và vào game): thêm item vào túi,
    /// cộng/trừ vàng và kim cương. Quyền do server quyết định (Admin trong appsettings); lệnh bị từ chối thì hiện lỗi server trả về.
    /// </summary>
    public class AdminCheatWindow : EditorWindow
    {
        /// <summary>Tên, nhãn và vùng icon tính một lần khi tải: VietnameseName quét asset Language mỗi lần gọi, quá nặng cho OnGUI.</summary>
        private sealed class Row
        {
            public ItemDefinition Item;
            public string Name;
            public string Label;
            public string SearchText;
            public Texture Icon;
            public Rect IconUv;
        }

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Row> _visible = new List<Row>();
        private string _visibleFilter;
        private NetworkManager _subscribed;
        private Vector2 _scroll;
        private string _search = string.Empty;
        private Row _selected;
        private int _quantity = 1;
        private long _amount = 10000;
        private string _status = string.Empty;
        private bool _busy;

        [MenuItem("Tools/Game Data/Admin Cheat")]
        private static void Open()
        {
            var window = GetWindow<AdminCheatWindow>();
            window.titleContent = new GUIContent("Admin Cheat");
            window.minSize = new Vector2(420, 480);
            window.Show();
        }

        private void OnEnable()
        {
            LoadItems();
            EditorApplication.update += Poll;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Poll;
            Unsubscribe();
        }

        private void LoadItems()
        {
            _rows.Clear();
            _selected = null;
            _visibleFilter = null;
            foreach (var item in ItemDataEditor.LoadItems())
            {
                var name = ItemDataEditor.VietnameseName(item);
                var sprite = item.Icon;
                var texture = sprite != null ? sprite.texture : null;
                var uv = texture != null
                    ? new Rect(sprite.textureRect.x / texture.width, sprite.textureRect.y / texture.height,
                        sprite.textureRect.width / texture.width, sprite.textureRect.height / texture.height)
                    : default;
                _rows.Add(new Row
                {
                    Item = item,
                    Name = name,
                    Label = $"{item.Id:D4}  {name}  [{ItemDisplay.TypeName(item.Type)}]",
                    SearchText = $"{item.Id} {name}".ToLowerInvariant(),
                    Icon = texture,
                    IconUv = uv,
                });
            }
        }

        private List<Row> Filtered(string filter)
        {
            if (_visibleFilter == filter)
                return _visible;

            _visibleFilter = filter;
            _visible.Clear();
            var lower = filter.ToLowerInvariant();
            foreach (var row in _rows)
            {
                if (lower.Length == 0 || row.SearchText.Contains(lower))
                    _visible.Add(row);
            }

            return _visible;
        }

        private static NetworkManager Manager
            => Application.isPlaying && GameServices.Instance != null ? GameServices.Instance.NetworkManager : null;

        /// <summary>Gắn event vào NetworkManager hiện tại (đổi mỗi lần vào Play) và vẽ lại khi trạng thái mạng đổi.</summary>
        private void Poll()
        {
            var manager = Manager;
            if (manager != _subscribed)
            {
                Unsubscribe();
                if (manager != null)
                {
                    manager.OnCheatResult += HandleCheatResult;
                    manager.OnAdminInfo += HandleAdminInfo;
                    manager.OnCharacterItemsChanged += Repaint;
                    manager.GetAdminInfo();
                }

                _subscribed = manager;
                _busy = false;
                Repaint();
            }
        }

        private void Unsubscribe()
        {
            if (_subscribed == null)
                return;

            _subscribed.OnCheatResult -= HandleCheatResult;
            _subscribed.OnAdminInfo -= HandleAdminInfo;
            _subscribed.OnCharacterItemsChanged -= Repaint;
            _subscribed = null;
        }

        private void HandleAdminInfo(AdminInfo info)
        {
            Repaint();
        }

        private void HandleCheatResult(InventoryResult result)
        {
            _busy = false;
            _status = result.Success
                ? "Xong."
                : result.Messages != null && result.Messages.Length > 0 ? result.Messages[0] : "Thất bại.";
            Repaint();
        }

        private void OnGUI()
        {
            var manager = Manager;
            if (manager == null || !manager.IsReady)
            {
                EditorGUILayout.HelpBox("Bấm Play, đăng nhập và vào Home rồi mới dùng được.", MessageType.Info);
                return;
            }

            var character = manager.MyCharacter;
            EditorGUILayout.LabelField(character != null
                ? $"{character.Name}   Vàng: {character.Gold:N0}   Kim cương: {character.Gem:N0}"
                : "Chưa có nhân vật");
            if (!manager.IsAdmin)
                EditorGUILayout.HelpBox("Server chưa xác nhận tài khoản này là admin (Admin:UserIds hoặc Admin:AllowAll trong appsettings).", MessageType.Warning);

            EditorGUI.BeginDisabledGroup(_busy);
            DrawCurrency(manager);
            EditorGUILayout.Space();
            DrawItems(manager);
            EditorGUI.EndDisabledGroup();

            if (_status.Length > 0)
                EditorGUILayout.HelpBox(_status, MessageType.None);
        }

        private void DrawCurrency(NetworkManager manager)
        {
            EditorGUILayout.LabelField("Tiền", EditorStyles.boldLabel);
            _amount = EditorGUILayout.LongField("Số tiền", _amount);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Vàng")) Send(manager.CheatCurrency(CurrencyType.Gold, Math.Abs(_amount)), "Đang cộng vàng...");
            if (GUILayout.Button("- Vàng")) Send(manager.CheatCurrency(CurrencyType.Gold, -Math.Abs(_amount)), "Đang trừ vàng...");
            if (GUILayout.Button("+ Kim cương")) Send(manager.CheatCurrency(CurrencyType.Gem, Math.Abs(_amount)), "Đang cộng kim cương...");
            if (GUILayout.Button("- Kim cương")) Send(manager.CheatCurrency(CurrencyType.Gem, -Math.Abs(_amount)), "Đang trừ kim cương...");
            EditorGUILayout.EndHorizontal();
        }

        private void DrawItems(NetworkManager manager)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Vật phẩm", EditorStyles.boldLabel, GUILayout.Width(80));
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("Tải lại", GUILayout.Width(60)))
                LoadItems();
            EditorGUILayout.EndHorizontal();

            var filter = _search?.Trim() ?? string.Empty;
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
            foreach (var row in Filtered(filter))
            {
                var style = row == _selected ? EditorStyles.helpBox : GUIStyle.none;
                EditorGUILayout.BeginHorizontal(style);
                var rect = GUILayoutUtility.GetRect(24, 24, GUILayout.Width(24));
                if (row.Icon != null && Event.current.type == EventType.Repaint)
                    GUI.DrawTextureWithTexCoords(rect, row.Icon, row.IconUv);

                if (GUILayout.Button(row.Label, EditorStyles.label, GUILayout.Height(24)))
                {
                    _selected = row;
                    _quantity = row.Item.MaxStack > 1 ? row.Item.MaxStack : 1;
                    GUI.FocusControl(null);
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            EditorGUI.BeginDisabledGroup(_selected == null);
            EditorGUILayout.BeginHorizontal();
            _quantity = Mathf.Max(1, EditorGUILayout.IntField("Số lượng", _quantity));
            if (GUILayout.Button("Thêm vào túi", GUILayout.Width(120)))
                Send(manager.CheatItem(_selected.Item.Id, _quantity), $"Đang thêm {_quantity} {_selected.Name}...");
            EditorGUILayout.EndHorizontal();
            EditorGUI.EndDisabledGroup();
        }

        private void Send(bool sent, string busyStatus)
        {
            _status = sent ? busyStatus : "Chưa kết nối tới server.";
            _busy = sent;
        }
    }
}
