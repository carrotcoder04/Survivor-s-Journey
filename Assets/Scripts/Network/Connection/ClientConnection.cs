using System;
using UnityEngine;

namespace Network
{
    /// <summary>Lớp cha chung cho kết nối đang handshake và kết nối đã vào game.</summary>
    public abstract class ClientConnection : BaseClient<MessageTag>, IRequester<MessageTag>
    {
        public TcpConnection Connection { get; protected set; }

        public bool IsConnected => Connection != null && Connection.IsConnected;

        /// <summary>Cho phép gọi thẳng client.MemSend(tag, ...) / client.Request(...).</summary>
        public void Send(Span<byte> data)
        {
            // Đang mất kết nối (chờ kết nối lại) thì bỏ qua thay vì ghi vào socket đã đóng.
            if (IsConnected)
            {
                Connection.Send(data);
            }
        }

        public void AddRequest(MessageTag tag, Action<IReader> response, int timeoutMilliseconds = 0,
            Action<Exception> onError = null)
        {
            AddRequest(Connection, tag, response, timeoutMilliseconds, onError);
        }

        public void Disconnect()
        {
            Connection?.Disconnect();
        }

        protected override void OnError(IProtocol<MessageTag> protocol, Exception ex)
        {
            Debug.LogException(ex);
        }
    }
}
