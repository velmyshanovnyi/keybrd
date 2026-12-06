using System;
using System.Collections.Generic;
using System.Linq;

namespace Keybrd.Core
{
    /// <summary>
    /// Об'єднання даних з двох комп'ютерів (локальний файл і копія в хмарі). Працює на рівні JSON,
    /// тому не залежить від того, що зараз у пам'яті програми. Правила:
    ///   • вправи складаються разом без дублів;
    ///   • для уроку — найкращий результат, «зараховано» не скасовується;
    ///   • для клавіші, пари літер, слова, сполучення — запис, у якому більше даних або який свіжіший;
    ///   • налаштування — цілком з того боку, де їх змінювали пізніше (розмір і місце вікна лишаються місцевими).
    /// Об'єднання не залежить від порядку: A+B дає те саме, що B+A, тож усі пристрої сходяться до одного стану.
    /// </summary>
    public static class SyncMerge
    {
        private static IDictionary<string, object> D(object o) => o as IDictionary<string, object>;
        private static double N(object o) => o is double d ? d : 0;
        private static double N(IDictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out var v) ? N(v) : 0;

        /// <summary>Запис із ключами за абеткою: однакові дані завжди дають однаковий текст, хоч би звідки вони прийшли.</summary>
        private static string W(object value) => Json.Write(Sorted(value));

        private static object Sorted(object value)
        {
            if (value is IDictionary<string, object> d)
            {
                var result = new Dictionary<string, object>();
                foreach (var key in d.Keys.OrderBy(k => k, StringComparer.Ordinal)) result[key] = Sorted(d[key]);
                return result;
            }
            if (value is List<object> list) return list.Select(Sorted).ToList();
            return value;
        }

