using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SherpaOnnx;
using Keybrd.Core;

namespace Keybrd.Voice
{
    /// <summary>
    /// Голосовий помічник. Читає з stdin рядки JSON, відповідає рядками JSON у stdout (UTF-8).
    ///   {"cmd":"load","model":"...onnx","tokens":"...txt","mode":"codepoints|text","sid":0,"threads":2}
    ///   {"cmd":"say","text":"слово","out":"C:\\...\\a.wav","speed":1.0}
    ///   {"cmd":"quit"}
    /// Відповідь: {"ok":true,...} або {"ok":false,"error":"..."}.
    /// Текст приходить у UTF-8 по каналу — не аргументом командного рядка, який калічить кирилицю.
    /// </summary>
    internal static class Program
    {
        private static OfflineTts tts;
        private static bool codepoints;
        private static HashSet<int> tokenSet;
        private static int sid;

        private static int Main()
        {
            var utf8 = new UTF8Encoding(false);
            var input = new StreamReader(Console.OpenStandardInput(), utf8);
            var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };

            string line;
            // Коли тренажер закривається, канал замикається, ReadLine повертає null — і помічник завершується сам.
            while ((line = input.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                var reply = new Dictionary<string, object>();
                try
                {
                    var req = Json.Parse(line) as IDictionary<string, object>;
                    string cmd = Json.GetString(req, "cmd", "");
                    if (cmd == "quit") { reply["ok"] = true; output.WriteLine(Json.Write(reply).Replace("\r", "").Replace("\n", "")); break; }
                    if (cmd == "load") Load(req, reply);
                    else if (cmd == "say") Say(req, reply);
                    else if (cmd == "ping") reply["ok"] = true;
                    else { reply["ok"] = false; reply["error"] = "unknown command"; }
                }
                catch (Exception ex)
                {
                    reply["ok"] = false;
                    reply["error"] = ex.GetType().Name + ": " + ex.Message;
                }
                output.WriteLine(Json.Write(reply).Replace("\r", "").Replace("\n", ""));
            }
            try { tts?.Dispose(); } catch { }
            return 0;
        }

        private static void Load(IDictionary<string, object> req, Dictionary<string, object> reply)
        {
            string model = Json.GetString(req, "model", ""), tokens = Json.GetString(req, "tokens", "");
            var cfg = new OfflineTtsConfig();
            cfg.Model.Vits.Model = model;
            cfg.Model.Vits.Tokens = tokens;
            cfg.Model.NumThreads = (int)Json.GetNumber(req, "threads", 2, 1, 8);
            cfg.Model.Provider = "cpu";
            cfg.Model.Debug = 0;
            cfg.MaxNumSentences = 1;
            try { tts?.Dispose(); } catch { }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            tts = new OfflineTts(cfg);
            codepoints = Json.GetString(req, "mode", "text") == "codepoints";
            sid = (int)Json.GetNumber(req, "sid", 0, 0, 1000);

            // Модель типу «text»: кожен символ тексту — свій токен. Запам'ятовуємо, які символи модель знає.
            tokenSet = new HashSet<int>();
            if (codepoints)
                foreach (var l in File.ReadAllLines(tokens, Encoding.UTF8))
                {
                    if (l.Length == 0) continue;
                    int cut = l.LastIndexOf(' ');
                    string sym = cut > 0 ? l.Substring(0, cut) : l;
                    if (sym.Length == 0 && cut == 0) sym = " ";
                    foreach (int cp in CodePoints(sym)) tokenSet.Add(cp);
                }
            reply["ok"] = true;
            reply["rate"] = tts.SampleRate;
            reply["ms"] = sw.ElapsedMilliseconds;
        }

        private static IEnumerable<int> CodePoints(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) { yield return char.ConvertToUtf32(s[i], s[i + 1]); i++; }
                else yield return s[i];
            }
        }

        private static void Say(IDictionary<string, object> req, Dictionary<string, object> reply)
        {
            if (tts == null) throw new InvalidOperationException("model not loaded");
            string text = Json.GetString(req, "text", "").Trim(), path = Json.GetString(req, "out", "");
            float speed = (float)Json.GetNumber(req, "speed", 1.0, 0.3, 3.0);
            if (text.Length == 0 || path.Length == 0) throw new ArgumentException("empty text or path");

            // Дуже короткий текст без розділового знака модель може «проковтнути» (тиша): крапка це виправляє.
            if (text.Length <= 3 && ".!?…,:;".IndexOf(text[text.Length - 1]) < 0) text += ".";

            var gen = new OfflineTtsGenerationConfig { Sid = sid, Speed = speed, SilenceScale = 0.15f };
            if (codepoints)
            {
                // Кожне речення — окремий масив кодів символів (малими літерами); невідомі моделі символи пропускаємо.
                var sentences = new List<int[]>();
                var cur = new List<int>();
                foreach (int cp in CodePoints(text.ToLowerInvariant()))
                {
                    if (tokenSet.Contains(cp)) cur.Add(cp);
                    if ((cp == '.' || cp == '!' || cp == '?') && cur.Count > 1) { sentences.Add(cur.ToArray()); cur.Clear(); }
                }
                if (cur.Count > 0) sentences.Add(cur.ToArray());
                if (sentences.Count == 0) throw new ArgumentException("no known symbols");
                gen.PhonemeCodepoints = sentences.ToArray();
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var audio = tts.GenerateWithConfig(text, gen, null);
            try
            {
                var samples = audio.Samples;
                if (samples == null || samples.Length == 0) throw new InvalidOperationException("empty audio");
                WriteWav(path, samples, audio.SampleRate);
                reply["ok"] = true;
                reply["ms"] = sw.ElapsedMilliseconds;
                reply["sec"] = Math.Round(samples.Length / (double)audio.SampleRate, 2);
            }
            finally { audio.Dispose(); }
        }

        /// <summary>
        /// 16-бітний моно WAV. Гучність вирівнюється до однакової: пік 0,85, але підсилення не більше ніж у 12 разів,
        /// щоб не роздувати шум у тихих слів. Запис через тимчасовий файл — недописаного звуку в кеші не лишається.
        /// </summary>
        private static void WriteWav(string path, float[] samples, int rate)
        {
            float peak = 0;
            foreach (var s in samples) { float a = Math.Abs(s); if (a > peak) peak = a; }
            float gain = peak > 0.0005f ? Math.Min(12f, 0.85f / peak) : 1f;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = samples.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var s in samples)
                {
                    float v = Math.Max(-1f, Math.Min(1f, s * gain));
                    w.Write((short)Math.Round(v * 32767));
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
