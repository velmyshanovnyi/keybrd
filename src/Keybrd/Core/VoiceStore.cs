using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Keybrd.Core
{
    /// <summary>Один нейромережевий голос зі списку voices.json.</summary>
    /// <summary>Один диктор моделі: у кожного свій голос і стать (f — жіночий, m — чоловічий, n — нейтральний).</summary>
    public sealed class NeuralSpeakerInfo
    {
        public int Sid;
        public string Name, Gender;

        public string GenderName => Gender == "m" ? "чоловічий" : Gender == "n" ? "нейтральний" : "жіночий";
        public string Label => $"{Name} · {GenderName}";
    }

    public sealed class NeuralVoiceInfo
    {
        public string Id, Lang, Title, Note, Url, Sha256, Dir, Model, Tokens, Mode, License;
        public int SizeMB, Sid;
        public List<NeuralSpeakerInfo> Speakers = new List<NeuralSpeakerInfo>();

        public NeuralSpeakerInfo Speaker(int sid) => Speakers.FirstOrDefault(s => s.Sid == sid) ?? Speakers.FirstOrDefault();
    }

    /// <summary>
    /// Нейромережеві голоси: що можна встановити, де це лежить на диску, як завантажити й видалити.
    ///
    /// На диску (корінь — у профілі користувача або поруч з програмою, на вибір):
    ///   runtime\   голосовий помічник (Keybrd.Voice.exe) і рідні бібліотеки — один на всі голоси;
    ///   models\ID\ модель кожного голосу;
    ///   cache\ID\  уже озвучені слова й назви літер (WAV), щоб повторне озвучення було миттєвим.
    /// Рушій і моделі завантажуються з інтернету за вимогою користувача, перевіряються за SHA-256
    /// і ставляться без прав адміністратора.
    /// </summary>
    public static class VoiceStore
    {
        /// <summary>Яка версія пакета помічника потрібна цій версії тренажера.</summary>
        public const int RuntimeVersion = 1;

        private const string RemoteManifest = "https://raw.githubusercontent.com/velmyshanovnyi/keybrd/main/src/Keybrd/Data/voices.json";

        private static List<NeuralVoiceInfo> voices;
        private static string runtimeUrl, runtimeShaUrl;

        // ---------- список голосів ----------

        public static List<NeuralVoiceInfo> Voices
        {
            get
            {
                if (voices == null)
                {
                    // Прихований параметр для тестів: список голосів з іншої адреси (наприклад, локального файлу).
                    bool loaded = false;
                    string over = AppConfig.Current.DebugVoiceManifest;
                    if (!string.IsNullOrEmpty(over))
                        try { using (var c = new WebClientEx { TimeoutMs = 5000 }) loaded = LoadManifest(c.DownloadString(over)); } catch { }
                    if (!loaded) LoadManifest(ReadEmbedded());
                }
                return voices;
            }
        }

        public static NeuralVoiceInfo Find(string id) => Voices.FirstOrDefault(v => v.Id == id);

        private static string ReadEmbedded()
        {
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Keybrd.Data.voices.json"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, DataStore.Utf8)) return r.ReadToEnd();
            }
        }

        private static bool LoadManifest(string json)
        {
            try
            {
                var root = Json.Parse(json) as IDictionary<string, object>;
                var list = new List<NeuralVoiceInfo>();
                var rt = Json.GetObject(root, "runtime");
                string url = Json.GetString(rt, "url", ""), sha = Json.GetString(rt, "sha256url", "");
                if (root != null && root.TryGetValue("voices", out var vs) && vs is List<object> items)
                    foreach (var o in items)
                    {
                        var d = o as IDictionary<string, object>;
                        if (d == null) continue;
                        var v = new NeuralVoiceInfo
                        {
                            Id = Json.GetString(d, "id", ""), Lang = Json.GetString(d, "lang", "uk"), Title = Json.GetString(d, "title", ""),
                            Note = Json.GetString(d, "note", ""), Url = Json.GetString(d, "url", ""), Sha256 = Json.GetString(d, "sha256", "").ToLowerInvariant(),
                            Dir = Json.GetString(d, "dir", ""), Model = Json.GetString(d, "model", ""), Tokens = Json.GetString(d, "tokens", "tokens.txt"),
                            Mode = Json.GetString(d, "mode", "text"), License = Json.GetString(d, "license", ""),
                            SizeMB = (int)Json.GetNumber(d, "sizeMB", 0), Sid = (int)Json.GetNumber(d, "sid", 0),
                        };
                        if (d.TryGetValue("speakers", out var sp) && sp is List<object> speakers)
                            foreach (var so in speakers)
                            {
                                var sd = so as IDictionary<string, object>;
                                if (sd == null) continue;
                                v.Speakers.Add(new NeuralSpeakerInfo
                                {
                                    Sid = (int)Json.GetNumber(sd, "sid", 0), Name = Json.GetString(sd, "name", ""),
                                    Gender = Json.GetString(sd, "gender", "f", "f", "m", "n"),
                                });
                            }
                        if (v.Speakers.Count == 0) v.Speakers.Add(new NeuralSpeakerInfo { Sid = v.Sid, Name = v.Title, Gender = "f" });
                        if (v.Id.Length > 0 && v.Url.Length > 0 && v.Model.Length > 0) list.Add(v);
                    }
                if (list.Count == 0 || url.Length == 0) return false;
                voices = list; runtimeUrl = url; runtimeShaUrl = sha;
                return true;
            }
            catch { return false; }
        }

        /// <summary>Те саме у фоні; done викликається в потоці інтерфейсу, коли список змінився.</summary>
        public static void RefreshManifestAsync(Action done)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string before = string.Join(",", Voices.Select(v => v.Id + v.Sha256));
                RefreshManifest();
                if (string.Join(",", Voices.Select(v => v.Id + v.Sha256)) == before) return;
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(done);
            });
        }

        /// <summary>Спробувати взяти свіжий список з репозиторію (нові голоси з'являються без нової версії програми).</summary>
        public static void RefreshManifest()
        {
            try
            {
                string url = AppConfig.Current.DebugVoiceManifest;
                if (string.IsNullOrEmpty(url)) url = RemoteManifest;
                using (var c = new WebClientEx { TimeoutMs = 6000 })
                    LoadManifest(c.DownloadString(url));
            }
            catch { /* немає інтернету — лишається вбудований список */ }
        }

        // ---------- місця на диску ----------

        public static string ProfileRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keybrd", "voices");
        public static string PortableRoot => Path.Combine(DataStore.ExeDir, "voices");

        public static string ChosenRoot => AppConfig.Current.VoiceStorage == "portable" ? PortableRoot : ProfileRoot;
        private static string OtherRoot => AppConfig.Current.VoiceStorage == "portable" ? ProfileRoot : PortableRoot;
        private static IEnumerable<string> Roots => new[] { ChosenRoot, OtherRoot };

        private static string Ok(string dir) => Path.Combine(dir, ".ok");

        /// <summary>Папка з рушієм, якщо він встановлений (спершу в обраному місці, потім в іншому).</summary>
        public static string RuntimeDir
        {
            get
            {
                foreach (var root in Roots)
                {
                    var dir = Path.Combine(root, "runtime");
                    try
                    {
                        if (File.Exists(Ok(dir)) && File.Exists(Path.Combine(dir, "Keybrd.Voice.exe"))
                            && int.TryParse(File.ReadAllText(Ok(dir)).Trim(), out int v) && v == RuntimeVersion) return dir;
                    }
                    catch { }
                }
                return null;
            }
        }

        public static string ModelDir(string id)
        {
            foreach (var root in Roots)
            {
                var dir = Path.Combine(root, "models", id);
                if (File.Exists(Ok(dir))) return dir;
            }
            return null;
        }

        /// <summary>Де лежить кеш озвучених слів цього голосу: поруч з його моделлю.</summary>
        public static string CacheDir(string id)
        {
            var model = ModelDir(id);
            string root = model != null ? Path.GetDirectoryName(Path.GetDirectoryName(model)) : ChosenRoot;
            return Path.Combine(root, "cache", id);
        }

        public static bool IsInstalled(string id) => !string.IsNullOrEmpty(id) && RuntimeDir != null && ModelDir(id) != null && Find(id) != null;

        /// <summary>Скільки місця займає встановлений голос (МБ), разом з кешем.</summary>
        public static int SizeOnDiskMB(string id)
        {
            long total = 0;
            foreach (var dir in new[] { ModelDir(id), CacheDir(id) })
                try { if (dir != null && Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) total += new FileInfo(f).Length; } catch { }
            return (int)(total / 1048576);
        }

        // ---------- встановлення ----------

        /// <summary>
        /// Встановити голос: за потреби спершу рушій, потім модель. Викликати з фонового потоку.
        /// status отримує текст про хід роботи, progress — частку 0…1 поточного завантаження.
        /// Повертає null у разі успіху або текст помилки.
        /// </summary>
        public static string Install(string id, Action<string> status, Action<double> progress)
        {
            var v = Find(id);
            if (v == null) return "Невідомий голос.";
            string root = ChosenRoot, tmp = Path.Combine(root, "tmp");
            try
            {
                Directory.CreateDirectory(root);
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);

                if (RuntimeDir == null)
                {
                    status("Завантажую голосовий рушій…");
                    string zip = Path.Combine(tmp, "runtime.zip");
                    Download(runtimeUrl, zip, progress);
                    string sha = ReadText(runtimeShaUrl).Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
                    if (Sha256Of(zip) != sha) return "Завантажений рушій пошкоджено (контрольна сума не збігається). Спробуйте ще раз.";
                    status("Розпаковую рушій…");
                    string x = Path.Combine(tmp, "runtime");
                    ZipFile.ExtractToDirectory(zip, x);
                    File.WriteAllText(Ok(x), RuntimeVersion.ToString());
                    string target = Path.Combine(root, "runtime");
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Directory.Move(x, target);
                }

                if (ModelDir(id) == null)
                {
                    status($"Завантажую голос «{v.Title}» ({v.SizeMB} МБ)…");
                    string pack = Path.Combine(tmp, "voice.tar.bz2");
                    Download(v.Url, pack, progress);
                    if (v.Sha256.Length == 64 && Sha256Of(pack) != v.Sha256) return "Завантажений файл голосу пошкоджено (контрольна сума не збігається). Спробуйте ще раз.";

                    status("Розпаковую голос…");
                    string x = Path.Combine(tmp, "model");
                    Directory.CreateDirectory(x);
                    string err = Untar(pack, x);
                    if (err != null) return err;
                    string src = Path.Combine(x, v.Dir);
                    if (!File.Exists(Path.Combine(src, v.Model)) || !File.Exists(Path.Combine(src, v.Tokens)))
                        return "В архіві голосу немає потрібних файлів.";
                    string target = Path.Combine(root, "models", v.Id);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Directory.Move(src, target);
                    File.WriteAllText(Ok(target), "1");
                }
                return null;
            }
            catch (UnauthorizedAccessException) { return "У цю папку не можна записувати. Оберіть інше місце для голосів."; }
            catch (WebException ex) { return "Не вдалося завантажити: " + ex.Message; }
            catch (Exception ex) { return "Не вдалося встановити голос: " + ex.Message; }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }

        public static void Uninstall(string id)
        {
            NeuralVoice.Release(id);
            foreach (var root in Roots)
                foreach (var sub in new[] { "models", "cache" })
                    try { var d = Path.Combine(root, sub, id); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }

        /// <summary>Видалити рушій (разом з усіма голосами він уже не потрібен).</summary>
        public static void UninstallRuntime()
        {
            NeuralVoice.Shutdown();
            foreach (var root in Roots)
                try { var d = Path.Combine(root, "runtime"); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }

        // ---------- допоміжне ----------

        /// <summary>Розпакувати .tar.bz2 системним tar.exe (є у Windows 10 і 11).</summary>
        private static string Untar(string archive, string dest)
        {
            string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tar)) return "У цій Windows немає програми tar.exe, потрібної для розпакування голосу.";
            var psi = new ProcessStartInfo(tar, $"-xjf \"{archive}\" -C \"{dest}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } return "Розпакування голосу тривало надто довго."; }
                if (p.ExitCode != 0) return "Не вдалося розпакувати голос: " + err.Trim();
            }
            return null;
        }

        private static string ReadText(string url)
        {
            using (var c = new WebClientEx { TimeoutMs = 15000 }) return c.DownloadString(url);
        }

        private static string Sha256Of(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Завантаження у файл з показом частки (працює і з http(s), і з file://, яким користуються тести).</summary>
        private static void Download(string url, string path, Action<double> progress)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = WebRequest.Create(url);
            req.Timeout = 30000;
            if (req is HttpWebRequest h) { h.ReadWriteTimeout = 60000; h.UserAgent = "Keybrd"; }
            using (var resp = req.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var output = File.Create(path))
            {
                long total = resp.ContentLength, done = 0;
                var buf = new byte[81920];
                int n, tick = 0;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    output.Write(buf, 0, n);
                    done += n;
                    if (total > 0 && (++tick % 8 == 0)) progress(Math.Min(1, (double)done / total));
                }
                progress(1);
            }
        }

        private sealed class WebClientEx : WebClient
        {
            public int TimeoutMs = 10000;
            protected override WebRequest GetWebRequest(Uri address)
            {
                var r = base.GetWebRequest(address);
                if (r != null) { r.Timeout = TimeoutMs; if (r is HttpWebRequest h) { h.ReadWriteTimeout = TimeoutMs; h.UserAgent = "Keybrd"; } }
                return r;
            }

            public WebClientEx() { Encoding = Encoding.UTF8; ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
        }
    }
}
