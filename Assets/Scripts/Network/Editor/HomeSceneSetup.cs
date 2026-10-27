using System.Collections.Generic;
using Gameplay;
using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Network.Editor
{
    /// <summary>
    /// Menu: Tools > Network > Setup Home Lobby
    /// Dựng lại UI của scene Home: menu chính (Chơi, Cửa hàng và Nâng cấp để sau), sảnh chờ (danh sách phòng,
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

            var resources = NetworkServicesSetup.GetUiResources();
            var canvas = NetworkServicesSetup.CreateCanvas();
            canvas.name = "HomeCanvas";
            NetworkServicesSetup.CreateBackground(canvas);

            // Menu chính.
            var mainMenu = NetworkServicesSetup.CreateColumn("MainMenu", canvas, resources, new Vector2(720, 720));
            Height(NetworkServicesSetup.CreateText("Title", mainMenu, "Survivor's Journey", 52), 90);
            var characterText = NetworkServicesSetup.CreateText("Character", mainMenu, string.Empty, 32);
            Height(characterText, 60);
            var playButton = NetworkServicesSetup.CreateButton(mainMenu, resources, "PlayButton", "Chơi");
            NetworkServicesSetup.CreateButton(mainMenu, resources, "ShopButton", "Cửa hàng (sắp có)").interactable = false;
            NetworkServicesSetup.CreateButton(mainMenu, resources, "UpgradeButton", "Nâng cấp (sắp có)").interactable = false;
            var status = NetworkServicesSetup.CreateText("Status", mainMenu, string.Empty, 26);
            Height(status, 80);

            // Sảnh chờ.
            var lobby = NetworkServicesSetup.CreateColumn("LobbyPanel", canvas, resources, new Vector2(1100, 920));
            Height(NetworkServicesSetup.CreateText("Title", lobby, "Sảnh chờ", 44), 70);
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

            // Panel phòng.
            var roomPanel = CreateRoomPanel(canvas, resources, lobby.gameObject);

            var controller = new GameObject("HomeController").AddComponent<HomeController>();
            Set(controller, "mainMenuRoot", mainMenu.gameObject);
            Set(controller, "characterText", characterText);
            Set(controller, "playButton", playButton);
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
            scrollObject.AddComponent<LayoutElement>().preferredHeight = 420;
            scrollObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.3f);
            var scroll = scrollObject.GetComponent<ScrollRect>();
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
            item.gameObject.AddComponent<Image>().color = SlotColor;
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
            slot.gameObject.AddComponent<Image>().color = SlotColor;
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
