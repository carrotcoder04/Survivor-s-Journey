using System;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace Gameplay.Items.Editor
{
    /// <summary>
    /// Menu: Tools > Game Data > Item Editor
    /// Bên trái: danh mục Shop và vật phẩm theo loại. Bên phải: sửa vật phẩm hoặc bảng giá shop.
    /// Thanh công cụ: thêm/xóa vật phẩm, đưa vào shop, nhập và xuất JSON cho server (thư mục GameData của server).
    /// </summary>
    public class ItemEditorWindow : OdinMenuEditorWindow
    {
        private const string ShopMenu = "Shop";
        private const string ItemsMenu = "Vật phẩm";

        [MenuItem("Tools/Game Data/Item Editor")]
        private static void Open()
        {
            var window = GetWindow<ItemEditorWindow>();
            window.titleContent = new GUIContent("Item Editor");
            window.minSize = new Vector2(900, 500);
            window.Show();
        }

        protected override OdinMenuTree BuildMenuTree()
        {
            var tree = new OdinMenuTree(false);
            tree.Config.DrawSearchToolbar = true;
            tree.DefaultMenuStyle.IconSize = 28;
            tree.Add(ShopMenu, ItemDataEditor.LoadOrCreateCatalog());
            foreach (var item in ItemDataEditor.LoadItems())
            {
                var path = $"{ItemsMenu}/{ItemDisplay.TypeName(item.Type)}/{item.Id:D4} {ItemDataEditor.VietnameseName(item)}";
                foreach (var menuItem in tree.Add(path, item))
                {
                    if (ReferenceEquals(menuItem.Value, item) && item.Icon != null)
                        menuItem.Icon = AssetPreview.GetAssetPreview(item.Icon) ?? item.Icon.texture;
                }
            }

            return tree;
        }

        protected override void OnBeginDrawEditors()
        {
            if (MenuTree == null)
                return;

            var selected = MenuTree.Selection.FirstOrDefault();
            SirenixEditorGUI.BeginHorizontalToolbar(MenuTree.Config.SearchToolbarHeight);
            GUILayout.Label(selected != null ? selected.Name : string.Empty);
            GUILayout.FlexibleSpace();

            if (SirenixEditorGUI.ToolbarButton(new GUIContent("+ Vật phẩm")))
                Run(() => Select(ItemDataEditor.CreateItem()));

            if (selected?.Value is ItemDefinition item)
            {
                if (SirenixEditorGUI.ToolbarButton(new GUIContent("Bán trong shop")))
                    Run(() =>
                    {
                        var catalog = ItemDataEditor.LoadOrCreateCatalog();
                        ItemDataEditor.AddShopEntry(catalog, item);
                        AssetDatabase.SaveAssets();
                        Select(catalog);
                    });

                if (SirenixEditorGUI.ToolbarButton(new GUIContent("Xóa"))
                    && EditorUtility.DisplayDialog("Xóa vật phẩm",
                        $"Xóa {item.name} và các món shop đang bán nó?\nItem người chơi đang có vẫn trỏ tới Id {item.Id}.",
                        "Xóa", "Hủy"))
                    Run(() => ItemDataEditor.DeleteItem(item));
            }

            if (SirenixEditorGUI.ToolbarButton(new GUIContent("Kiểm tra")))
                Run(ShowValidation);

            if (SirenixEditorGUI.ToolbarButton(new GUIContent("Nhập JSON")))
                Run(Import);

            if (SirenixEditorGUI.ToolbarButton(new GUIContent("Xuất JSON")))
                Run(Export);

            SirenixEditorGUI.EndHorizontalToolbar();
        }

        private void ShowValidation()
        {
            var items = ItemDataEditor.LoadItems();
            var errors = ItemDataEditor.Validate(items, ItemDataEditor.LoadOrCreateCatalog());
            var missing = ItemDataEditor.MissingTexts(items);
            var message = errors.Count == 0 ? "Dữ liệu hợp lệ." : "Lỗi:\n" + string.Join("\n", errors.Take(15));
            if (missing.Count > 0)
                message += $"\n\n{missing.Count} key chưa có bản dịch (thêm vào Google Sheet):\n" + string.Join("\n", missing.Take(15));
            EditorUtility.DisplayDialog("Kiểm tra dữ liệu", message, "OK");
        }

        private void Import()
        {
            var folder = EditorUtility.OpenFolderPanel("Thư mục chứa items.json và shop.json", ItemDataEditor.ExportFolder, string.Empty);
            if (string.IsNullOrEmpty(folder))
                return;

            ItemDataEditor.ExportFolder = folder;
            ItemDataEditor.Import(folder);
        }

        private void Export()
        {
            var folder = ItemDataEditor.ExportFolder;
            if (string.IsNullOrEmpty(folder) || Event.current.shift)
            {
                // Giữ Shift khi bấm để chọn lại thư mục.
                folder = EditorUtility.OpenFolderPanel("Thư mục GameData của SurvivalsJourneyServer", folder, string.Empty);
                if (string.IsNullOrEmpty(folder))
                    return;

                ItemDataEditor.ExportFolder = folder;
            }

            foreach (var item in ItemDataEditor.LoadItems())
                ItemDataEditor.RenameAsset(item);

            ItemDataEditor.Export(folder);
            EditorUtility.DisplayDialog("Xuất JSON", $"Đã ghi items.json và shop.json vào:\n{folder}\n\nKhởi động lại server để nạp dữ liệu mới.", "OK");
        }

        private void Select(UnityEngine.Object target)
        {
            ForceMenuTreeRebuild();
            EditorApplication.delayCall += () => TrySelectMenuItemWithObject(target);
        }

        private void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Item Editor", e.Message, "OK");
            }
            finally
            {
                ForceMenuTreeRebuild();
            }

            GUIUtility.ExitGUI();
        }
    }
}