        private static IDictionary<string, object> Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return D(Json.Parse(json)); } catch { return null; }
        }

        /// <summary>Текст у єдиному вигляді — щоб порівнювати «чи щось змінилось».</summary>
        public static string Canonical(string json)
        {
            var d = Parse(json);
            return d == null ? "" : W(d);
        }

        /// <summary>Об'єднати два словники: спільні ключі — через pick, решта переноситься як є.</summary>
        private static Dictionary<string, object> Map(object local, object remote, Func<object, object, object> pick)
        {
            var result = new Dictionary<string, object>();
            var a = D(local); var b = D(remote);
            if (a != null) foreach (var kv in a) result[kv.Key] = kv.Value;
            if (b != null)
                foreach (var kv in b)
                    result[kv.Key] = result.TryGetValue(kv.Key, out var mine) ? pick(mine, kv.Value) : kv.Value;
            return result;
        }

        /// <summary>Словник «розкладка → елементи»: об'єднуємо елементи кожної розкладки.</summary>
        private static Dictionary<string, object> ByLayout(object local, object remote, Func<object, object, object> pick)
            => Map(local, remote, (x, y) => Map(x, y, pick));

        private static double At(object list, int i) => list is List<object> l && l.Count > i ? N(l[i]) : 0;

        // ---------- stats.json ----------

        public static string Stats(string local, string remote)
        {
            var a = Parse(local); var b = Parse(remote);
            if (a == null) return b == null ? local : W(b);
            if (b == null) return W(a);

            var result = new Dictionary<string, object>();
            foreach (var kv in a) result[kv.Key] = kv.Value;

            // Вправи: разом, без дублів, за часом.
            var seen = new HashSet<string>();
            var sessions = new List<object>();
            foreach (var src in new[] { a, b })
                if (src.TryGetValue("sessions", out var s) && s is List<object> list)
                    foreach (var o in list)
                    {
                        var d = D(o);
                        if (d == null) continue;
                        string key = $"{Json.GetString(d, "ts", "")}|{Json.GetString(d, "layout", "")}|{Json.GetString(d, "lesson", "")}|{N(d, "chars")}|{N(d, "errors")}";
                        if (seen.Add(key)) sessions.Add(o);
                    }
            result["sessions"] = sessions.OrderBy(o => Json.GetString(D(o), "ts", ""), StringComparer.Ordinal).ToList();

            // Уроки: найкраще з обох.
            a.TryGetValue("lessons", out var la); b.TryGetValue("lessons", out var lb);
            result["lessons"] = Map(la, lb, (x, y) =>
            {
                var dx = D(x); var dy = D(y);
                if (dx == null) return y;
                if (dy == null) return x;
                return new Dictionary<string, object>
                {
                    ["best"] = Math.Max(N(dx, "best"), N(dy, "best")),
                    ["bestAccuracy"] = Math.Max(N(dx, "bestAccuracy"), N(dy, "bestAccuracy")),
                    ["passed"] = Json.GetBool(dx, "passed", false) || Json.GetBool(dy, "passed", false),
                    ["attempts"] = Math.Max(N(dx, "attempts"), N(dy, "attempts")),
                };
            });

            // Клавіші й пари: запис, у якому більше натискань (при рівності — більший час, щоб вибір не залежав від порядку).
            object MoreData(object x, object y)
            {
                double tx = N(D(x), "hits") + N(D(x), "errors"), ty = N(D(y), "hits") + N(D(y), "errors");
                if (tx != ty) return tx > ty ? x : y;
                return N(D(x), "totalMs") >= N(D(y), "totalMs") ? x : y;
            }
            foreach (var name in new[] { "keys", "bigrams" })
            {
                a.TryGetValue(name, out var xa); b.TryGetValue(name, out var xb);
                result[name] = ByLayout(xa, xb, MoreData);
            }

            a.TryGetValue("confusions", out var ca); b.TryGetValue("confusions", out var cb);
            result["confusions"] = ByLayout(ca, cb, (x, y) => At(x, 0) != At(y, 0) ? (At(x, 0) > At(y, 0) ? x : y) : (At(x, 1) >= At(y, 1) ? x : y));

            a.TryGetValue("shift", out var sa); b.TryGetValue("shift", out var sb);
            result["shift"] = Map(sa, sb, (x, y) =>
            {
                double tx = At(x, 0) + At(x, 1), ty = At(y, 0) + At(y, 1);
                return tx != ty ? (tx > ty ? x : y) : (At(x, 0) >= At(y, 0) ? x : y);
            });

            return W(result);
        }

        // ---------- mastery.json ----------

        public static string Mastery(string local, string remote)
        {
            var a = Parse(local); var b = Parse(remote);
            if (a == null) return b == null ? local : W(b);
            if (b == null) return W(a);

            var result = new Dictionary<string, object>();
            foreach (var kv in a) result[kv.Key] = kv.Value;

            // Елемент: [оцінка, спроб, чистих поспіль, мс, день, помилок, інтервал, день перевірки].
            // Беремо свіжіший; за однакового дня — той, де більше спроб, далі — вища оцінка.
            object Fresher(object x, object y)
            {
                if (At(x, 4) != At(y, 4)) return At(x, 4) > At(y, 4) ? x : y;
                if (At(x, 1) != At(y, 1)) return At(x, 1) > At(y, 1) ? x : y;
                return At(x, 0) >= At(y, 0) ? x : y;
            }
            foreach (var name in new[] { "words", "grams", "keys" })
            {
                a.TryGetValue(name, out var xa); b.TryGetValue(name, out var xb);
                result[name] = ByLayout(xa, xb, Fresher);
            }

            a.TryGetValue("unlocked", out var ua); b.TryGetValue("unlocked", out var ub);
            result["unlocked"] = Map(ua, ub, (x, y) => Math.Max(N(x), N(y)));

            // Власний темп: швидший з двох (менший інтервал) — він відповідає кращій навичці.
            a.TryGetValue("pace", out var pa); b.TryGetValue("pace", out var pb);
            result["pace"] = Map(pa, pb, (x, y) => N(x) > 0 && N(y) > 0 ? Math.Min(N(x), N(y)) : Math.Max(N(x), N(y)));

            return W(result);
        }

        // ---------- config.json ----------

        /// <summary>Вибір пальців: у хмару йде лише тоді, коли користувач сам поставив для цього окрему галочку.</summary>
        private static readonly string[] HealthKeys = { "fingers", "useFingers", "syncFingers" };

        /// <summary>Ключі, що лишаються місцевими на кожному комп'ютері.</summary>
        private static readonly string[] LocalOnly = { "window", "debugLog", "debugDayOffset" };

        /// <summary>Налаштування: перемагає той бік, де їх змінювали пізніше. Вікно — завжди місцеве.</summary>
        public static string Config(string local, string remote)
        {
            var a = Parse(local); var b = Parse(remote);
            if (a == null) return b == null ? local : W(b);
            if (b == null) return W(a);
            string ta = Json.GetString(a, "updatedAt", ""), tb = Json.GetString(b, "updatedAt", "");
            if (string.CompareOrdinal(tb, ta) <= 0) return W(a);

            var result = new Dictionary<string, object>();
            foreach (var kv in b) if (!LocalOnly.Contains(kv.Key)) result[kv.Key] = kv.Value;
            foreach (var key in LocalOnly) if (a.TryGetValue(key, out var v)) result[key] = v;
            // Вибір пальців — відомості про здоров'я: у хмарі його може не бути (за замовчуванням не зберігається), тоді лишається місцевий.
            foreach (var key in HealthKeys) if (!result.ContainsKey(key) && a.TryGetValue(key, out var hv)) result[key] = hv;
            return W(result);
        }

        /// <summary>Що з налаштувань іде в хмару: усе, крім місцевого.</summary>
        public static string ConfigForCloud(string json)
        {
            var a = Parse(json);
            if (a == null) return json;
            var result = new Dictionary<string, object>();
            foreach (var kv in a) if (!LocalOnly.Contains(kv.Key)) result[kv.Key] = kv.Value;
            if (!Json.GetBool(a, "syncFingers", false)) { result.Remove("fingers"); result.Remove("useFingers"); }
            return W(result);
        }
    }
}
