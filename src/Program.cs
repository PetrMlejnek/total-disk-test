using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TotalDiskTest
{
    /// <summary>Parametry příkazové řádky. Kromě --report slouží jen ke zkoušení programu.</summary>
    internal sealed class Options
    {
        public bool NoElevate;        // --noelevate: nežádat o oprávnění správce
        public string Report;         // --report soubor: zapsat přehled všech disků a skončit
        public string Image;          // --image soubor: přidat soubor jako zkušební "disk"
        public int Disk = -1;         // --disk N: předvybrat disk
        public bool Simulate;         // --simulate: uměle vkládat chyby (jen ukázka)
        public bool FakeUsb2;         // --fakeusb2: předstírat, že USB disky běží na USB 2.0 (jen ukázka upozornění)
        public bool FakeSsd;          // --ssd: zacházet se zkušebním souborem jako s SSD (náhodná data a ověření čtením)
        public bool FakeNoCache;      // --nocache: předstírat, že má disk vypnutou vyrovnávací paměť zápisu (jen ukázka upozornění)
        public string Look;           // --theme light|dark|system: vzhled okna pro toto spuštění (neukládá se)
        public string Lang;           // --lang cs|en: jazyk rozhraní pro toto spuštění (jinak uložená volba nebo jazyk Windows)
        public string SelfTest;       // --selftest short|extended|stop|watch: vývojová zkouška vlastního testu disku
        public bool SwitchTheme;      // --switchtheme: po prodlevě --shotdelay přepnout vzhled (zkouška přepínání)
        public bool SwitchLang;       // --switchlang: po prodlevě --shotdelay přepnout jazyk (zkouška přepínání)
        public int ThrottleMs;        // --throttle ms: zpomalit test
        public int SlowMs = -1;       // --slowms ms: od kolika ms se úsek počítá jako pomalý (0 = každý; zkouška chování na vadném disku)
        public string AutoStart;      // --autostart read|write|both
        public bool Full;             // --full: úplný test místo rychlého
        public string EraseSerial;    // --erase-serial S/N: povolit automatický zápis na skutečný disk s tímto sériovým číslem
        public int Tab = -1;          // --tab N
        public string Shot;           // --shot soubor.png
        public int ShotDelayMs = 4000;
        public int ScreenW, ScreenH;  // --screen ŠxV: okno se chová, jako by pracovní plocha měla tuto velikost (zkouška malého monitoru)
        public bool ExitAfterShot;    // --exit
        public bool ExitWhenDone;     // --exitdone
        public string DoneShot;       // --doneshot soubor.png: snímek a zpráva po dokončení testu
        public double[] SimDrop;      // --simdrop 30,60: předstírat odpojení disku na těchto místech (procenta kapacity)
        public bool SimDropTwice;     // --simdroptwice: disk se „odpojí“ i při opakovaném pokusu na stejném místě
        public string DevSwitches = "";  // přepínače z příkazové řádky, které mění průběh nebo výsledek testu; uvádějí se v protokolu
        public bool FakeFlash;        // --flash: zacházet se zkušebním souborem jako s flash diskem (pomalé médium, náhodná data a ověření čtením)
        public long SimFakeBytes;     // --simfake 8: napodobit disk s nepravdivou kapacitou, který má ve skutečnosti jen tolik MiB
        public bool SimFakeDrop;      // --simfakedrop: …a zápisy za skutečnou kapacitu zahazuje (jinak je ukládá znovu od začátku)
        public long SimCylinderBytes; // --simcyl 416: napodobit disk, který zapíše jen na válec, na kterém má hlavy; velikost válce v kB
        public long SimTrackBytes;    // --simtrack 104: velikost stopy v kB, kterou má test u zkušebního souboru brát jako známou
        public bool SimDropGone;      // --simdropgone: „odpojený“ disk se už nevrátí
        public int ReturnWait;        // --returnwait s: jak dlouho čekat na návrat odpojeného disku (jinak 60 s)
        public bool AutoRetest;       // --autoretest: po automaticky spuštěném testu hned zopakovat jeho pomalá a chybná místa
        public bool SimRetest;        // --simretest: umělé chyby (--simulate) vkládat i při opakování, takže se místa projeví znovu
        public double SimEmptyMs = -1, SimDataMs = -1;   // --simempty 0.3,12: předstíraná odezva disku na prázdných místech a na místech s daty (ms)
        public double SimRefMbps = -1;                   // --simref 180: předstíraná rychlost čtení pro srovnání se zápisem (MB/s na začátku disku)
        public bool SimNeighbour;                        // --simneighbour: předstírat, že ve stejném rámečku pracuje další disk
        public double SimMbps = -1;                      // --simspeed 60: předstíraná rychlost testu v blocích mapy (MB/s)
        public int SimMaxRequest;                        // --simmaxreq 4: požadavek delší než tolik kB skončí chybou (disk, který nezvládá velké požadavky)

        public static Options Parse(string[] a)
        {
            Options o = new Options();
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i].ToLowerInvariant();
                string next = i + 1 < a.Length ? a[i + 1] : null;
                if (s.StartsWith("--sim") || s == "--throttle" || s == "--slowms" || s == "--fakeusb2" || s == "--ssd" || s == "--flash" || s == "--nocache")
                    o.DevSwitches += (o.DevSwitches.Length > 0 ? " " : "") + s;
                int n;
                switch (s)
                {
                    case "--noelevate": o.NoElevate = true; break;
                    case "--simulate": o.Simulate = true; break;
                    case "--fakeusb2": o.FakeUsb2 = true; break;
                    case "--ssd": o.FakeSsd = true; break;
                    case "--flash": o.FakeFlash = true; break;
                    case "--simfake": if (int.TryParse(next, out n) && n > 0) o.SimFakeBytes = n * 1048576L; i++; break;
                    case "--simfakedrop": o.SimFakeDrop = true; break;
                    case "--nocache": o.FakeNoCache = true; break;
                    case "--simneighbour": o.SimNeighbour = true; break;
                    case "--simref":
                    case "--simspeed":
                        {
                            double mb;
                            if (next != null && double.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out mb))
                            {
                                if (s == "--simref") o.SimRefMbps = mb; else o.SimMbps = mb;
                            }
                            i++;
                        }
                        break;
                    case "--switchlang": o.SwitchLang = true; break;
                    case "--switchtheme": o.SwitchTheme = true; break;
                    case "--selftest": o.SelfTest = next; if (next == "watchext") SmartReader.ForceExtLog = true; i++; break;
                    case "--lang": o.Lang = next; i++; break;
                    case "--theme": o.Look = next; i++; break;
                    case "--full": o.Full = true; break;
                    case "--exit": o.ExitAfterShot = true; break;
                    case "--exitdone": o.ExitWhenDone = true; break;
                    case "--autoretest": o.AutoRetest = true; break;
                    case "--simretest": o.SimRetest = true; break;
                    case "--simdroptwice": o.SimDropTwice = true; break;
                    case "--simcyl": if (int.TryParse(next, out n) && n > 0) o.SimCylinderBytes = n * 1024L; i++; break;
                    case "--simtrack": if (int.TryParse(next, out n) && n > 0) o.SimTrackBytes = n * 1024L; i++; break;
                    case "--simdropgone": o.SimDropGone = true; break;
                    case "--returnwait": if (int.TryParse(next, out n)) o.ReturnWait = n; i++; break;
                    case "--simdrop":
                        if (next != null)
                        {
                            List<double> at = new List<double>();
                            foreach (string part in next.Split(','))
                            {
                                double pct;
                                if (double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct)) at.Add(pct);
                            }
                            if (at.Count > 0) o.SimDrop = at.ToArray();
                        }
                        i++;
                        break;
                    case "--simempty":
                        if (next != null)
                        {
                            string[] ms = next.Split(',');
                            double v;
                            if (double.TryParse(ms[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) o.SimEmptyMs = v;
                            if (ms.Length > 1 && double.TryParse(ms[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) o.SimDataMs = v;
                        }
                        i++;
                        break;
                    case "--report": o.Report = next; i++; break;
                    case "--image": o.Image = next; i++; break;
                    case "--autostart": o.AutoStart = next; i++; break;
                    case "--erase-serial": o.EraseSerial = next; i++; break;
                    case "--shot": o.Shot = next; i++; break;
                    case "--doneshot": o.DoneShot = next; i++; break;
                    case "--disk": if (int.TryParse(next, out n)) o.Disk = n; i++; break;
                    case "--throttle": if (int.TryParse(next, out n)) o.ThrottleMs = n; i++; break;
                    case "--slowms": if (int.TryParse(next, out n)) o.SlowMs = n; i++; break;
                    case "--simmaxreq": if (int.TryParse(next, out n) && n > 0) o.SimMaxRequest = n * 1024; i++; break;
                    case "--tab": if (int.TryParse(next, out n)) o.Tab = n; i++; break;
                    case "--shotdelay": if (int.TryParse(next, out n)) o.ShotDelayMs = n; i++; break;
                    case "--screen":
                        {
                            string[] wh = (next ?? "").ToLowerInvariant().Split('x');
                            int sw, sh;
                            if (wh.Length == 2 && int.TryParse(wh[0], out sw) && int.TryParse(wh[1], out sh) && sw >= 640 && sh >= 480) { o.ScreenW = sw; o.ScreenH = sh; }
                            i++;
                            break;
                        }
                }
            }
            return o;
        }

        public static string Join(string[] args)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string a in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                if (a.IndexOf(' ') >= 0 || a.Length == 0) sb.Append('"').Append(a).Append('"');
                else sb.Append(a);
            }
            return sb.ToString();
        }
    }

    internal static class Program
    {
        static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Proč se program nepodařilo spustit jako správce (null = spustil se, nebo uživatel dotaz odmítl).</summary>
        public static string ElevationError;

        static void ReportCrash(Exception ex, bool fatal)
        {
            try
            {
                string what = ex != null ? ex.GetType().Name + ": " + ex.Message : L.T("neznámá chyba", "unknown error");
                string text = L.T("V programu došlo k neočekávané chybě:", "An unexpected error occurred in the program:") + "\r\n\r\n" + what + "\r\n\r\n" +
                              (fatal ? L.T("Program se teď ukončí. Běžící test tím končí; na disk se už nic dalšího nezapíše.", "The program will now close. A running test ends with it; nothing more will be written to the disk.")
                                     : L.T("Program běží dál. Kdyby se choval divně, zavřete ho a spusťte znovu.", "The program keeps running. If it behaves oddly, close it and start it again.")) +
                              "\r\n\r\n" + L.T("Chybu prosím nahlaste na stránce projektu (odkaz je dole v okně programu).", "Please report the error on the project page (the link is at the bottom of the program window).");
                MessageBox.Show(text, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception) { }
        }

        [STAThread]
        static int Main(string[] args)
        {
            Options opt = Options.Parse(args);
            L.Init(opt.Lang);
            Theme.Init(opt.Look);
            bool admin = IsAdmin();

            // SMART i přímý přístup k disku vyžadují oprávnění správce – požádáme o ně hned při startu.
            if (!admin && !opt.NoElevate)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, Options.Join(args));
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    Process.Start(psi);
                    return 0;
                }
                // 1223 = uživatel dotaz na oprávnění odmítl: program poběží v omezeném režimu a řekne to v okně.
                // Jiná chyba znamená, že se program jako správce spustit nepodařilo (například ze síťové jednotky,
                // kterou správce nevidí); i tehdy poběží v omezeném režimu, ale s pravdivým vysvětlením.
                catch (Win32Exception ex) { if (ex.NativeErrorCode != 1223) ElevationError = ex.Message; }
            }

            if (opt.Report != null)
            {
                try
                {
                    File.WriteAllText(opt.Report, Report.BuildAll(admin), new UTF8Encoding(true));
                    return 0;
                }
                catch (Exception) { return 1; }
            }

            // Neošetřená chyba v okně by jinak skončila systémovým dialogem .NET; chyba v jiném vlákně by program ukončila
            // beze slova. Obojí se ohlásí srozumitelně a program, pokud to jde, běží dál.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e) { ReportCrash(e.Exception, false); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { ReportCrash(e.ExceptionObject as Exception, true); };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SessionState state = null;
            while (true)
            {
                MainForm form = new MainForm(opt, admin, state);
                Application.Run(form);
                state = form.RestartState;      // vyplněno jen při přepnutí jazyka – okno se otevře znovu
                if (state == null) break;
            }
            return 0;
        }
    }

    /// <summary>Textová zpráva o disku a výsledcích testů.</summary>
    internal static class Report
    {
        /// <summary>Popisek řádku zarovnaný na společnou šířku.</summary>
        static string Lbl(string cs, string en)
        {
            return ("  " + L.T(cs, en) + ":").PadRight(22);
        }

        static string NotAvailable { get { return L.T("není k dispozici", "not available"); } }
        // Disk údaj hlásit může, jen způsobem, který program u této značky nezná – proto se netvrdí, že ho nehlásí.
        static string NotReported { get { return L.T("program ho u tohoto disku neumí určit", "the program cannot tell for this disk model"); } }
        static string YesNo(bool b) { return b ? L.T("ano", "yes") : L.T("ne", "no"); }

        public static string BuildAll(bool admin)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(App.NameVersion + L.T(" – přehled všech disků", " – overview of all disks"));
            sb.AppendLine(L.T("Vytvořeno: ", "Created: ") + DateTime.Now.ToString(L.DateTimeFormat));
            sb.AppendLine(L.T("Oprávnění správce: ", "Administrator rights: ") + YesNo(admin));
            sb.AppendLine();
            foreach (DiskInfo d in DiskEnumerator.Enumerate())
            {
                SmartReader reader = new SmartReader(d);
                SmartData s = reader.Read();
                AppendDisk(sb, d, s);
                using (LoadSampler load = new LoadSampler(d))
                {
                    load.Sample();
                    Thread.Sleep(400);
                    sb.AppendLine(Lbl("Vytížení", "Load") + (load.Sample()
                        ? load.ActivePercent.ToString("0") + " %"
                        : L.T("nepodařilo se změřit", "could not be measured")));
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        public static string BuildOne(DiskInfo d, SmartData s, TestResult read, TestResult write, string log)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(App.NameVersion + L.T(" – zpráva", " – report"));
            sb.AppendLine(L.T("Vytvořeno: ", "Created: ") + DateTime.Now.ToString(L.DateTimeFormat));
            sb.AppendLine();
            AppendDisk(sb, d, s);
            sb.AppendLine();
            AppendTest(sb, read);
            AppendTest(sb, write);
            if (!string.IsNullOrEmpty(log))
            {
                string head = L.T("Protokol", "Log");
                sb.AppendLine(head);
                sb.AppendLine(new string('-', head.Length));
                sb.AppendLine(log.TrimEnd());
            }
            return sb.ToString();
        }

        static void AppendDisk(StringBuilder sb, DiskInfo d, SmartData s)
        {
            sb.AppendLine(d.Title);
            sb.AppendLine(new string('=', Math.Min(100, d.Title.Length)));
            if (!d.IsImageFile)
            {
                sb.AppendLine(Lbl("Model", "Model") + d.Model);
                sb.AppendLine(Lbl("Sériové číslo", "Serial number") + d.Serial);
                sb.AppendLine(Lbl("Firmware", "Firmware") + (d.Firmware.Length > 0 ? d.Firmware : NotAvailable));
                sb.AppendLine(Lbl("Typ", "Type") + d.KindName);
                sb.AppendLine(Lbl("Rozhraní", "Interface") + d.InterfaceName +
                              (d.Usb != null && d.Usb.IsSlow ? L.T("  (POMALÉ – testy potrvají zbytečně dlouho)", "  (SLOW – tests will take needlessly long)") : ""));
                sb.AppendLine(Lbl("Kapacita", "Capacity") + Fmt.Bytes(d.Size) + " (" + d.Size.ToString("N0") + L.T(" bajtů)", " bytes)"));
                sb.AppendLine(Lbl("Sektor", "Sector") + d.LogicalSector + L.T(" B logický, ", " B logical, ") + d.PhysicalSector + L.T(" B fyzický", " B physical"));
                if (d.WriteCache.HasValue)
                    sb.AppendLine(Lbl("Paměť zápisu", "Write cache") + (d.WriteCache.Value ? L.T("zapnutá", "on") : L.T("vypnutá – disk proto zapisuje pomaleji, než čte", "off – so the disk writes more slowly than it reads")));
                sb.AppendLine(Lbl("Svazky", "Volumes") + d.VolumeList + (d.IsSystem ? L.T("  (systémový disk)", "  (system disk)") : d.IsBoot ? L.T("  (disk se spouštěcím oddílem počítače)", "  (disk with the computer's boot partition)") : ""));
            }
            if (s == null) return;
            sb.AppendLine(Lbl("Stav (SMART)", "Status (SMART)") + SmartData.HealthText(s.Health) + (s.Notes.Count > 0 ? " – " + string.Join("; ", s.Notes.ToArray()) : ""));
            foreach (string detail in s.Details)
                foreach (string line in Fmt.Wrap(detail, 90).Split('\n'))
                    sb.AppendLine(new string(' ', 22) + line.TrimEnd('\r'));
            sb.AppendLine(Lbl("Zdroj SMART", "SMART source") + (s.Available ? s.Source : L.T("nedostupné – ", "unavailable – ") + s.Error));
            if (s.Available && s.SelfTest != null && s.SelfTest.Supported)
                sb.AppendLine(Lbl("Vlastní test disku", "Disk self-test") + SelfTestText.Status(s.SelfTest, s.PowerOnHours) + (s.SelfTest.Note != null ? " [" + s.SelfTest.Note + "]" : ""));
            sb.AppendLine(Lbl("Teplota", "Temperature") + (s.HasTemperature ? s.Temperature + " °C" : NotAvailable));
            sb.AppendLine(Lbl("Počet zapnutí", "Power-on count") + (s.PowerCycles >= 0 ? s.PowerCycles.ToString("N0") : NotAvailable));
            sb.AppendLine(Lbl("Hodiny provozu", "Power-on hours") + (s.PowerOnHours >= 0 ? s.PowerOnHours.ToString("N0") + " h" : NotAvailable));
            if (d.IsSsd && !d.IsFlash)       // flash disk údaje o životnosti nemá
            {
                string unknown = s.Available ? NotReported : NotAvailable;     // bez dat SMART není co vyhodnocovat
                sb.AppendLine(Lbl("Zbývá životnosti", "Life remaining") + (s.LifePercent >= 0 ? s.LifePercent + " %  (" + s.LifeSource + ")" : unknown));
                sb.AppendLine(Lbl("Zapsáno celkem", "Total written") + (s.BytesWritten >= 0 ? Fmt.Bytes(s.BytesWritten) : unknown));
                if (d.TrimSupported.HasValue) sb.AppendLine(Lbl("TRIM", "TRIM") + YesNo(d.TrimSupported.Value));
            }
            if (!s.Available) return;
            sb.AppendLine();
            int nameWidth = 40;      // sloupec se přizpůsobí nejdelšímu názvu, aby žádný nebyl useknutý
            foreach (SmartAttr a in s.Attrs) nameWidth = Math.Max(nameWidth, a.Name.Length + 1);
            sb.AppendLine("  ID  " + L.T("Atribut", "Attribute").PadRight(nameWidth) + L.T("Hodn. Nejh.  Práh  ", "Value Worst   Thr  ") +
                          L.T("Naměřený údaj", "Raw value").PadLeft(18) + L.T("  Stav", "  Status"));
            foreach (SmartAttr a in s.Attrs)
            {
                sb.AppendLine("  " + (a.Id >= 0 ? a.Id.ToString("X2") : "  ") + "  " + a.Name.PadRight(nameWidth) +
                              (a.Value >= 0 ? a.Value.ToString() : "").PadLeft(5) + " " +
                              (a.Worst >= 0 ? a.Worst.ToString() : "").PadLeft(5) + " " +
                              (a.Threshold >= 0 ? a.Threshold.ToString() : "").PadLeft(5) + "  " +
                              a.RawText.PadLeft(18) + "  " +
                              (a.Status == Health.Good ? L.T("v pořádku", "OK") : a.Status == Health.Caution ? L.T("POZOR", "CAUTION") : L.T("ŠPATNÝ", "BAD")));
            }
        }

        static void AppendTest(StringBuilder sb, TestResult r)
        {
            if (r == null) return;
            if (r.IsRetest)
            {
                // Opakovaný test nahrazuje v okně test, ze kterého vychází; ve zprávě zůstávají oba, původní první.
                AppendTest(sb, r.RetestOf);
                AppendRetest(sb, r);
                return;
            }
            string title = r.Title;
            sb.AppendLine(title);
            sb.AppendLine(new string('-', title.Length));
            string state = !r.Finished ? L.T("probíhá", "running")
                         : r.FatalError != null ? L.T("selhal: ", "failed: ") + r.FatalError
                         : r.GaveUp ? L.T("ukončen předčasně – disk je zjevně vadný (", "ended early – the disk is clearly faulty (") +
                                      r.ProblemCells + L.T(" z ", " of ") + r.TestedCells + L.T(" prošlých bloků pomalých nebo chybných)", " tested blocks slow or bad)")
                         : r.Aborted ? L.T("přerušen", "aborted") : L.T("dokončen", "finished");
            sb.AppendLine(Lbl("Stav", "Status") + state);
            sb.AppendLine(Lbl("Spuštěn", "Started") + r.Started.ToString(L.DateTimeFormat));
            sb.AppendLine(Lbl("Trvání", "Duration") + Fmt.Duration(r.Elapsed));
            sb.AppendLine(Lbl("Prošlo", "Processed") + Fmt.Bytes(r.DoneBytes) + L.T(" z ", " of ") + Fmt.Bytes(r.WorkBytes) +
                          (r.Quick ? L.T("  (vzorky po ", "  (samples of ") + Fmt.Bytes(r.SampleBytes) + L.T(" v ", " at ") + r.CellCount + L.T(" místech disku)", " places on the disk)") : "") +
                          (r.SkippedBytes > 0 ? L.T("; přeskočeno ", "; skipped ") + Fmt.Bytes(r.SkippedBytes) + L.T(" za pomalými nebo chybnými místy", " after slow or bad places") : ""));
            sb.AppendLine(Lbl("Průměrná rychlost", "Average speed") + Fmt.Speed(r.AverageSpeed));
            sb.AppendLine(Lbl("Chybné bloky", "Bad blocks") + r.BadChunks);
            sb.AppendLine(Lbl("Pomalé bloky", "Slow blocks") + r.SlowChunks);
            if (r.DropoutCount > 0)
                sb.AppendLine(Lbl("Odpojení disku", "Disconnections") + r.DropoutCount + L.T(" (pozice: ", " (positions: ") + r.DropoutPlaces + ")");
            if (r.Verify)
                sb.AppendLine(Lbl("Ověření čtením", "Read-back check") + L.T("porovnáno ", "compared ") + Fmt.Bytes(r.VerifyBytes) + L.T(" z ", " of ") + Fmt.Bytes(r.WorkBytes) +
                              L.T(", neshody a chyby čtení: ", ", mismatches and read errors: ") + r.VerifyErrors +
                              (r.VerifySpeed > 0 ? L.T(", průměrně ", ", average ") + Fmt.Speed(r.VerifySpeed) : ""));
            if (r.FakeCapacity) sb.AppendLine(Lbl("Nepravdivá kapacita", "False capacity") + MainForm.FakeText(r));
            if (r.Note != null) sb.AppendLine(Lbl("Poznámka", "Note") + r.Note);
            string speedText = r.SpeedText;
            if (speedText != null) sb.AppendLine(Lbl("Rychlost", "Speed") + speedText);
            string emptyText = r.EmptyText;
            if (emptyText != null) sb.AppendLine(Lbl("Prázdná místa", "Empty space") + emptyText);
            sb.AppendLine();
        }

        /// <summary>Opakování pomalých a chybných bloků předchozího testu.</summary>
        static void AppendRetest(StringBuilder sb, TestResult r)
        {
            string title = r.Title + L.T(" (jen pomalé a chybné bloky)", " (slow and bad blocks only)");
            sb.AppendLine(title);
            sb.AppendLine(new string('-', title.Length));
            string state = !r.Finished ? L.T("probíhá", "running")
                         : r.FatalError != null ? L.T("selhal: ", "failed: ") + r.FatalError
                         : r.Aborted ? L.T("přerušen", "aborted") : L.T("dokončen", "finished");
            sb.AppendLine(Lbl("Stav", "Status") + state);
            sb.AppendLine(Lbl("Spuštěn", "Started") + r.Started.ToString(L.DateTimeFormat));
            sb.AppendLine(Lbl("Trvání", "Duration") + Fmt.Duration(r.Elapsed));
            sb.AppendLine(Lbl("Opakované bloky", "Blocks retested") + r.RetestSpots.Length +
                          L.T(" (v předchozím testu pomalé: ", " (in the previous test slow: ") + r.RetestWasSlow + L.T(", chybné: ", ", bad: ") + r.RetestWasBad +
                          L.T("), každý zkoušen až ", "), each tried up to ") + TestResult.RetestPasses + L.T("×", " times"));
            int untried = r.RetestCount(BlockState.None);
            sb.AppendLine(Lbl("Výsledek", "Result") + L.T("v pořádku ", "OK ") + r.RetestCount(BlockState.Ok) + L.T(", pomalé ", ", slow ") + r.RetestCount(BlockState.Slow) +
                          L.T(", chybné ", ", bad ") + r.RetestCount(BlockState.Bad) + (untried > 0 ? L.T(", nezkoušené ", ", not tried ") + untried : ""));
            if (r.DropoutCount > 0)
                sb.AppendLine(Lbl("Odpojení disku", "Disconnections") + r.DropoutCount + L.T(" (pozice: ", " (positions: ") + r.DropoutPlaces + ")");
            if (r.Verify)
                sb.AppendLine(Lbl("Ověření čtením", "Read-back check") + L.T("neshody a chyby čtení: ", "mismatches and read errors: ") + r.VerifyErrors);
            if (r.Note != null) sb.AppendLine(Lbl("Poznámka", "Note") + r.Note);
            sb.AppendLine();
        }
    }
}
