using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Keybrd.Core;

namespace Keybrd.Pages
{
    public partial class SettingsPage : UserControl
    {
        // true до першої синхронізації: під час InitializeComponent повзунки «проходять» через Minimum
        // і викликають ValueChanged — це не має потрапити в config.json.
        private bool syncing = true;

        public SettingsPage()
        {
            InitializeComponent();
            DataPath.Text = DataStore.Dir;
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = $"Тренажер клавіатури {v.Major}.{v.Minor}.{v.Build} · працює без інтернету";
            BuildAccents();
            Loaded += (s, e) => ShowVoiceStatus();
            Sync();
            Loaded += (s, e) =>
            {
                ThemeManager.Changed += Sync;
                AppConfig.Changed += Sync;
                Sync();
            };
            Loaded += (s, e) => { CloudSync.Changed += ShowAccount; ShowAccount(); };
            Unloaded += (s, e) => CloudSync.Changed -= ShowAccount;
            Unloaded += (s, e) =>
            {
                ThemeManager.Changed -= Sync;
                AppConfig.Changed -= Sync;
            };
        }

        // ---------- акцентні кольори ----------

        private void BuildAccents()
        {
            AccentPanel.Children.Clear();
            foreach (var a in ThemeManager.Accents) AddSwatch(a.Id, a.Name);
            AddSwatch("system", "Як у Windows");
        }

        private void AddSwatch(string id, string name)
        {
            var rb = new RadioButton { GroupName = "Accent", Tag = id, ToolTip = name };
            rb.SetResourceReference(StyleProperty, "SwatchRadio");
            rb.Checked += (s, e) => { if (!syncing) ThemeManager.SetAccent(id); };
            AccentPanel.Children.Add(rb);
        }

        private void PaintSwatches()
        {
            foreach (RadioButton rb in AccentPanel.Children)
            {
                var id = (string)rb.Tag;
                var b = new SolidColorBrush(ThemeManager.AccentColor(id, ThemeManager.IsDark));
                b.Freeze();
                rb.Background = b;
                rb.IsChecked = id == AppConfig.Current.Accent;
            }
            foreach (var a in ThemeManager.Accents)
                if (a.Id == AppConfig.Current.Accent) AccentName.Text = a.Name;
            if (AppConfig.Current.Accent == "system") AccentName.Text = "Як у Windows (колір з налаштувань персоналізації)";
        }

        // ---------- синхронізація ----------

        private void Sync()
        {
            var c = AppConfig.Current;
            syncing = true;
            switch (c.Theme)
            {
                case "light": ThemeLight.IsChecked = true; break;
                case "dark": ThemeDark.IsChecked = true; break;
                default: ThemeSystem.IsChecked = true; break;
            }
            PaintSwatches();
            FontSizeSlider.Value = c.TextFontSize;
            FontSizeValue.Text = $"{c.TextFontSize:0} пт";
            FontPreview.FontSize = c.TextFontSize;

            (c.KeyboardStyle == "laptop" ? StyleLaptop : StyleStandard).IsChecked = true;
            FingerColors.IsChecked = c.ShowFingerColors;
            AltLetters.IsChecked = c.ShowAltLetters;
            FnRow.IsChecked = c.ShowFnRow;
            FocusMode.IsChecked = c.FocusMode;
            SingleLine.IsChecked = c.SingleLine;
            AutoHide.IsChecked = c.AutoHideKeyboard;
            Eggs.IsChecked = c.Eggs;
            VoiceToggle.IsChecked = c.Voice;
            VoiceRateSlider.Value = c.VoiceRate;
            VoiceRateValue.Text = c.VoiceRate == 0 ? "звичайна" : c.VoiceRate > 0 ? $"швидше +{c.VoiceRate}" : $"повільніше {c.VoiceRate}";
            foreach (var rb in new[] { Break0, Break5, Break10, Break15, Break20, Break30 })
                if ((string)rb.Tag == c.BreakMinutes.ToString()) rb.IsChecked = true;

            (c.SpeedUnit == "wpm" ? UnitWpm : UnitCpm).IsChecked = true;
            AccuracySlider.Value = c.UnlockAccuracy;
            AccuracyValue.Text = $"{c.UnlockAccuracy:0}%";
            UnlockAll.IsChecked = c.UnlockAll;
            Sound.IsChecked = c.Sound;
            CheckUpdates.IsChecked = c.CheckUpdates;
            if (Updater.Newer != null) ShowUpdate(Updater.Newer);

            if (!RepeatBox.IsKeyboardFocusWithin) RepeatBox.Text = c.RepeatLimit.ToString();
            StrictShift.IsChecked = c.StrictShift;
            FixMode.IsChecked = c.FixMode;
            Metronome.IsChecked = c.Metronome;
            Pacer.IsChecked = c.Pacer;
            TargetSlider.Value = c.TargetCpm;
            TargetValue.Text = $"{TypingSession.FormatSpeed(c.TargetCpm, c.SpeedUnit)} {TypingSession.SpeedLabel(c.SpeedUnit)}";
            foreach (var rb in new[] { Goal5, Goal10, Goal15, Goal20, Goal30 })
                if ((string)rb.Tag == c.DailyGoal.ToString()) rb.IsChecked = true;
            foreach (var rb in new[] { Exam1, Exam3, Exam5 })
                if ((string)rb.Tag == c.ExamMinutes.ToString()) rb.IsChecked = true;
            syncing = false;
        }

