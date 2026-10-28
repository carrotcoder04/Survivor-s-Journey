using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Network.Editor
{
    /// <summary>
    /// Bộ sprite pixel art dùng cho UI dựng bằng script (Boot, Auth, Home), lấy từ Assets/Clone/PhysicsMaterial2D/Resources.
    /// Sprite thiếu thì giữ nguyên kiểu cũ (màu trơn) và báo warning.
    /// </summary>
    internal static class UiSkin
    {
        private const string Root = "Assets/Clone/PhysicsMaterial2D/Resources/";
        private const string AtlasFolder = Root + "atlas/";
        private const string LargeUiFolder = Root + "texture/largeui/";
        private const string BigIconFolder = Root + "texture/bigicon/";

        // Khung gỗ dùng cho panel chính; ảnh gốc chưa có 9-slice nên đặt border (trái, dưới, phải, trên) khi import.
        private const string PanelFile = "UI_TXNewComer_BG";
        private static readonly Vector4 PanelBorder = new Vector4(76, 14, 76, 40);

        public const float PanelScale = 2f;
        // Chừa chỗ cho dây thừng và chuông trên đầu khung gỗ (40px gốc x PanelScale).
        public const int PanelTopPadding = 96;

        public static readonly Color TextColor = new Color(1f, 0.94f, 0.82f);
        public static readonly Color PlaceholderColor = new Color(1f, 0.94f, 0.82f, 0.45f);
        private static readonly Color BackgroundTint = new Color(0.42f, 0.42f, 0.48f);

        public static Sprite Panel => Large(PanelFile);
        public static Sprite BackgroundTile => Large("UI_TXDeadMan_BG");
        public static Sprite Button => Atlas("btn_retreat_270x89");
        public static Sprite InputFrame => Atlas("UI_PromptBG_0");
        public static Sprite Inset => Atlas("UI_PromptBG");
        public static Sprite ItemSlot => Atlas("UI_EquipSlotOff");
        public static Sprite PlayerSlot => Atlas("UI_TeamSlotBG");
        public static Sprite TitleBanner => Atlas("UI_GShopTitle");
        public static Sprite CheckBox => Atlas("UI_SettingCheckBox");
        public static Sprite CheckMark => Atlas("UI_SettingCheckBox_Check");
        public static Sprite ScrollHandle => Atlas("UI_ScrollBar");
        public static Sprite CloseIcon => Atlas("btn_menuClose_46x46");
        public static Sprite Coin => Atlas("Icon_Coin");

        public static Sprite Atlas(string name) => Load(AtlasFolder + name + ".asset");
        public static Sprite Large(string name) => Load(LargeUiFolder + name + ".png");
        public static Sprite BigIcon(string name) => Load(BigIconFolder + name + ".png");

        /// <summary>Đặt border 9-slice cho khung gỗ (chỉ reimport khi khác).</summary>
        public static void EnsureImportSettings()
        {
            var importer = AssetImporter.GetAtPath(LargeUiFolder + PanelFile + ".png") as TextureImporter;
            if (importer == null || importer.spriteBorder == PanelBorder)
                return;

            importer.spriteBorder = PanelBorder;
            importer.SaveAndReimport();
        }

        /// <summary>Gán sprite 9-slice; scale phóng to pixel art (2 = mỗi pixel gốc thành 2 đơn vị UI).</summary>
        public static bool Sliced(Image image, Sprite sprite, float scale = 1f)
        {
            if (sprite == null)
                return false;

            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / scale;
            image.color = Color.white;
            return true;
        }

        public static bool Tiled(Image image, Sprite sprite, float scale)
        {
            if (sprite == null)
                return false;

            image.sprite = sprite;
            image.type = Image.Type.Tiled;
            image.pixelsPerUnitMultiplier = 1f / scale;
            image.color = BackgroundTint;
            return true;
        }

        /// <summary>Icon giữ tỉ lệ trong layout, không nhận click.</summary>
        public static Image Icon(Transform parent, Sprite sprite, float size)
        {
            var go = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var element = go.GetComponent<LayoutElement>();
            element.preferredWidth = size;
            element.preferredHeight = size;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.enabled = sprite != null;
            return image;
        }

        /// <summary>Ảnh nhân vật trang trí đặt quanh panel, nằm dưới mọi UI khác (gọi trước khi tạo panel).</summary>
        public static void Decoration(Transform canvas, string largeUiName, Vector2 position, float scale)
        {
            var sprite = Large(largeUiName);
            if (sprite == null)
                return;

            var go = new GameObject("Deco_" + largeUiName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = sprite.rect.size * scale;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static Sprite Load(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null)
                Debug.LogWarning("[UiSkin] Missing sprite: " + path);
            return sprite;
        }
    }
}
