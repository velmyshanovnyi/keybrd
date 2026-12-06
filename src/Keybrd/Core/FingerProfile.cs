using System;
using System.Collections.Generic;
using System.Linq;

namespace Keybrd.Core
{
    /// <summary>
    /// Навчання для користувачів, у яких є лише частина пальців.
    ///
    /// Користувач позначає наявні пальці, а програма сама розподіляє клавіші клавіатури між ними:
    ///   • менший рух пальців — кожна клавіша йде пальцю, для якого вона ближча до його домашньої позиції;
    ///   • рівніше навантаження — часті літери не збираються на одному пальці;
    ///   • рідше один палець на двох сусідніх літерах слова (це найповільніше).
    /// Далі працює звичайне розумне навчання (потік слів без курсу), але відкриття літер іде від домашніх клавіш
    /// наявних пальців, а кольори пальців і підказки на екрані — за новим розподілом.
    ///
    /// Тренажер не бачить, яким пальцем натиснуто клавішу, а лише саму клавішу: розподіл — підказка, а не перевірка.
    /// </summary>
    public static class FingerProfile
    {
        public const string AllTokens = "LP,LR,LM,LI,LT,RT,RI,RM,RR,RP";

        // Вісім пальців без великих (великий палець — пробіл) від лівого мізинця до правого.
        private static readonly string[] Tokens = { "LP", "LR", "LM", "LI", "RI", "RM", "RR", "RP" };
        private static readonly Finger[] Fingers = { Finger.LPinky, Finger.LRing, Finger.LMiddle, Finger.LIndex, Finger.RIndex, Finger.RMiddle, Finger.RRing, Finger.RPinky };
        // Домашні клавіші: Ф І В А і О Л Д Ж (скан-коди основного ряду).
        private static readonly int[] HomeScan = { 0x1E, 0x1F, 0x20, 0x21, 0x24, 0x25, 0x26, 0x27 };
        // Наскільки «дорогий» рух палець-за-пальцем: мізинець слабший, вказівний сильніший.
        private static readonly double[] Weight = { 1.35, 1.15, 1.0, 0.9, 0.9, 1.0, 1.15, 1.35 };

        public static string Name(string token)
        {
            switch (token)
            {
                case "LP": return "лівий мізинець"; case "LR": return "лівий безіменний"; case "LM": return "лівий середній";
                case "LI": return "лівий вказівний"; case "LT": return "лівий великий"; case "RT": return "правий великий";
                case "RI": return "правий вказівний"; case "RM": return "правий середній"; case "RR": return "правий безіменний";
                default: return "правий мізинець";
            }
        }

        public static IEnumerable<string> AllTokenList => AllTokens.Split(',');

        // ---------- вибір користувача ----------

        private static string cachedConfig, cachedKey;
        private static bool cachedUse;
        private static int[] cachedIdx = new int[0];

        private static void Refresh()
        {
            var c = AppConfig.Current;
            if (cachedConfig == c.Fingers && cachedUse == c.UseFingers) return;
            cachedConfig = c.Fingers; cachedUse = c.UseFingers;
            var have = new HashSet<string>((c.Fingers ?? "").Split(',').Select(t => t.Trim()));
            cachedIdx = Enumerable.Range(0, 8).Where(i => have.Contains(Tokens[i])).ToArray();
            bool active = c.UseFingers && cachedIdx.Length > 0 && cachedIdx.Length < 8;
            cachedKey = active ? string.Join("", cachedIdx.Select(i => Tokens[i])) : "";
        }

        /// <summary>Чи діє зараз індивідуальний розподіл клавіш (увімкнено, і пальців не всі вісім).</summary>
        public static bool Active { get { Refresh(); return cachedKey.Length > 0; } }

        /// <summary>Короткий ключ профілю («LIRIRM») для збереження прогресу; порожній, якщо профіль не діє.</summary>
        public static string Key { get { Refresh(); return cachedKey; } }

        /// <summary>Наявні пальці без великих (індекси в масивах від лівого мізинця до правого).</summary>
        public static int[] AvailableIndexes { get { Refresh(); return cachedIdx; } }

        public static bool HasThumb(char side) => (AppConfig.Current.Fingers ?? "").Split(',').Contains(side == 'L' ? "LT" : "RT");

        /// <summary>Підключити розподіл до таблиці пальців розкладки.</summary>
        public static void Install()
        {
            KeyboardLayout.FingerOverride = id =>
            {
                if (!Active) return null;
                return MapFor(AppConfig.Current.Layout).Map.TryGetValue(id, out var f) ? f : (Finger?)null;
            };
        }

        // ---------- розподіл ----------

        public sealed class Result
        {
            public Dictionary<int, Finger> Map = new Dictionary<int, Finger>();
            public Dictionary<int, double> Dist = new Dictionary<int, double>();
            public string Order = "";
            public Dictionary<char, int> KeyOf = new Dictionary<char, int>();
        }

        private static readonly Dictionary<string, Result> Cache = new Dictionary<string, Result>();

        public static Result MapFor(string layout)
        {
            string key = layout + "|" + Key;
            if (Cache.TryGetValue(key, out var r)) return r;
            r = Compute(layout, AvailableIndexes);
            Cache[key] = r;
            return r;
        }

        /// <summary>Порядок відкриття літер і знаків для цього профілю.</summary>
        public static string Order(string layout) => MapFor(layout).Order;

        /// <summary>Наскільки клавіша далека від домашньої позиції свого пальця (0 — домашня).</summary>
        public static double Distance(string layout, int id) => MapFor(layout).Dist.TryGetValue(id, out var d) ? d : 2;

        private static bool Pos(int id, out int row, out double x) => KeyboardLayout.Position(id, out row, out x);

