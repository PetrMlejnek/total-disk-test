using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

// Údaje, které Windows ukazuje ve vlastnostech souboru (karta Podrobnosti).
[assembly: AssemblyTitle(TotalDiskTest.App.Name + " - HDD and SSD health check")]
[assembly: AssemblyProduct(TotalDiskTest.App.Name)]
[assembly: AssemblyCompany(TotalDiskTest.App.Author)]
[assembly: AssemblyCopyright("Copyright © " + TotalDiskTest.App.Year + " " + TotalDiskTest.App.Author + ", MIT license")]
[assembly: AssemblyVersion(TotalDiskTest.App.Version + ".0")]
[assembly: AssemblyFileVersion(TotalDiskTest.App.Version + ".0")]
[assembly: AssemblyInformationalVersion(TotalDiskTest.App.Version)]

namespace TotalDiskTest
{
    /// <summary>Název programu, verze, autor a adresy na jednom místě.</summary>
    internal static class App
    {
        public const string Name = "Total Disk Test";

        /// <summary>
        /// Verze programu. Zvyšuje se v commitu, který připravuje vydání; vydání na GitHubu pak nese
        /// značku „v“ + toto číslo (například v1.0.0).
        /// </summary>
        public const string Version = "1.1.1";

        public const string Author = "Petr Mlejnek";
        public const string Year = "2026";

        /// <summary>Stránka projektu a stránka s vydanými verzemi ke stažení.</summary>
        public const string Website = "https://github.com/PetrMlejnek/total-disk-test";
        public const string Releases = Website + "/releases";

        /// <summary>
        /// Stránka pro dobrovolný příspěvek autorovi. Je společná pro všechny autorovy projekty.
        /// Kdyby byla prázdná, odkaz „Podpořit autora“ se v okně neukáže.
        /// </summary>
        public const string Donate = "https://ko-fi.com/petrmlejnek";

        /// <summary>Název bez mezer – pro složku s nastavením.</summary>
        public const string Id = "TotalDiskTest";

        public const string NameVersion = Name + " " + Version;

        public static string Title
        {
            get { return NameVersion + L.T(" – kontrola disků HDD a SSD", " – HDD and SSD health check"); }
        }
    }

    /// <summary>Jeden jazyk rozhraní.</summary>
    internal sealed class Language
    {
        public string Code;         // "cs", "en", "de", "pt-br"…
        public string Name;         // název jazyka v tom jazyce; nepřekládá se
        public string Resource;     // překlad vložený do programu, nebo null
        public string File;         // překlad v souboru vedle programu, nebo null
    }

    /// <summary>
    /// Jazyk rozhraní. Čeština a angličtina jsou přímo ve zdrojovém kódu, vždy ve dvojici L.T("česky", "English"),
    /// takže tyto dva texty nemohou chybět ani se rozejít s kódem. Další jazyky jsou překlady anglických textů
    /// v souborech .po (běžný formát gettext, který znají překladatelské nástroje): složka lang se při sestavení
    /// vkládá do programu a soubor lang\kód.po vedle programu přidá nový jazyk nebo opraví vložený překlad.
    /// Text, který v překladu chybí, se ukáže anglicky.
    /// </summary>
    internal static class L
    {
        static bool czech = true;
        static string code = "cs";
        static Dictionary<string, string> table;      // překlady zvoleného jazyka podle anglického textu; u češtiny a angličtiny null
        static List<Language> languages;

        public static bool Czech { get { return czech; } }

        /// <summary>Kód zvoleného jazyka, například „cs“, „en“ nebo „de“.</summary>
        public static string Code { get { return code; } }

        public static string T(string cs, string en)
        {
            if (legacyCulture) Sync();
            if (czech) return cs;
            Dictionary<string, string> t = table;
            string s;
            return t != null && t.TryGetValue(en, out s) ? s : en;
        }

        // .NET Framework 3.5 (varianta pro Windows 7) neumí nastavit jazyk a zápis čísel všem vláknům najednou;
        // tam si ho každé vlákno bere samo: při vzniku (Apply) a při každém překladu textu (Sync).
        static CultureInfo culture;
        static bool legacyCulture;

        /// <summary>Nastaví nově vytvořenému vláknu jazyk programu. Potřeba jen ve starším .NET Frameworku.</summary>
        public static void Apply(Thread t)
        {
            CultureInfo ci = culture;
            if (!legacyCulture || ci == null) return;
            t.CurrentCulture = ci;
            t.CurrentUICulture = ci;
        }