        // ---------- обробники ----------

        private void Theme_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            ThemeManager.Set((string)((FrameworkElement)sender).Tag);
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            bool playSound = sender == Sound && Sound.IsChecked == true;
            bool playVoice = sender == VoiceToggle && VoiceToggle.IsChecked == true;
            AppConfig.Update(c =>
            {
                c.KeyboardStyle = StyleLaptop.IsChecked == true ? "laptop" : "standard";
                c.ShowFingerColors = FingerColors.IsChecked == true;
                c.ShowAltLetters = AltLetters.IsChecked == true;
                c.ShowFnRow = FnRow.IsChecked == true;
                c.FocusMode = FocusMode.IsChecked == true;
                c.SingleLine = SingleLine.IsChecked == true;
                c.AutoHideKeyboard = AutoHide.IsChecked == true;
                c.Eggs = Eggs.IsChecked == true;
                if (sender == Eggs && c.Eggs) c.AutoHideKeyboard = true;   // пасхалки видно лише на місці схованої клавіатури
                c.Voice = VoiceToggle.IsChecked == true;
                c.SpeedUnit = UnitWpm.IsChecked == true ? "wpm" : "cpm";
                c.UnlockAll = UnlockAll.IsChecked == true;
                c.Sound = Sound.IsChecked == true;
                c.CheckUpdates = CheckUpdates.IsChecked == true;
                c.StrictShift = StrictShift.IsChecked == true;
                c.FixMode = FixMode.IsChecked == true;
                c.Metronome = Metronome.IsChecked == true;
                c.Pacer = Pacer.IsChecked == true;
            });
            if (playSound) Sounds.Error(); // одразу дати почути, як він звучить
            if (playVoice) Speech.Say(AppConfig.Current.Layout == "en" ? "Voice is on." : "Озвучення увімкнено.", AppConfig.Current.Layout);
        }

