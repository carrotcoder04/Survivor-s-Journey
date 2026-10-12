namespace Network.Photon
{
    /// <summary>
    /// Represents the result of acquiring a client credential for the room backend.
    /// </summary>
    public sealed class PlayerSessionTicketResult
    {
        public bool IsSuccess { get; }
        public string SessionTicket { get; }
        public string ErrorMessage { get; }

        private PlayerSessionTicketResult(bool isSuccess, string sessionTicket, string errorMessage)
        {
            IsSuccess = isSuccess;
            SessionTicket = sessionTicket ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
        }

        public static PlayerSessionTicketResult Success(string sessionTicket)
        {
            return new PlayerSessionTicketResult(true, sessionTicket, string.Empty);
        }

        public static PlayerSessionTicketResult Failure(string errorMessage)
        {
            return new PlayerSessionTicketResult(false, string.Empty, errorMessage);
        }
    }
}
