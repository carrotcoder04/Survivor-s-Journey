using NativeTcp = System.Net.Sockets.TcpClient;

namespace Network
{
    /// <summary>Kết nối TCP tới server, dùng MessageTag làm header.</summary>
    public class TcpConnection : Tcp<MessageTag>
    {
        public TcpConnection(NativeTcp socket) : base(socket)
        {
        }
    }
}