        private void FontSize_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || FontSizeValue == null) return;
            double v = System.Math.Round(e.NewValue);
            AppConfig.Update(c => c.TextFontSize = v);
        }

        // ---------- повтори підряд ----------

        private void Repeat_Preview(object sender, System.Windows.Input.TextCompositionEventArgs e)
        {
            foreach (var ch in e.Text) if (!char.IsDigit(ch)) { e.Handled = true; return; }
        }

        private void Repeat_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            CommitRepeat();
            System.Windows.Input.Keyboard.ClearFocus();
            e.Handled = true;
        }

        private void Repeat_LostFocus(object sender, RoutedEventArgs e) => CommitRepeat();

        /// <summary>Число від 1 до 99; порожнє чи хибне значення повертає попереднє.</summary>
        private void CommitRepeat()
        {
            if (syncing) return;
            int now = AppConfig.Current.RepeatLimit;
            if (!int.TryParse(RepeatBox.Text, out int v)) v = now;
            v = System.Math.Max(1, System.Math.Min(99, v));
            RepeatBox.Text = v.ToString();
            if (v != now) AppConfig.Update(c => c.RepeatLimit = v);
        }

        private void Target_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || TargetValue == null) return;
            int v = (int)(System.Math.Round(e.NewValue / 10) * 10);
            AppConfig.Update(c => c.TargetCpm = v);
        }

        private void Goal_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            int minutes = int.Parse((string)((FrameworkElement)sender).Tag);
            AppConfig.Update(c => c.DailyGoal = minutes);
        }

        private void Exam_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            int minutes = int.Parse((string)((FrameworkElement)sender).Tag);
            AppConfig.Update(c => c.ExamMinutes = minutes);
        }

        private void Break_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            int minutes = int.Parse((string)((FrameworkElement)sender).Tag);
            AppConfig.Update(c => c.BreakMinutes = minutes);
        }

        private void VoiceRate_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || VoiceRateValue == null) return;
            int v = (int)System.Math.Round(e.NewValue);
            AppConfig.Update(c => c.VoiceRate = v);
        }

        /// <summary>Які голоси знайдено у Windows і що робити, якщо українського немає.</summary>
        private void ShowVoiceStatus()
        {
            string uk = Speech.VoiceName("uk"), en = Speech.VoiceName("en");
            VoiceStatus.Text =
                "Українська: " + (uk ?? "голосу немає. Перевірте, чи є український голос у «Параметри → Час і мова → Мовлення», або встановіть сторонній голос SAPI 5, наприклад безкоштовний RHVoice.") +
                "\nАнглійська: " + (en ?? "голосу немає.");
        }

        private void Accuracy_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || AccuracyValue == null) return;
            double v = System.Math.Round(e.NewValue);
            AppConfig.Update(c => c.UnlockAccuracy = v);
        }

        // ---------- обліковий запис ----------

        private bool signingIn;

        private void ShowAccount()
        {
            AccountSection.Visibility = CloudSync.Available ? Visibility.Visible : Visibility.Collapsed;
            bool on = CloudSync.Enabled;
            SignInButton.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            SignInButton.IsEnabled = !signingIn;
            SyncButton.Visibility = SignOutButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            SignOutButton.Visibility = GoogleAccount.SignedIn ? Visibility.Visible : Visibility.Collapsed;
            SyncButton.IsEnabled = !CloudSync.Busy;
            string who = GoogleAccount.SignedIn ? "Ви увійшли" + (GoogleAccount.Email.Length > 0 ? " як " + GoogleAccount.Email : "") + ". " : "";
            AccountStatus.Text = signingIn ? "Завершіть вхід у браузері, що відкрився, і поверніться сюди."
                : on ? who + CloudSync.Status
                : CloudSync.Status.Length > 0 ? CloudSync.Status
                : "Ви не увійшли: дані зберігаються лише на цьому комп’ютері.";
        }

        private void SignIn_Click(object sender, RoutedEventArgs e)
        {
            signingIn = true;
            ShowAccount();
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = GoogleAccount.SignIn();
                Dispatcher.BeginInvoke(new System.Action(() =>
                {
                    signingIn = false;
                    ShowAccount();
                    if (error != null) AccountStatus.Text = error;
                    else CloudSync.SyncNow();
                    Window.GetWindow(this)?.Activate();
                }));
            });
        }

        private void SyncNow_Click(object sender, RoutedEventArgs e) => CloudSync.SyncNow();

        private void SignOut_Click(object sender, RoutedEventArgs e)
        {
            GoogleAccount.SignOut();
            CloudSync.SignedOut();
            ShowAccount();
        }

        // ---------- оновлення ----------

        private void ShowUpdate(System.Version found)
        {
            UpdateStatus.Text = found != null
                ? $"Є нова версія {found} (у вас {Updater.Current}). Натисніть «Оновити зараз» — програма завантажить її і перезапуститься."
                : $"У вас найновіша версія ({Updater.Current}) або немає зв’язку з GitHub.";
            DownloadButton.Visibility = found != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CheckNow_Click(object sender, RoutedEventArgs e)
        {
            UpdateStatus.Text = "Перевіряю…";
            Updater.Check(found => Dispatcher.BeginInvoke(new System.Action(() => ShowUpdate(found))));
        }

        private void Download_Click(object sender, RoutedEventArgs e)
            => (Window.GetWindow(this) as MainWindow)?.InstallUpdate(s => UpdateStatus.Text = s);
        private void OpenRepo_Click(object sender, RoutedEventArgs e) => Updater.OpenRepo();

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start("explorer.exe", "\"" + DataStore.Dir + "\""); } catch { }
        }

        private void ResetStats_Click(object sender, RoutedEventArgs e)
        {
            var answer = MessageBox.Show(Window.GetWindow(this),
                "Видалити всю статистику і прогрес уроків?\n\nПоточний файл буде збережено як stats.bak.json, тож його можна повернути вручну.",
                "Скинути статистику", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
            StatsStore.Reset();
            Mastery.Reset();
            ResetInfo.Text = "Статистику скинуто. Копія — stats.bak.json.";
            ResetInfo.Visibility = Visibility.Visible;
        }
    }
}