        private static double CostOf(int fingerIdx, int row, double x)
        {
            Pos(HomeScan[fingerIdx], out int hr, out double hx);
            double dx = x - hx, dy = 1.15 * (row - hr);
            return Weight[fingerIdx] * (0.35 + Math.Sqrt(dx * dx + dy * dy));
        }

        private static double DistOf(int fingerIdx, int row, double x)
        {
            Pos(HomeScan[fingerIdx], out int hr, out double hx);
            double dx = x - hx, dy = 1.15 * (row - hr);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Розподіл клавіш між наявними пальцями. Мета — сума за клавішами: частота × ціна руху пальця,
        /// плюс штраф за нерівне навантаження, плюс штраф за часті пари літер одним пальцем.
        /// Починаємо з «кожна клавіша — найближчому пальцю» і по одній переставляємо клавіші, доки це покращує мету.
        /// Алгоритм детермінований: той самий вибір пальців завжди дає той самий розподіл.
        /// </summary>
        private static Result Compute(string layout, int[] fingers)
        {
            var res = new Result();
            if (fingers.Length == 0) return res;
            var m = LanguageModel.For(layout);

            // Клавіші: літери розкладки плюс знаки, що натискаються без Shift.
            string letters = DynamicTrainer.BaseLetters(layout);
            var keys = new List<(char c, int id, int row, double x, bool letter)>();
            var seen = new HashSet<int>();
            foreach (char c in letters)
                if (KeyboardLayout.Find(layout, c, out int id, out bool sh) && !sh && Pos(id, out int row, out double x) && seen.Add(id))
                    keys.Add((c, id, row, x, true));
            foreach (char c in ".,-")
                if (KeyboardLayout.Find(layout, c, out int id, out bool sh) && !sh && Pos(id, out int row, out double x) && seen.Add(id))
                    keys.Add((c, id, row, x, false));
            int n = keys.Count;

            double total = keys.Where(k => k.letter).Sum(k => m.LetterWeight(k.c));
            var freq = keys.Select(k => k.letter ? m.LetterWeight(k.c) / Math.Max(1e-9, total) : 0.002).ToArray();

            // Пари літер: вага «літера a, потім літера b».
            var pair = new double[n, n];
            double pairTotal = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    if (keys[i].letter && keys[j].letter) { pair[i, j] = m.BigramWeight("" + keys[i].c + keys[j].c); pairTotal += pair[i, j]; }
            if (pairTotal > 0) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) pair[i, j] /= pairTotal;

            const double Balance = 6.0, SameFinger = 8.0;
            var assign = new int[n];
            for (int i = 0; i < n; i++)
                assign[i] = fingers.OrderBy(f => CostOf(f, keys[i].row, keys[i].x)).First();

            double Objective()
            {
                double j = 0;
                var load = new Dictionary<int, double>();
                for (int i = 0; i < n; i++)
                {
                    j += freq[i] * CostOf(assign[i], keys[i].row, keys[i].x);
                    load[assign[i]] = (load.TryGetValue(assign[i], out var l) ? l : 0) + freq[i];
                }
                j += Balance * load.Values.Sum(l => l * l);
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < n; b++)
                        if (pair[a, b] > 0 && assign[a] == assign[b] && a != b) j += SameFinger * pair[a, b];
                return j;
            }

            double best = Objective();
            var order = Enumerable.Range(0, n).OrderByDescending(i => freq[i]).ThenBy(i => keys[i].c).ToArray();
            for (int pass = 0; pass < 40; pass++)
            {
                bool changed = false;
                foreach (int i in order)
                {
                    int keep = assign[i];
                    int bestF = keep; double bestJ = best;
                    foreach (int f in fingers)
                    {
                        if (f == keep) continue;
                        assign[i] = f;
                        double j = Objective();
                        if (j < bestJ - 1e-9) { bestJ = j; bestF = f; }
                    }
                    assign[i] = bestF;
                    if (bestF != keep) { best = bestJ; changed = true; }
                }
                if (!changed) break;
            }

            for (int i = 0; i < n; i++)
            {
                res.Map[keys[i].id] = Fingers[assign[i]];
                res.Dist[keys[i].id] = DistOf(assign[i], keys[i].row, keys[i].x);
                res.KeyOf[keys[i].c] = keys[i].id;
            }

            // Порядок відкриття: спершу домашні клавіші наявних пальців, далі сусідні; серед рівних — частіші літери.
            var letterKeys = Enumerable.Range(0, n).Where(i => keys[i].letter).OrderBy(i => Math.Round(res.Dist[keys[i].id], 2)).ThenByDescending(i => freq[i]).ThenBy(i => keys[i].c);
            var extraKeys = Enumerable.Range(0, n).Where(i => !keys[i].letter).OrderBy(i => res.Dist[keys[i].id]).ThenBy(i => keys[i].c);
            res.Order = new string(letterKeys.Concat(extraKeys).Select(i => keys[i].c).ToArray());
            return res;
        }

        /// <summary>Що розподілено на кожен палець — для показу в налаштуваннях.</summary>
        public static List<KeyValuePair<string, string>> Summary(string layout)
        {
            var r = MapFor(layout);
            var list = new List<KeyValuePair<string, string>>();
            foreach (int i in AvailableIndexes)
            {
                var chars = r.KeyOf.Where(kv => r.Map[kv.Value] == Fingers[i]).OrderBy(kv => r.Dist[kv.Value]).Select(kv => char.ToUpperInvariant(kv.Key).ToString());
                list.Add(new KeyValuePair<string, string>(Name(Tokens[i]), string.Join(" ", chars)));
            }
            return list;
        }
    }
}
