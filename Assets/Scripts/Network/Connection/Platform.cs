using UnityEngine;

namespace Network
{
    /// <summary>Nền tảng gửi lên server khi kết nối. Phải giữ đúng thứ tự với SurvivalsJourneyServer.Network.Platform bên server.</summary>
    public enum Platform : byte
    {
        Unknown,
        Android,
        IOS,
        Windows,
        MacOS,
        Linux,
        WebGL,
        Editor,
    }

    public static class PlatformUtils
    {
        public static Platform Current
        {
            get
            {
                if (Application.isEditor)
                {
                    return Platform.Editor;
                }

                return Application.platform switch
                {
                    RuntimePlatform.Android => Platform.Android,
                    RuntimePlatform.IPhonePlayer => Platform.IOS,
                    RuntimePlatform.WindowsPlayer => Platform.Windows,
                    RuntimePlatform.OSXPlayer => Platform.MacOS,
                    RuntimePlatform.LinuxPlayer => Platform.Linux,
                    RuntimePlatform.WebGLPlayer => Platform.WebGL,
                    _ => Platform.Unknown,
                };
            }
        }
    }
}
