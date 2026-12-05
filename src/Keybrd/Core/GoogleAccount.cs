using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Keybrd.Core
{
    /// <summary>
    /// Вхід через Google і сховище в Google Диску користувача.
    ///
    /// Програма просить мінімум: доступ лише до власної прихованої папки на Диску (appDataFolder)
    /// та адресу пошти, щоб показати, хто увійшов. Інших файлів користувача вона не бачить.
    /// Пароль вводиться в браузері на сторінці Google і до програми не потрапляє.
    /// Ключ входу зберігається у файлі account.dat поруч з exe, зашифрований засобами Windows
    /// для поточного користувача цього комп'ютера: на іншому комп'ютері файл не відкриється,
    /// там треба увійти ще раз.
    /// </summary>
    public static class GoogleAccount
    {
        // Ідентифікатор застосунку з Google Cloud Console (тип «Desktop app»).
        // Для програм на комп'ютері Google не вважає «секрет» таємницею: його неможливо сховати в exe.
        // У вихідному коді ключів немає: під час збірки в exe вбудовується файл client_secret*.json
        // з папки tools (його завантажують з Google Cloud Console; у репозиторій він не потрапляє).
        // Хто збирає програму сам без такого файлу, отримує збірку без входу через Google.
        public static readonly string ClientId, ClientSecret;

        static GoogleAccount()
        {
            ClientId = ClientSecret = "";
            try
            {
                using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Keybrd.google.json"))
                {
                    if (s == null) return;
                    using (var r = new StreamReader(s, Encoding.UTF8))
                    {
                        var root = Json.Parse(r.ReadToEnd()) as IDictionary<string, object>;
                        var d = Json.GetObject(root, "installed");
                        ClientId = Json.GetString(d, "client_id", "");
                        ClientSecret = Json.GetString(d, "client_secret", "");
                    }
                }
            }
            catch { ClientId = ClientSecret = ""; }
        }

        private const string Scope = "https://www.googleapis.com/auth/drive.appdata openid email";
        private const string FileName = "account.dat";

        public static bool Configured => ClientId.Length > 0;
        public static bool SignedIn => refreshToken != null;
        public static string Email { get; private set; } = "";

        private static string refreshToken, accessToken;
        private static DateTime accessUntil = DateTime.MinValue;
        private static readonly object Gate = new object();

        // ---------- збережений вхід ----------

        public static void Load()
        {
            try
            {
                var path = DataStore.PathOf(FileName);
                if (!File.Exists(path)) return;
                var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                var d = Json.Parse(Encoding.UTF8.GetString(plain)) as IDictionary<string, object>;
                refreshToken = Json.GetString(d, "refresh", null);
                Email = Json.GetString(d, "email", "");
                if (string.IsNullOrEmpty(refreshToken)) refreshToken = null;
            }
            catch { refreshToken = null; Email = ""; }   // файл з іншого комп'ютера чи пошкоджений — просто не увійшли
        }

        private static void Save()
        {
            try
            {
                var json = Json.Write(new Dictionary<string, object> { ["refresh"] = refreshToken, ["email"] = Email });
                var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(DataStore.PathOf(FileName), data);
            }
            catch { }
        }

        public static void SignOut()
        {
            lock (Gate) { refreshToken = accessToken = null; Email = ""; accessUntil = DateTime.MinValue; }
            try { File.Delete(DataStore.PathOf(FileName)); } catch { }
        }

        // ---------- вхід ----------

        /// <summary>
        /// Відкрити сторінку входу Google у браузері й дочекатися згоди (до трьох хвилин).
        /// Викликати з фонового потоку. Повертає null у разі успіху або текст помилки.
        /// </summary>
        public static string SignIn()
        {
            if (!Configured) return "Вхід через Google у цій збірці не налаштовано.";
            TcpListener listener = null;
            try
            {
                // Google повертає відповідь на тимчасову адресу цього ж комп'ютера.
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                string redirect = $"http://127.0.0.1:{port}";
                string state = Random(16), verifier = Random(48);
                string challenge = Base64Url(SHA256.Create().ComputeHash(Encoding.ASCII.GetBytes(verifier)));

                string url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&access_type=offline&prompt=consent" +
                             "&client_id=" + Uri.EscapeDataString(ClientId) +
                             "&redirect_uri=" + Uri.EscapeDataString(redirect) +
                             "&scope=" + Uri.EscapeDataString(Scope) +
                             "&state=" + state + "&code_challenge=" + challenge + "&code_challenge_method=S256";
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

                var wait = Stopwatch.StartNew();
                string code = null, error = null;
                while (wait.Elapsed.TotalSeconds < 180 && code == null && error == null)
                {
                    if (!listener.Pending()) { System.Threading.Thread.Sleep(150); continue; }
                    using (var client = listener.AcceptTcpClient())
                    using (var stream = client.GetStream())
                    {
                        stream.ReadTimeout = 3000;
                        var buffer = new byte[8192];
                        int n = stream.Read(buffer, 0, buffer.Length);
                        string first = Encoding.ASCII.GetString(buffer, 0, Math.Max(0, n)).Split('\r', '\n')[0];   // GET /?code=...&state=... HTTP/1.1
                        var query = ParseQuery(first);
                        bool ours = query.TryGetValue("state", out var st) && st == state;
                        if (ours && query.TryGetValue("code", out var c)) code = c;
                        else if (ours && query.TryGetValue("error", out var e)) error = e;
                        string text = code != null ? "Вхід виконано. Це вікно можна закрити й повернутися до тренажера."
                                    : error != null ? "Вхід скасовано. Це вікно можна закрити."
                                    : "Очікую відповідь Google…";
                        var body = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Тренажер клавіатури</title>" +
                            "<body style=\"font-family:Segoe UI,sans-serif;margin:15% auto;max-width:520px;text-align:center;font-size:18px\">" + text + "</body>");
                        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                        stream.Write(head, 0, head.Length);
                        stream.Write(body, 0, body.Length);
                    }
                }
                if (error != null) return "Вхід скасовано.";
                if (code == null) return "Не дочекався відповіді від Google. Спробуйте ще раз.";

                var token = PostForm("https://oauth2.googleapis.com/token", new Dictionary<string, string>
                {
                    ["code"] = code, ["client_id"] = ClientId, ["client_secret"] = ClientSecret,
                    ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier,
                });
                string refresh = Json.GetString(token, "refresh_token", null);
                if (string.IsNullOrEmpty(refresh)) return "Google не видав ключ для постійного входу. Спробуйте ще раз.";
                lock (Gate)
                {
                    refreshToken = refresh;
                    accessToken = Json.GetString(token, "access_token", null);
                    accessUntil = DateTime.UtcNow.AddSeconds(Json.GetNumber(token, "expires_in", 3000) - 120);
                    Email = EmailFrom(Json.GetString(token, "id_token", ""));
                }
                Save();
                return null;
            }
            catch (Exception ex) { return "Не вдалося увійти: " + ex.Message; }
            finally { try { listener?.Stop(); } catch { } }
        }

        /// <summary>Чинний ключ доступу (оновлюється сам). Кидає виняток, якщо входу немає або він відкликаний.</summary>
        public static string AccessToken()
        {
            lock (Gate)
            {
                if (refreshToken == null) throw new InvalidOperationException("Не виконано вхід.");
                if (accessToken != null && DateTime.UtcNow < accessUntil) return accessToken;
                IDictionary<string, object> token;
                try
                {
                    token = PostForm("https://oauth2.googleapis.com/token", new Dictionary<string, string>
                    {
                        ["client_id"] = ClientId, ["client_secret"] = ClientSecret,
                        ["refresh_token"] = refreshToken, ["grant_type"] = "refresh_token",
                    });
                }
                catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.BadRequest)
                {
                    // Доступ відкликано в обліковому записі Google — вважаємо, що користувач вийшов.
                    refreshToken = accessToken = null;
                    try { File.Delete(DataStore.PathOf(FileName)); } catch { }
                    throw new InvalidOperationException("Вхід більше не дійсний. Увійдіть ще раз.");
                }
                accessToken = Json.GetString(token, "access_token", null);
                accessUntil = DateTime.UtcNow.AddSeconds(Json.GetNumber(token, "expires_in", 3000) - 120);
                return accessToken;
            }
        }

        // ---------- допоміжне ----------

        private static string Random(int bytes)
        {
            var b = new byte[bytes];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return Base64Url(b);
        }

        private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static Dictionary<string, string> ParseQuery(string requestLine)
        {
            var result = new Dictionary<string, string>();
            int q = requestLine.IndexOf('?');
            if (q < 0) return result;
            int end = requestLine.IndexOf(' ', q);
            string query = end > q ? requestLine.Substring(q + 1, end - q - 1) : requestLine.Substring(q + 1);
            foreach (var pair in query.Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) result[Uri.UnescapeDataString(pair.Substring(0, eq))] = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
            }
            return result;
        }

        /// <summary>Адреса пошти з посвідчення Google (середня частина — JSON у base64).</summary>
        private static string EmailFrom(string idToken)
        {
            try
            {
                var parts = idToken.Split('.');
                if (parts.Length < 2) return "";
                string s = parts[1].Replace('-', '+').Replace('_', '/');
                s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
                var d = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(s))) as IDictionary<string, object>;
                return Json.GetString(d, "email", "");
            }
            catch { return ""; }
        }

        private static IDictionary<string, object> PostForm(string url, Dictionary<string, string> fields)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var sb = new StringBuilder();
            foreach (var kv in fields)
            {
                if (sb.Length > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
            }
            var data = Encoding.ASCII.GetBytes(sb.ToString());
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = "POST"; r.ContentType = "application/x-www-form-urlencoded"; r.Timeout = 10000; r.ReadWriteTimeout = 10000;
            using (var s = r.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var resp = r.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return Json.Parse(reader.ReadToEnd()) as IDictionary<string, object>;
        }
    }

    /// <summary>Сховище файлів синхронізації.</summary>
    public interface ICloudStore
    {
        /// <summary>Вміст файлу або null, якщо його ще немає.</summary>
        string Get(string name);
        void Put(string name, string content);
    }

    /// <summary>Папка на диску замість хмари — для тестів (прихований параметр debugCloudDir).</summary>
    public sealed class FolderStore : ICloudStore
    {
        private readonly string dir;
        public FolderStore(string dir) { this.dir = dir; Directory.CreateDirectory(dir); }
        public string Get(string name)
        {
            var path = Path.Combine(dir, name);
            return File.Exists(path) ? File.ReadAllText(path, DataStore.Utf8) : null;
        }
        public void Put(string name, string content) => File.WriteAllText(Path.Combine(dir, name), content, DataStore.Utf8);
    }

    /// <summary>Прихована папка застосунку в Google Диску користувача (appDataFolder).</summary>
    public sealed class DriveStore : ICloudStore
    {
        private readonly Dictionary<string, string> ids = new Dictionary<string, string>();

        private static HttpWebRequest Request(string url, string method)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = method; r.Timeout = 10000; r.ReadWriteTimeout = 10000; r.UserAgent = "Keybrd";
            r.Headers[HttpRequestHeader.Authorization] = "Bearer " + GoogleAccount.AccessToken();
            return r;
        }

        private static string Read(HttpWebRequest r)
        {
            using (var resp = r.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private string IdOf(string name)
        {
            if (ids.TryGetValue(name, out var id)) return id;
            string q = Uri.EscapeDataString($"name = '{name}'");
            var list = Json.Parse(Read(Request($"https://www.googleapis.com/drive/v3/files?spaces=appDataFolder&fields=files(id,name)&q={q}", "GET"))) as IDictionary<string, object>;
            if (list != null && list.TryGetValue("files", out var f) && f is List<object> files && files.Count > 0)
                id = Json.GetString(files[0] as IDictionary<string, object>, "id", null);
            if (id != null) ids[name] = id;
            return id;
        }

        public string Get(string name)
        {
            var id = IdOf(name);
            return id == null ? null : Read(Request($"https://www.googleapis.com/drive/v3/files/{id}?alt=media", "GET"));
        }

        public void Put(string name, string content)
        {
            var id = IdOf(name);
            var body = Encoding.UTF8.GetBytes(content);
            HttpWebRequest r;
            if (id != null)
            {
                r = Request($"https://www.googleapis.com/upload/drive/v3/files/{id}?uploadType=media", "PATCH");
                r.ContentType = "application/json; charset=utf-8";
            }
            else
            {
                // Новий файл: опис і вміст одним запитом.
                const string boundary = "keybrd-sync-boundary";
                string meta = Json.Write(new Dictionary<string, object> { ["name"] = name, ["parents"] = new List<object> { "appDataFolder" } });
                var head = Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Type: application/json; charset=utf-8\r\n\r\n{meta}\r\n--{boundary}\r\nContent-Type: application/json; charset=utf-8\r\n\r\n");
                var tail = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
                var all = new byte[head.Length + body.Length + tail.Length];
                Buffer.BlockCopy(head, 0, all, 0, head.Length);
                Buffer.BlockCopy(body, 0, all, head.Length, body.Length);
                Buffer.BlockCopy(tail, 0, all, head.Length + body.Length, tail.Length);
                body = all;
                r = Request("https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id", "POST");
                r.ContentType = "multipart/related; boundary=" + boundary;
            }
            using (var s = r.GetRequestStream()) s.Write(body, 0, body.Length);
            var answer = Json.Parse(Read(r)) as IDictionary<string, object>;
            if (id == null) { id = Json.GetString(answer, "id", null); if (id != null) ids[name] = id; }
        }
    }
}
