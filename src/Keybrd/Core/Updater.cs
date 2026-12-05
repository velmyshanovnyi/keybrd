using System;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Threading;

namespace Keybrd.Core
{
    /// <summary>
    /// Перевірка нової версії на GitHub. Програма лише читає маленький файл dist/version.txt з репозиторію
    /// і порівнює з власною версією; нічого про комп'ютер чи користувача не надсилає і сама себе не оновлює.
    /// Без інтернету мовчить і запуск не затримує: запит іде у фоновому потоці з коротким тайм-аутом.
    /// </summary>
    public static class Updater
    {
        public const string RepoUrl = "https://github.com/velmyshanovnyi/keybrd";
        // Збірки лежать у GitHub Releases; ця адреса завжди веде на файли останнього випуску:
        // Keybrd.exe, version.txt (номер версії) і Keybrd.sha256 (контрольна сума exe).
        private const string LatestUrl = RepoUrl + "/releases/latest/download";
        public const string ReleasesUrl = RepoUrl + "/releases/latest";

        /// <summary>Звідки брати файли випуску (прихований параметр debugUpdateUrl підміняє адресу для тестів).</summary>
        private static string Base
        {
            get
            {
                string url = AppConfig.Current.DebugUpdateUrl;
                return string.IsNullOrEmpty(url) ? LatestUrl : url.TrimEnd('/');
            }
        }

        private const string OldName = "Keybrd.old.exe", NewName = "Keybrd.new.exe";

        /// <summary>Після оновлення поруч лишається попередній exe — прибираємо його при наступному запуску.</summary>
        public static void CleanUp()
        {
            foreach (var name in new[] { OldName, NewName })
                try { var p = System.IO.Path.Combine(DataStore.ExeDir, name); if (System.IO.File.Exists(p)) System.IO.File.Delete(p); } catch { }
        }

        /// <summary>
        /// Оновити програму на місці: завантажити новий exe з останнього випуску, перевірити його,
        /// підмінити ним поточний файл і запустити нову версію. Викликати з фонового потоку.
        /// Повертає null, якщо нову версію вже запущено (програму треба закрити), або текст помилки.
        ///
        /// Windows дозволяє перейменувати exe, що зараз виконується, тому заміна проста:
        /// поточний файл стає Keybrd.old.exe, новий — Keybrd.exe. Якщо щось пішло не так,
        /// старий файл повертається на місце.
        /// </summary>
        public static string Install(Action<string> status)
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            string dir = System.IO.Path.GetDirectoryName(exe);
            string fresh = System.IO.Path.Combine(dir, NewName), old = System.IO.Path.Combine(dir, OldName);
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                status("Завантажую нову версію…");
                string sum;
                using (var client = new QuickClient { TimeoutMs = 60000 })
                {
                    sum = client.DownloadString(Base + "/Keybrd.sha256").Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
                    try { if (System.IO.File.Exists(fresh)) System.IO.File.Delete(fresh); } catch { }
                    client.DownloadFile(Base + "/Keybrd.exe", fresh);
                }

                status("Перевіряю файл…");
                var bytes = System.IO.File.ReadAllBytes(fresh);
                string actual;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (bytes.Length < 50000 || bytes[0] != 'M' || bytes[1] != 'Z' || sum.Length != 64 || actual != sum)
                {
                    System.IO.File.Delete(fresh);
                    return "Завантажений файл пошкоджено (контрольна сума не збігається). Спробуйте ще раз.";
                }
                var info = FileVersionInfo.GetVersionInfo(fresh);
                if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) <= Current)
                {
                    System.IO.File.Delete(fresh);
                    return "У вас уже найновіша версія.";
                }

                status("Встановлюю…");
                try { if (System.IO.File.Exists(old)) System.IO.File.Delete(old); } catch { }
                System.IO.File.Move(exe, old);
                try { System.IO.File.Move(fresh, exe); }
                catch { System.IO.File.Move(old, exe); throw; }   // не вдалося — повертаємо старий файл

                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
                DebugLog.Write("UPDATED", info.FileVersion);
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                try { if (System.IO.File.Exists(fresh)) System.IO.File.Delete(fresh); } catch { }
                return "У цю папку не можна записувати, тому програма не може оновити себе сама. Завантажте нову версію вручну.";
            }
            catch (Exception ex)
            {
                try { if (System.IO.File.Exists(fresh)) System.IO.File.Delete(fresh); } catch { }
                return "Не вдалося оновити: " + ex.Message;
            }
        }

        public static Version Current
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        /// <summary>Найновіша версія, знайдена за цей запуск (null — не перевіряли або нової немає).</summary>
        public static Version Newer { get; private set; }

        /// <summary>Перевірити у фоні. onDone викликається у фоновому потоці: нова версія або null.</summary>
        public static void Check(Action<Version> onDone)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Version found = null;
                try
                {
                    string url = Base + "/version.txt";
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var client = new QuickClient())
                    {
                        string text = client.DownloadString(url).Trim();
                        if (text.Length > 0 && text.Length < 40 && Version.TryParse(text, out var remote))
                        {
                            remote = new Version(remote.Major, remote.Minor, Math.Max(0, remote.Build));
                            if (remote > Current) found = remote;
                        }
                    }
                }
                catch { /* немає інтернету, файлу чи доступу — це не помилка для користувача */ }
                Newer = found;
                DebugLog.Write("UPDATE", found == null ? "none" : found.ToString());
                try { onDone?.Invoke(found); } catch { }
            });
        }

        public static void OpenDownload()
        {
            try { Process.Start(new ProcessStartInfo(ReleasesUrl) { UseShellExecute = true }); } catch { }
        }

        public static void OpenRepo()
        {
            try { Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true }); } catch { }
        }

        /// <summary>WebClient з тайм-аутом 6 секунд і без кешу.</summary>
        private sealed class QuickClient : WebClient
        {
            public int TimeoutMs = 6000;
            protected override WebRequest GetWebRequest(Uri address)
            {
                var r = base.GetWebRequest(address);
                if (r != null)
                {
                    r.Timeout = TimeoutMs;
                    r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                    if (r is HttpWebRequest h) { h.ReadWriteTimeout = TimeoutMs; h.UserAgent = "Keybrd"; }
                }
                return r;
            }
        }
    }
}
