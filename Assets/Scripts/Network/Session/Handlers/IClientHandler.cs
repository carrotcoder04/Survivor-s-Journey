namespace Network.Session.Handlers
{
    /// <summary>Handler chạy song song với state của Client, không phụ thuộc client đang ở state nào.</summary>
    public interface IClientHandler : ICoreMessageHandler<MessageTag>
    {
    }
}
