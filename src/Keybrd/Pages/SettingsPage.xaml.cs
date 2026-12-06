using System.Diagnostics;
using System.Linq;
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
            Loaded += (s, e) => { CloudSync.Changed += ShowAccount; ShowAccount(); NeuralVoice.Changed += ShowNeuralStatus; BuildVoices(); VoiceStore.RefreshManifestAsync(BuildVoices); };
            Unloaded += (s, e) => { CloudSync.Changed -= ShowAccount; NeuralVoice.Changed -= ShowNeuralStatus; };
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

            (c.Hand == "left" ? SHandLeft : c.Hand == "right" ? SHandRight : SHandBoth).IsChecked = true;
            UseFingers.IsChecked = c.UseFingers;
            SyncFingers.IsChecked = c.SyncFingers;
            PlanetPanel.Visibility = c.Eggs ? Visibility.Visible : Visibility.Collapsed;
            if (!c.Eggs && HandsPic.PerHand != 4) { HandsPic.PerHand = 4; PlanetEarth.IsChecked = true; }
            RefreshFingers();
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

        // ---------- мої пальці ----------

        private readonly System.Collections.Generic.Dictionary<string, System.Windows.Controls.Primitives.ToggleButton> fingerButtons =
            new System.Collections.Generic.Dictionary<string, System.Windows.Controls.Primitives.ToggleButton>();

        private static readonly string[] LeftOrder = { "LP", "LR", "LM", "LI", "LT" }, RightOrder = { "RT", "RI", "RM", "RR", "RP" };

        private static string ShortName(string token)
        {
            switch (token.Substring(1))
            {
                case "P": return "мізин."; case "R": return "безімен."; case "M": return "середній"; case "I": return "вказівн."; default: return "великий";
            }
        }

        private void BuildFingerButtons()
        {
            if (fingerButtons.Count > 0) return;
            foreach (var token in LeftOrder.Concat(RightOrder))
            {
                var b = new System.Windows.Controls.Primitives.ToggleButton { Content = ShortName(token), Margin = new Thickness(0, 0, 6, 6), Tag = token, Padding = new Thickness(1, 6, 1, 6), FontSize = 11 };
                b.SetResourceReference(StyleProperty, "Chip");
                b.Click += Finger_Click;
                fingerButtons[token] = b;
                (token[0] == 'L' ? LeftFingers : RightFingers).Children.Add(b);
            }
        }

        private void RefreshFingers()
        {
            BuildFingerButtons();
            if (!picHooked) { picHooked = true; HandsPic.Changed += Pic_Changed; }
            var c = AppConfig.Current;
            var have = new System.Collections.Generic.HashSet<string>((c.Fingers ?? "").Split(','));
            foreach (var kv in fingerButtons) { kv.Value.IsChecked = have.Contains(kv.Key); kv.Value.IsEnabled = c.UseFingers; }
            bool alien = HandsPic.PerHand != 4;
            FingerButtonsPanel.Visibility = alien ? Visibility.Collapsed : Visibility.Visible;
            if (!alien)
            {
                var all = FingerProfile.AllTokenList.ToArray();
                for (int i = 0; i < 5; i++) { HandsPic.Set('L', i, have.Contains(all[i])); HandsPic.Set('R', i, have.Contains(all[5 + i])); }
                HandsPic.Editable = c.UseFingers;
                HandsPic.Opacity = c.UseFingers ? 1 : 0.5;
            }
            else
            {
                HandsPic.Editable = true; HandsPic.Opacity = 1;
                string[] names;
                switch (HandsPic.PerHand)
                {
                    case 5: names = new[] { "хвостик", "мізинець", "безіменний", "середній", "вказівний" }; break;
                    case 6: names = new[] { "кільце", "хвостик", "мізинець", "безіменний", "середній", "вказівний" }; break;
                    default: names = new[] { "кільце", "хвостик", "мізинець", "безіменний", "середній", "вказівний", "провідник" }; break;
                }
                FingerSummary.Text = "Це жарт: на тренування не впливає, а розкладка підсвічена за кількістю пальців. Пальці лівої руки від краю: " + string.Join(", ", names) + " і великий; права — дзеркально.";
                return;
            }

            if (!c.UseFingers) FingerSummary.Text = "Увімкніть перемикач і позначте пальці, які у вас є.";
            else if (!FingerProfile.Active) FingerSummary.Text = "Позначено всі вісім пальців: розподіл клавіш звичайний. Зніміть позначку з пальців, яких у вас немає.";
            else
            {
                var lines = FingerProfile.Summary(c.Layout).Select(kv => $"{kv.Key}: {kv.Value}");
                FingerSummary.Text = "Клавіші розподілено так (" + KeyboardLayout.ShortName(c.Layout) + "):\n" + string.Join("\n", lines);
            }
        }

        private const string NoFingersText = "Без жодного пальця друкувати нічим, тож цей вибір не збережено \U0001F642 Спробуйте голосовий набір (у Windows — Win+H) або ШІ-помічника, який записує й пише тексти під диктування.";

        private void Planet_Click(object sender, RoutedEventArgs e)
        {
            if (HandsPic == null || FingerSummary == null) return;
            PlanetChanged(sender);
        }

        private void PlanetChanged(object sender)
        {
            HandsPic.PerHand = int.Parse((string)((FrameworkElement)sender).Tag);
            HandsPic.Height = HandsPic.PerHand > 4 ? 235 : 150;

            RefreshFingers();
        }

        private bool picHooked;
        private void Pic_Changed()
        {
            if (HandsPic.PerHand != 4) return;   // у жартівливих планетах нічого не зберігається
            var all = FingerProfile.AllTokenList.ToArray();
            var have = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 5; i++) { if (HandsPic.Get('L', i)) have.Add(all[i]); if (HandsPic.Get('R', i)) have.Add(all[5 + i]); }
            if (!have.Any(t => t != "LT" && t != "RT")) { RefreshFingers(); FingerSummary.Text = NoFingersText; return; }
            string value = string.Join(",", all.Where(have.Contains));
            if (AppConfig.Current.Fingers != value) AppConfig.Update(c => c.Fingers = value);
        }

        private void Finger_Click(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            var have = new System.Collections.Generic.HashSet<string>(fingerButtons.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key));
            // Потрібен хоча б один палець, крім великих: інакше нічим друкувати літери.
            if (!have.Any(t => t != "LT" && t != "RT"))
            {
                RefreshFingers();
                FingerSummary.Text = NoFingersText;
                return;
            }
            string value = string.Join(",", FingerProfile.AllTokenList.Where(have.Contains));
            if (AppConfig.Current.Fingers != value) AppConfig.Update(c => c.Fingers = value);
        }

        private void UseFingers_Click(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            bool on = UseFingers.IsChecked == true;
            AppConfig.Update(c => c.UseFingers = on);
        }

        private void AllFingers_Click(object sender, RoutedEventArgs e) => AppConfig.Update(c => c.Fingers = FingerProfile.AllTokens);

        private void SyncFingers_Click(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            bool on = SyncFingers.IsChecked == true;
            AppConfig.Update(c => c.SyncFingers = on);
        }

        private void SettingsHand_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            string hand = sender == SHandLeft ? "left" : sender == SHandRight ? "right" : "both";
            if (AppConfig.Current.Hand != hand) AppConfig.Update(c => c.Hand = hand);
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

        // ---------- нейромережеві голоси ----------

        private bool installing;

        private void Store_Checked(object sender, RoutedEventArgs e)
        {
            if (syncing) return;
            string where = sender == StorePortable ? "portable" : "profile";
            if (AppConfig.Current.VoiceStorage != where) AppConfig.Update(c => c.VoiceStorage = where);
            BuildVoices();
        }

        private void ShowNeuralStatus()
        {
            if (installing) return;
            NeuralStatus.Text = NeuralVoice.Status;
        }

        private static string Mb(NeuralVoiceInfo v) => v.SizeMB > 0 ? v.SizeMB + " МБ" : "";

        /// <summary>Список голосів: вибір, встановлення, прослуховування, видалення.</summary>
        private void BuildVoices()
        {
            var c = AppConfig.Current;
            syncing = true;
            (c.VoiceStorage == "portable" ? StorePortable : StoreProfile).IsChecked = true;
            syncing = false;
            // Шлях показуємо узагальнено (змінні середовища замість імені користувача); повний — у підказці.
            StorePath.Text = c.VoiceStorage == "portable" ? @"<папка з Keybrd.exe>\voices" : @"%LOCALAPPDATA%\Keybrd\voices";
            StorePath.ToolTip = VoiceStore.ChosenRoot;

            VoiceList.Children.Clear();
            var system = new RadioButton { GroupName = "NeuralVoice", Content = "Системний голос Windows", IsChecked = string.IsNullOrEmpty(c.NeuralVoice), Margin = new Thickness(0, 0, 0, 10) };
            system.SetResourceReference(StyleProperty, "OptionRadio");
            system.Checked += (s, e) => { if (!syncing && !string.IsNullOrEmpty(AppConfig.Current.NeuralVoice)) AppConfig.Update(x => x.NeuralVoice = ""); };
            VoiceList.Children.Add(system);

            // Голоси, що вже є у Windows (SAPI 5 і сучасні голоси Windows), — обираємо окремо для кожної мови.
            foreach (var lay in new[] { "uk", "en" })
            {
                var installedVoices = Speech.Installed(lay);
                string chosen = lay == "en" ? c.SystemVoiceEn : c.SystemVoiceUk;
                string lname = lay == "en" ? "англійська" : "українська";
                if (installedVoices.Count == 0)
                {
                    var none = new TextBlock { Text = "Для мови «" + lname + "» у Windows голосів не знайдено. Їх можна додати в Параметри → Час і мова → Мовлення.", Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24, 0, 0, 8) };
                    VoiceList.Children.Add(none);
                    continue;
                }
                string effective = Speech.VoiceName(lay) ?? "";
                foreach (var iv in installedVoices)
                {
                    var name = iv.Key;
                    var rb = new RadioButton { GroupName = "SysVoice" + lay, Content = $"Windows ({lname}): {name}, {iv.Value}", IsChecked = (string.IsNullOrEmpty(chosen) ? effective : chosen) == name, Margin = new Thickness(24, 0, 0, 6) };
                    rb.SetResourceReference(StyleProperty, "OptionRadio");
                    rb.Checked += (s, e) =>
                    {
                        if (syncing) return;
                        AppConfig.Update(x => { if (lay == "en") x.SystemVoiceEn = name; else x.SystemVoiceUk = name; if (!string.IsNullOrEmpty(x.NeuralVoice)) x.NeuralVoice = ""; });
                        Speech.Say(lay == "en" ? "Hello! This is a voice check." : "Привіт! Це перевірка голосу.", lay);
                    };
                    VoiceList.Children.Add(rb);
                }
            }
            VoiceList.Children.Add(new Border { Height = 10 });

            foreach (var v in VoiceStore.Voices)
            {
                var voice = v;
                bool have = VoiceStore.IsInstalled(voice.Id);

                var title = new TextBlock { Text = voice.Title, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                Button B(Panel into, string text, bool accent, RoutedEventHandler click)
                {
                    var b = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0), IsEnabled = !installing };
                    b.SetResourceReference(StyleProperty, accent ? "AccentButton" : "StdButton");
                    b.Click += click;
                    into.Children.Add(b);
                    return b;
                }

                var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (have) B(buttons, "Видалити", false, (s, e) => RemoveVoice(voice));
                else B(buttons, "Встановити", true, (s, e) => InstallVoice(voice));
                var header = new DockPanel();
                DockPanel.SetDock(buttons, Dock.Right);
                header.Children.Add(buttons);
                header.Children.Add(title);

                string info = voice.Note;
                info += (info.Length > 0 ? " " : "") + (have ? $"Встановлено, займає {VoiceStore.SizeOnDiskMB(voice.Id)} МБ." : $"Завантаження {Mb(voice)}" + (VoiceStore.RuntimeDir == null ? " плюс рушій ≈ 10 МБ." : "."));
                if (voice.License.Length > 0) info += " Ліцензія: " + voice.License + ".";
                var note = new TextBlock { Text = info, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
                note.SetResourceReference(StyleProperty, "Muted");

                var item = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                item.Children.Add(header);
                item.Children.Add(note);

                if (have)
                {
                    // Диктори моделі: чоловічі, жіночі, нейтральні — кожен окремою кнопкою вибору.
                    foreach (var sp in voice.Speakers)
                    {
                        var speaker = sp;
                        var radio = new RadioButton
                        {
                            GroupName = "NeuralVoice", Content = speaker.Label, IsEnabled = !installing,
                            IsChecked = c.NeuralVoice == voice.Id && c.NeuralSpeaker == speaker.Sid,
                        };
                        radio.SetResourceReference(StyleProperty, "OptionRadio");
                        radio.Checked += (s, e) =>
                        {
                            var cur = AppConfig.Current;
                            if (syncing || (cur.NeuralVoice == voice.Id && cur.NeuralSpeaker == speaker.Sid)) return;
                            AppConfig.Update(x => { x.NeuralVoice = voice.Id; x.NeuralSpeaker = speaker.Sid; });
                            NeuralVoice.Precache(voice.Lang);
                            Preview(voice, speaker.Sid);   // обрали — одразу чути
                        };
                        var listen = new StackPanel { Orientation = Orientation.Horizontal };
                        B(listen, "Прослухати", false, (s, e) => Preview(voice, speaker.Sid));
                        bool inWindows = SapiInstaller.IsRegistered(voice.Id, speaker.Sid);
                        B(listen, inWindows ? "Прибрати з Windows" : "Додати до Windows", false, (s, e) => ToWindows(voice, speaker.Sid, !inWindows));
                        var row = new DockPanel { Margin = new Thickness(18, 2, 0, 2) };
                        DockPanel.SetDock(listen, Dock.Right);
                        row.Children.Add(listen);
                        row.Children.Add(radio);
                        item.Children.Add(row);
                    }
                }
                else
                {
                    var who = new TextBlock { Text = "Диктори: " + string.Join(", ", voice.Speakers.Select(s => $"{s.Name} ({s.GenderName})")) + ".", TextWrapping = TextWrapping.Wrap };
                    who.SetResourceReference(StyleProperty, "Muted");
                    item.Children.Add(who);
                }
                VoiceList.Children.Add(item);
            }
            ShowNeuralStatus();
        }

        private void InstallVoice(NeuralVoiceInfo voice)
        {
            installing = true;
            BuildVoices();
            NeuralStatus.Text = "Починаю…";
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string stage = "";
                string error = VoiceStore.Install(voice.Id,
                    s => { stage = s; Dispatcher.BeginInvoke(new System.Action(() => NeuralStatus.Text = s)); },
                    p => Dispatcher.BeginInvoke(new System.Action(() => NeuralStatus.Text = $"{stage} {p * 100:0}%")));
                Dispatcher.BeginInvoke(new System.Action(() =>
                {
                    installing = false;
                    if (error == null)
                    {
                        int first = voice.Speakers.Count > 0 ? voice.Speakers[0].Sid : voice.Sid;
                        AppConfig.Update(x => { x.NeuralVoice = voice.Id; x.NeuralSpeaker = first; });   // щойно встановлений голос одразу вмикається
                        NeuralVoice.Precache(voice.Lang);
                        BuildVoices();
                        NeuralStatus.Text = $"Голос «{voice.Title}» встановлено й увімкнено.";
                        Preview(voice, first);
                    }
                    else { BuildVoices(); NeuralStatus.Text = error; }
                }));
            });
        }

        private void ToWindows(NeuralVoiceInfo voice, int sid, bool add)
        {
            NeuralStatus.Text = add ? "Додаю голос до Windows… підтвердьте запит адміністратора." : "Прибираю голос із Windows…";
            System.Threading.Tasks.Task.Run(() =>
            {
                int rate = add ? NeuralVoice.RateOf(voice, sid) : 22050;
                string err = SapiInstaller.RunElevated(add ? "install" : "remove", voice.Id, sid, rate);
                Dispatcher.Invoke(() =>
                {
                    BuildVoices();
                    NeuralStatus.Text = err != null ? "Не вдалося: " + err + "." : add ? "Голос додано до Windows: тепер його бачать інші програми (Параметри → Мовлення, читання вголос, програми з SAPI)." : "Голос прибрано з Windows.";
                });
            });
        }

        private void RemoveVoice(NeuralVoiceInfo voice)
        {
            VoiceStore.Uninstall(voice.Id);
            if (AppConfig.Current.NeuralVoice == voice.Id) AppConfig.Update(x => x.NeuralVoice = "");
            BuildVoices();
            NeuralStatus.Text = $"Голос «{voice.Title}» видалено.";
        }

        private void Preview(NeuralVoiceInfo voice, int sid)
        {
            NeuralStatus.Text = "Готую озвучення…";
            NeuralVoice.Speak("Привіт! Це перевірка голосу. Друкуйте, не дивлячись на клавіатуру.", voice.Id, sid);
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