        static void Sync()
        {
            CultureInfo ci = culture;
            Thread t = Thread.CurrentThread;
            if (ci == null || ReferenceEquals(t.CurrentCulture, ci)) return;
            t.CurrentCulture = ci;
            t.CurrentUICulture = ci;
        }

        /// <summary>Formát data a času ve zprávách.</summary>
        public static string DateTimeFormat { get { return czech ? "d. M. yyyy HH:mm:ss" : "yyyy-MM-dd HH:mm:ss"; } }

        /// <summary>
        /// Názvy atributů SMART jsou zapsány jako „Český název (English Name)“.
        /// V ostatních jazycích se použije část v závorce, případně její překlad.
        /// </summary>
        public static string Attr(string name)
        {
            if (czech) return name;
            int a = name.LastIndexOf('('), b = name.LastIndexOf(')');
            string en = a >= 0 && b > a ? name.Substring(a + 1, b - a - 1) : name;
            Dictionary<string, string> t = table;
            string s;
            return t != null && t.TryGetValue(en, out s) ? s : en;
        }

        /// <summary>
        /// Text uprostřed věty začíná malým písmenem („Spuštěn rychlý test…“). Němčina píše podstatná jména
        /// s velkým písmenem všude, tam se proto nic nemění.
        /// </summary>
        public static string LowerFirst(string s)
        {
            if (string.IsNullOrEmpty(s) || code == "de") return s;
            return char.ToLower(s[0]) + s.Substring(1);
        }

        // ------------------------------------------------------------------ seznam jazyků

        /// <summary>Jazyky, které program nabízí: čeština, angličtina a všechny nalezené překlady.</summary>
        public static List<Language> Languages
        {
            get
            {
                if (languages == null) languages = FindLanguages();
                return languages;
            }
        }

        static Language Make(string c, string name)
        {
            Language l = new Language();
            l.Code = c;
            l.Name = name;
            return l;
        }

        static string LangDir
        {
            get
            {
                try { return Path.Combine(Path.GetDirectoryName(typeof(L).Assembly.Location), "lang"); }
                catch (Exception) { return null; }
            }
        }

