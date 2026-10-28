using System.Collections.Generic;
using Gameplay;
using Gameplay.Shop;
using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Network.Editor
{
    /// <summary>
    /// Menu: Tools > Network > Setup Home Lobby
    /// Dựng lại UI của scene Home: menu chính (Chơi, Cửa hàng, Túi đồ, Kho đồ, Ghép đồ, Nâng cấp), cửa hàng, túi đồ, kho đồ, ghép đồ, nâng cấp, sảnh chờ (danh sách phòng,
    /// làm mới, ghép nhanh, tạo phòng, vào bằng mã) và panel phòng (4 slot, Ready/Start/Rời phòng).
    /// Giữ nguyên FusionNetworkRoot, camera và đèn; bỏ component thiếu script (Room API cũ) trên FusionNetworkRoot.
    /// </summary>
    public static class HomeSceneSetup
    {
        private const string HomeScenePath = "Assets/Scenes/Home.unity";
        private const string NetworkRootName = "FusionNetworkRoot";
        private static readonly HashSet<string> OldUiRoots = new HashSet<string> { "HomeCanvas", "HomeController", "EventSystem", "Canvas" };
        private static readonly Color SlotColor = new Color(1f, 1f, 1f, 0.08f);

        [MenuItem("Tools/Network/Setup Home Lobby")]
        public static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (OldUiRoots.Contains(root.name))
                    Object.DestroyImmediate(root);
            }

            var networkRoot = GameObject.Find(NetworkRootName);
            if (networkRoot == null)
                throw new System.InvalidOperationException($"Missing '{NetworkRootName}' in {HomeScenePath}.");

            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(networkRoot);
            // FusionLauncher tạo DedicatedServerBootstrap riêng (DontDestroyOnLoad) khi chạy ở chế độ server.
            foreach (var bootstrap in networkRoot.GetComponents<DedicatedServerBootstrap>())
                Object.DestroyImmediate(bootstrap);

            var fusionLauncher = networkRoot.GetComponent<FusionLauncher>();
            if (fusionLauncher == null)
                throw new System.InvalidOperationException("FusionNetworkRoot is missing FusionLauncher.");

            var clientLauncher = networkRoot.GetComponent<ClientLauncher>();
            if (clientLauncher == null)
                clientLauncher = networkRoot.AddComponent<ClientLauncher>();
            Set(clientLauncher, "fusionLauncher", fusionLauncher);

            UiSkin.EnsureImportSettings();
            var resources = NetworkServicesSetup.GetUiResources();
            var canvas = NetworkServicesSetup.CreateCanvas();
            canvas.name = "HomeCanvas";
            NetworkServicesSetup.CreateBackground(canvas);
            UiSkin.Decoration(canvas, "UI_oldman", new Vector2(-660, -60), 3f);
            UiSkin.Decoration(canvas, "UI_Octopus", new Vector2(660, -40), 2.2f);

            // Menu chính.
            var mainMenu = NetworkServicesSetup.CreateColumn("MainMenu", canvas, resources, new Vector2(720, 1040));
            NetworkServicesSetup.CreateTitle(mainMenu, "Survivor's Journey", 52, 90);
            var characterText = NetworkServicesSetup.CreateText("Character", mainMenu, string.Empty, 32);
            Height(characterText, 90);
            var playButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "PlayButton", "Chơi");
            var shopButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "ShopButton", "Cửa hàng");
            var inventoryButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "InventoryButton", "Túi đồ");
            var warehouseButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "WarehouseButton", "Kho đồ");
            var fusionButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "FusionButton", "Ghép đồ");
            var upgradeButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "UpgradeButton", "Nâng cấp");
            var status = NetworkServicesSetup.CreateText("Status", mainMenu, string.Empty, 26);
            Height(status, 80);

            // Sảnh chờ.
            var lobby = NetworkServicesSetup.CreateColumn("LobbyPanel", canvas, resources, new Vector2(1100, 1030));
            NetworkServicesSetup.CreateTitle(lobby, "Sảnh chờ", 44, 70);
            var emptyLabel = NetworkServicesSetup.CreateText("EmptyLabel", lobby, "Chưa có phòng nào đang mở", 26);
            Height(emptyLabel, 40);
            var (listContent, itemTemplate) = CreateRoomList(lobby, resources);
            var actions = NetworkServicesSetup.CreateRow("Actions", lobby, 70);
            var refreshButton = NetworkServicesSetup.CreateButton(actions, resources, "RefreshButton", "Làm mới");
            var quickMatchButton = NetworkServicesSetup.CreateButton(actions, resources, "QuickMatchButton", "Ghép nhanh");
            var createButton = NetworkServicesSetup.CreateButton(actions, resources, "CreateButton", "Tạo phòng");
            var joinRow = NetworkServicesSetup.CreateRow("JoinByCode", lobby, 70);
            joinRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var codeInput = NetworkServicesSetup.CreateInput(joinRow, resources, "RoomCodeInput", "Mã phòng (6 số)", InputField.ContentType.IntegerNumber);
            codeInput.characterLimit = 6;
            codeInput.GetComponent<LayoutElement>().flexibleWidth = 1;
            var joinButton = NetworkServicesSetup.CreateButton(joinRow, resources, "JoinButton", "Vào phòng");
            joinButton.GetComponent<LayoutElement>().preferredWidth = 240;
            var backButton = NetworkServicesSetup.CreateButton(lobby, resources, "BackButton", "Quay lại");
            var lobbyStatus = NetworkServicesSetup.CreateText("Status", lobby, string.Empty, 26);
            Height(lobbyStatus, 70);
            lobby.gameObject.SetActive(false);

            var shopPanel = CreateShopPanel(canvas, resources);
            var inventoryPanel = CreateInventoryPanel(canvas, resources);
            var fusionPanel = CreateFusionPanel(canvas, resources);
            var upgradePanel = CreateUpgradePanel(canvas, resources);
            var warehousePanel = CreateWarehousePanel(canvas, resources);

            // Panel phòng.
            var roomPanel = CreateRoomPanel(canvas, resources, lobby.gameObject);

            var controller = new GameObject("HomeController").AddComponent<HomeController>();
            Set(controller, "mainMenuRoot", mainMenu.gameObject);
            Set(controller, "characterText", characterText);
            Set(controller, "playButton", playButton);
            Set(controller, "shopButton", shopButton);
            Set(controller, "inventoryButton", inventoryButton);
            Set(controller, "shopPanel", shopPanel);
            Set(controller, "inventoryPanel", inventoryPanel);
            Set(controller, "fusionButton", fusionButton);
            Set(controller, "fusionPanel", fusionPanel);
            Set(controller, "upgradeButton", upgradeButton);
            Set(controller, "upgradePanel", upgradePanel);
            Set(controller, "warehouseButton", warehouseButton);
            Set(controller, "warehousePanel", warehousePanel);
            Set(controller, "statusText", status);
            Set(controller, "lobbyRoot", lobby.gameObject);
            Set(controller, "roomListContent", listContent);
            Set(controller, "roomItemTemplate", itemTemplate);
            Set(controller, "emptyListLabel", emptyLabel.gameObject);
            Set(controller, "refreshButton", refreshButton);
            Set(controller, "quickMatchButton", quickMatchButton);
            Set(controller, "createButton", createButton);
            Set(controller, "roomCodeInput", codeInput);
            Set(controller, "joinButton", joinButton);
            Set(controller, "backButton", backButton);
            Set(controller, "lobbyStatusText", lobbyStatus);
            Set(controller, "roomPanel", roomPanel);
            Set(controller, "clientLauncher", clientLauncher);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Home] Home lobby UI rebuilt.", controller);
        }

        /// <summary>ScrollView dọc, Content tự giãn theo số phòng; một dòng mẫu (ẩn) để HomeController nhân bản.</summary>
        private static (RectTransform, RoomListItemView) CreateRoomList(Transform parent, DefaultControls.Resources resources)
        {
            var scrollObject = DefaultControls.CreateScrollView(resources);
            scrollObject.name = "RoomList";
            scrollObject.transform.SetParent(parent, false);
            scrollObject.AddComponent<LayoutElement>().preferredHeight = 360;
            var scroll = SkinScrollView(scrollObject);
            scroll.horizontal = false;
            if (scroll.horizontalScrollbar != null)
            {
                Object.DestroyImmediate(scroll.horizontalScrollbar.gameObject);
                scroll.horizontalScrollbar = null;
            }

            var content = scroll.content;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 12, 12);
            layout.spacing = 10;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var item = NetworkServicesSetup.CreateRow("RoomItemTemplate", content, 64);
            SkinOrTint(item.gameObject.AddComponent<Image>(), UiSkin.InputFrame, 1.5f);
            item.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            item.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(16, 8, 4, 4);
            var label = NetworkServicesSetup.CreateText("Label", item, "#000000", 26);
            label.alignment = TextAnchor.MiddleLeft;
            label.GetComponent<LayoutElement>().flexibleWidth = 1;
            var join = NetworkServicesSetup.CreateButton(item, resources, "JoinButton", "Vào");
            join.GetComponent<LayoutElement>().preferredWidth = 160;
            var view = item.gameObject.AddComponent<RoomListItemView>();
            Set(view, "label", label);
            Set(view, "joinButton", join);
            item.gameObject.SetActive(false);
            return (content, view);
        }

        /// <summary>Cửa hàng: tiêu đề + tiền + Đóng, hàng tab loại, lưới vật phẩm bên trái, chi tiết và nút Mua bên phải.</summary>
        private static ShopPanelController CreateShopPanel(Transform canvas, DefaultControls.Resources resources)
        {
            var (container, view) = CreatePanelRoot("ShopPanel", canvas, resources);
            var panel = container.gameObject.AddComponent<ShopPanelController>();
            var (currency, close) = CreateHeader(view, resources, "Cửa hàng");

            var tabsRow = NetworkServicesSetup.CreateRow("Tabs", view, 60);
            var tabNames = new[] { "Tất cả", "Tiêu hao", "Nguyên liệu", "Vũ khí", "Giáp", "Phụ kiện" };
            var tabs = new Button[tabNames.Length];
            for (int i = 0; i < tabNames.Length; i++)
                tabs[i] = NetworkServicesSetup.CreateButton(tabsRow, resources, $"Tab_{i}", tabNames[i]);

            var body = CreateBody(view);
            var (grid, emptyLabel) = CreateGrid(body, resources, new Vector2(190, 230));
            var template = CreateItemSlot("ItemTemplate", grid, 110, 22, 20);
            var detail = CreateDetailColumn(body, resources, out var icon, out var detailName, out var info);
            var price = NetworkServicesSetup.CreateText("Price", detail, string.Empty, 24);
            Height(price, 70);
            var quantityRow = NetworkServicesSetup.CreateRow("Quantity", detail, 64);
            var minus = NetworkServicesSetup.CreateButton(quantityRow, resources, "Minus", "-");
            var quantity = NetworkServicesSetup.CreateInput(quantityRow, resources, "QuantityInput", "1", InputField.ContentType.IntegerNumber);
            quantity.characterLimit = 2;
            var plus = NetworkServicesSetup.CreateButton(quantityRow, resources, "Plus", "+");
            var buy = NetworkServicesSetup.CreateButton(detail, resources, "BuyButton", "Mua");
            var status = NetworkServicesSetup.CreateText("Status", view, string.Empty, 24);
            Height(status, 44);

            Set(panel, "root", view.gameObject);
            Set(panel, "currencyText", currency);
            SetArray(panel, "tabButtons", tabs);
            Set(panel, "gridContent", grid);
            Set(panel, "itemTemplate", template);
            Set(panel, "emptyLabel", emptyLabel.gameObject);
            Set(panel, "detailIcon", icon);
            Set(panel, "detailName", detailName);
            Set(panel, "detailInfo", info);
            Set(panel, "priceText", price);
            Set(panel, "quantityInput", quantity);
            Set(panel, "minusButton", minus);
            Set(panel, "plusButton", plus);
            Set(panel, "buyButton", buy);
            Set(panel, "closeButton", close);
            Set(panel, "statusText", status);
            view.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Túi đồ: 3 ô trang bị và lưới túi bên trái, chi tiết với Trang bị/Tháo và Bán bên phải.</summary>
        private static InventoryPanelController CreateInventoryPanel(Transform canvas, DefaultControls.Resources resources)
        {
            var (container, view) = CreatePanelRoot("InventoryPanel", canvas, resources);
            var panel = container.gameObject.AddComponent<InventoryPanelController>();
            var (currency, close) = CreateHeader(view, resources, "Túi đồ");

            var body = CreateBody(view);
            var left = NetworkServicesSetup.CreateColumn("Left", body, resources, Vector2.zero, withBackground: false);
            left.GetComponent<LayoutElement>().flexibleWidth = 1;
            left.GetComponent<VerticalLayoutGroup>().childForceExpandHeight = false;
            var equipRow = NetworkServicesSetup.CreateRow("Equipped", left, 170);
            equipRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var equipSlots = new ItemSlotView[3];
            for (int i = 0; i < equipSlots.Length; i++)
            {
                equipSlots[i] = CreateItemSlot($"EquipSlot_{i}", equipRow, 90, 20, 18);
                equipSlots[i].gameObject.AddComponent<LayoutElement>().preferredWidth = 170;
            }

            var (grid, emptyLabel) = CreateGrid(left, resources, new Vector2(120, 140));
            Object.DestroyImmediate(emptyLabel.gameObject);
            var template = CreateItemSlot("SlotTemplate", grid, 80, 16, 20);
            var detail = CreateDetailColumn(body, resources, out var icon, out var detailName, out var info);
            var quantity = NetworkServicesSetup.CreateInput(detail, resources, "QuantityInput", "Số lượng bán", InputField.ContentType.IntegerNumber);
            quantity.characterLimit = 4;
            var equip = NetworkServicesSetup.CreateButton(detail, resources, "EquipButton", "Trang bị");
            var sell = NetworkServicesSetup.CreateButton(detail, resources, "SellButton", "Bán");
            var status = NetworkServicesSetup.CreateText("Status", view, string.Empty, 24);
            Height(status, 44);

            Set(panel, "root", view.gameObject);
            Set(panel, "currencyText", currency);
            SetArray(panel, "equipSlots", equipSlots);
            Set(panel, "gridContent", grid);
            Set(panel, "slotTemplate", template);
            Set(panel, "detailIcon", icon);
            Set(panel, "detailName", detailName);
            Set(panel, "detailInfo", info);
            Set(panel, "quantityInput", quantity);
            Set(panel, "equipButton", equip);
            Set(panel, "equipButtonLabel", equip.GetComponentInChildren<Text>());
            Set(panel, "sellButton", sell);
            Set(panel, "closeButton", close);
            Set(panel, "statusText", status);
            view.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Ghép đồ: lưới trang bị trong túi bên trái; các ô đã chọn, thông tin bậc ghép và nút Ghép bên phải.</summary>
        private static EquipmentFusionPanelController CreateFusionPanel(Transform canvas, DefaultControls.Resources resources)
        {
            var (container, view) = CreatePanelRoot("FusionPanel", canvas, resources);
            var panel = container.gameObject.AddComponent<EquipmentFusionPanelController>();
            var (currency, close) = CreateHeader(view, resources, "Ghép đồ");

            var body = CreateBody(view);
            var (grid, emptyLabel) = CreateGrid(body, resources, new Vector2(120, 140));
            Object.DestroyImmediate(emptyLabel.gameObject);
            var template = CreateItemSlot("SlotTemplate", grid, 80, 16, 18);

            var detail = NetworkServicesSetup.CreateColumn("Detail", body, resources, Vector2.zero, withBackground: false);
            SkinOrTint(detail.gameObject.AddComponent<Image>(), UiSkin.Inset, 1f);
            detail.GetComponent<LayoutElement>().preferredWidth = 620;
            detail.GetComponent<LayoutElement>().flexibleWidth = 0;
            var layout = detail.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 12;
            var selectedRow = NetworkServicesSetup.CreateRow("Selected", detail, 170);
            selectedRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            selectedRow.GetComponent<HorizontalLayoutGroup>().spacing = 8;
            var selected = new ItemSlotView[5];
            for (int i = 0; i < selected.Length; i++)
            {
                selected[i] = CreateItemSlot($"Selected_{i}", selectedRow, 80, 16, 16);
                selected[i].gameObject.AddComponent<LayoutElement>().preferredWidth = 108;
            }

            var info = NetworkServicesSetup.CreateText("Info", detail, string.Empty, 24);
            info.alignment = TextAnchor.UpperLeft;
            info.GetComponent<LayoutElement>().flexibleHeight = 1;
            info.GetComponent<LayoutElement>().preferredHeight = 300;
            var buttons = NetworkServicesSetup.CreateRow("Buttons", detail, 70);
            var clear = NetworkServicesSetup.CreateButton(buttons, resources, "ClearButton", "Bỏ chọn");
            var fuse = NetworkServicesSetup.CreateButton(buttons, resources, "FuseButton", "Ghép");
            var status = NetworkServicesSetup.CreateText("Status", view, string.Empty, 24);
            Height(status, 44);

            Set(panel, "root", view.gameObject);
            Set(panel, "currencyText", currency);
            Set(panel, "gridContent", grid);
            Set(panel, "slotTemplate", template);
            SetArray(panel, "selectedSlots", selected);
            Set(panel, "infoText", info);
            Set(panel, "fuseButton", fuse);
            Set(panel, "clearButton", clear);
            Set(panel, "closeButton", close);
            Set(panel, "statusText", status);
            view.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Nâng cấp: lưới trang bị (đang mặc trước, rồi trong túi) bên trái; chỉ số, chi phí và nút Nâng cấp bên phải.</summary>
        private static UpgradePanelController CreateUpgradePanel(Transform canvas, DefaultControls.Resources resources)
        {
            var (container, view) = CreatePanelRoot("UpgradePanel", canvas, resources);
            var panel = container.gameObject.AddComponent<UpgradePanelController>();
            var (currency, close) = CreateHeader(view, resources, "Nâng cấp");

            var body = CreateBody(view);
            var (grid, emptyLabel) = CreateGrid(body, resources, new Vector2(120, 140));
            Object.DestroyImmediate(emptyLabel.gameObject);
            var template = CreateItemSlot("SlotTemplate", grid, 80, 16, 16);
            var detail = CreateDetailColumn(body, resources, out var icon, out var detailName, out var info);
            detail.GetComponent<LayoutElement>().preferredWidth = 620;
            info.GetComponent<LayoutElement>().preferredHeight = 360;
            var upgrade = NetworkServicesSetup.CreateButton(detail, resources, "UpgradeButton", "Nâng cấp");
            var status = NetworkServicesSetup.CreateText("Status", view, string.Empty, 24);
            Height(status, 44);

            Set(panel, "root", view.gameObject);
            Set(panel, "currencyText", currency);
            Set(panel, "gridContent", grid);
            Set(panel, "slotTemplate", template);
            Set(panel, "detailIcon", icon);
            Set(panel, "detailName", detailName);
            Set(panel, "detailInfo", info);
            Set(panel, "upgradeButton", upgrade);
            Set(panel, "closeButton", close);
            Set(panel, "statusText", status);
            view.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Kho đồ: lưới túi bên trái, lưới kho bên phải; dòng dưới là vật phẩm đang chọn, Chuyển và Mở rộng.</summary>
        private static WarehousePanelController CreateWarehousePanel(Transform canvas, DefaultControls.Resources resources)
        {
            var (container, view) = CreatePanelRoot("WarehousePanel", canvas, resources);
            var panel = container.gameObject.AddComponent<WarehousePanelController>();
            var (currency, close) = CreateHeader(view, resources, "Kho đồ");

            var body = CreateBody(view);
            var (bagGrid, template) = CreateLabeledGrid(body, resources, "Bag", "Túi đồ", out _);
            var (warehouseGrid, _) = CreateLabeledGrid(body, resources, "Warehouse", "Kho", out var warehouseTitle, withTemplate: false);

            var actions = NetworkServicesSetup.CreateRow("Actions", view, 70);
            actions.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var selected = NetworkServicesSetup.CreateText("Selected", actions, string.Empty, 26);
            selected.alignment = TextAnchor.MiddleLeft;
            selected.GetComponent<LayoutElement>().flexibleWidth = 1;
            var transfer = NetworkServicesSetup.CreateButton(actions, resources, "TransferButton", "Cất vào kho");
            transfer.GetComponent<LayoutElement>().preferredWidth = 280;
            var expand = NetworkServicesSetup.CreateButton(actions, resources, "ExpandButton", "Mở rộng");
            expand.GetComponent<LayoutElement>().preferredWidth = 440;
            var status = NetworkServicesSetup.CreateText("Status", view, string.Empty, 24);
            Height(status, 44);

            Set(panel, "root", view.gameObject);
            Set(panel, "currencyText", currency);
            Set(panel, "bagContent", bagGrid);
            Set(panel, "warehouseContent", warehouseGrid);
            Set(panel, "slotTemplate", template);
            Set(panel, "warehouseTitle", warehouseTitle);
            Set(panel, "selectedText", selected);
            Set(panel, "transferButton", transfer);
            Set(panel, "transferButtonLabel", transfer.GetComponentInChildren<Text>());
            Set(panel, "expandButton", expand);
            Set(panel, "expandButtonLabel", expand.GetComponentInChildren<Text>());
            Set(panel, "closeButton", close);
            Set(panel, "statusText", status);
            view.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Cột gồm nhãn và lưới ô vật phẩm (ô 120x140); ô mẫu (ẩn) nằm trong lưới đầu tiên.</summary>
        private static (RectTransform, ItemSlotView) CreateLabeledGrid(Transform body, DefaultControls.Resources resources,
            string name, string title, out Text titleText, bool withTemplate = true)
        {
            var column = NetworkServicesSetup.CreateColumn(name, body, resources, Vector2.zero, withBackground: false);
            column.GetComponent<LayoutElement>().flexibleWidth = 1;
            column.GetComponent<VerticalLayoutGroup>().spacing = 8;
            titleText = NetworkServicesSetup.CreateText("Title", column, title, 30);
            Height(titleText, 44);
            var (grid, emptyLabel) = CreateGrid(column, resources, new Vector2(120, 140));
            Object.DestroyImmediate(emptyLabel.gameObject);
            var template = withTemplate ? CreateItemSlot("SlotTemplate", grid, 80, 16, 18) : null;
            return (grid, template);
        }

        /// <summary>Object chứa controller luôn bật (để nhận event), panel hiển thị là con của nó.</summary>
        private static (RectTransform, RectTransform) CreatePanelRoot(string name, Transform canvas, DefaultControls.Resources resources)
        {
            var container = new GameObject(name, typeof(RectTransform));
            container.transform.SetParent(canvas, false);
            NetworkServicesSetup.Stretch((RectTransform)container.transform);
            var view = NetworkServicesSetup.CreateColumn("View", container.transform, resources, new Vector2(1700, 980));
            view.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(48, 48, UiSkin.PanelTopPadding, 36);
            view.GetComponent<VerticalLayoutGroup>().spacing = 14;
            return ((RectTransform)container.transform, view);
        }

        private static (Text, Button) CreateHeader(Transform view, DefaultControls.Resources resources, string title)
        {
            var header = NetworkServicesSetup.CreateRow("Header", view, 70);
            header.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var titleText = NetworkServicesSetup.CreateText("Title", header, title, 40);
            titleText.alignment = TextAnchor.MiddleLeft;
            titleText.GetComponent<LayoutElement>().flexibleWidth = 1;

            // Ô tiền: khung tối, icon vàng bên trái, chữ (vàng + kim cương) bên phải.
            var currencyBox = NetworkServicesSetup.CreateRow("CurrencyBox", header, 70);
            currencyBox.GetComponent<LayoutElement>().preferredWidth = 600;
            var boxLayout = currencyBox.GetComponent<HorizontalLayoutGroup>();
            boxLayout.childForceExpandWidth = false;
            boxLayout.padding = new RectOffset(16, 20, 8, 8);
            boxLayout.spacing = 10;
            var boxImage = currencyBox.gameObject.AddComponent<Image>();
            boxImage.raycastTarget = false;
            if (!UiSkin.Sliced(boxImage, UiSkin.InputFrame, 1.5f))
                boxImage.enabled = false;
            UiSkin.Icon(currencyBox, UiSkin.Coin, 40);
            var currency = NetworkServicesSetup.CreateText("Currency", currencyBox, string.Empty, 28);
            currency.alignment = TextAnchor.MiddleRight;
            currency.GetComponent<LayoutElement>().flexibleWidth = 1;

            // Nút đóng chỉ có dấu X.
            var close = NetworkServicesSetup.CreateButton(header, resources, "CloseButton", "Đóng");
            close.GetComponent<LayoutElement>().preferredWidth = 90;
            if (UiSkin.CloseIcon != null)
            {
                close.GetComponentInChildren<Text>().text = string.Empty;
                var x = UiSkin.Icon(close.transform, UiSkin.CloseIcon, 0);
                Object.DestroyImmediate(x.GetComponent<LayoutElement>());
                x.rectTransform.sizeDelta = new Vector2(36, 36);
            }

            return (currency, close);
        }

        private static RectTransform CreateBody(Transform view)
        {
            var body = NetworkServicesSetup.CreateRow("Body", view, 700);
            body.GetComponent<LayoutElement>().flexibleHeight = 1;
            var layout = body.GetComponent<HorizontalLayoutGroup>();
            layout.childForceExpandWidth = false;
            layout.spacing = 20;
            return body;
        }

        /// <summary>ScrollView dọc với GridLayoutGroup, kèm nhãn "trống" nằm trên lưới.</summary>
        private static (RectTransform, Text) CreateGrid(Transform parent, DefaultControls.Resources resources, Vector2 cellSize)
        {
            var scrollObject = DefaultControls.CreateScrollView(resources);
            scrollObject.name = "Grid";
            scrollObject.transform.SetParent(parent, false);
            var element = scrollObject.AddComponent<LayoutElement>();
            element.flexibleWidth = 1;
            element.flexibleHeight = 1;
            var scroll = SkinScrollView(scrollObject);
            scroll.horizontal = false;
            if (scroll.horizontalScrollbar != null)
            {
                Object.DestroyImmediate(scroll.horizontalScrollbar.gameObject);
                scroll.horizontalScrollbar = null;
            }

            var content = scroll.content;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(12, 12, 12, 12);
            grid.spacing = new Vector2(10, 10);
            grid.cellSize = cellSize;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var empty = NetworkServicesSetup.CreateText("EmptyLabel", scrollObject.transform, "Chưa có vật phẩm", 26);
            Object.DestroyImmediate(empty.GetComponent<LayoutElement>());
            NetworkServicesSetup.Stretch((RectTransform)empty.transform);
            empty.raycastTarget = false;
            empty.gameObject.SetActive(false);
            return (content, empty);
        }

        /// <summary>Ô vật phẩm: nền (đổi màu khi chọn), icon, tên và dòng phụ; cả ô là một nút.</summary>
        private static ItemSlotView CreateItemSlot(string name, Transform parent, float iconSize, int nameSize, int infoSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var background = go.GetComponent<Image>();
            SkinOrTint(background, UiSkin.ItemSlot, 1f);
            go.GetComponent<Button>().targetGraphic = background;
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 8, 6);
            layout.spacing = 2;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            icon.transform.SetParent(go.transform, false);
            icon.GetComponent<LayoutElement>().preferredHeight = iconSize;
            var iconImage = icon.GetComponent<Image>();
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            // Chưa có vật phẩm thì ẩn, tránh ô trắng (ItemSlotView bật lại khi có icon).
            iconImage.enabled = false;

            var itemName = NetworkServicesSetup.CreateText("Name", go.transform, string.Empty, nameSize);
            itemName.GetComponent<LayoutElement>().preferredHeight = nameSize * 2.2f;
            itemName.raycastTarget = false;
            var info = NetworkServicesSetup.CreateText("Info", go.transform, string.Empty, infoSize);
            info.GetComponent<LayoutElement>().preferredHeight = infoSize * 2.2f;
            info.raycastTarget = false;

            var view = go.AddComponent<ItemSlotView>();
            Set(view, "background", background);
            Set(view, "icon", iconImage);
            Set(view, "nameText", itemName);
            Set(view, "infoText", info);
            Set(view, "button", go.GetComponent<Button>());
            return view;
        }

        private static RectTransform CreateDetailColumn(Transform body, DefaultControls.Resources resources,
            out Image icon, out Text itemName, out Text info)
        {
            var detail = NetworkServicesSetup.CreateColumn("Detail", body, resources, Vector2.zero, withBackground: false);
            SkinOrTint(detail.gameObject.AddComponent<Image>(), UiSkin.Inset, 1f);
            // Rộng cố định, phần còn lại dành cho lưới vật phẩm.
            detail.GetComponent<LayoutElement>().preferredWidth = 460;
            detail.GetComponent<LayoutElement>().flexibleWidth = 0;
            var layout = detail.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 20, 20);
            layout.spacing = 12;

            var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconObject.transform.SetParent(detail, false);
            iconObject.GetComponent<LayoutElement>().preferredHeight = 128;
            icon = iconObject.GetComponent<Image>();
            icon.preserveAspect = true;
            icon.enabled = false;

            itemName = NetworkServicesSetup.CreateText("Name", detail, string.Empty, 32);
            Height(itemName, 50);
            info = NetworkServicesSetup.CreateText("Info", detail, string.Empty, 22);
            info.alignment = TextAnchor.UpperLeft;
            info.GetComponent<LayoutElement>().flexibleHeight = 1;
            info.GetComponent<LayoutElement>().preferredHeight = 240;
            return detail;
        }

        private static void SetArray(Object target, string propertyName, Object[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(propertyName)
                           ?? throw new System.InvalidOperationException($"Missing serialized property '{propertyName}' on {target.GetType().Name}.");
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RoomPanelController CreateRoomPanel(Transform canvas, DefaultControls.Resources resources, GameObject lobby)
        {
            var root = new GameObject("RoomPanel", typeof(RectTransform));
            root.transform.SetParent(canvas, false);
            NetworkServicesSetup.Stretch((RectTransform)root.transform);
            var panel = root.AddComponent<RoomPanelController>();

            var view = NetworkServicesSetup.CreateColumn("LobbyView", root.transform, resources, new Vector2(1400, 820));
            var roomCode = NetworkServicesSetup.CreateText("RoomCode", view, "ROOM: 000000", 44);
            Height(roomCode, 70);
            var waiting = NetworkServicesSetup.CreateText("WaitingStatus", view, string.Empty, 28);
            Height(waiting, 60);

            var slotsRow = NetworkServicesSetup.CreateRow("PlayerSlots", view, 340);
            var slots = new RoomPlayerSlotView[LobbyManager.MaxPlayers];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = CreateSlot(slotsRow, resources, i + 1);

            var buttons = NetworkServicesSetup.CreateRow("Buttons", view, 80);
            var ready = NetworkServicesSetup.CreateButton(buttons, resources, "ReadyButton", "READY");
            var start = NetworkServicesSetup.CreateButton(buttons, resources, "StartButton", "START");
            var leave = NetworkServicesSetup.CreateButton(buttons, resources, "LeaveButton", "Rời phòng");
            view.gameObject.SetActive(false);

            Set(panel, "lobbyRoot", view.gameObject);
            Set(panel, "roomCodeText", roomCode);
            Set(panel, "waitingStatusText", waiting);
            Set(panel, "startButton", start);
            Set(panel, "readyButton", ready);
            Set(panel, "readyButtonLabel", ready.GetComponentInChildren<Text>());
            Set(panel, "leaveButton", leave);
            var so = new SerializedObject(panel);
            var entries = so.FindProperty("entryObjects");
            entries.arraySize = 1;
            entries.GetArrayElementAtIndex(0).objectReferenceValue = lobby;
            var slotProperty = so.FindProperty("playerSlots");
            slotProperty.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++)
                slotProperty.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return panel;
        }

        /// <summary>Một slot: tên nhân vật ở trên, hệ và trạng thái Ready ở dưới.</summary>
        private static RoomPlayerSlotView CreateSlot(Transform parent, DefaultControls.Resources resources, int number)
        {
            var slot = NetworkServicesSetup.CreateColumn($"PlayerSlot_{number}", parent, resources, Vector2.zero, withBackground: false);
            SkinOrTint(slot.gameObject.AddComponent<Image>(), UiSkin.PlayerSlot, 1.5f);
            slot.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(12, 12, 24, 24);
            slot.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var name = NetworkServicesSetup.CreateText("PlayerName", slot, string.Empty, 30);
            Height(name, 80);
            var content = NetworkServicesSetup.CreateText("Content", slot, "?", 26);
            Height(content, 120);
            var view = slot.gameObject.AddComponent<RoomPlayerSlotView>();
            Set(view, "contentText", content);
            Set(view, "playerNameText", name);
            return view;
        }

        /// <summary>Nền ScrollView dùng khung tối, thanh cuộn dùng sprite; trả về ScrollRect.</summary>
        private static ScrollRect SkinScrollView(GameObject scrollObject)
        {
            var image = scrollObject.GetComponent<Image>();
            if (!UiSkin.Sliced(image, UiSkin.Inset))
                image.color = new Color(0f, 0f, 0f, 0.3f);

            var scroll = scrollObject.GetComponent<ScrollRect>();
            var scrollbar = scroll.verticalScrollbar;
            if (scrollbar != null && UiSkin.ScrollHandle != null)
            {
                scrollbar.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);
                UiSkin.Sliced((Image)scrollbar.targetGraphic, UiSkin.ScrollHandle, 2f);
            }

            return scroll;
        }

        private static void SkinOrTint(Image image, Sprite sprite, float scale)
        {
            if (!UiSkin.Sliced(image, sprite, scale))
                image.color = SlotColor;
        }

        private static void Height(Text text, float height)
        {
            text.GetComponent<LayoutElement>().preferredHeight = height;
        }

        private static void Set(Object target, string propertyName, Object value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(propertyName)
                           ?? throw new System.InvalidOperationException($"Missing serialized property '{propertyName}' on {target.GetType().Name}.");
            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
