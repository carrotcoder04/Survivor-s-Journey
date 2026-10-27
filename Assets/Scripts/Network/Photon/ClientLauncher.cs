using System;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Client-only entry point for joining a session and requesting lobby actions.
    /// The authoritative session lifecycle remains inside FusionLauncher.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ClientLauncher : MonoBehaviour
    {
        [SerializeField] private FusionLauncher fusionLauncher;

        public bool IsRunning => ResolveFusionLauncher() != null && fusionLauncher.IsRunning;
        public string LastError => ResolveFusionLauncher() != null ? fusionLauncher.LastError : string.Empty;

        public event Action<string> SessionStarted
        {
            add
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionStarted += value;
            }
            remove
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionStarted -= value;
            }
        }

        public event Action<string> SessionFailed
        {
            add
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionFailed += value;
            }
            remove
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionFailed -= value;
            }
        }

        public event Action<string> SessionClosed
        {
            add
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionClosed += value;
            }
            remove
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.SessionClosed -= value;
            }
        }

        public event Action<LobbyManager> LobbyManagerAvailable
        {
            add
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.LobbyManagerAvailable += value;
            }
            remove
            {
                FusionLauncher launcher = ResolveFusionLauncher();
                if (launcher != null)
                    launcher.LobbyManagerAvailable -= value;
            }
        }

        private void Awake()
        {
            ResolveFusionLauncher();
        }

        public bool JoinDedicatedRoom(
            string roomCode,
            string photonRegion,
            string joinTicket)
        {
            FusionLauncher launcher = ResolveFusionLauncher();
            return launcher != null && launcher.JoinDedicatedRoom(
                roomCode,
                photonRegion,
                joinTicket);
        }

        public bool RequestMatchStart()
        {
            FusionLauncher launcher = ResolveFusionLauncher();
            return launcher != null && launcher.RequestMatchStart();
        }

        public void Shutdown()
        {
            ResolveFusionLauncher()?.Shutdown();
        }

        private FusionLauncher ResolveFusionLauncher()
        {
            if (fusionLauncher == null)
                fusionLauncher = GetComponent<FusionLauncher>();
            if (fusionLauncher == null)
                fusionLauncher = FusionLauncher.Active;

            return fusionLauncher;
        }
    }
}
