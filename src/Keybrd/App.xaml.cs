using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Keybrd.Core;

namespace Keybrd
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var cli = Environment.GetCommandLineArgs();
            if (cli.Length >= 6 && cli[1] == "--sapi") { Shutdown(Keybrd.Core.SapiInstaller.Run(cli)); return; }   // режим адміністратора: реєстрація голосу в Windows
            DispatcherUnhandledException += OnUnhandled;

            AppConfig.Load();
            Updater.CleanUp();   // прибрати попередній exe, якщо програма щойно оновилась
            FingerProfile.Install();   // індивідуальний розподіл клавіш між пальцями (якщо користувач його ввімкнув)
            StatsStore.Load();
            Mastery.Load();
            ThemeManager.Init();

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            CloudSync.Start();   // якщо користувач увійшов — одразу підтягнути дані з його облікового запису
        }

        protected override void OnExit(ExitEventArgs e)
        {
            NeuralVoice.Shutdown();
            ThemeManager.Shutdown();
            base.OnExit(e);
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                var dir = AppConfig.DataDir ?? AppDomain.CurrentDomain.BaseDirectory;
                File.AppendAllText(Path.Combine(dir, "crash.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\r\n\r\n");
            }
            catch { /* нікуди писати — нічого не робимо */ }

            MessageBox.Show("Сталася неочікувана помилка. Подробиці записано в crash.log.\n\n" + e.Exception.Message,
                "Тренажер клавіатури", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
