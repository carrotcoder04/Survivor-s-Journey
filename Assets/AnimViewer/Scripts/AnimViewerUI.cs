using System.Collections.Generic;
using System.IO;
using System.Linq;
using AnimViewer.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AnimViewer
{
    /// <summary>
    /// Builds the whole landscape UI in code: category tabs, Prev / dropdown / Next, one button per clip,
    /// Loop, speed and Reset view. The camera viewport is shrunk to the free area between the bars.
    /// </summary>
    public sealed class AnimViewerUI : MonoBehaviour
    {
        private const float TopBar = 90f;
        private const float NavBar = 80f;
        private const float NameBar = 60f;
        private const float SideWidth = 420f;
        private const float BottomBar = 80f;
        private const float RowHeight = 64f;

        private static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f };
        private static readonly Color ButtonColor = new Color(0.22f, 0.22f, 0.22f, 0.95f);
        private static readonly Color ActiveColor = new Color(0.95f, 0.6f, 0.15f, 1f);
        private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.45f);

        [SerializeField] private AnimViewerCatalog catalog;
        [SerializeField] private AnimViewerStage stage;
        [SerializeField] private AnimViewerCameraControl cameraControl;

        private readonly List<Image> _tabImages = new List<Image>();
        private readonly List<Image> _clipImages = new List<Image>();
        private readonly List<Image> _speedImages = new List<Image>();

        private RectTransform _canvasRect;
        private RectTransform _clipContent;
        private TMP_Dropdown _dropdown;
        private TextMeshProUGUI _counter;
        private TextMeshProUGUI _nameLabel;
        private TextMeshProUGUI _noClips;
        private TextMeshProUGUI _loopLabel;
        private Image _loopImage;
        private int _tab;
        private int _index;

        private void Awake()
        {
            BuildUi();
            stage.ContentChanged += OnContentChanged;
            stage.ClipChanged += RefreshClipHighlight;
        }

        private void Start()
        {
            FitCameraViewport();
            if (catalog == null || catalog.Categories.Count == 0)
            {
                _nameLabel.text = "Catalog rỗng: chạy Tools/Anim Viewer/Rebuild Catalog";
                return;
            }

            SelectTab(0);
        }

        private void OnDestroy()
        {
            if (stage == null)
                return;
            stage.ContentChanged -= OnContentChanged;
            stage.ClipChanged -= RefreshClipHighlight;
        }

        private void SelectTab(int tab)
        {
            _tab = tab;
            for (int i = 0; i < _tabImages.Count; i++)
                _tabImages[i].color = i == tab ? ActiveColor : ButtonColor;

            _dropdown.ClearOptions();
            _dropdown.AddOptions(catalog.Categories[tab].resourcePaths.Select(Path.GetFileName).ToList());
            ShowIndex(0);
        }

        private void ShowIndex(int index)
        {
            string[] paths = catalog.Categories[_tab].resourcePaths;
            if (paths.Length == 0)
                return;

            _index = AnimViewerRules.WrapIndex(index, paths.Length);
            _dropdown.SetValueWithoutNotify(_index);
            _counter.text = $"{_index + 1}/{paths.Length}";
            _nameLabel.text = Path.GetFileName(paths[_index]);
            stage.Show(paths[_index]);
        }

        private void OnContentChanged()
        {
            cameraControl.Frame(stage.ContentBounds);

            foreach (Image image in _clipImages)
                Destroy(image.gameObject);
            _clipImages.Clear();

            for (int i = 0; i < stage.Clips.Count; i++)
            {
                int clipIndex = i;
                AnimationClip clip = stage.Clips[i];
                Image button = CreateButton(_clipContent, $"{clip.name}  {clip.length:0.00}s", 0f, () => stage.PlayClip(clipIndex));
                // Clip names are long ("HiddenBoss_Attack1Ready_Animation"): shrink to fit before truncating.
                TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>();
                label.enableAutoSizing = true;
                label.fontSizeMin = 18f;
                label.fontSizeMax = 30f;
                _clipImages.Add(button);
            }

            _noClips.gameObject.SetActive(stage.Clips.Count == 0);
            RefreshClipHighlight();
        }

        private void RefreshClipHighlight()
        {
            for (int i = 0; i < _clipImages.Count; i++)
                _clipImages[i].color = i == stage.CurrentClip ? ActiveColor : ButtonColor;
        }

        private void ToggleLoop()
        {
            stage.Loop = !stage.Loop;
            _loopLabel.text = stage.Loop ? "Loop: ON" : "Loop: OFF";
            _loopImage.color = stage.Loop ? ActiveColor : ButtonColor;
        }

        private void SetSpeed(int speedIndex)
        {
            stage.Speed = Speeds[speedIndex];
            for (int i = 0; i < _speedImages.Count; i++)
                _speedImages[i].color = i == speedIndex ? ActiveColor : ButtonColor;
        }

        private void FitCameraViewport()
        {
            // Bars are in canvas units; the canvas rect is the screen in those same units.
            Vector2 size = _canvasRect.rect.size;
            if (size.x <= 0f || size.y <= 0f)
                return;

            float bottom = BottomBar / size.y;
            float top = (TopBar + NavBar + NameBar) / size.y;
            cameraControl.GetComponent<Camera>().rect = new Rect(0f, bottom, 1f - SideWidth / size.x, 1f - top - bottom);
        }

        // ---------- UI construction ----------

        private void BuildUi()
        {
            var canvasObject = new GameObject("AnimViewerCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasRect = (RectTransform)canvasObject.transform;

            // Top: category tabs, scrolls sideways.
            RectTransform tabBar = CreatePanel(_canvasRect, "Tabs", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -TopBar), Vector2.zero);
            RectTransform tabContent = CreateScroll(tabBar, horizontal: true);
            for (int i = 0; i < catalog.Categories.Count; i++)
            {
                int tab = i;
                AnimViewerCatalog.Category category = catalog.Categories[i];
                _tabImages.Add(CreateButton(tabContent, $"{category.name} ({category.resourcePaths.Length})", 0f, () => SelectTab(tab)));
            }

            // Row 2: Prev, prefab dropdown, Next, counter.
            RectTransform nav = CreatePanel(_canvasRect, "Nav", new Vector2(0f, 1f), Vector2.one,
                new Vector2(0f, -TopBar - NavBar), new Vector2(0f, -TopBar));
            HorizontalLayoutGroup navLayout = AddRowLayout(nav.gameObject);
            navLayout.childAlignment = TextAnchor.MiddleLeft;
            CreateButton(nav, "< Prev", 180f, () => ShowIndex(_index - 1));
            _dropdown = CreateDropdown(nav, 600f);
            _dropdown.onValueChanged.AddListener(ShowIndex);
            CreateButton(nav, "Next >", 180f, () => ShowIndex(_index + 1));
            _counter = CreateText(nav, "0/0", 32, TextAlignmentOptions.MidlineLeft);
            _counter.gameObject.AddComponent<LayoutElement>().preferredWidth = 200f;

            // Prefab name above the view area.
            _nameLabel = CreateText(_canvasRect, "", 40, TextAlignmentOptions.Center);
            SetRect(_nameLabel.rectTransform, new Vector2(0f, 1f), Vector2.one,
                new Vector2(0f, -TopBar - NavBar - NameBar), new Vector2(-SideWidth, -TopBar - NavBar));

            // Right column: one button per clip.
            RectTransform side = CreatePanel(_canvasRect, "Clips", new Vector2(1f, 0f), Vector2.one,
                new Vector2(-SideWidth, BottomBar), new Vector2(0f, -TopBar - NavBar));
            _clipContent = CreateScroll(side, horizontal: false);
            _noClips = CreateText(_clipContent, "Không có anim", 32, TextAlignmentOptions.Center);
            _noClips.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
            _noClips.gameObject.SetActive(false);

            // Bottom: Loop, speeds, Reset view.
            RectTransform bottom = CreatePanel(_canvasRect, "Playback", Vector2.zero, new Vector2(1f, 0f),
                Vector2.zero, new Vector2(0f, BottomBar));
            AddRowLayout(bottom.gameObject).childAlignment = TextAnchor.MiddleLeft;
            _loopImage = CreateButton(bottom, "Loop: ON", 220f, ToggleLoop);
            _loopImage.color = ActiveColor;
            _loopLabel = _loopImage.GetComponentInChildren<TextMeshProUGUI>();
            for (int i = 0; i < Speeds.Length; i++)
            {
                int speedIndex = i;
                _speedImages.Add(CreateButton(bottom, $"{Speeds[i]:0.##}x", 140f, () => SetSpeed(speedIndex)));
            }
            CreateButton(bottom, "Reset view", 220f, () => cameraControl.ResetView());
            SetSpeed(System.Array.IndexOf(Speeds, 1f));
        }

        private static RectTransform CreatePanel(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            panel.GetComponent<Image>().color = PanelColor;
            var rect = (RectTransform)panel.transform;
            SetRect(rect, anchorMin, anchorMax, offsetMin, offsetMax);
            return rect;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        /// <summary>Fills <paramref name="parent"/> with a masked ScrollRect and returns its auto-sized content.</summary>
        private static RectTransform CreateScroll(RectTransform parent, bool horizontal)
        {
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(parent, false);
            var viewportRect = (RectTransform)viewport.transform;
            SetRect(viewportRect, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewportRect, false);
            var contentRect = (RectTransform)content.transform;
            var fitter = content.AddComponent<ContentSizeFitter>();

            HorizontalOrVerticalLayoutGroup layout;
            if (horizontal)
            {
                SetRect(contentRect, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
                contentRect.pivot = new Vector2(0f, 0.5f);
                layout = content.AddComponent<HorizontalLayoutGroup>();
                layout.childControlHeight = true;
                layout.childForceExpandHeight = true;
                layout.childControlWidth = true;
                layout.childForceExpandWidth = false;
                fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            else
            {
                SetRect(contentRect, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
                contentRect.pivot = new Vector2(0.5f, 1f);
                layout = content.AddComponent<VerticalLayoutGroup>();
                layout.childControlWidth = true;
                layout.childForceExpandWidth = true;
                layout.childControlHeight = true;
                layout.childForceExpandHeight = false;
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            layout.spacing = 8f;

            var scroll = parent.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewportRect;
            scroll.content = contentRect;
            scroll.horizontal = horizontal;
            scroll.vertical = !horizontal;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return contentRect;
        }

        private static HorizontalLayoutGroup AddRowLayout(GameObject row)
        {
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            return layout;
        }

        /// <summary>Button with a centered label; width 0 lets the layout size it from the label.</summary>
        private static Image CreateButton(RectTransform parent, string label, float width, UnityAction onClick)
        {
            var buttonObject = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(parent, false);
            var image = buttonObject.GetComponent<Image>();
            image.color = ButtonColor;
            buttonObject.GetComponent<Button>().onClick.AddListener(onClick);

            TextMeshProUGUI text = CreateText((RectTransform)buttonObject.transform, label, 30, TextAlignmentOptions.Center);
            SetRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-16f, 0f));

            var element = buttonObject.GetComponent<LayoutElement>();
            element.preferredHeight = RowHeight;
            element.preferredWidth = width > 0f ? width : text.preferredWidth + 32f;
            return image;
        }

        private static TextMeshProUGUI CreateText(RectTransform parent, string value, float size, TextAlignmentOptions alignment)
        {
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);
            var text = textObject.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static TMP_Dropdown CreateDropdown(RectTransform parent, float width)
        {
            GameObject dropdownObject = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
            dropdownObject.transform.SetParent(parent, false);
            dropdownObject.AddComponent<LayoutElement>().preferredWidth = width;

            var dropdown = dropdownObject.GetComponent<TMP_Dropdown>();
            dropdown.captionText.fontSize = 30;
            dropdown.itemText.fontSize = 30;

            // Bigger touch targets: taller list and items.
            dropdown.template.sizeDelta = new Vector2(dropdown.template.sizeDelta.x, 720f);
            var content = (RectTransform)dropdown.template.Find("Viewport/Content");
            content.sizeDelta = new Vector2(content.sizeDelta.x, RowHeight);
            var item = (RectTransform)content.GetChild(0);
            item.sizeDelta = new Vector2(item.sizeDelta.x, RowHeight);
            return dropdown;
        }
    }
}
