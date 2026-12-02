using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace Cirak
{
    /// <summary>QR menü sunucusu: /api/sefim/pair, /api/sefim/push, /api/sefim/orders.</summary>
    public sealed class MenuApi
    {
        public sealed class ApiError : Exception
        {
            public readonly int Status;
            public ApiError(int status, string message) : base(message) { Status = status; }
            public bool Unlinked => Status == 401;
        }

        static readonly HttpClient Http;

        static MenuApi()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd($"Runner/{App.Version}");
        }

        /// <summary>"menu.ornek.com" → "https://menu.ornek.com"; sondaki "/" ve yol atılır.</summary>
        public static string NormalizeUrl(string url)
        {
            var u = (url ?? "").Trim();
            if (u.Length == 0) return "";
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u;
            if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return "";
            return uri.GetLeftPart(UriPartial.Authority);
        }

        static Task<Dictionary<string, object>> Post(string baseUrl, string path, object body, string token) =>
            Send(HttpMethod.Post, baseUrl, path, body, token);

        static async Task<Dictionary<string, object>> Send(HttpMethod method, string baseUrl, string path, object body, string token)
        {
            var req = new HttpRequestMessage(method, baseUrl + path);
            if (body != null) req.Content = new StringContent(J.Ser(body), Encoding.UTF8, "application/json");
            if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            HttpResponseMessage res;
            try
            {
                res = await Http.SendAsync(req).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                throw new ApiError(0, "Menü sunucusu zamanında yanıt vermedi. İnternet bağlantısını kontrol edin.");
            }
            catch (HttpRequestException)
            {
                throw new ApiError(0, "Menü sunucusuna ulaşılamadı. İnternet bağlantısını ve menü adresini kontrol edin.");
            }
            var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            var json = J.Obj(text);
            if (!res.IsSuccessStatusCode)
            {
                var msg = J.Str(J.Get(json, "message"));
                if (msg.Length == 0)
                    msg = (int)res.StatusCode == 404 ? "Bu adreste QR menü bulunamadı (menü sunucusu güncel mi?)." : $"Sunucu hatası ({(int)res.StatusCode}).";
                throw new ApiError((int)res.StatusCode, msg);
            }
            if (json.Count == 0) throw new ApiError((int)res.StatusCode, "Bu adres bir QR menü sunucusu gibi yanıt vermedi. Adresi kontrol edin.");
            return json;
        }

        public static async Task<(string token, string restaurant)> Pair(string baseUrl, string code, string device)
        {
            var r = await Post(baseUrl, "/api/sefim/pair", new Dictionary<string, object> { ["code"] = code, ["device"] = device }, null).ConfigureAwait(false);
            var token = J.Str(J.Get(r, "token"));
            if (!token.StartsWith("crk_", StringComparison.Ordinal)) throw new ApiError(500, "Sunucu geçerli bir anahtar vermedi.");
            return (token, J.Str(J.Get(r, "restaurant")));
        }

        public static Task<Dictionary<string, object>> Push(string baseUrl, string token, Dictionary<string, object> body) =>
            Post(baseUrl, "/api/sefim/push", body, token);

        /// <summary>Şefim'e yazılmayı bekleyen QR siparişleri</summary>
        public static Task<Dictionary<string, object>> Orders(string baseUrl, string token) =>
            Send(HttpMethod.Get, baseUrl, "/api/sefim/orders", null, token);

        public static Task<Dictionary<string, object>> WaiterCalls(string baseUrl, string token) =>
            Send(HttpMethod.Get, baseUrl, "/api/sefim/waiter-calls?sefimTable=1", null, token);

        public static Task<Dictionary<string, object>> OrderResult(string baseUrl, string token, Dictionary<string, object> body) =>
            Post(baseUrl, "/api/sefim/orders/result", body, token);
    }
}
