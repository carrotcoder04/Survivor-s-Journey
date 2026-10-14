using System;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace Services
{
    public static class GoogleSheetLoader
    {
        // Id của Google Sheet chứa bản dịch (đoạn giữa /d/ và /edit trong link). Sheet phải để
        // "Bất kỳ ai có đường liên kết đều xem được", nếu không Google trả về trang đăng nhập thay vì CSV.
        private const string SpreadsheetId = "1x_i_RMubBmEbLt96A7gHvT65Je6PAEwnqCOykEJKuqk";
        private const string BaseUrl = "https://docs.google.com/spreadsheets/d/" + SpreadsheetId + "/export?format=csv&gid=";
        private const int TimeoutSeconds = 100;

        public static Task<string> GetStringAsync(int gId)
        {
            if (string.IsNullOrEmpty(SpreadsheetId))
            {
                throw new InvalidOperationException("Chưa cấu hình GoogleSheetLoader.SpreadsheetId");
            }

            var completion = new TaskCompletionSource<string>();
            var request = UnityWebRequest.Get(BaseUrl + gId);
            request.timeout = TimeoutSeconds;
            request.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        completion.SetException(new Exception($"GET gid={gId} lỗi: {request.responseCode} {request.error}"));
                    }
                    else if (request.GetResponseHeader("Content-Type")?.StartsWith("text/csv") != true)
                    {
                        completion.SetException(new Exception($"GET gid={gId} không trả về CSV, kiểm tra quyền chia sẻ của sheet"));
                    }
                    else
                    {
                        completion.SetResult(request.downloadHandler.text);
                    }
                }
                finally
                {
                    request.Dispose();
                }
            };
            return completion.Task;
        }
    }
}