        static List<Language> FindLanguages()
        {
            List<Language> list = new List<Language>();
            list.Add(Make("cs", "Čeština"));
            list.Add(Make("en", "English"));
            List<Language> more = new List<Language>();
            try
            {
                foreach (string res in typeof(L).Assembly.GetManifestResourceNames())
                {
                    // Vložený překlad se jmenuje například TotalDiskTest.lang.de.po.
                    int a = res.IndexOf(".lang.", StringComparison.OrdinalIgnoreCase);
                    if (a < 0 || !res.EndsWith(".po", StringComparison.OrdinalIgnoreCase)) continue;
                    Language l = Make(res.Substring(a + 6, res.Length - a - 9).ToLowerInvariant(), null);
                    l.Resource = res;
                    more.Add(l);
                }
            }
            catch (Exception) { }
            try
            {
                string dir = LangDir;
                if (dir != null && Directory.Exists(dir))
                    foreach (string file in Directory.GetFiles(dir, "*.po"))
                    {
                        string c = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                        Language l = null;
                        foreach (Language x in more) if (x.Code == c) l = x;
                        if (l == null) { l = Make(c, null); more.Add(l); }
                        l.File = file;      // soubor vedle programu má přednost před vloženým překladem
                    }
            }
            catch (Exception) { }
            foreach (Language l in more)
            {
                if (l.Code == "cs" || l.Code == "en" || l.Code.Length < 2) continue;
                string header = null;
                try { using (TextReader r = Open(l)) ParsePo(r, out header, true); }
                catch (Exception) { continue; }
                l.Name = HeaderValue(header, "X-Native-Name");
                if (string.IsNullOrEmpty(l.Name))
                {
                    try { l.Name = CultureFor(l.Code).Parent.NativeName; }
                    catch (Exception) { l.Name = l.Code; }
                }
                if (l.Name.Length > 0) l.Name = char.ToUpper(l.Name[0]) + l.Name.Substring(1);
            }
            more.RemoveAll(delegate(Language l) { return l.Name == null; });
            more.Sort(delegate(Language a, Language b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            list.AddRange(more);
            return list;
        }

        static TextReader Open(Language l)
        {
            if (l.File != null) return new StreamReader(l.File, Encoding.UTF8);
            return new StreamReader(typeof(L).Assembly.GetManifestResourceStream(l.Resource), Encoding.UTF8);
        }

        static string HeaderValue(string header, string key)
        {
            if (header == null) return null;
            foreach (string line in header.Split('\n'))
                if (line.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase)) return line.Substring(key.Length + 1).Trim();
            return null;
        }

        static Language Find(string c)
        {
            if (string.IsNullOrEmpty(c)) return null;
            c = c.Trim().ToLowerInvariant().Replace('_', '-');
            if (c == "cz") c = "cs";
            foreach (Language l in Languages) if (l.Code == c) return l;
            int dash = c.IndexOf('-');
            string two = dash > 0 ? c.Substring(0, dash) : c;
            foreach (Language l in Languages) if (l.Code == two) return l;
            foreach (Language l in Languages) if (l.Code.StartsWith(two + "-")) return l;      // „pt“ najde „pt-br“
            if (two == "sk") return Find("cs");      // bez slovenského překladu je čeština bližší než angličtina
            return null;
        }

        static CultureInfo CultureFor(string c)
        {
            try { return CultureInfo.CreateSpecificCulture(c == "cs" ? "cs-CZ" : c == "en" ? "en-US" : c); }
            catch (Exception) { return CultureInfo.GetCultureInfo("en-US"); }
        }

        // ------------------------------------------------------------------ soubory .po

        /// <summary>
        /// Přečte soubor .po: dvojice msgid (anglický text) a msgstr (překlad). Záznam s prázdným msgid je hlavička.
        /// Stačí podmnožina formátu, kterou program používá: bez množných čísel a bez kontextu.
        /// </summary>
        internal static Dictionary<string, string> ParsePo(TextReader r, out string header, bool headerOnly)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            header = null;
            StringBuilder id = null, str = null, cur = null;
            while (true)
            {
                string line = r.ReadLine();
                string t = line == null ? null : line.Trim();
                bool start = t != null && t.StartsWith("msgid ", StringComparison.Ordinal);
                if (line == null || start)
                {
                    if (id != null && str != null)
                    {
                        if (id.Length == 0) { if (header == null) header = str.ToString(); if (headerOnly) return d; }
                        else if (str.Length > 0) d[id.ToString()] = str.ToString();
                    }
                    id = str = cur = null;
                    if (line == null) break;
                    if (headerOnly && header == null && d.Count > 0) return d;      // soubor bez hlavičky
                    id = cur = new StringBuilder();
                    Unquote(t.Substring(6), cur);
                }
                else if (t.Length == 0 || t[0] == '#') { }
                else if (t.StartsWith("msgstr ", StringComparison.Ordinal)) { str = cur = new StringBuilder(); Unquote(t.Substring(7), cur); }
                else if (t[0] == '"') { if (cur != null) Unquote(t, cur); }
                else cur = null;        // msgctxt, msgid_plural a podobné: program je nepoužívá
            }
            return d;
        }

        static void Unquote(string s, StringBuilder to)
        {
            int a = s.IndexOf('"'), b = s.LastIndexOf('"');
            if (a < 0 || b <= a) return;
            for (int i = a + 1; i < b; i++)
            {
                char ch = s[i];
                if (ch != '\\' || i + 1 >= b) { to.Append(ch); continue; }
                ch = s[++i];
                to.Append(ch == 'n' ? '\n' : ch == 't' ? '\t' : ch == 'r' ? '\r' : ch);
            }
        }

