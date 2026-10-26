using UnityEngine;

namespace Network
{
    /// <summary>
    /// Địa chỉ SurvivalsJourneyServer cho một môi trường (Dev / Release).
    /// Không có Master Server nên client kết nối thẳng tới địa chỉ này.
    /// </summary>
    [CreateAssetMenu(fileName = "ServerEnvironment", menuName = "Services/ServerEnvironment")]
    public class ServerEnvironment : ScriptableObject
    {
        [field: SerializeField] public bool IsDev { get; private set; }
        [field: SerializeField] public string Host { get; private set; } = "127.0.0.1";
        [field: SerializeField] public int Port { get; private set; } = 6787;

        public ServerAddress Address => new ServerAddress(Host, Port);
    }
}
