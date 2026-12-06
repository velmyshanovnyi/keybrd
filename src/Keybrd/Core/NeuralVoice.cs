using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Keybrd.Core
{
    /// <summary>
    /// Озвучення нейромережевими голосами. Синтез робить окремий процес-помічник (Keybrd.Voice.exe),
    /// тренажер лише просить його «озвуч слово у цей файл» і програє готовий WAV.
    ///
    /// Кожне слово синтезується один раз: файл лишається в кеші, і наступного разу звук починається миттєво.
    /// Нове прохання скасовує попереднє: якщо людина друкує швидко, застарілі слова не накопичуються.
    /// Помилка помічника (немає моделі, збій) нічого не ламає: озвучення просто мовчить, а причина пишеться в налаштуваннях.
    /// </summary>
    public static class NeuralVoice
    {
        public static string Status { get; private set; } = "";
        public static event Action Changed;

        private sealed class Item { public string Text, VoiceId; public int Sid; }

        private static readonly object queueLock = new object(), helperLock = new object(), playLock = new object();
        private static readonly AutoResetEvent wake = new AutoResetEvent(false);
        private static List<Item> playlist;
        private static int generation;
        private static Thread worker;
        private static SoundPlayer playing;

        private static Process helper;
        private static StreamWriter helperIn;
        private static string loadedId;
        private static int loadedSid;
        private static readonly HashSet<string> precached = new HashSet<string>();

        // ---------- стан ----------

        /// <summary>Чи озвучуватиме програма цією мовою нейромережевим голосом.</summary>
        public static bool Active(string layout)
        {
            var c = AppConfig.Current;
            if (string.IsNullOrEmpty(c.NeuralVoice) || !VoiceStore.IsInstalled(c.NeuralVoice)) return false;
            var v = VoiceStore.Find(c.NeuralVoice);
            return v != null && v.Lang == (layout == "en" ? "en" : "uk");
        }

        public static string ActiveTitle
        {
            get
            {
                var v = VoiceStore.Find(AppConfig.Current.NeuralVoice);
                var s = v?.Speaker(AppConfig.Current.NeuralSpeaker);
                return v == null ? null : v.Speakers.Count > 1 ? $"{v.Title} — {s.Label}" : v.Title;
            }
        }

        private static void SetStatus(string text)
        {
            Status = text;
            DebugLog.Write("VOICE", text);
            var app = System.Windows.Application.Current;
            if (app == null) return;
            if (app.Dispatcher.CheckAccess()) Changed?.Invoke();
            else app.Dispatcher.BeginInvoke(new Action(() => Changed?.Invoke()));
        }

        /// <summary>Швидкість мовлення з налаштування −5…5: кожен крок — приблизно на 12%.</summary>
        private static double Speed() => Math.Round(Math.Pow(1.12, AppConfig.Current.VoiceRate), 2);

        // ---------- прохання озвучити ----------

        /// <summary>Сказати текст; усе, що говорилось раніше, переривається.</summary>
        public static void Speak(string text, string voiceId = null, int? sid = null) => SpeakSequence(new[] { text }, voiceId, sid);

        /// <summary>Сказати кілька фрагментів один за одним (наприклад, слово по літерах).</summary>
        public static void SpeakSequence(IEnumerable<string> texts, string voiceId = null, int? sid = null)
        {
            voiceId = voiceId ?? AppConfig.Current.NeuralVoice;
            int speaker = sid ?? AppConfig.Current.NeuralSpeaker;
            var items = texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => new Item { Text = t.Trim(), VoiceId = voiceId, Sid = speaker }).ToList();
            lock (queueLock)
            {
                playlist = items;
                generation++;
                if (worker == null)
                {
                    worker = new Thread(Work) { IsBackground = true, Name = "Keybrd voice" };
                    worker.Start();
                }
            }
            StopPlayer();
            wake.Set();
        }

        public static void Stop()
        {
            lock (queueLock) { playlist = null; generation++; }
            StopPlayer();
        }

        private static void StopPlayer()
        {
            lock (playLock) { try { playing?.Stop(); } catch { } }
        }

        private static void Work()
        {
            while (true)
            {
                wake.WaitOne();
                List<Item> list; int gen;
                lock (queueLock) { list = playlist; gen = generation; playlist = null; }
                if (list == null) continue;
                foreach (var item in list)
                {
                    if (gen != generation) break;
                    string wav = Ensure(item.Text, item.VoiceId, item.Sid);
                    if (wav == null || gen != generation) continue;
                    Play(wav, gen);
                }
            }
        }

        private static void Play(string wav, int gen)
        {
            try
            {
                var sp = new SoundPlayer(wav);
                sp.Load();
                lock (playLock)
                {
                    if (gen != generation) return;
                    playing = sp;
                }
                DebugLog.Write("PLAY", Path.GetFileName(wav));
                sp.PlaySync();
                lock (playLock) { if (playing == sp) playing = null; }
            }
            catch (Exception ex) { DebugLog.Write("PLAYERR", ex.Message); }
        }

        // ---------- синтез і кеш ----------

        private static string CachePath(string text, NeuralVoiceInfo v, int sid)
        {
            string key = v.Id + "|" + sid + "|" + Speed().ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "|" + text;
            using (var sha = SHA1.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").ToLowerInvariant();
                return Path.Combine(VoiceStore.CacheDir(v.Id), hash.Substring(0, 20) + ".wav");
            }
        }

        /// <summary>Шлях до WAV зі словом: з кешу або щойно синтезований. null — не вдалося.</summary>
        public static string Ensure(string text, string voiceId, int sid)
        {
            var v = VoiceStore.Find(voiceId);
            if (v == null || !VoiceStore.IsInstalled(voiceId)) return null;
            string path = CachePath(text, v, sid);
            if (File.Exists(path)) return path;
            lock (helperLock)
            {
                if (File.Exists(path)) return path;
                try
                {
                    EnsureHelper(v, sid);
                    var reply = Ask(new Dictionary<string, object> { ["cmd"] = "say", ["text"] = text, ["out"] = path, ["speed"] = Speed() }, 30000);
                    if (Json.GetBool(reply, "ok", false) && File.Exists(path))
                    {
                        DebugLog.Write("SYNTH", $"{text}\t{Json.GetNumber(reply, "ms", 0):0}");
                        return path;
                    }
                    DebugLog.Write("SYNTHERR", text + "\t" + Json.GetString(reply, "error", "?"));
                }
                catch (Exception ex)
                {
                    DebugLog.Write("SYNTHERR", ex.Message);
                    SetStatus("Голосовий помічник не відповідає: " + ex.Message);
                    KillHelper();
                }
            }
            return null;
        }

        private static int lastRate = 22050;

        /// <summary>Частота дискретизації голосу (для реєстрації в Windows); завантажує модель, якщо ще не завантажена.</summary>
        public static int RateOf(NeuralVoiceInfo v, int sid)
        {
            lock (typeof(NeuralVoice)) { try { EnsureHelper(v, sid); } catch { } return lastRate; }
        }

        private static void EnsureHelper(NeuralVoiceInfo v, int sid)
        {
            if (helper != null && !helper.HasExited && loadedId == v.Id && loadedSid == sid) return;
            if (helper == null || helper.HasExited)
            {
                string runtime = VoiceStore.RuntimeDir;
                if (runtime == null) throw new InvalidOperationException("рушій не встановлено");
                var psi = new ProcessStartInfo(Path.Combine(runtime, "Keybrd.Voice.exe"))
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = runtime,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                helper = Process.Start(psi);
                helperIn = new StreamWriter(helper.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
                helper.ErrorDataReceived += (s, e) => { };   // читаємо й відкидаємо, щоб канал не заповнився
                helper.BeginErrorReadLine();
                loadedId = null;
            }
            SetStatus($"Завантажую голос «{v.Title}»…");
            string dir = VoiceStore.ModelDir(v.Id);
            var reply = Ask(new Dictionary<string, object>
            {
                ["cmd"] = "load", ["model"] = Path.Combine(dir, v.Model), ["tokens"] = Path.Combine(dir, v.Tokens),
                ["mode"] = v.Mode, ["sid"] = sid, ["threads"] = 2,
            }, 90000);
            if (!Json.GetBool(reply, "ok", false)) throw new InvalidOperationException(Json.GetString(reply, "error", "не вдалося завантажити модель"));
            loadedId = v.Id;
            loadedSid = sid;
            lastRate = (int)Json.GetNumber(reply, "rate", 22050);
            SetStatus($"Голос «{v.Title}» готовий.");
        }

        private static IDictionary<string, object> Ask(Dictionary<string, object> request, int timeoutMs)
        {
            helperIn.WriteLine(Json.Write(request).Replace("\r", "").Replace("\n", ""));
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                var read = helper.StandardOutput.ReadLineAsync();
                if (!read.Wait(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds)))
                {
                    KillHelper();
                    throw new TimeoutException("немає відповіді");
                }
                string line = read.Result;
                if (line == null) { KillHelper(); throw new InvalidOperationException("помічник завершився"); }
                line = line.Trim();
                if (line.StartsWith("{")) return Json.Parse(line) as IDictionary<string, object>;
            }
        }

        private static void KillHelper()
        {
            try { if (helper != null && !helper.HasExited) helper.Kill(); } catch { }
            helper = null; helperIn = null; loadedId = null;
        }

        /// <summary>Голос видаляють: помічник більше не тримає його модель.</summary>
        public static void Release(string id)
        {
            lock (helperLock) { if (loadedId == id) KillHelper(); }
        }

        /// <summary>Закриття програми: зупинити звук і помічника.</summary>
        public static void Shutdown()
        {
            Stop();
            lock (helperLock) { KillHelper(); }
        }

        // ---------- заготовка назв літер ----------

        /// <summary>
        /// Заздалегідь синтезувати назви літер і знаків, щоб помилку було чути миттєво.
        /// Робиться у фоні один раз за запуск для кожного голосу (далі все береться з кешу).
        /// </summary>
        public static void Precache(string layout)
        {
            var c = AppConfig.Current;
            if (!Active(layout)) return;
            string id = c.NeuralVoice;
            int sid = c.NeuralSpeaker;
            lock (precached) { if (!precached.Add(id + "|" + sid + "|" + Speed())) return; }
            var names = LetterNames.All(layout).ToList();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int made = 0;
                foreach (var n in names) if (Ensure(n, id, sid) != null) made++;
                DebugLog.Write("PRECACHE", $"{made} з {names.Count}");
            });
        }
    }

    /// <summary>Як називати літери, цифри й знаки голосом.</summary>
    public static class LetterNames
    {
        private static readonly Dictionary<char, string> Uk = new Dictionary<char, string>
        {
            ['а'] = "а", ['б'] = "бе", ['в'] = "ве", ['г'] = "ге", ['ґ'] = "ґе", ['д'] = "де", ['е'] = "е", ['є'] = "є", ['ж'] = "же",
            ['з'] = "зе", ['и'] = "и", ['і'] = "і", ['ї'] = "ї", ['й'] = "йот", ['к'] = "ка", ['л'] = "ел", ['м'] = "ем", ['н'] = "ен",
            ['о'] = "о", ['п'] = "пе", ['р'] = "ер", ['с'] = "ес", ['т'] = "те", ['у'] = "у", ['ф'] = "еф", ['х'] = "ха", ['ц'] = "це",
            ['ч'] = "че", ['ш'] = "ша", ['щ'] = "ща", ['ь'] = "м'який знак", ['ю'] = "ю", ['я'] = "я",
            ['\''] = "апостроф", ['ʼ'] = "апостроф", ['’'] = "апостроф",
            [' '] = "пробіл", ['.'] = "крапка", [','] = "кома", ['?'] = "знак питання", ['!'] = "знак оклику", ['-'] = "дефіс",
            ['–'] = "тире", ['—'] = "тире", [':'] = "двокрапка", [';'] = "крапка з комою", ['"'] = "лапки", ['('] = "дужка", [')'] = "дужка",
            ['0'] = "нуль", ['1'] = "один", ['2'] = "два", ['3'] = "три", ['4'] = "чотири", ['5'] = "п'ять", ['6'] = "шість",
            ['7'] = "сім", ['8'] = "вісім", ['9'] = "дев'ять",
        };

        /// <summary>Назва символу для озвучення: літера «б» — «бе», пробіл — «пробіл».</summary>
        public static string Name(string layout, char c)
        {
            char lower = char.ToLowerInvariant(c);
            if (layout != "en" && Uk.TryGetValue(lower, out var name)) return name;
            if (layout == "en") return c == ' ' ? "space" : char.IsLetter(c) ? char.ToUpperInvariant(c).ToString() : c.ToString();
            return c.ToString();
        }

        /// <summary>Усе, що може знадобитись при помилці, — для заготовки в кеші.</summary>
        public static IEnumerable<string> All(string layout)
            => layout == "en" ? Enumerable.Empty<string>() : Uk.Values.Distinct();

        /// <summary>Слово по літерах: «ава» → «а», «ве», «а».</summary>
        public static List<string> Spell(string layout, string token)
            => token.Where(ch => ch != ' ').Select(ch => Name(layout, ch)).ToList();
    }
}
