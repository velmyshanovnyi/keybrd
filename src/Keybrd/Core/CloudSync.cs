using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Keybrd.Core
{
    /// <summary>
    /// Синхронізація налаштувань, статистики й прогресу з обліковим записом користувача.
    ///
    /// Один прохід: завантажити копії з хмари → об'єднати з місцевими файлами → записати об'єднане
    /// місцево і перечитати → відправити об'єднане в хмару. Так робиться при запуску (ще до першої
    /// вправи), через кілька секунд після кожної вправи чи зміни налаштувань і при закритті програми.
    /// Без інтернету нічого не ламається: програма працює з місцевими файлами, а об'єднання
    /// відбудеться наступного разу, коли з'явиться зв'язок.
    /// </summary>
    public static class CloudSync
    {
        private static readonly string[] Files = { AppConfig.FileName, StatsStore.FileName, Mastery.FileName };

        /// <summary>Коротко про стан — для налаштувань.</summary>
        public static string Status { get; private set; } = "";
        public static DateTime LastSync { get; private set; } = DateTime.MinValue;
        public static bool Busy { get; private set; }
        public static event Action Changed;

        private static readonly object Gate = new object();
        private static DispatcherTimer timer;
        private static bool dirty, applying;
        private static ICloudStore store;

        private static string DebugDir => AppConfig.Current.DebugCloudDir;

        /// <summary>Чи є взагалі з чим синхронізуватись у цій збірці.</summary>
        public static bool Available => GoogleAccount.Configured || !string.IsNullOrEmpty(DebugDir);

        /// <summary>Чи синхронізація зараз увімкнена (користувач увійшов).</summary>
        public static bool Enabled => GoogleAccount.SignedIn || !string.IsNullOrEmpty(DebugDir);

        private static ICloudStore Store
        {
            get
            {
                if (!string.IsNullOrEmpty(DebugDir)) return store is FolderStore ? store : store = new FolderStore(DebugDir);
                return store is DriveStore ? store : store = new DriveStore();
            }
        }

        /// <summary>Запуск програми: прочитати збережений вхід, одразу синхронізуватись і стежити за змінами.</summary>
        public static void Start()
        {
            GoogleAccount.Load();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += (s, e) => { timer.Stop(); if (dirty) SyncNow(); };
            StatsStore.Changed += MarkDirty;
            AppConfig.Changed += MarkDirty;
            if (Enabled) SyncNow();
        }

        private static void MarkDirty()
        {
            if (applying || !Enabled) return;
            dirty = true;
            timer.Stop();
            timer.Start();   // чекаємо паузи: кілька змін поспіль — одна синхронізація
        }

        private static void Set(string status)
        {
            Status = status;
            DebugLog.Write("SYNC", status);
            var app = Application.Current;
            if (app == null) return;
            if (app.Dispatcher.CheckAccess()) Changed?.Invoke();
            else app.Dispatcher.BeginInvoke(new Action(() => Changed?.Invoke()));
        }

        /// <summary>Синхронізувати у фоні.</summary>
        public static void SyncNow()
        {
            if (!Enabled) return;
            dirty = false;
            ThreadPool.QueueUserWorkItem(_ => Run());
        }

        /// <summary>Закриття програми: якщо є невідправлені зміни — відправити, не довше кількох секунд.</summary>
        public static void Flush()
        {
            if (!Enabled || !dirty) return;
            dirty = false;
            Run();
        }

        public static void SignedOut()
        {
            store = null;
            LastSync = DateTime.MinValue;
            Set("");
        }

        private static void Ui(Action a)
        {
            var d = Application.Current?.Dispatcher;
            if (d == null || d.CheckAccess()) a(); else d.Invoke(a);
        }

        private static string ReadLocal(string name)
        {
            try { var p = DataStore.PathOf(name); return File.Exists(p) ? File.ReadAllText(p, DataStore.Utf8) : ""; }
            catch { return ""; }
        }

        private static string Merge(string name, string local, string remote)
            => name == AppConfig.FileName ? SyncMerge.Config(local, remote)
             : name == StatsStore.FileName ? SyncMerge.Stats(local, remote)
             : SyncMerge.Mastery(local, remote);

        private static void Run()
        {
            if (!Monitor.TryEnter(Gate)) { dirty = true; return; }   // уже йде — зміни підуть наступним проходом
            Busy = true;
            try
            {
                Set("Синхронізація…");
                var cloud = Store;

                // 1. Копії з хмари (мережа — поза потоком інтерфейсу).
                var remote = new string[Files.Length];
                for (int i = 0; i < Files.Length; i++) remote[i] = cloud.Get(Files[i]);

                // 2. Об'єднати з місцевими файлами. Усе, що читає й пише файли програми, — у потоці інтерфейсу,
                //    щоб не перетнутись із записом після вправи.
                var merged = new string[Files.Length];
                bool reloaded = false;
                Ui(() =>
                {
                    AppConfig.Current.Save(); StatsStore.Save(); Mastery.Save();
                    bool config = false, data = false;
                    for (int i = 0; i < Files.Length; i++)
                    {
                        string local = ReadLocal(Files[i]);
                        merged[i] = remote[i] == null ? SyncMerge.Canonical(local) : Merge(Files[i], local, remote[i]);
                        if (merged[i].Length == 0 || merged[i] == SyncMerge.Canonical(local)) continue;
                        DataStore.WriteAtomic(DataStore.PathOf(Files[i]), merged[i]);
                        if (i == 0) config = true; else data = true;
                    }
                    if (!config && !data) return;
                    // 3. З хмари прийшло нове — перечитати, щоб програма одразу працювала з об'єднаними даними.
                    applying = true;
                    try
                    {
                        if (data) { Mastery.Load(); StatsStore.Reload(); Mastery.RaiseChanged(); }
                        if (config) AppConfig.Reload();
                    }
                    finally { applying = false; }
                    reloaded = true;
                });

                // 4. Відправити об'єднане туди, де воно відрізняється.
                int sent = 0;
                for (int i = 0; i < Files.Length; i++)
                {
                    if (merged[i].Length == 0) continue;
                    string forCloud = i == 0 ? SyncMerge.ConfigForCloud(merged[i]) : merged[i];
                    if (remote[i] != null && SyncMerge.Canonical(remote[i]) == forCloud) continue;
                    cloud.Put(Files[i], forCloud);
                    sent++;
                }

                LastSync = DateTime.Now;
                DebugLog.Write("SYNCED", $"reloaded={reloaded}\tsent={sent}");
                Set($"Синхронізовано о {LastSync:HH:mm}" + (reloaded ? " — отримано дані з іншого пристрою" : ""));
            }
            catch (InvalidOperationException ex)
            {
                Set(ex.Message);   // вхід більше не дійсний
            }
            catch (Exception ex)
            {
                dirty = true;      // спробуємо ще раз після наступної зміни або запуску
                DebugLog.Write("SYNCERR", ex.Message);
                Set("Немає зв’язку з Google Диском — дані збережено на цьому комп’ютері, синхронізую пізніше.");
            }
            finally
            {
                Busy = false;
                Monitor.Exit(Gate);
            }
        }
    }
}