        /// <summary>
        /// Zástupná místa textu ({0}, {1:0.0}…) v ustáleném pořadí. Překlad, který je nemá stejná jako originál,
        /// by při dosazování hodnot shodil program, a proto se nepoužije.
        /// </summary>
        internal static string Holes(string s)
        {
            List<string> list = new List<string>();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '}') { list.Add("?"); continue; }
                if (s[i] != '{') continue;
                int end = s.IndexOf('}', i);
                if (end < 0 || end == i + 1 || !char.IsDigit(s[i + 1])) { list.Add("?"); continue; }
                list.Add(s.Substring(i + 1, end - i - 1));
                i = end;
            }
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list.ToArray());
        }

        /// <summary>
        /// Upraví překlad, aby šel bezpečně použít místo originálu. Zástupná místa musí být stejná. Texty se skládají
        /// za sebe, proto záleží na mezerách a koncích řádků na okrajích: kde je překladatel napsal, platí jeho volba
        /// (větu smí poskládat jinak, například „3“ + „× během testu“); kde chybějí, doplní se z originálu, protože
        /// mezera na konci se snadno ztratí. Před znaménko, před které se mezera nepíše, se nedoplňuje.
        /// Nepoužitelný překlad vrátí jako null.
        /// </summary>
        internal static string Fit(string en, string tr)
        {
            if (tr == null) return null;
            string core = tr.Trim();
            if (core.Length == 0) return null;
            if (Holes(en) != Holes(tr)) return null;
            int a = 0;
            while (a < en.Length && char.IsWhiteSpace(en[a])) a++;
            int b = en.Length;
            while (b > a && char.IsWhiteSpace(en[b - 1])) b--;
            int c = 0;
            while (c < tr.Length && char.IsWhiteSpace(tr[c])) c++;
            int e = tr.Length;
            while (e > c && char.IsWhiteSpace(tr[e - 1])) e--;
            // Okraj, který překladatel napsal, platí. Chybí-li, vezme se z originálu.
            string lead = c > 0 ? tr.Substring(0, c) : "×.,;:)!?%。，、；：）".IndexOf(core[0]) >= 0 ? "" : en.Substring(0, a);
            string tail = e < tr.Length ? tr.Substring(e) : en.Substring(b);
            return lead + core + tail;
        }

        static Dictionary<string, string> Load(Language l)
        {
            Dictionary<string, string> t = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string header;
                Dictionary<string, string> raw;
                using (TextReader r = Open(l)) raw = ParsePo(r, out header, false);
                foreach (KeyValuePair<string, string> p in raw)
                {
                    string s = Fit(p.Key, p.Value);
                    if (s != null) t[p.Key] = s;
                }
            }
            catch (Exception) { }       // nečitelný soubor: texty zůstanou anglicky
            return t;
        }

        // ------------------------------------------------------------------ volba jazyka


        /// <summary>Zvolí jazyk: parametr --lang, jinak dříve uložená volba, jinak jazyk Windows.</summary>
        public static void Init(string forced)
        {
            string c = forced;
            if (string.IsNullOrEmpty(c))
            {
                c = Settings.Get("lang");
            }
            if (string.IsNullOrEmpty(c)) c = CultureInfo.CurrentUICulture.Name;
            Set(c);
        }

        public static void Set(bool cz) { Set(cz ? "cs" : "en"); }

        /// <summary>Přepne jazyk textů i zápis čísel (desetinná čárka nebo tečka) ve všech vláknech. Neznámý kód znamená angličtinu.</summary>
        public static void Set(string c)
        {
            Language l = Find(c) ?? Find("en");
            table = l.Code == "cs" || l.Code == "en" ? null : Load(l);
            czech = l.Code == "cs";
            code = l.Code;
            CultureInfo ci = CultureFor(l.Code);
            culture = ci;
            // Výchozí jazyk nových vláken umí až .NET Framework 4.5, proto se nastavuje přes reflexi, jen když existuje.
            PropertyInfo p1 = typeof(CultureInfo).GetProperty("DefaultThreadCurrentCulture");
            PropertyInfo p2 = typeof(CultureInfo).GetProperty("DefaultThreadCurrentUICulture");
            legacyCulture = p1 == null || p2 == null;
            if (!legacyCulture)
            {
                p1.SetValue(null, ci, null);
                p2.SetValue(null, ci, null);
            }
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;
        }

        /// <summary>Zapamatuje zvolený jazyk pro příští spuštění.</summary>
        public static void Save()
        {
            Settings.Set("lang", Code);     // nejde-li volbu uložit, jazyk platí jen pro toto spuštění
        }
    }

    /// <summary>Volby, které si program pamatuje mezi spuštěními (jazyk, naposledy použitá karta): řádky „název=hodnota“.</summary>
    internal static class Settings
    {
        /// <summary>Jen pro zkoušky: jiný soubor než ten v profilu uživatele.</summary>
        public static string FileOverride;

        static string FilePath
        {
            get
            {
                if (FileOverride != null) return FileOverride;
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App.Id);
                return Path.Combine(dir, "settings.ini");
            }
        }

        /// <summary>Uložená hodnota, nebo null, když chybí nebo soubor nejde přečíst.</summary>
        public static string Get(string key)
        {
            string found = null;
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) found = line.Substring(key.Length + 1).Trim();
            }
            catch (Exception) { }     // soubor s nastavením ještě neexistuje
            return found;
        }

        /// <summary>Uloží hodnotu a ostatní řádky nechá být. Když to nejde (jen pro čtení), volba platí pro toto spuštění.</summary>
        public static void Set(string key, string value)
        {
            try
            {
                List<string> lines = new List<string>();
                try
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                        if (line.Trim().Length > 0 && !line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) lines.Add(line);
                }
                catch (Exception) { }
                lines.Add(key + "=" + value);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch (Exception) { }
        }
    }
}
