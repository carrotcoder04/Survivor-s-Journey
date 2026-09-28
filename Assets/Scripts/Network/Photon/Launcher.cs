using System.Threading.Tasks;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Kết nối Photon Fusion (Shared Mode) và spawn Player cho client hiện tại.
    /// </summary>
    public class Launcher : SimulationBehaviour, IPlayerJoined, IPlayerLeft
    {

        [SerializeField] private NetworkObject playerPrefab;
        [SerializeField] private string roomName = "SurvivorRoom";
        [SerializeField] private float spawnRadius = 3f;

        [SerializeField] private NetworkRunner runner;

        private async void Start()
        {
            var result = await runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Shared,
                SessionName = roomName
            });
            if (!result.Ok)
            {
                Debug.LogError($"[Launcher] Kết nối thất bại: {result.ShutdownReason}");
                return;
            }
            Debug.Log($"[Launcher] Đã vào phòng '{roomName}' - Player {runner.LocalPlayer}");
            Vector3 spawnPos = Random.insideUnitCircle * spawnRadius;
            runner.Spawn(playerPrefab, spawnPos, Quaternion.identity, runner.LocalPlayer);
        }

        // Fusion tự gọi khi có người vào phòng (kể cả chính mình)
        public void PlayerJoined(PlayerRef player)
        {
            if (player == Runner.LocalPlayer) return;
            Debug.Log($"[Launcher] Player {player} đã vào phòng");
        }

        // Fusion tự gọi khi có người rời phòng
        public void PlayerLeft(PlayerRef player)
        {
            Debug.Log($"[Launcher] Player {player} đã rời phòng");
        }
    }
}
