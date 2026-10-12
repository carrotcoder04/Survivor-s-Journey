namespace Network.Photon
{
    /// <summary>
    /// Carries either a parsed backend room response or a user-safe transport failure.
    /// </summary>
    public sealed class RoomApiResult
    {
        public bool IsSuccess { get; }
        public long StatusCode { get; }
        public RoomApiRoom Room { get; }
        public string ErrorMessage { get; }

        private RoomApiResult(bool isSuccess, long statusCode, RoomApiRoom room, string errorMessage)
        {
            IsSuccess = isSuccess;
            StatusCode = statusCode;
            Room = room;
            ErrorMessage = errorMessage;
        }

        public static RoomApiResult Success(long statusCode, RoomApiRoom room)
        {
            return new RoomApiResult(true, statusCode, room, string.Empty);
        }

        public static RoomApiResult Failure(long statusCode, string message)
        {
            return new RoomApiResult(false, statusCode, null, message ?? string.Empty);
        }
    }
}
