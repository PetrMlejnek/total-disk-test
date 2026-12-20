using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace TotalDiskTest
{
    /// <summary>Název programu na jednom místě.</summary>
    internal static class App
    {
        public const string Name = "Total Disk Test";

        /// <summary>Název bez mezer – pro složku s nastavením.</summary>
        public const string Id = "TotalDiskTest";

        public static string Title
        {
            get { return Name + L.T(" – kontrola disků HDD a SSD", " – HDD and SSD health check"); }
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
