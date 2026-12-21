using System;
using System.Globalization;
using System.IO;
using System.Reflection;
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
        public const string Version = "1.0.3";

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

    /// <summary>
    /// Jazyk rozhraní: čeština nebo angličtina. Texty jsou ve zdrojovém kódu vždy ve dvojici
    /// L.T("česky", "English"), takže překlad nemůže chybět ani se rozejít s kódem.
    /// </summary>
    internal static class L
    {
        public static bool Czech = true;

        public static string T(string cs, string en) { return Czech ? cs : en; }

        public static string Code { get { return Czech ? "cs" : "en"; } }

        /// <summary>Formát data a času ve zprávách.</summary>
        public static string DateTimeFormat { get { return Czech ? "d. M. yyyy HH:mm:ss" : "yyyy-MM-dd HH:mm:ss"; } }

        /// <summary>
        /// Názvy atributů SMART jsou zapsány jako „Český název (English Name)“.
        /// V angličtině se použije jen část v závorce.
        /// </summary>
        public static string Attr(string name)
        {
            if (Czech) return name;
            int a = name.LastIndexOf('('), b = name.LastIndexOf(')');
            return a >= 0 && b > a ? name.Substring(a + 1, b - a - 1) : name;
        }

        static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App.Id);
                return Path.Combine(dir, "settings.ini");
            }
        }

        /// <summary>Zvolí jazyk: parametr --lang, jinak dříve uložená volba, jinak jazyk Windows.</summary>
        public static void Init(string forced)
        {
            string code = forced;
            if (string.IsNullOrEmpty(code))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(SettingsPath))
                        if (line.StartsWith("lang=", StringComparison.OrdinalIgnoreCase)) code = line.Substring(5).Trim();
                }
                catch (Exception) { }     // soubor s nastavením ještě neexistuje
            }
            if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            code = code.ToLowerInvariant();
            Set(code == "cs" || code == "cz" || code == "sk");
        }

        /// <summary>Přepne jazyk textů i zápis čísel (desetinná čárka nebo tečka) ve všech vláknech.</summary>
        public static void Set(bool czech)
        {
            Czech = czech;
            CultureInfo ci = CultureInfo.GetCultureInfo(czech ? "cs-CZ" : "en-US");
            CultureInfo.DefaultThreadCurrentCulture = ci;
            CultureInfo.DefaultThreadCurrentUICulture = ci;
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;
        }

        /// <summary>Zapamatuje zvolený jazyk pro příští spuštění.</summary>
        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                File.WriteAllText(SettingsPath, "lang=" + Code + "\r\n");
            }
            catch (Exception) { }     // nejde-li volbu uložit, jazyk platí jen pro toto spuštění
        }
    }
}
