using System.Text;
using System.Text.RegularExpressions;
Console.OutputEncoding = Encoding.UTF8;
// Розгортає словник hunspell (.dic + .aff) у форми слів і відбирає ті, що складаються лише з літер однієї руки.
string lang = args[0], dicPath = args[1], affPath = args[2], outDir = args[3];
string leftSet = lang == "uk" ? "йцукефівапячсми'" : "qwertasdfgzxcvb";
string rightSet = lang == "uk" ? "нгшщзхїґролджєтьбю" : "yuiophjklnm";
string alpha = lang == "uk" ? "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя'" : "abcdefghijklmnopqrstuvwxyz";

var rules = new Dictionary<char, List<Rule>>();
var cross = new Dictionary<(bool, char), bool>();
foreach (var raw in File.ReadLines(affPath, Encoding.UTF8))
{
    var p = raw.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
    if (p.Length < 4 || (p[0] != "SFX" && p[0] != "PFX")) continue;
    bool pre = p[0] == "PFX"; char flag = p[1][0];
    if (p.Length == 4 && (p[2] == "Y" || p[2] == "N")) { cross[(pre, flag)] = p[2] == "Y"; continue; }
    if (p.Length < 5) continue;
    string strip = p[2] == "0" ? "" : p[2], add = p[3] == "0" ? "" : p[3];
    int slash = add.IndexOf('/'); if (slash >= 0) add = add.Substring(0, slash);
    string cond = p[4];
    Regex re = cond == "." ? null : new Regex(pre ? "^" + cond : cond + "$", RegexOptions.CultureInvariant);
    if (!rules.TryGetValue(flag, out var list)) rules[flag] = list = new List<Rule>();
    list.Add(new Rule { Prefix = pre, Strip = strip, Add = add, Cond = re, Cross = cross.TryGetValue((pre, flag), out var c) && c });
}
Console.WriteLine($"правил афіксів: {rules.Sum(r => r.Value.Count)}");

var lemmas = new List<string>(); var forms = new HashSet<string>(StringComparer.Ordinal); var lemmaSet = new HashSet<string>(StringComparer.Ordinal);
int entries = 0;
foreach (var raw in File.ReadLines(dicPath, Encoding.UTF8).Skip(1))
{
    if (raw.Length == 0 || raw[0] == '+') continue;
    string stem = raw, flags = "";
    int s = raw.IndexOf('/'); if (s >= 0) { stem = raw.Substring(0, s); flags = raw.Substring(s + 1); }
    int tab = flags.IndexOfAny(new[] { ' ', '\t' }); if (tab >= 0) flags = flags.Substring(0, tab);
    stem = stem.Replace('ʼ', '\'').Replace('’', '\'');
    if (stem.Length == 0) continue;
    entries++;
    bool keep = true; foreach (char ch in stem) { if (!alpha.Contains(ch)) { keep = false; break; } }   // малі літери: власні назви відпадають самі
    var outs = new List<string>();
    if (keep) { outs.Add(stem); if (lemmaSet.Add(stem)) lemmas.Add(stem); }
    foreach (char f in flags)
    {
        if (!rules.TryGetValue(f, out var rl)) continue;
        foreach (var r in rl)
        {
            if (r.Prefix) continue;   // у цих словниках префікси майже не вживаються (en: un-, re-… пропускаємо)
            if (r.Cond != null && !r.Cond.IsMatch(stem)) continue;
            if (r.Strip.Length > 0 && !stem.EndsWith(r.Strip, StringComparison.Ordinal)) continue;
            string w = stem.Substring(0, stem.Length - r.Strip.Length) + r.Add;
            outs.Add(w);
        }
    }
    foreach (var w0 in outs) { string w = w0.Replace('ʼ', '\'').Replace('’', '\''); bool ok = true; foreach (char ch in w) if (!alpha.Contains(ch)) { ok = false; break; } if (ok) forms.Add(w); }
}
Console.WriteLine($"записів .dic: {entries}, лем (малі літери): {lemmas.Count}, форм слів: {forms.Count}");

bool Only(string w, string set) { foreach (char ch in w) if (set.IndexOf(ch) < 0) return false; return true; }

// Відсіюємо те, чого не варто друкувати для навчання: вигуки й скорочення без голосних, «ггг», лайку.
string vowels = lang == "uk" ? "аеєиіїоуюя" : "aeiou";
string[] badSub = lang == "uk"
    ? new[] { "бля", "хуй", "хуя", "хує", "хуї", "пізд", "їб", "єб", "срак", "сран", "ссе", "ссу", "ссав", "мудак", "мудил", "гівн", "говн", "сук", "сучк", "курв", "шлюх", "підор", "педик", "залуп", "дрочи", "лох" }
    : Array.Empty<string>();
var badExact = lang == "en"
    ? new HashSet<string> { "ass", "asses", "arse", "arses", "sex", "sexy", "sexed", "sexes", "bastard", "bastards", "fag", "fags", "retard", "retards", "retarded", "tit", "tits", "wank" }
    : new HashSet<string>();
bool Decent(string w)
{
    if (!w.Any(c => vowels.IndexOf(c) >= 0)) return false;
    for (int i = 2; i < w.Length; i++) if (w[i] == w[i - 1] && w[i] == w[i - 2]) return false;   // «ггг»
    if (w[0] == w[1]) return false;                                                              // «вві», «iii»
    if (w.IndexOf('\'') == 0 || w.EndsWith("'")) return false;
    if (badExact.Contains(w)) return false;
    foreach (var b in badSub) if (w.Contains(b)) return false;
    return true;
}
Directory.CreateDirectory(outDir);
var merged = new List<string>();
foreach (var (name, set) in new[] { ("left", leftSet), ("right", rightSet) })
{
    var all = forms.Where(w => w.Length >= 3 && w.Length <= 9 && Only(w, set) && Decent(w)).ToList();
    // Спершу початкові форми (їх люди знають найкраще), потім решта; коротші раніше.
    var ordered = all.OrderBy(w => lemmaSet.Contains(w) ? 0 : 1).ThenBy(w => w.Length).ThenBy(w => w, StringComparer.Ordinal).ToList();
    File.WriteAllLines(Path.Combine(outDir, $"{lang}_{name}.txt"), ordered, new UTF8Encoding(false));
    merged.AddRange(ordered);
    Console.WriteLine($"{lang}/{name}: слів {ordered.Count} (з них початкових форм {ordered.Count(w => lemmaSet.Contains(w))}); приклади: {string.Join(" ", ordered.Take(12))} … {string.Join(" ", ordered.Skip(Math.Max(0, ordered.Count / 2)).Take(8))}");
}
File.WriteAllText(Path.Combine(outDir, $"words_{lang}_hand.txt"), string.Join(" ", merged.Distinct()), new UTF8Encoding(false));
Console.WriteLine($"разом {merged.Distinct().Count()} слів у words_{lang}_hand.txt");

class Rule { public bool Prefix, Cross; public string Strip, Add; public System.Text.RegularExpressions.Regex Cond; }
