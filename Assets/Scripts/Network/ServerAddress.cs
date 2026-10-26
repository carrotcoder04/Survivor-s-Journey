using System;
using UnityEngine;

namespace Network
{
    [Serializable]
    public class ServerAddress
    {
        [field: SerializeField] public string Host { get; private set; }
        [field: SerializeField] public int Port { get; private set; }

        public ServerAddress(string host, int port)
        {
            Host = host;
            Port = port;
        }

        public override string ToString()
        {
            return $"{Host}:{Port}";
        }
    }
}
