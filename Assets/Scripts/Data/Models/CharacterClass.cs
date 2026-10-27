namespace Data.Models
{
    /// <summary>
    /// Hệ nhân vật, chọn khi tạo nhân vật. Phải khớp SurvivalsJourneyServer.Data.Models.CharacterClass
    /// (cùng thứ tự); thêm hệ mới thì thêm vào cuối ở cả hai bên.
    /// </summary>
    public enum CharacterClass : byte
    {
        /// <summary>Pháp sư.</summary>
        Mage,

        /// <summary>Xạ thủ.</summary>
        Marksman,

        /// <summary>Đấu sĩ.</summary>
        Fighter,

        /// <summary>Đỡ đòn.</summary>
        Tank,
    }
}
