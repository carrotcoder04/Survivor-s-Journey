using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>What a map ping means; the HUD gives each kind its color and label.</summary>
    public enum TeamPingKind : byte
    {
        /// <summary>"Đến đây" - gather / go here.</summary>
        Gather = 0,
        /// <summary>"Nguy hiểm" - danger, enemies here.</summary>
        Danger = 1,
        /// <summary>"Cần hỗ trợ" - help needed here.</summary>
        Help = 2
    }

    /// <summary>A ping a teammate placed on the map, as every peer receives it.</summary>
    public readonly struct TeamPing
    {
        public readonly PlayerRef Sender;
        public readonly Vector2 Position;
        public readonly TeamPingKind Kind;

        public TeamPing(PlayerRef sender, Vector2 position, TeamPingKind kind)
        {
            Sender = sender;
            Position = position;
            Kind = kind;
        }
    }

    /// <summary>A quick-chat line a teammate sent (index into <see cref="MatchDirector.QuickMessages"/>).</summary>
    public readonly struct TeamQuickChat
    {
        public readonly PlayerRef Sender;
        public readonly int MessageIndex;

        public TeamQuickChat(PlayerRef sender, int messageIndex)
        {
            Sender = sender;
            MessageIndex = messageIndex;
        }
    }

    /// <summary>A free-text chat line a teammate sent (already cleaned by the server).</summary>
    public readonly struct TeamChat
    {
        public readonly PlayerRef Sender;
        public readonly string Text;

        public TeamChat(PlayerRef sender, string text)
        {
            Sender = sender;
            Text = text;
        }
    }

    /// <summary>
    /// Team communication in a match: map pings, quick-chat lines and short typed messages. A client asks the server (RPC to
    /// StateAuthority); the server checks the sender is a player of this match, rate-limits them and relays the
    /// ping / line to everybody. Nothing here touches gameplay state. Typed messages are cleaned on the server
    /// (no rich-text tags, no control characters, at most <see cref="MaxChatLength"/> characters) before anyone sees them.
    /// </summary>
    public sealed partial class MatchDirector
    {
        /// <summary>The quick-chat lines, in menu order. The index is what goes over the network.</summary>
        public static readonly string[] QuickMessages =
        {
            "Tập trung lại!",
            "Cần hỗ trợ!",
            "Bảo vệ trụ!",
            "Cẩn thận, quái mạnh!",
            "Đợi mình với!",
            "Làm tốt lắm!",
            "Mình sắp hết mana!",
            "Đi thôi!"
        };

        /// <summary>The quick-chat line in the player's language (key comms.quick.N, falls back to <see cref="QuickMessages"/>).</summary>
        public static string QuickMessageText(int index)
        {
            if (index < 0 || index >= QuickMessages.Length)
                return string.Empty;
            return Localizations.Loc.GetOr("comms.quick." + index, QuickMessages[index]);
        }

        /// <summary>Server rate limit: at most this many pings + lines per player in <see cref="CommsWindowSeconds"/>.</summary>
        public const int CommsPerWindow = 4;
        public const float CommsWindowSeconds = 4f;
        public const int MaxChatLength = 80;
        private const float MaxPingDistance = 500f;

        private readonly Dictionary<PlayerRef, (float WindowStart, int Count)> _commsBudget =
            new Dictionary<PlayerRef, (float, int)>();

        /// <summary>Every client: a teammate (or we) placed a ping.</summary>
        public static event Action<TeamPing> PingReceived;

        /// <summary>Every client: a teammate (or we) sent a quick-chat line.</summary>
        public static event Action<TeamQuickChat> QuickChatReceived;

        /// <summary>Every client: a teammate (or we) sent a typed message.</summary>
        public static event Action<TeamChat> ChatReceived;

        /// <summary>Client: send a typed message (cleaned again by the server).</summary>
        public void RequestChat(string text)
        {
            text = CleanChat(text);
            if (Object != null && Object.IsValid && text.Length > 0)
                RPC_RequestChat(text);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestChat(string text, RpcInfo info = default)
        {
            text = CleanChat(text);
            if (text.Length == 0 || !AllowComms(info.Source))
                return;

            RPC_Chat(info.Source, text);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Chat(PlayerRef sender, string text)
        {
            ChatReceived?.Invoke(new TeamChat(sender, CleanChat(text)));
        }

        // ---------------------------------------------------------------- praise ("Khen" on the result screen)

        /// <summary>Server: players who already praised someone this match (one praise each).</summary>
        private readonly HashSet<PlayerRef> _praiseGiven = new HashSet<PlayerRef>();

        /// <summary>Client, result screen: praise a teammate once per match.</summary>
        public void RequestPraise(PlayerProgression target)
        {
            if (Object != null && Object.IsValid && IsFinished && target != null && target.Object != null)
                RPC_RequestPraise(target.Object.Id);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestPraise(NetworkId target, RpcInfo info = default)
        {
            if (!IsFinished || !info.Source.IsRealPlayer || _praiseGiven.Contains(info.Source))
                return;

            // The sender must be a player of this match, and praise someone else.
            NetworkObject senderObject = Runner.GetPlayerObject(info.Source);
            PlayerProgression receiver = PlayerProgression.FindByObject(target);
            if (senderObject == null || receiver == null || receiver.Object == senderObject)
                return;

            _praiseGiven.Add(info.Source);
            receiver.ServerAddPraise();
        }

        /// <summary>
        /// One line of plain text: control characters and rich-text brackets removed, spaces collapsed, trimmed and
        /// cut to <see cref="MaxChatLength"/> characters.
        /// </summary>
        public static string CleanChat(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var builder = new System.Text.StringBuilder(Math.Min(text.Length, MaxChatLength));
            bool space = false;
            foreach (char character in text)
            {
                if (builder.Length >= MaxChatLength)
                    break;

                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    space = builder.Length > 0;
                    continue;
                }

                if (character == '<' || character == '>')
                    continue;

                if (space)
                {
                    builder.Append(' ');
                    space = false;
                    if (builder.Length >= MaxChatLength)
                        break;
                }

                builder.Append(character);
            }

            return builder.ToString();
        }

        /// <summary>Client: place a ping at a world position.</summary>
        public void RequestPing(Vector2 position, TeamPingKind kind)
        {
            if (Object != null && Object.IsValid && !IsFinished)
                RPC_RequestPing(position, (byte)kind);
        }

        /// <summary>Client: send quick-chat line <paramref name="messageIndex"/>.</summary>
        public void RequestQuickChat(int messageIndex)
        {
            if (Object != null && Object.IsValid && messageIndex >= 0 && messageIndex < QuickMessages.Length)
                RPC_RequestQuickChat((byte)messageIndex);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestPing(Vector2 position, byte kind, RpcInfo info = default)
        {
            if (kind > (byte)TeamPingKind.Help
                || float.IsNaN(position.x) || float.IsNaN(position.y)
                || float.IsInfinity(position.x) || float.IsInfinity(position.y)
                || position.sqrMagnitude > MaxPingDistance * MaxPingDistance
                || !AllowComms(info.Source))
            {
                return;
            }

            RPC_Ping(info.Source, position, kind);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestQuickChat(byte messageIndex, RpcInfo info = default)
        {
            if (messageIndex >= QuickMessages.Length || !AllowComms(info.Source))
                return;

            RPC_QuickChat(info.Source, messageIndex);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Ping(PlayerRef sender, Vector2 position, byte kind)
        {
            PingReceived?.Invoke(new TeamPing(sender, position, (TeamPingKind)kind));
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_QuickChat(PlayerRef sender, byte messageIndex)
        {
            QuickChatReceived?.Invoke(new TeamQuickChat(sender, messageIndex));
        }

        /// <summary>
        /// Server: the sender controls a character in this match and has not used up their budget for the
        /// current window.
        /// </summary>
        private bool AllowComms(PlayerRef sender)
        {
            if (!HasStateAuthority || !sender.IsRealPlayer || Runner.GetPlayerObject(sender) == null)
                return false;

            float now = Time.realtimeSinceStartup;
            if (!_commsBudget.TryGetValue(sender, out var budget) || now - budget.WindowStart >= CommsWindowSeconds)
                budget = (now, 0);

            if (budget.Count >= CommsPerWindow)
                return false;

            _commsBudget[sender] = (budget.WindowStart, budget.Count + 1);
            return true;
        }
    }
}
