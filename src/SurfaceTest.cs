using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    internal enum TestKind { Read, Write }

    internal static class BlockState
    {
        public const byte None = 0, Ok = 1, Slow = 2, Bad = 3;
    }

    internal sealed class TestError
    {
        public long Offset;
        public int Length;
        public int Code;
        public bool Verify;     // chyba nalezená při ověřování zapsaných dat; Code 0 = data nesouhlasí
    }

    /// <summary>Jedno odpojení disku během testu (například když se USB rámeček na okamžik odmlčí).</summary>
    internal sealed class Dropout
    {
        public long Offset;         // místo na disku, kde test v tu chvíli byl
        public int Code;            // chyba, kterou odpojení ohlásily Windows
        public bool Returned;       // disk se vrátil a test pokračoval
        public double Seconds;      // jak dlouho byl disk pryč
    }

    /// <summary>Místo, které test označil jako pomalé nebo chybné. Podle těchto míst se dá test zopakovat jen na nich.</summary>
    internal struct ProblemSpot
    {
        public long Offset;
        public int Length;
        public byte State;          // BlockState.Slow nebo BlockState.Bad
    }

    /// <summary>Průběh a výsledek jednoho testu povrchu. Zapisuje pracovní vlákno, čte okno programu.</summary>
    internal sealed class TestResult
    {
        public readonly TestKind Kind;
        public readonly bool Quick;            // rychlý test = jen vzorky rozložené po disku
        public readonly long TotalBytes;       // velikost disku
        public long WorkBytes;                 // kolik bajtů test skutečně projde
        public readonly int CellCount;
        public int ChunkBytes;                 // velikost jedné operace čtení/zápisu; před testem ji může zmenšit UseSmallRequests
        public int SampleBytes;                // rychlý test: velikost vzorku v jednom bloku mapy
        public bool SmallRequests;             // disk nezvládl požadavek běžné velikosti, test pracuje po malých částech
        public readonly byte[] Cells;
        public readonly float[] CellSpeed;     // MB/s, NaN = zatím nezměřeno
        public readonly List<TestError> Errors = new List<TestError>();

        public long DoneBytes;
        public long Position;
        public int BadChunks, SlowChunks;
        public int CurrentCell = -1;
        public double CurrentSpeed, AverageSpeed;   // bajty za sekundu
        public DateTime Started;
        public TimeSpan Elapsed;
        public volatile bool Finished;
        public volatile bool Aborted;
        public volatile string FatalError;
        public volatile string Phase;
        public volatile string Note;           // doplňující informace k výsledku (např. o TRIM)
        public readonly bool Ssd;
        public readonly bool Verify;           // zápis na SSD: náhodná data, která se po zápisu přečtou a porovnají
        public long VerifyBytes;               // kolik bajtů už prošlo ověřením
        public int VerifyErrors;               // úseky, které při ověření nešly přečíst nebo obsahovaly jiná data
        public double VerifySpeed;             // průměrná rychlost ověřovacího čtení, bajty za sekundu

        // Test zápisu na plotnový disk: rychlost čtení změřená před testem na několika místech disku. Zápis se s ní
        // porovnává, protože zdravý disk zapisuje zhruba tak rychle, jak čte. Nastavuje pracovní vlákno před prvním zápisem.
        public volatile double[] RefPos;       // poloha na disku 0–1
        public volatile double[] RefMbps;      // MB/s
        // Bloky mapy, při kterých test běžel pomaleji, než disk umí. Vyplňuje okno podle toho, co právě ukazuje.
        public readonly bool[] CellSlowed;
        public int SlowedCells;
        public SlowCause SlowCauses;           // co všechno test během běhu brzdilo
        public string SlowNeighbour;           // disk ve stejném rámečku, který při tom pracoval
        int judgedCell = -1;                   // po který blok mapy už je rychlost posouzená

        /// <summary>Rychlost čtení (MB/s) změřená pro srovnání v daném místě disku (0–1); -1 = neměřeno.</summary>
        public double RefAt(double fraction)
        {
            double[] p = RefPos, m = RefMbps;
            return p == null || m == null ? -1 : SpeedJudge.RefAt(p, m, fraction);
        }

        /// <summary>
        /// Rychlost v naposledy měřených blocích mapy (MB/s); -1, dokud není co měřit. Rychlý test projde desítky bloků
        /// za sekundu, proto se u něj průměruje víc bloků, aby údaj neposkakoval.
        /// </summary>
        public double RecentSpeed
        {
            get
            {
                int c = CurrentCell;
                if (c < 0 || c >= CellCount) return -1;
                int want = Quick ? 30 : 3;
                double sum = 0;
                int n = 0;
                for (int i = c; i >= 0 && i > c - 2 * want && n < want; i--)
                {
                    float s = CellSpeed[i];
                    if (float.IsNaN(s)) continue;
                    sum += s;
                    n++;
                }
                return n > 0 ? sum / n : -1;
            }
        }

        /// <summary>Okno sem hlásí, jak právě posoudilo rychlost; pomalé úseky se zapamatují po blocích mapy.</summary>
        public void NoteSpeed(SpeedVerdict v, string neighbour)
        {
            int c = CurrentCell;
            if (c < 0 || c >= CellCount) return;
            if (v != null && v.Level == SpeedLevel.Slow)
            {
                for (int i = Math.Max(0, judgedCell + 1); i <= c; i++)
                    if (!CellSlowed[i]) { CellSlowed[i] = true; SlowedCells++; }
                SlowCauses |= v.Causes;
                if ((v.Causes & SlowCause.Neighbour) != 0 && neighbour != null) SlowNeighbour = neighbour;
            }
            if (c - 1 > judgedCell) judgedCell = c - 1;     // právě rozdělaný blok se posoudí znovu při příštím volání
        }

        /// <summary>Průměrná rychlost zápisu proti rychlosti čtení na stejných místech (1 = stejná); -1 = neporovnáno.</summary>
        public double SpeedRatio
        {
            get
            {
                if (RefMbps == null) return -1;
                double w = 0, rd = 0;
                for (int i = 0; i < CellCount; i++)
                {
                    float s = CellSpeed[i];
                    if (float.IsNaN(s)) continue;
                    double rf = RefAt((i + 0.5) / CellCount);
                    if (rf <= 0) continue;
                    w += s;
                    rd += rf;
                }
                return rd > 0 ? w / rd : -1;
            }
        }

        /// <summary>Test běžel pomaleji, než disk umí, aspoň v polovině prošlých bloků.</summary>
        public bool SlowedMostly
        {
            get
            {
                int measured = 0;
                foreach (float s in CellSpeed) if (!float.IsNaN(s)) measured++;
                return measured > 0 && SlowedCells * 2 >= measured;
            }
        }

        /// <summary>Věta do protokolu a do zprávy o rychlosti testu; null, když se nesrovnávalo a test nic nebrzdilo.</summary>
        public string SpeedText
        {
            get
            {
                if (IsRetest) return null;
                int measured = 0;
                foreach (float s in CellSpeed) if (!float.IsNaN(s)) measured++;
                if (measured == 0) return null;
                List<string> parts = new List<string>();
                double ratio = SpeedRatio;
                if (ratio >= 0)
                    parts.Add(ratio >= SpeedJudge.SameRatio
                        ? L.T("Zápis byl stejně rychlý jako čtení na stejných místech disku.", "Writing was as fast as reading in the same places on the disk.")
                        : L.T("Zápis běžel v průměru na ", "On average, writing ran at ") + SpeedJudge.Pct(ratio) +
                          L.T(" % rychlosti čtení na stejných místech disku.", " % of the read speed in the same places on the disk."));
                if (SlowedCells * 10 >= measured)           // aspoň desetina testu, jinak to nestojí za zmínku
                {
                    int share = (int)Math.Max(1, Math.Min(100, Math.Round(100.0 * SlowedCells / measured)));
                    SlowCause c = SlowCauses;
                    if (c == SlowCause.Usb)                 // u portu jde o úsudek, ne o měření
                        parts.Add(L.T("Rychlost testu nejspíš omezovalo připojení přes pomalý port USB (v ", "The test speed was most likely limited by the slow USB port (in ") + share +
                                  L.T(" % prošlých bloků).", " % of the blocks tested)."));
                    else
                        parts.Add(L.T("Test běžel pomaleji, než disk umí, v ", "The test ran slower than the disk can go in ") + share +
                                  L.T(" % prošlých bloků.", " % of the blocks tested."));
                    if ((c & SlowCause.Usb) != 0 && c != SlowCause.Usb)
                        parts.Add(L.T("Disk byl připojen přes pomalý port USB.", "The disk was connected through a slow USB port."));
                    if ((c & SlowCause.Neighbour) != 0)
                        parts.Add(L.T("Ve stejném rámečku při tom pracoval i ", "In the same enclosure, ") + (SlowNeighbour ?? L.T("další disk", "another disk")) +
                                  L.T("; oba disky se dělí o jeden čip.", " was working at the same time; both disks share one chip."));
                    if ((c & SlowCause.CacheOff) != 0)
                        parts.Add(L.T("Disk má vypnutou vyrovnávací paměť zápisu.", "The disk has its write cache turned off."));
                    else if ((c & SlowCause.Ratio) != 0 && (c & (SlowCause.Usb | SlowCause.Neighbour)) == 0)
                    {
                        string p = SpeedJudge.PossibleCauses((c & SlowCause.CacheUnknown) != 0);
                        parts.Add(char.ToUpper(p[0]) + p.Substring(1) + ".");
                    }
                }
                return parts.Count > 0 ? string.Join(" ", parts.ToArray()) : null;
            }
        }

        // Test čtení: prázdná místa. Disk, který umí TRIM (SSD, ale i řada plotnových disků se šindelovým zápisem),
        // vrací místa bez dat jako nuly, aniž by je četl. Test čtení je tedy neprověří a výsledek to musí říct.
        public long ZeroBytes;                 // kolik přečtených bajtů tvořily samé nuly
        public double EmptyProbeMs = -1;       // plotnový disk: odezva na prázdných místech (medián v ms); -1 = neměřeno
        public double DataProbeMs = -1;        // totéž na místech s daty, pro srovnání
        public volatile bool EmptySkipped;     // prázdná místa disk vrátil bez čtení (plotnový disk: změřeno; SSD: obvyklé chování řadiče)
        /// <summary>Odezva kratší než tolik ms znamená, že plotnový disk kvůli čtení nepřestavoval hlavy ani nečekal na otočení ploten.</summary>
        public const double SkippedBelowMs = 2.0;
        /// <summary>Mez použitá při tomto testu, viz <see cref="SkipLimit"/>.</summary>
        public double SkipLimitMs = SkippedBelowMs;
        /// <summary>
        /// Mez pro disk s danými otáčkami. Skutečné čtení na náhodném místě čeká v průměru půl otáčky ploten, než se
        /// sektor dostane pod hlavu (4,2 ms při 7200 ot./min, 5,6 ms při 5400), a k tomu přestavuje hlavy. Medián odezvy
        /// pod 60 % té půlotáčky proto z ploten pocházet nemůže. Bez známých otáček platí <see cref="SkippedBelowMs"/>.
        /// </summary>
        public static double SkipLimit(int rpm)
        {
            return rpm >= 3000 && rpm <= 20000 ? 0.6 * 30000.0 / rpm : SkippedBelowMs;
        }
        /// <summary>Menší podíl prázdných míst nestojí za zmínku.</summary>
        public const double EmptyNoteShare = 0.01;
        /// <summary>Podíl přečtených dat, který tvořily samé nuly (0–1).</summary>
        public double EmptyShare { get { return DoneBytes > 0 ? Math.Min(1.0, ZeroBytes / (double)DoneBytes) : 0; } }
        /// <summary>Test čtení část disku neprověřil, protože na ni disk odpověděl bez čtení.</summary>
        public bool EmptyUnchecked { get { return Kind == TestKind.Read && !IsRetest && EmptySkipped && EmptyShare >= EmptyNoteShare; } }
        /// <summary>
        /// Výsledek „bez chyb“ by tu říkal víc, než test zjistil. U pevného disku tehdy, když disk nečetl většinu povrchu.
        /// SSD pro volné místo žádné paměťové buňky nedrží, není tam tedy co číst a uložená data se přečetla všechna;
        /// varování proto až tehdy, když je prázdný celý disk a test neprověřil nic.
        /// </summary>
        public bool EmptyMostly { get { return EmptyUnchecked && EmptyShare >= (Ssd ? 1.0 : 0.5); } }
        /// <summary>Podíl prázdných míst v procentech pro zobrazení: 100 jen tehdy, když nebylo nic jiného, a nikdy 0.</summary>
        public int EmptyPercent
        {
            get
            {
                double s = EmptyShare;
                return s >= 1.0 ? 100 : (int)Math.Max(1, Math.Min(99, Math.Round(100 * s)));
            }
        }
        /// <summary>
        /// O prázdných místech rozhodlo měření na plotnách. Neplatí pro SSD ani pro disk, který se sice hlásí jako plotnový,
        /// ale okamžitě odpovídá i na místech s daty: u těch se vychází jen z toho, že disk umí TRIM.
        /// </summary>
        public bool EmptyMeasured { get { return !Ssd && EmptyProbeMs >= 0 && !(DataProbeMs >= 0 && DataProbeMs < SkipLimitMs); } }

        /// <summary>Věta do protokolu a do zprávy o prázdných místech při testu čtení; null, když není co říct.</summary>
        public string EmptyText
        {
            get
            {
                if (Kind != TestKind.Read || IsRetest || EmptyShare < EmptyNoteShare) return null;
                string s = EmptyPercent + " % " + L.T("přečtených dat tvořily samé nuly. ", "of the data read was all zeros. ");
                string assumed = L.T("Disk, který umí TRIM, taková místa zpravidla vrací, aniž by je četl, test je tedy neprověřil.",
                                     "A disk that supports TRIM normally returns such places without reading them, so the test did not check them.");
                if (Ssd) return EmptySkipped ? s + assumed : null;
                if (EmptyProbeMs < 0) return s + L.T("Jestli je disk opravdu četl, se nepodařilo změřit.", "Whether the disk really read them could not be measured.");
                s += L.T("Odezva disku na těchto místech: ", "Response of the disk in these places: ") + EmptyProbeMs.ToString("0.0") + " ms" +
                     (DataProbeMs >= 0 ? L.T(", na místech s daty: ", ", in places with data: ") + DataProbeMs.ToString("0.0") + " ms" : "") + ". ";
                if (!EmptyMeasured) return EmptySkipped ? s + assumed : s.TrimEnd();
                return s + (EmptySkipped ? L.T("Disk je vrátil bez čtení ploten, test je tedy neprověřil.", "The disk returned them without reading its platters, so the test did not check them.")
                                         : L.T("Disk je opravdu četl.", "The disk really read them."));
            }
        }

        // Jak moc je disk poškozený – počítáno po blocích mapy, tedy tak, jak to uživatel vidí.
        public int TestedCells;                // bloky mapy, které už test celé prošel
        public int ProblemCells;               // z nich pomalé nebo chybné
        public int BadCells;                   // z nich chybné
        public long SkippedBytes;              // rychlý test čtení: zbytek vzorku přeskočený po pomalé odezvě nebo chybě
        public volatile bool GaveUp;           // rychlý test ukončil program sám, protože disk je zjevně vadný
        public volatile bool Hopeless;         // úplný test: disk je zjevně vadný, test ale běží dál (uživatel chtěl celý povrch)
        public bool HopelessLogged;            // okno už na to upozornilo v protokolu
        public Dictionary<int, long> SmartBefore, SmartAfter;   // počitadla chyb ze SMART na začátku a na konci testu (vyplňuje okno)

        // Odpojení disku během testu. Seznam plní pracovní vlákno, okno ho čte pod zámkem.
        public readonly List<Dropout> Dropouts = new List<Dropout>();
        public volatile int DropoutCount;
        readonly List<string> messages = new List<string>();    // zprávy pracovního vlákna pro protokol v okně

        /// <summary>Předá oknu zprávu do protokolu (okno si ji vyzvedne při nejbližším překreslení).</summary>
        public void Say(string text)
        {
            lock (messages) messages.Add(text);
        }

        /// <summary>Vrátí zprávy, které okno ještě nevidělo; null, když žádné nejsou.</summary>
        public string[] TakeMessages()
        {
            lock (messages)
            {
                if (messages.Count == 0) return null;
                string[] all = messages.ToArray();
                messages.Clear();
                return all;
            }
        }

        /// <summary>Pozice, na kterých se disk odpojil, například „452,0 GB a 455,1 GB“.</summary>
        public string DropoutPlaces
        {
            get
            {
                List<string> p = new List<string>();
                lock (Dropouts)
                    foreach (Dropout d in Dropouts) p.Add(Fmt.Bytes(d.Offset));
                if (p.Count <= 1) return p.Count == 1 ? p[0] : "";
                string last = p[p.Count - 1];
                p.RemoveAt(p.Count - 1);
                return string.Join(", ", p.ToArray()) + L.T(" a ", " and ") + last;
            }
        }

        // Pomalá a chybná místa, aby šel test zopakovat jen na nich. Plní pracovní vlákno, okno čte pod zámkem.
        public const int MaxProblems = 5000;
        public readonly List<ProblemSpot> Problems = new List<ProblemSpot>();
        public int ProblemsMissed;                  // místa, která se už do seznamu nevešla

        public void AddProblem(long offset, int length, byte state)
        {
            lock (Problems)
            {
                if (Problems.Count >= MaxProblems) { ProblemsMissed++; return; }
                ProblemSpot s;
                s.Offset = offset; s.Length = length; s.State = state;
                Problems.Add(s);
            }
        }

        /// <summary>Počet různých míst, která test označil jako pomalá nebo chybná (a zná jejich polohu).</summary>
        public int ProblemSpotCount
        {
            get
            {
                HashSet<long> seen = new HashSet<long>();
                lock (Problems)
                    foreach (ProblemSpot s in Problems) seen.Add(s.Offset);
                return seen.Count;
            }
        }

        // Opakovaný test: projde jen pomalá a chybná místa předchozího testu.
        /// <summary>Kolikrát se každé místo při opakování zkusí; počítá se nejhorší výsledek.</summary>
        public const int RetestPasses = 3;
        public readonly TestResult RetestOf;        // test, jehož pomalá a chybná místa se opakují; null = běžný test
        public readonly ProblemSpot[] RetestSpots;  // opakovaná místa seřazená podle polohy na disku
        public readonly byte[] RetestNow;           // nejhorší výsledek každého místa při opakování; None = ještě se nezkoušelo
        public readonly int RetestWasSlow, RetestWasBad;    // kolik z nich bylo v předchozím testu pomalých a kolik chybných
        public volatile int RetestPass, RetestIndex;        // kolikátý pokus a kolikáté místo právě běží (od 1)
        public bool IsRetest { get { return RetestOf != null; } }

        /// <summary>Kolik opakovaných míst dopadlo daným způsobem (BlockState).</summary>
        public int RetestCount(byte state)
        {
            int n = 0;
            if (RetestNow != null)
                foreach (byte b in RetestNow) if (b == state) n++;
            return n;
        }

        /// <summary>Blok mapy, do kterého patří daná pozice na disku.</summary>
        public int CellOf(long pos)
        {
            if (TotalBytes <= 0) return 0;
            return (int)Math.Max(0, Math.Min(CellCount - 1, pos * CellCount / TotalBytes));
        }

        public bool Flash;                  // flash disk nebo paměťová karta: pomalé médium bez SMART (viz DiskInfo.IsFlash)

        // Ověření zapsaných dat: disk vrátil na některém místě přesně ta data, která program zapsal jinam. Tak se chová
        // disk s nepravdivou kapacitou, který zápisy za svou skutečnou kapacitou ukládá znovu od začátku.
        public long AliasCount;             // kolikrát se to stalo
        public long AliasPos = -1;          // první takové místo…
        public long AliasGot = -1;          // …a odkud data na něm pocházela
        public long AliasStep;              // nejmenší vzdálenost mezi místem a původem dat: odpovídá skutečné kapacitě
        public long AliasGcd;               // společný dělitel všech těch vzdáleností: u rychlého testu odpovídá skutečné kapacitě
        public long MismatchFrom = -1;      // první místo, kde ověření našlo jiná data, než jaká se zapsala
        public long LostFrom = -1;          // od této pozice až do konce disku se zapsaná data nevrátila (-1 = nic takového)

        /// <summary>Disk podle ověření zapsaných dat udává větší kapacitu, než jakou opravdu má.</summary>
        public bool FakeCapacity { get { return AliasCount >= 3 || LostFrom > 0; } }
        /// <summary>
        /// Odhad skutečné kapacity takového disku. Když se zapsaná data nevrátila už na začátku disku, ukládá disk zápisy
        /// dokola a jeho kapacitě odpovídá nejmenší vzdálenost mezi místem a původem dat. Jinak je to místo, od kterého se
        /// zapsaná data přestala vracet.
        /// </summary>
        public long RealCapacity
        {
            get
            {
                if (AliasCount < 3) return LostFrom;
                // Rychlý test zapisuje jen vzorky, takže první neshoda leží na náhodném místě. Vzdálenosti mezi místem
                // a původem dat jsou ale násobky skutečné kapacity, a tu proto dává jejich společný dělitel.
                if (Quick) return AliasGcd >= 1024 * 1024 ? AliasGcd : 0;
                return MismatchFrom > 0 ? MismatchFrom : AliasStep;
            }
        }

        /// <summary>Rychlý test se vzdá, když je vadná aspoň polovina z nejméně tolika prošlých bloků…</summary>
        public const int GiveUpMinCells = 20;
        /// <summary>…nebo když je nečitelných bloků aspoň tolik.</summary>
        public const int GiveUpBadCells = 50;
        public const int MinQuickSample = 64 * 1024;   // kratší vzorky už rychlý test nezrychlí, viz konstruktor

        public TestResult(TestKind kind, bool quick, long totalBytes, int cells, int sector, bool ssd, bool flash = false)
        {
            Kind = kind;
            Ssd = ssd;
            Flash = flash;
            Verify = kind == TestKind.Write && ssd;
            TotalBytes = totalBytes;
            CellCount = cells;
            Cells = new byte[cells];
            CellSpeed = new float[cells];
            CellSlowed = new bool[cells];
            for (int i = 0; i < cells; i++) CellSpeed[i] = float.NaN;
            if (sector <= 0) sector = 512;
            long cellBytes = Math.Max(sector, totalBytes / cells);
            const int MiB = 1 << 20;

            if (quick)
            {
                // Vzorek na začátku každého bloku mapy: nejvýše 4 MiB u plotnových disků, 16 MiB u SSD
                // (SSD je řádově rychlejší, takže větší vzorek test neprodlouží nad pár minut) a 1 MiB u flash disků
                // a karet, které zapisují i jen několik MB/s.
                long sample = Math.Min((flash ? 1L : ssd ? 16L : 4L) * MiB, cellBytes / 4 / sector * sector);
                long chunk = Math.Min(MiB, sample / 4 / sector * sector);
                // U malého disku (při 2 500 blocích mapy zhruba pod 650 MB) by vzorky byly kratší než 64 kB a přesuny hlav by
                // trvaly déle než samotné čtení. Conner CP-344 o 43 MB potřeboval na každý přesun asi vteřinu: rychlý test
                // odhadl na 42 minut, celý disk se přitom přečte za pár minut. Takový disk se proto testuje celý.
                if (chunk >= sector && sample >= MinQuickSample)
                {
                    Quick = true;
                    ChunkBytes = (int)chunk;
                    SampleBytes = (int)(sample / chunk * chunk);
                    WorkBytes = (long)SampleBytes * cells;
                    return;
                }
            }
            // Úplný test (nebo disk tak malý, že vzorkování nemá smysl)
            long c = Math.Min(MiB, Math.Max(64 * 1024, cellBytes / sector * sector));
            c = Math.Max(sector, c / sector * sector);
            ChunkBytes = (int)c;
            WorkBytes = totalBytes;
        }

        /// <summary>
        /// Disk nezvládá požadavky běžné velikosti (viz SurfaceTester.CheckRequestSize): test bude pracovat po částech
        /// této velikosti. Volá se před prvním čtením nebo zápisem testu, později už ne.
        /// </summary>
        public void UseSmallRequests(int bytes)
        {
            ChunkBytes = bytes;
            SmallRequests = true;
            if (Quick)
            {
                SampleBytes = Math.Max(bytes, SampleBytes / bytes * bytes);
                WorkBytes = (long)SampleBytes * CellCount;
            }
        }

        /// <summary>
        /// Opakovaný test: stejný druh testu jako <paramref name="of"/>, ale jen na místech, která v něm byla pomalá
        /// nebo chybná. Mapa začíná jako kopie mapy původního testu; bloky s opakovanými místy jsou v ní zatím
        /// netestované a obarví je až výsledek opakování. Graf rychlosti zůstává z původního testu.
        /// </summary>
        public TestResult(TestResult of)
        {
            RetestOf = of;
            Kind = of.Kind;
            Quick = of.Quick;
            Ssd = of.Ssd;
            Flash = of.Flash;
            Verify = of.Verify;
            TotalBytes = of.TotalBytes;
            CellCount = of.CellCount;
            ChunkBytes = of.ChunkBytes;
            SmallRequests = of.SmallRequests;
            SampleBytes = of.SampleBytes;
            Cells = (byte[])of.Cells.Clone();
            CellSpeed = (float[])of.CellSpeed.Clone();
            // Graf rychlosti zůstává z původního testu, a s ním i to, kde test běžel pomaleji, než disk umí.
            CellSlowed = (bool[])of.CellSlowed.Clone();
            SlowedCells = of.SlowedCells;
            SlowCauses = of.SlowCauses;
            SlowNeighbour = of.SlowNeighbour;
            RefPos = of.RefPos;
            RefMbps = of.RefMbps;
            AverageSpeed = of.AverageSpeed;

            // Totéž místo může být v seznamu dvakrát (pomalý zápis a pak neshoda při ověření); počítá se jednou, s horším stavem.
            SortedDictionary<long, ProblemSpot> byPos = new SortedDictionary<long, ProblemSpot>();
            lock (of.Problems)
                foreach (ProblemSpot s in of.Problems)
                {
                    ProblemSpot old;
                    if (!byPos.TryGetValue(s.Offset, out old) || old.State < s.State) byPos[s.Offset] = s;
                }
            RetestSpots = new ProblemSpot[byPos.Count];
            byPos.Values.CopyTo(RetestSpots, 0);
            RetestNow = new byte[RetestSpots.Length];
            long work = 0;
            foreach (ProblemSpot s in RetestSpots)
            {
                work += s.Length;
                if (s.State == BlockState.Bad) RetestWasBad++; else RetestWasSlow++;
                int last = CellOf(s.Offset + s.Length - 1);
                for (int c = CellOf(s.Offset); c <= last; c++) Cells[c] = BlockState.None;
            }
            WorkBytes = work * RetestPasses;
        }

        public bool Clean { get { return Finished && !Aborted && !GaveUp && FatalError == null && BadChunks == 0 && DropoutCount == 0; } }

        /// <summary>Podíl hotové části právě probíhajícího průchodu (zápis nebo čtení) 0–1, včetně přeskočených úseků.</summary>
        public double PassFraction
        {
            get { return Math.Min(1.0, (DoneBytes + SkippedBytes) / (double)Math.Max(1, WorkBytes)); }
        }

        /// <summary>
        /// Disk je zjevně ve špatném stavu: aspoň desetina prošlých bloků mapy (a nejméně pět) je pomalá nebo chybná.
        /// Slouží k tomu, aby verdikt řekl víc než jen počty.
        /// </summary>
        public bool HeavilyDamaged
        {
            get { return GaveUp || Hopeless || (ProblemCells >= 5 && ProblemCells * 10 >= TestedCells); }
        }

        /// <summary>Název testu, například „Rychlý test čtení“ nebo „Quick read test“.</summary>
        public string Title
        {
            get
            {
                // Celé názvy, ne skládané ze slov: pořadí slov je v každém jazyce jiné.
                if (IsRetest) return Kind == TestKind.Read ? L.T("Opakovaný test čtení", "Read retest") : L.T("Opakovaný test zápisu", "Write retest");
                if (Quick) return Kind == TestKind.Read ? L.T("Rychlý test čtení", "Quick read test") : L.T("Rychlý test zápisu", "Quick write test");
                return Kind == TestKind.Read ? L.T("Úplný test čtení", "Full read test") : L.T("Úplný test zápisu", "Full write test");
            }
        }

        public string TitleLower
        {
            get { return L.LowerFirst(Title); }
        }

        /// <summary>Podíl hotové práce 0–1; u zápisu s ověřením tvoří zápis první polovinu a ověření druhou.</summary>
        public double Progress
        {
            get
            {
                double w = Math.Max(1, WorkBytes);
                return Verify ? Math.Min(1.0, (DoneBytes + SkippedBytes + VerifyBytes) / (2 * w)) : PassFraction;
            }
        }
    }

    /// <summary>Provádí test povrchu ve vlastním vlákně.</summary>
    internal sealed class SurfaceTester
    {
        public readonly DiskInfo Disk;
        public readonly TestResult Result;
        public int SlowMs = 500;
        public bool Simulate;        // vývojový režim: uměle vkládá chyby
        public int ThrottleMs;       // vývojový režim: zpomalení

        // Odpojení disku během testu: test počká, až se disk vrátí, a pokračuje.
        public int ReturnWaitSeconds = 60;   // jak dlouho se na návrat disku čeká
        public int MaxDropouts = 10;         // po tolika odpojeních test skončí, další čekání už nemá smysl
        // Vývojový režim: předstírat odpojení disku.
        public long[] SimDropAt;             // pozice, na kterých se disk „odpojí“ při čtení nebo zápisu
        public long[] SimDropVerifyAt;       // totéž při ověřovacím čtení zapsaných dat
        public bool SimDropTwice;            // „odpojí“ se i při opakovaném pokusu na stejném místě
        public bool SimDropGone;             // a už se nevrátí
        public Action SimOnDrop;             // zavolá se ve chvíli, kdy je disk „odpojený“
        // Vývojový režim: úseky obsahující tyto pozice dopadnou jako pomalé, respektive chybné.
        public long[] SimSlowAt, SimBadAt;
        public long[] SimVerifyBadAt;        // totéž při ověřovacím čtení: zapsaná data „nesouhlasí“
        // Vývojový režim: předstíraná odezva disku na prázdných místech a na místech s daty (ms). Záporná hodnota = měřit
        // doopravdy; u zkušebního souboru se pak prázdná místa nesledují vůbec (soubor není disk, nic by to neřeklo).
        public double SimEmptyMs = -1, SimDataMs = -1;
        public bool ProbeAlways;             // zkouška samotného měření: sledovat prázdná místa i u zkušebního souboru a odezvu měřit, i když jich je zanedbatelně
        // Vývojový režim: předstíraná rychlost čtení pro srovnání se zápisem (MB/s na začátku disku; na konci polovina).
        public double SimRefMbps = -1;
        public bool RefOnImage;              // zkouška samotného měření: měřit rychlost čtení pro srovnání i u zkušebního souboru
        public double SimMbps = -1;          // vývojový režim: předstíraná rychlost v blocích mapy (MB/s), pro ukázky a snímky okna
        public int SimMaxRequest;            // vývojový režim: požadavek delší než tolik bajtů skončí chybou (disk, který nezvládá velké požadavky)
        public long SimCylinderBytes;        // vývojový režim: napodobit disk, který zapíše jen na válec, na kterém má hlavy (viz SimWriteFails); velikost jeho válce
        public int SimForeignEvery;          // vývojový režim: při každém tolikátém zápisu na napodobený disk mu mezi čtením a zápisem někdo jiný odvede hlavy pryč
        public long TrackBytes;              // velikost stopy, když ji zkouška chce zadat sama; jinak se bere z geometrie disku
        public int RetryPauseMs = 500;       // pauza před opakováním nepovedeného zápisu (dál trojnásobná); zkoušky si ji zkracují
        public long SimFakeBytes;            // vývojový režim: napodobit disk s nepravdivou kapacitou, který má ve skutečnosti jen tolik bajtů
        public bool SimFakeDrop;             // …a zápisy za skutečnou kapacitu zahazuje (jinak je ukládá znovu od začátku)
        // Pomalá média (flash disky, karty, zařízení na USB 1.x): pevná hranice SlowMs by u nich označila za pomalé úplně
        // všechno. Úsek se u nich proto počítá jako pomalý, až když trvá několikrát déle, než je u toho média obvyklé.
        bool adaptiveSlow;
        readonly double[] recentMs = new double[31];
        int recentCount, recentAt;
        double typicalMs = -1;
        long mismatchBytes, matchAfterBytes;      // ověření: kolik dat se nevrátilo a kolik se jich za prvním takovým místem ještě vrátilo

        // Disk, který pracuje po malých částech: před každým zápisem se čte začátek stopy, viz WriteWithSeek.
        IntPtr seekBuf = IntPtr.Zero;
        int seekLen;
        long trackBytes;                     // velikost stopy podle geometrie disku; 0 = neznámá
        int writeRetries;                    // kolikrát se zápis musel zopakovat
        int retryNotes;                      // kolik opakování už je v protokolu jednotlivě
        int maxTries;                        // nejvíc pokusů, které potřebovalo jedno místo, než se zapsalo
        int simWrites;                       // napodobený disk: počet zápisů (pro SimForeignEvery)
        long simHeadCyl = -1;                // napodobený disk: válec, na kterém jsou hlavy; -1 = neví se
        long simReadEnd = -1;                // napodobený disk: kde skončilo čtení, po kterém disk čte napřed; -1 = poslední požadavek nebyl čtení

        /// <summary>Kolikrát se zápis musel zopakovat (jen disk, který pracuje po malých částech).</summary>
        public int WriteRetries { get { return writeRetries; } }

        /// <summary>Největší disk, který lze adresovat bez LBA (16 383 válců × 16 hlav × 63 sektorů). Větší disk LBA má.</summary>
        public const long ChsLimit = 16383L * 16 * 63 * 512;
        /// <summary>Velikost požadavku pro disk, který větší nezvládá. Conner CP-344 takhle přečetl celý povrch bez chyby.</summary>
        public const int SmallRequest = 1024;
        // Disky, u kterých se to v tomto spuštění programu už zjistilo: zkouška trvá i několik minut a další test ji nemusí opakovat.
        static readonly Dictionary<string, int> smallRequestDisks = new Dictionary<string, int>();

        // Test čtení: po jednom místě se samými nulami a po jednom s daty z každého dílu disku, pro měření odezvy na konci.
        const int ProbeSlices = 64;
        readonly long[] zeroSpot = new long[ProbeSlices];
        readonly long[] dataSpot = new long[ProbeSlices];

        byte lastState;              // jak dopadl naposledy zpracovaný úsek (BlockState)

        DiskLock volumes;            // svazky odpojené po dobu testu zápisu
        // Otisk jednoho už prošlého úseku. Po návratu odpojeného disku se podle něj ověří, že jde o tentýž disk.
        long fpPos = -1;
        int fpLen;
        ulong fpHash;
        const int FpHashBytes = 64 * 1024;

        volatile bool stop;
        volatile bool giveUp;        // rychlý test: disk je zjevně vadný, dál se netestuje
        bool Halted { get { return stop || giveUp; } }
        SafeFileHandle handle;
        IntPtr buffer = IntPtr.Zero;
        IntPtr pool = IntPtr.Zero;   // zásoba náhodných dat pro zápis na SSD
        const int PoolChunks = 16;
        bool verifying;              // probíhá ověřovací čtení zapsaných dat
        readonly HashSet<long> failedWrites = new HashSet<long>();
        readonly Stopwatch verifyWatch = new Stopwatch();
        readonly Stopwatch total = new Stopwatch();
        readonly Stopwatch window = new Stopwatch();
        readonly Stopwatch op = new Stopwatch();
        long windowBytes;
        int fastFailures;
        int accCell = -1;
        long accBytes;
        double accSeconds;
        bool firstWriteDone;

        public SurfaceTester(DiskInfo disk, TestResult result)
        {
            Disk = disk;
            Result = result;
            for (int i = 0; i < ProbeSlices; i++) { zeroSpot[i] = -1; dataSpot[i] = -1; }
        }

        public void Start()
        {
            Thread t = new Thread(Run);
            t.IsBackground = true;
            L.Apply(t);
            t.Name = "Test povrchu";
            t.Start();
        }

        public void Stop() { stop = true; }

        void Run()
        {
            TestResult r = Result;
            r.Started = DateTime.Now;
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);
            try
            {
                if (r.Kind == TestKind.Write && !Disk.IsImageFile)
                {
                    // Mezi potvrzením a touto chvílí se disk mohl odpojit a jeho číslo mohl dostat jiný disk.
                    // Před smazáním tabulky oddílů se proto ještě jednou ověří, že je to pořád on.
                    bool there = false;
                    for (int i = 0; i < 3 && !there; i++)
                    {
                        if (i > 0) Thread.Sleep(300);
                        there = DiskIdentity.StillThere(Disk);
                    }
                    if (!there)
                    {
                        r.FatalError = L.T("Disk už není tam, kde ho program naposledy viděl: odpojil se, nebo mu Windows daly jiné číslo. Test se nespustil a na žádný disk se nic nezapsalo.",
                                           "The disk is no longer where the program last saw it: it was disconnected, or Windows gave it a different number. The test did not start and nothing was written to any disk.");
                        return;
                    }
                    r.Phase = L.T("odpojuji svazky a připravuji disk…", "dismounting volumes and preparing the disk…");
                    string err;
                    volumes = DiskPrep.PrepareForWrite(Disk, out err);
                    if (volumes == null) { r.FatalError = err; return; }
                }

                uint access = r.Kind == TestKind.Read ? Native.GENERIC_READ : (Native.GENERIC_READ | Native.GENERIC_WRITE);
                handle = Native.Open(Disk.DevicePath, access, Native.FILE_FLAG_NO_BUFFERING | Native.FILE_FLAG_SEQUENTIAL_SCAN);
                if (handle.IsInvalid)
                {
                    int e = Marshal.GetLastWin32Error();
                    r.FatalError = e == 5
                        ? L.T("Přístup k disku byl odepřen. Program musí běžet jako správce.", "Access to the disk was denied. The program must run as administrator.")
                        : L.T("Disk se nepodařilo otevřít: ", "The disk could not be opened: ") + Native.ErrorText(e);
                    return;
                }

                adaptiveSlow = r.Flash || (Disk.Usb != null && Disk.Usb.Speed >= 0 && Disk.Usb.Speed < 2);
                quickSeed = QuickSeed != 0 ? QuickSeed : unchecked((ulong)Stopwatch.GetTimestamp() ^ ((ulong)DateTime.UtcNow.Ticks << 20));
                CheckRequestSize();     // může zmenšit r.ChunkBytes, proto před přidělením paměti
                buffer = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)r.ChunkBytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                if (buffer == IntPtr.Zero) { r.FatalError = L.T("Nedostatek paměti.", "Out of memory."); return; }

                // Disk, který pracuje po malých částech, se zapisuje zvlášť opatrně, viz WriteWithSeek.
                if (r.SmallRequests && r.Kind == TestKind.Write)
                {
                    int sectorBytes = Math.Max(1, Disk.LogicalSector);
                    seekLen = Math.Min(r.ChunkBytes, sectorBytes);
                    seekBuf = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)seekLen, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    // Kde začínají stopy, říká nejlíp sám disk. Windows u disku bez tabulky oddílů hlásí smyšlenou geometrii
                    // (255 hlav, 63 sektorů): čtení podle ní přesouvalo hlavy Conneru CP-344 na jinou stopu, disk pak zápisy
                    // odmítal desetkrát častěji a test trval hodiny místo dvaceti minut.
                    bool ownGeometry = TrackBytes <= 0 && Disk.IdSectors > 0;
                    bool madeUp = Disk.GeoHeads == 255 && Disk.GeoSectors == 63;
                    bool fromGeometry = TrackBytes <= 0 && !ownGeometry && Disk.GeoSectors > 0 && !madeUp;
                    trackBytes = TrackBytes > 0 ? TrackBytes : ownGeometry ? (long)Disk.IdSectors * sectorBytes : fromGeometry ? (long)Disk.GeoSectors * sectorBytes : 0;
                    if (trackBytes < 2L * r.ChunkBytes || trackBytes > (1 << 20)) { trackBytes = 0; fromGeometry = false; ownGeometry = false; }
                    if (seekBuf != IntPtr.Zero)
                    {
                        if (!r.IsRetest)
                            r.Say(L.T("Takhle starý disk nemusí zvládnout zápis, kvůli kterému musí přesunout hlavy. Program proto před každým zápisem krátce přečte začátek stopy, na kterou zapisuje, aby se hlavy přesunuly už při čtení.",
                                      "A disk this old may not manage a write for which it has to move its heads. Before each write the program therefore briefly reads the start of the track it writes to, so that the heads move during the read.") +
                                  (ownGeometry ? L.T(" Geometrie podle údajů samotného disku (válce/hlavy/sektory na stopu): ", " Geometry according to the disk itself (cylinders/heads/sectors per track): ") +
                                                  Disk.IdCylinders + "/" + Disk.IdHeads + "/" + Disk.IdSectors + "."
                                 : fromGeometry ? L.T(" Geometrie disku podle Windows (válce/hlavy/sektory na stopu): ", " Disk geometry according to Windows (cylinders/heads/sectors per track): ") +
                                                  Disk.GeoCylinders + "/" + Disk.GeoHeads + "/" + Disk.GeoSectors + "."
                                                : trackBytes > 0 ? ""
                                                : L.T(" Velikost stopy Windows neudávají, čte se proto přímo místo zápisu.", " Windows does not give the track size, so the place of the write itself is read.")));
                        if (!Disk.IsImageFile)
                        {
                            // Po smazání tabulky oddílů si Windows disk znovu prohlížejí. Zápis, mezi jehož čtením a zápisem
                            // na disk sáhne někdo jiný, tenhle disk nezvládne, proto se počká, až bude klid.
                            r.Phase = L.T("čekám, až Windows po přípravě disku přestanou s diskem pracovat…", "waiting for Windows to finish working with the disk after preparing it…");
                            for (int w = 0; w < 60 && !stop; w++) Thread.Sleep(100);
                        }
                        // mezi čtením začátku stopy a zápisem nemá být prodleva
                        try { Thread.CurrentThread.Priority = ThreadPriority.AboveNormal; } catch (Exception) { }
                    }
                }

                if (r.Verify)
                {
                    // Nuly umí některé řadiče SSD zkomprimovat a do paměti pak skoro nic nezapíšou.
                    // Proto se na SSD zapisují náhodná data, připravená předem, aby jejich tvorba test nebrzdila.
                    r.Phase = L.T("připravuji náhodná data…", "preparing random data…");
                    pool = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)((ulong)r.ChunkBytes * PoolChunks),
                        Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (pool == IntPtr.Zero) { r.FatalError = L.T("Nedostatek paměti.", "Out of memory."); return; }
                    byte[] rnd = new byte[r.ChunkBytes];
                    // Bez „using“: v .NET Frameworku 3.5 (varianta pro Windows 7) tento generátor ještě nejde uvolnit příkazem using.
                    RandomNumberGenerator rng = new RNGCryptoServiceProvider();
                    try
                    {
                        for (int i = 0; i < PoolChunks; i++)
                        {
                            rng.GetBytes(rnd);
                            Marshal.Copy(rnd, 0, Native.Add(pool, i * r.ChunkBytes), rnd.Length);
                        }
                    }
                    finally
                    {
                        IDisposable d = rng as IDisposable;
                        if (d != null) d.Dispose();
                    }
                }

                WarmUp();
                MeasureReference();
                r.Phase = null;
                total.Start();
                window.Start();
                if (r.IsRetest) RunRetest();
                else if (r.Quick) RunQuick();
                else RunFull();

                // handle == null: test skončil ve chvíli, kdy byl disk odpojený
                if (r.Kind == TestKind.Read && !r.IsRetest && r.FatalError == null && !Halted && handle != null) JudgeEmpty();

                if (r.Verify && !r.IsRetest && r.FatalError == null && !Halted)
                {
                    // Druhý průchod: zapsaná data přečíst a porovnat. SSD totiž vadnou buňku často
                    // přijme bez chyby při zápisu a problém se ukáže až při čtení.
                    r.Phase = L.T("ověřuji zapsaná data zpětným čtením…", "verifying the written data by reading it back…");
                    Native.FlushFileBuffers(handle);
                    verifying = true;
                    fastFailures = 0;
                    windowBytes = 0;
                    Native.Restart(window);
                    verifyWatch.Start();
                    if (r.Quick) RunQuick(); else RunFull();
                    verifyWatch.Stop();
                    verifying = false;
                    // I když rychlý test ověřování vzdal pro množství neshod: právě tak se disk s nepravdivou kapacitou projeví.
                    if (!stop && r.FatalError == null) JudgeLost();
                    double vs = verifyWatch.Elapsed.TotalSeconds;
                    if (vs > 0) r.VerifySpeed = r.VerifyBytes / vs;
                }
                total.Stop();
                // Velmi krátký test (zlomek sekundy) by jinak zůstal bez průměrné rychlosti.
                double passSeconds = total.Elapsed.TotalSeconds - verifyWatch.Elapsed.TotalSeconds;
                if (r.AverageSpeed <= 0 && r.DoneBytes > 0 && passSeconds > 0) r.AverageSpeed = r.DoneBytes / passSeconds;
                if (writeRetries > 0)
                    r.Say(L.T("Na některých místech se zápis nepovedl napoprvé a program ho po krátké pauze zopakoval (počet opakování: ", "At some places the write did not succeed at first and the program repeated it after a short pause (repeats: ") + writeRetries +
                          (maxTries > 1 ? L.T("; nejvíc pokusů na jedno místo, které se zapsalo: ", "; most attempts for one place that was written: ") + maxTries : "") + ").");

                // handle == null: test byl zastaven ve chvíli, kdy byl disk odpojený, a není tedy na čem uklízet
                if (r.Kind == TestKind.Write && r.FatalError == null && handle != null)
                {
                    if (r.Verify) FinishSsd();
                    r.Phase = L.T("dokončuji zápis…", "finishing the write…");
                    Native.FlushFileBuffers(handle);
                    if (!Disk.IsImageFile) DiskPrep.UpdateProperties(handle);
                }
            }
            catch (Exception ex)
            {
                r.FatalError = ex.Message;
            }
            finally
            {
                total.Stop();
                r.Elapsed = total.Elapsed;
                if (handle != null) handle.Dispose();
                if (buffer != IntPtr.Zero) Native.VirtualFree(buffer, UIntPtr.Zero, Native.MEM_RELEASE);
                if (seekBuf != IntPtr.Zero) Native.VirtualFree(seekBuf, UIntPtr.Zero, Native.MEM_RELEASE);
                if (pool != IntPtr.Zero) Native.VirtualFree(pool, UIntPtr.Zero, Native.MEM_RELEASE);
                if (volumes != null) volumes.Dispose();
                Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
                r.Phase = null;
                r.CurrentCell = -1;
                r.GaveUp = giveUp;
                r.Aborted = !giveUp && stop && (r.DoneBytes + r.SkippedBytes < r.WorkBytes || (r.Verify && r.VerifyBytes < r.WorkBytes));
                r.Finished = true;
            }
        }

        /// <summary>
        /// Velmi starý disk nemusí zvládnout požadavek o velikosti, se kterou test běžně pracuje. Conner CP-344 z roku 1989
        /// přečetl pod Windows 7 celý povrch po 1 kB bez chyby, ale první požadavek o 64 kB skončil po několika minutách
        /// chybou a druhý zůstal viset. Před testem se proto jeden úsek ze začátku disku zkusí přečíst najednou. Když se to
        /// nepovede, přečte se tentýž úsek po malých částech. Povede-li se celý, je příčinou velikost požadavku a test
        /// pracuje po malých částech. Selže-li i některá malá část, je na začátku disku vadné místo: test běží jako obvykle
        /// a najde ho sám.
        /// Zkouší se jen disky do velikosti, kterou lze adresovat bez LBA. Větší disk je o mnoho let mladší a čtení po 1 kB
        /// by u něj trvalo neúnosně dlouho, kdyby zkouška jednou vyšla mylně.
        /// </summary>
        void CheckRequestSize()
        {
            TestResult r = Result;
            if (r.IsRetest) return;                 // opakování přebírá velikost požadavku z původního testu
            int sector = Math.Max(1, Disk.LogicalSector);
            int small = Math.Max(sector, SmallRequest / sector * sector);
            int big = r.ChunkBytes;
            if (r.TotalBytes > ChsLimit || big <= small || r.TotalBytes < big) return;

            // Disk, o kterém se ví, že adresování LBA neumí, velký požadavek nedostane ani na zkoušku: Conner CP-344 po něm
            // zůstal viset a pomohlo až vypnutí počítače. Po 1 kB se takový disk přečte za pár minut.
            if (Disk.NoLba)
            {
                r.UseSmallRequests(small);
                r.Say(L.T("Disk je z doby před adresováním LBA. Takhle staré disky nemusí zvládnout velké požadavky, test proto pracuje po částech o velikosti ",
                          "The disk predates LBA addressing. Disks this old may not handle large requests, so the test works in pieces of ") + Fmt.Bytes(small) + ".");
                return;
            }

            string key = Disk.IsImageFile ? null : Disk.Model + "|" + Disk.Serial + "|" + r.TotalBytes;
            if (key != null)
            {
                bool known;
                lock (smallRequestDisks) known = smallRequestDisks.ContainsKey(key);
                if (known)
                {
                    r.UseSmallRequests(small);
                    r.Say(L.T("Disk nezvládá požadavky o velikosti ", "The disk cannot handle requests of ") + Fmt.Bytes(big) +
                          L.T(" (zjištěno při předchozím testu). Test proto pracuje po částech o velikosti ", " (found during the previous test). The test therefore works in pieces of ") + Fmt.Bytes(small) + ".");
                    return;
                }
            }

            r.Phase = L.T("zkouším, jak velké požadavky disk zvládá (u velmi starého disku to může trvat i několik minut)…",
                          "checking how large requests the disk can handle (this can take several minutes on a very old disk)…");
            IntPtr buf = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)big, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (buf == IntPtr.Zero) return;
            try
            {
                int err, pieceErr;
                // Odpojený disk nic neříká o velikosti požadavku; s odpojením si poradí test sám.
                Stopwatch first = Stopwatch.StartNew();
                if (ProbeRead(buf, 0, big, out err) || IsDropout(err) || IsFatal(err) || stop) return;
                first.Stop();
                for (long p = 0; p < big; p += small)
                    if (stop || !ProbeRead(buf, p, small, out pieceErr)) return;
                // Jedno nepovedené čtení ještě nic neznamená: uspaný disk se nestihl roztočit, čtečka ohlásila výměnu karty
                // nebo slabý sektor napodruhé přečte. Po malých částech by test trval mnohonásobně déle, proto se velký
                // požadavek zkusí ještě jednou a test na malé části přejde, jen když selže znovu. Neplatí to pro disk, který
                // na velký požadavek odpovídal chybou dlouho (Conner CP-344 asi šest minut): tam je příčina jasná a druhý
                // pokus by jen prodloužil čekání.
                int again;
                if (first.ElapsedMilliseconds < 10000 && (ProbeRead(buf, 0, big, out again) || stop)) return;
                r.UseSmallRequests(small);
                if (key != null) lock (smallRequestDisks) smallRequestDisks[key] = small;
                r.Say(L.T("Úsek o velikosti ", "A stretch of ") + Fmt.Bytes(big) + L.T(" na začátku disku se najednou přečíst nepodařilo (", " at the start of the disk could not be read in one request (") +
                      Native.ErrorText(err) + L.T("), po částech o velikosti ", "), but in pieces of ") + Fmt.Bytes(small) +
                      L.T(" se přečetl celý. Takhle se chovají některé velmi staré disky. Test proto pracuje po menších částech.",
                          " all of it was read. Some very old disks behave this way. The test therefore works in smaller pieces."));
            }
            finally { Native.VirtualFree(buf, UIntPtr.Zero, Native.MEM_RELEASE); }
        }

        /// <summary>Jedno zkušební čtení mimo test (do vlastní paměti, bez vlivu na mapu a počitadla).</summary>
        bool ProbeRead(IntPtr buf, long pos, int n, out int err)
        {
            long np;
            int got = 0;
            err = 0;
            bool ok = Native.SetFilePointerEx(handle, pos, out np, 0) && Native.ReadFile(handle, buf, n, out got, IntPtr.Zero);
            if (!ok) err = Marshal.GetLastWin32Error();
            else if (got != n) { ok = false; err = 38; }
            if (SimMaxRequest > 0 && n > SimMaxRequest) { ok = false; err = 1117; }
            if (ok && Hits(SimBadAt, pos, n)) { ok = false; err = 23; }
            return ok;
        }

        /// <summary>Jedno čtení naprázdno, aby se uspaný disk roztočil a nezkreslil měření.</summary>
        void WarmUp()
        {
            TestResult r = Result;
            r.Phase = L.T("probouzím disk…", "waking the disk…");
            int size = Math.Max(Disk.LogicalSector, Math.Min(4096, r.ChunkBytes));     // ne víc, než kolik disk zvládá (viz CheckRequestSize)
            IntPtr warm = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)size, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (warm == IntPtr.Zero) return;
            try
            {
                long np;
                int got;
                if (Native.SetFilePointerEx(handle, 0, out np, 0))
                    Native.ReadFile(handle, warm, size, out got, IntPtr.Zero);
            }
            finally { Native.VirtualFree(warm, UIntPtr.Zero, Native.MEM_RELEASE); }
        }

        /// <summary>
        /// Před testem zápisu na plotnový disk změří na několika místech, jak rychle disk čte. Zdravý disk zapisuje zhruba
        /// stejně rychle, takže výrazně pomalejší zápis ukazuje na brzdu mimo plotny (například vypnutou vyrovnávací paměť
        /// zápisu). Čte se do vlastního bufferu: buffer testu musí zůstat plný nul, které se budou zapisovat.
        /// Jen při úplném testu: ten zapisuje souvisle, stejně jako se tu čte. Rychlý test skáče mezi vzorky a disk při něm
        /// většinu času přesouvá hlavy; čas přesunů se přes vyrovnávací paměť disku přimíchá i do měřených úseků, takže
        /// zápis vychází několikrát pomalejší než souvislé čtení i na zdravém disku (ověřeno na Toshiba MQ01ABF050:
        /// 43 MB/s proti 126 až 63 MB/s).
        /// </summary>
        void MeasureReference()
        {
            TestResult r = Result;
            if (r.Kind != TestKind.Write || r.IsRetest || r.Ssd || r.Quick) return;
            // Po malých částech stojí každý zápis celou otáčku ploten (a čtení před ním další), takže je mnohokrát pomalejší
            // než souvislé čtení i na zdravém disku. Srovnání by jen vyvolalo planou poznámku o pomalém zápisu.
            if (r.SmallRequests) return;
            if (SimRefMbps >= 0)
            {
                r.RefPos = new double[] { 0, 1 };
                r.RefMbps = new double[] { SimRefMbps, SimRefMbps / 2 };
                return;
            }
            if (Disk.IsImageFile && !RefOnImage) return;       // soubor není disk, srovnání by nic neřeklo

            const int Places = 5;                               // začátek, čtvrtiny a konec disku
            int sector = Math.Max(1, Disk.LogicalSector);
            int chunk = r.ChunkBytes;
            int count = (int)Math.Min(16, r.TotalBytes / 16 / chunk - 1);   // měřených úseků na jednom místě
            if (count < 2) return;
            r.Phase = L.T("měřím rychlost čtení pro srovnání…", "measuring the read speed for comparison…");
            IntPtr buf = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)chunk, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (buf == IntPtr.Zero) return;
            try
            {
                List<double> pos = new List<double>(), mbps = new List<double>();
                Stopwatch sw = new Stopwatch();
                long len = (long)chunk * (count + 1);
                for (int i = 0; i < Places && !stop; i++)
                {
                    long start = (long)((r.TotalBytes - len) * (i / (double)(Places - 1))) / sector * sector;
                    long np;
                    int got;
                    // První čtení obsahuje přesun hlav, do měření se nepočítá.
                    if (!Native.SetFilePointerEx(handle, start, out np, 0)) continue;
                    if (!Native.ReadFile(handle, buf, chunk, out got, IntPtr.Zero) || got != chunk) continue;
                    bool ok = true, zeros = true;
                    Native.Restart(sw);
                    for (int c = 0; c < count && ok; c++)
                    {
                        ok = Native.ReadFile(handle, buf, chunk, out got, IntPtr.Zero) && got == chunk;
                        if (ok && zeros && (Marshal.ReadInt64(buf, 0) != 0 || Marshal.ReadInt64(buf, chunk / 2 / 8 * 8) != 0)) zeros = false;
                    }
                    sw.Stop();
                    double sec = sw.Elapsed.TotalSeconds;
                    if (!ok || sec <= 0) continue;
                    // Disk, který umí TRIM, vrací prázdná místa bez čtení ploten a mnohem rychleji; takové měření nic neříká.
                    if (zeros && Disk.TrimSupported == true) continue;
                    pos.Add((start + len / 2.0) / r.TotalBytes);
                    mbps.Add((double)chunk * count / sec / 1e6);
                }
                if (mbps.Count < 2 || stop) return;
                r.RefPos = pos.ToArray();
                r.RefMbps = mbps.ToArray();
                r.Say(L.T("Rychlost čtení pro srovnání se zápisem: ", "Read speed for comparison with writing: ") + Fmt.Speed(mbps[0] * 1e6) +
                      L.T(" na začátku disku, ", " at the start of the disk, ") + Fmt.Speed(mbps[mbps.Count - 1] * 1e6) + L.T(" na konci.", " at the end."));
            }
            finally { Native.VirtualFree(buf, UIntPtr.Zero, Native.MEM_RELEASE); }
        }

        /// <summary>
        /// Úklid po zápisu na SSD: uvolnit celý disk příkazem TRIM (jinak by si SSD myslelo, že je plné,
        /// a zapisovalo pomaleji) a vynulovat začátek a konec, kde Windows hledají tabulku oddílů.
        /// Provádí se i po přerušeném testu – data na disku jsou v tu chvíli stejně ztracena.
        /// </summary>
        void FinishSsd()
        {
            TestResult r = Result;
            if (r.Flash && Disk.TrimSupported != true)
            {
                // Flash disky a karty příkaz TRIM zpravidla neznají: nic se neuvolňuje a není o čem psát poznámku.
            }
            else if (!Disk.IsImageFile)
            {
                if (Disk.TrimSupported == false) r.Note = L.T("Disk nehlásí podporu příkazu TRIM, jeho bloky proto nebyly po testu uvolněny.", "The disk does not report TRIM support, so its blocks were not released after the test.");
                else TrimAll();
            }
            r.Phase = L.T("nuluji začátek a konec disku…", "zeroing the start and end of the disk…");
            int sector = Math.Max(1, Disk.LogicalSector);
            int n = (int)Math.Min(r.ChunkBytes, r.TotalBytes);
            Marshal.Copy(new byte[n], 0, buffer, n);
            long np;
            int got;
            if (Native.SetFilePointerEx(handle, 0, out np, 0))
                Native.WriteFile(handle, buffer, n, out got, IntPtr.Zero);
            long tail = (r.TotalBytes - n) / sector * sector;
            if (tail > 0 && Native.SetFilePointerEx(handle, tail, out np, 0))
                Native.WriteFile(handle, buffer, n, out got, IntPtr.Zero);
        }

        void TrimAll()
        {
            TestResult r = Result;
            const long Slice = 8L << 30;                    // po 8 GiB, aby bylo vidět postup
            long totalBytes = r.TotalBytes;
            for (long pos = 0; pos < totalBytes; pos += Slice)
            {
                long len = Math.Min(Slice, totalBytes - pos);
                r.Phase = L.T("uvolňuji bloky SSD příkazem TRIM – ", "releasing SSD blocks with TRIM – ") + (100 * pos / totalBytes) + " %…";
                byte[] b = new byte[48];                    // DEVICE_MANAGE_DATA_SET_ATTRIBUTES + jeden rozsah
                Native.Put32(b, 0, 28);                     // velikost hlavičky
                Native.Put32(b, 4, 1);                      // DeviceDsmAction_Trim
                Native.Put32(b, 8, 0x80000000);             // rozsah nepatří žádnému souborovému systému
                Native.Put32(b, 20, 32);                    // kde začínají rozsahy
                Native.Put32(b, 24, 16);                    // délka rozsahů
                Native.Put64(b, 32, (ulong)pos);
                Native.Put64(b, 40, (ulong)len);
                int ret;
                if (!Native.Ioctl(handle, Native.IOCTL_STORAGE_MANAGE_DATA_SET_ATTRIBUTES, b, null, out ret))
                {
                    r.Note = L.T("Příkaz TRIM se po testu nezdařil (", "The TRIM command failed after the test (") + Native.ErrorText(Marshal.GetLastWin32Error()) +
                             L.T("). Disk je použitelný, bloky se uvolní při jeho formátování.", "). The disk is usable; the blocks will be released when it is formatted.");
                    return;
                }
            }
            r.Note = L.T("Po testu byl celý disk uvolněn příkazem TRIM.", "After the test the whole disk was released with the TRIM command.");
        }

        void RunFull()
        {
            TestResult r = Result;
            long totalBytes = r.TotalBytes;
            int cells = r.CellCount;
            long pos = 0;
            int counted = 0;
            while (pos < totalBytes && !stop)
            {
                int n = (int)Math.Min(r.ChunkBytes, totalBytes - pos);
                int first = (int)(pos * cells / totalBytes);
                int last = (int)((pos + n - 1) * cells / totalBytes);
                if (!DoChunk(pos, n, first, last, true)) return;
                pos += n;
                if (!verifying)
                {
                    int whole = (int)Math.Min(cells, pos * cells / totalBytes);    // tolik bloků mapy je už celých za námi
                    while (counted < whole) CellDone(counted++);
                }
            }
        }

        ulong quickSeed;             // rychlý zápis na flash: náhodné posunutí vzorků, stejné pro zápis i ověření
        public ulong QuickSeed;      // zkoušky: pevná hodnota místo náhodné (0 = náhodná)

        /// <summary>
        /// Začátek vzorku v bloku mapy při rychlém testu. Běžně leží na začátku bloku. Při zápisu na flash disk jsou
        /// vzorky rozmístěné tak, aby se na padělku s nepravdivou kapacitou potkaly: padělek, který adresy za svou
        /// skutečnou kapacitou „přetáčí“ zpět na začátek, uloží dva vzorky na stejné místo a ověření to pozná.
        /// Vzorky v pravidelných rozestupech by se na něm nepotkaly nikdy. Sudé bloky proto mají vzorek na násobku
        /// velké mocniny dvou (padělky adresu ořezávají na mocninu dvou, takže se takové vzorky potkají jistě),
        /// liché bloky na náhodném místě (pro padělky, které se chovají jinak).
        /// </summary>
        long QuickStart(int c, long cellBytes, int sector)
        {
            TestResult r = Result;
            long start = cellBytes * c / sector * sector;
            if (r.Flash && r.Kind == TestKind.Write && !r.IsRetest && cellBytes >= 4L * r.SampleBytes)
            {
                if ((c & 1) == 0)
                {
                    long g = sector;
                    while (g * 2 <= cellBytes / 2) g *= 2;
                    long up = (start + g - 1) / g * g;
                    if (up + r.SampleBytes <= cellBytes * (c + 1)) start = up;
                }
                else
                {
                    long room = (cellBytes - r.SampleBytes) / sector;
                    if (room > 0) start += (long)(Mix(quickSeed, c) % (ulong)room) * sector;
                }
            }
            if (start + r.SampleBytes > r.TotalBytes)
                start = Math.Max(0, (r.TotalBytes - r.SampleBytes) / sector * sector);
            return start;
        }

        static ulong Mix(ulong seed, int c)
        {
            unchecked
            {
                ulong x = seed + (ulong)c * 0x9E3779B97F4A7C15UL;
                x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL;
                x ^= x >> 27; x *= 0x94D049BB133111EBUL;
                x ^= x >> 31;
                return x;
            }
        }

        void RunQuick()
        {
            TestResult r = Result;
            int cells = r.CellCount;
            int sector = Math.Max(1, Disk.LogicalSector);
            long cellBytes = r.TotalBytes / cells;
            for (int c = 0; c < cells && !Halted; c++)
            {
                long start = QuickStart(c, cellBytes, sector);
                bool whole = true;
                for (int off = 0; off < r.SampleBytes; off += r.ChunkBytes)
                {
                    if (stop) { whole = false; break; }
                    // První operace vzorku obsahuje přesun hlav, do měření rychlosti se nepočítá.
                    if (!DoChunk(start + off, r.ChunkBytes, c, c, off > 0)) return;
                    // Test čtení: po pomalé odezvě nebo chybě se zbytek vzorku přeskočí. Blok už je označený
                    // a na vadném disku by čekání na každý další kus protáhlo „rychlý“ test na hodiny.
                    if (r.Kind == TestKind.Read && !verifying && r.Cells[c] >= BlockState.Slow)
                    {
                        r.SkippedBytes += r.SampleBytes - off - r.ChunkBytes;
                        break;
                    }
                }
                if (whole && !verifying) CellDone(c);
            }
        }

        /// <summary>
        /// Opakovaný test: projde jen místa, která předchozí test označil jako pomalá nebo chybná. Každé zkusí
        /// několikrát a počítá se nejhorší výsledek, protože slabé místo se nemusí projevit pokaždé. Po první
        /// chybě se místo dál nezkouší: horší už být nemůže a čekání na nečitelný sektor trvá dlouho.
        /// Při zápisu na SSD se po každém kole zapsaná data přečtou a porovnají.
        /// </summary>
        void RunRetest()
        {
            TestResult r = Result;
            ProblemSpot[] spots = r.RetestSpots;
            byte[] now = r.RetestNow;
            try
            {
                for (int pass = 0; pass < TestResult.RetestPasses && !stop; pass++)
                {
                    r.RetestPass = pass + 1;
                    for (int i = 0; i < spots.Length && !stop; i++)
                    {
                        if (now[i] == BlockState.Bad) { r.SkippedBytes += spots[i].Length; continue; }
                        r.RetestIndex = i + 1;
                        lastState = BlockState.None;
                        bool go = DoChunk(spots[i].Offset, spots[i].Length, r.CellOf(spots[i].Offset), r.CellOf(spots[i].Offset + spots[i].Length - 1), true);
                        if (lastState > now[i]) now[i] = lastState;
                        CountRetest();
                        if (!go) return;
                    }
                    if (!r.Verify || stop) continue;

                    Native.FlushFileBuffers(handle);
                    verifying = true;
                    verifyWatch.Start();
                    try
                    {
                        for (int i = 0; i < spots.Length && !stop; i++)
                        {
                            if (now[i] == BlockState.Bad) { r.VerifyBytes += spots[i].Length; continue; }
                            r.RetestIndex = i + 1;
                            lastState = BlockState.None;
                            bool go = VerifyChunk(spots[i].Offset, spots[i].Length, r.CellOf(spots[i].Offset), r.CellOf(spots[i].Offset + spots[i].Length - 1));
                            if (lastState > now[i]) now[i] = lastState;
                            CountRetest();
                            if (!go) return;
                        }
                    }
                    finally
                    {
                        verifyWatch.Stop();
                        verifying = false;
                        r.Phase = null;
                    }
                }
            }
            finally
            {
                double vs = verifyWatch.Elapsed.TotalSeconds;
                if (vs > 0) r.VerifySpeed = r.VerifyBytes / vs;
                // Místo, na které nedošlo (test byl přerušen), si nechá výsledek z předchozího testu. Co je pořád
                // pomalé nebo chybné, se zapamatuje, aby šlo opakování spustit znovu.
                for (int i = 0; i < spots.Length; i++)
                {
                    byte st = now[i];
                    if (st == BlockState.None)
                    {
                        st = spots[i].State;
                        Mark(r.CellOf(spots[i].Offset), r.CellOf(spots[i].Offset + spots[i].Length - 1), st);
                    }
                    if (st >= BlockState.Slow) r.AddProblem(spots[i].Offset, spots[i].Length, st);
                }
            }
        }

        /// <summary>Počty chybných a pomalých míst při opakování: každé místo se počítá jednou, svým nejhorším výsledkem.</summary>
        void CountRetest()
        {
            Result.BadChunks = Result.RetestCount(BlockState.Bad);
            Result.SlowChunks = Result.RetestCount(BlockState.Slow);
        }

        /// <summary>
        /// Započte hotový blok mapy a rozhodne, jestli má smysl pokračovat. Rychlý test má poškozený disk
        /// rychle odhalit; jakmile je to jasné, skončí sám. Úplný test běží dál a jen na to upozorní.
        /// </summary>
        void CellDone(int c)
        {
            TestResult r = Result;
            byte st = r.Cells[c];
            if (st >= BlockState.Slow) r.ProblemCells++;
            if (st == BlockState.Bad) r.BadCells++;
            r.TestedCells++;
            bool hopeless = (r.TestedCells >= TestResult.GiveUpMinCells && r.ProblemCells * 2 >= r.TestedCells) ||
                            r.BadCells >= TestResult.GiveUpBadCells;
            if (!hopeless) return;
            if (r.Quick) giveUp = true; else r.Hopeless = true;
        }

        /// <summary>Přečte nebo zapíše jeden úsek. Vrací false, když test nemůže pokračovat.</summary>
        bool DoChunk(long pos, int n, int firstCell, int lastCell, bool countSpeed)
        {
            if (verifying) return VerifyChunk(pos, n, firstCell, lastCell);
            TestResult r = Result;
            r.CurrentCell = firstCell;
            r.Position = pos;

            if (pool != IntPtr.Zero)
            {
                // SSD: náhodná data ze zásoby, na začátku označená adresou úseku. Při ověření se tak pozná
                // i disk, který data uloží jinam, než kam měl (například padělek s nepravdivou kapacitou).
                Native.CopyMemory(buffer, PoolSlot(pos), (UIntPtr)(uint)n);
                Marshal.WriteInt64(buffer, 0, pos);
                // Opakovaný test zapisuje na stejné místo několikrát. Každý pokus si data označí svým číslem,
                // jinak by ověření nepoznalo zápis, který se neprovedl (na disku by zůstala stejná data z minula).
                if (r.IsRetest) Marshal.WriteInt64(buffer, 8, r.RetestPass);
            }

            bool ok;
            int err;
            double sec;
            // Při zápisu na plotnový disk obsahuje buffer nuly.
            if (!Transfer(pos, n, r.Kind == TestKind.Write, out ok, out err, out sec))
            {
                Mark(firstCell, lastCell, BlockState.Bad);      // tady test skončil, na mapě je to vidět
                return false;
            }

            if (SimMbps > 0 && ok) sec = n / (SimMbps * 1e6);
            if (Simulate)
            {
                uint hsh = (uint)(pos / Math.Max(1, r.ChunkBytes)) * 2654435761u;
                uint v = (hsh >> 9) % 2000;
                if (v < 3) { ok = false; err = 23; sec = 0.3; }
                else if (v < 12) sec = 0.9;
            }
            if (Hits(SimBadAt, pos, n)) { ok = false; err = 23; sec = 0.3; }
            else if (Hits(SimSlowAt, pos, n)) sec = Math.Max(sec, (SlowMs + 400) / 1000.0);

            byte state;
            if (!ok)
            {
                state = BlockState.Bad;
                r.BadChunks++;
                if (r.Verify) failedWrites.Add(pos);
                if (r.Errors.Count < 500)
                {
                    TestError e = new TestError();
                    e.Offset = pos; e.Length = n; e.Code = err;
                    lock (r.Errors) r.Errors.Add(e);
                }
                if (!r.IsRetest) r.AddProblem(pos, n, state);
                lastState = state;
                // Chyba odpojení se sem dostane jen tehdy, když se disk odpojil i při opakovaném pokusu a pak se vrátil.
                // Úsek zůstane chybný a test jde dál.
                bool dropped = IsDropout(err);
                if (IsFatal(err) && !dropped)
                {
                    r.FatalError = FatalText(err);
                    Mark(firstCell, lastCell, state);
                    return false;
                }
                // Skutečně vadný sektor disk zkouší číst i několik sekund. Dlouhá řada okamžitých chyb znamená, že disk přestal odpovídat.
                if (sec < 0.05 && !dropped)
                {
                    if (++fastFailures >= 64)
                    {
                        r.FatalError = L.T("Disk přestal odpovídat (dlouhá řada okamžitých chyb) na pozici ", "The disk stopped responding (a long run of instant errors) at position ") + Fmt.Bytes(pos) +
                                       L.T(". Poslední chyba: ", ". Last error: ") + Native.ErrorText(err);
                        Mark(firstCell, lastCell, state);
                        return false;
                    }
                }
                else fastFailures = 0;
            }
            else
            {
                fastFailures = 0;
                if (fpPos < 0) TakeFingerprint(pos, n);
                if (r.Kind == TestKind.Read && !r.IsRetest) NoteContent(pos, n);
                if (sec * 1000.0 > SlowLimit())
                {
                    state = BlockState.Slow;
                    r.SlowChunks++;
                    if (!r.IsRetest) r.AddProblem(pos, n, state);
                }
                else state = BlockState.Ok;
                NoteDuration(sec * 1000.0);
                if (r.Kind == TestKind.Write && !firstWriteDone)
                {
                    firstWriteDone = true;
                    if (!Disk.IsImageFile) DiskPrep.UpdateProperties(handle);   // Windows zapomenou starou tabulku oddílů
                }
            }
            lastState = state;
            Mark(firstCell, lastCell, state);

            // Rychlost v jednotlivých blocích mapy. Při opakování jen několika míst zůstává graf z původního testu.
            if (!r.IsRetest)
            {
                if (firstCell != accCell) { accCell = firstCell; accBytes = 0; accSeconds = 0; }
                // Pomalý úsek se započte vždy, i když je ve vzorku první – jinak by blok v grafu rychlosti chyběl.
                if (countSpeed || state == BlockState.Slow) { accBytes += n; accSeconds += sec; }
                if (accSeconds > 0)
                {
                    float mbps = (float)(accBytes / accSeconds / 1e6);
                    for (int c = firstCell; c <= lastCell; c++) r.CellSpeed[c] = mbps;
                }
            }

            r.DoneBytes += n;
            if (!r.Quick && !r.Hopeless && !r.IsRetest)
            {
                // Úplný test na velkém disku by na vyhodnocení po blocích mapy čekal hodiny, proto se hlídají i jednotlivé úseky.
                long problems = r.SlowChunks + r.BadChunks;
                if (problems >= 100 && problems * 10 * r.ChunkBytes >= r.DoneBytes) r.Hopeless = true;
            }
            windowBytes += n;
            if (window.ElapsedMilliseconds >= 1000)
            {
                r.CurrentSpeed = windowBytes / window.Elapsed.TotalSeconds;
                windowBytes = 0;
                Native.Restart(window);
            }
            double el = total.Elapsed.TotalSeconds;
            if (el > 0.2 && !r.IsRetest) r.AverageSpeed = r.DoneBytes / el;
            r.Elapsed = total.Elapsed;
            if (ThrottleMs > 0) Thread.Sleep(ThrottleMs);
            return true;
        }

        // ------------------------------------------------------------------ prázdná místa při testu čtení

        /// <summary>Test čtení: zapamatuje si, jestli právě přečtený úsek obsahuje data, nebo samé nuly.</summary>
        void NoteContent(long pos, int n)
        {
            if (Disk.IsImageFile && SimEmptyMs < 0 && !ProbeAlways) return;
            TestResult r = Result;
            int slice = (int)Math.Max(0, Math.Min(ProbeSlices - 1, pos / Math.Max(1, r.TotalBytes / ProbeSlices)));
            if (IsZero(n))
            {
                r.ZeroBytes += n;
                if (zeroSpot[slice] < 0) zeroSpot[slice] = pos;
            }
            else if (dataSpot[slice] < 0) dataSpot[slice] = pos;
        }

        /// <summary>
        /// Jsou v bufferu samé nuly? Kontrolují se dvě osmice bajtů z každých 512 bajtů: úplná kontrola by rychlé disky
        /// brzdila a úsek s daty, který by na všech těchto místech měl nuly, prakticky neexistuje.
        /// </summary>
        bool IsZero(int n)
        {
            if (n < 512) return false;
            for (int i = 0; i + 512 <= n; i += 512)
                if (Marshal.ReadInt64(buffer, i) != 0 || Marshal.ReadInt64(buffer, i + 248) != 0) return false;
            return true;
        }

        /// <summary>
        /// Po testu čtení rozhodne, jestli disk místa se samými nulami opravdu četl. Disk, který umí TRIM, na místa bez
        /// dat odpoví nulami, aniž by je četl, a test čtení je pak neprověří. U SSD je to běžné chování řadiče. U plotnového
        /// disku se to změří: skutečné čtení na vzdáleném místě znamená přestavit hlavy a počkat na otočení ploten, což
        /// trvá několik milisekund. Odpověď za zlomek té doby z ploten nepochází. Samé nuly samy nic neznamenají, jsou
        /// i na disku, který právě prošel testem zápisu – a ten je disk čte doopravdy.
        /// </summary>
        void JudgeEmpty()
        {
            TestResult r = Result;
            if (r.EmptyShare < TestResult.EmptyNoteShare && !ProbeAlways) return;
            bool trim = Disk.TrimSupported == true || SimEmptyMs >= 0;
            if (r.Ssd) { r.EmptySkipped = trim; return; }

            r.SkipLimitMs = TestResult.SkipLimit(Disk.RotationRate);
            r.Phase = L.T("zjišťuji, jestli disk prázdná místa opravdu četl…", "checking whether the disk really read the empty areas…");
            r.EmptyProbeMs = Probe(zeroSpot, 24, SimEmptyMs);
            r.DataProbeMs = Probe(dataSpot, 12, SimDataMs);
            r.Phase = null;
            if (r.EmptyProbeMs < 0) return;                 // nepodařilo se změřit: o prázdných místech se nic netvrdí
            if (r.DataProbeMs >= 0 && r.DataProbeMs < r.SkipLimitMs)
                r.EmptySkipped = trim;                      // i data odpovídají okamžitě: disk se chová jako SSD, platí pro něj totéž
            else
                r.EmptySkipped = r.EmptyProbeMs < r.SkipLimitMs;
        }

        /// <summary>
        /// Změří odezvu disku na krátké čtení na zapamatovaných místech; vrací medián v ms, nebo -1, když měřit nejde.
        /// Místa se střídají tak, aby mezi dvěma po sobě jdoucími ležela asi polovina jejich rozsahu.
        /// </summary>
        double Probe(long[] spots, int max, double simulated)
        {
            List<long> at = new List<long>();
            foreach (long p in spots) if (p >= 0) at.Add(p);
            if (at.Count < 4) return -1;
            if (simulated >= 0) return simulated;

            int half = at.Count / 2;
            List<long> order = new List<long>();
            for (int i = 0; i < half || half + i < at.Count; i++)
            {
                if (i < half) order.Add(at[i]);
                if (half + i < at.Count) order.Add(at[half + i]);
            }
            TestResult r = Result;
            int sector = Math.Max(1, Disk.LogicalSector);
            int size = Math.Min(r.ChunkBytes, Math.Max(sector, 4096));
            long inside = r.ChunkBytes >= 2 * size ? (long)(r.ChunkBytes / 2 / sector) * sector : 0;   // uprostřed úseku, mimo dosah čtení napřed
            List<double> ms = new List<double>();
            Stopwatch sw = new Stopwatch();
            foreach (long p in order)
            {
                if (ms.Count >= max || stop) break;
                long where = p + inside;
                if (where + size > r.TotalBytes) where = p;
                long np;
                int got;
                Native.Restart(sw);
                bool ok = Native.SetFilePointerEx(handle, where, out np, 0) && Native.ReadFile(handle, buffer, size, out got, IntPtr.Zero);
                sw.Stop();
                if (!ok) return -1;
                ms.Add(sw.Elapsed.TotalMilliseconds);
            }
            if (ms.Count < 4) return -1;
            ms.Sort();
            return ms[ms.Count / 2];
        }

        /// <summary>Leží některá ze zadaných pozic v úseku? (vývojové pomůcky)</summary>
        static bool Hits(long[] at, long pos, int n)
        {
            if (at == null) return false;
            foreach (long p in at)
                if (p >= pos && p < pos + n) return true;
            return false;
        }

        /// <summary>Od kolika milisekund se úsek počítá jako pomalý.</summary>
        double SlowLimit()
        {
            if (!adaptiveSlow) return SlowMs;
            bool write = Result.Kind == TestKind.Write;
            double floor = write ? 4.0 * SlowMs : SlowMs;                   // flash při zápisu běžně na chvíli zaváhá
            if (typicalMs < 0) return Math.Max(floor, 10.0 * SlowMs);       // prvních pár úseků: ještě není s čím srovnávat
            return Math.Max(floor, (write ? 8.0 : 4.0) * typicalMs);
        }

        /// <summary>Zapamatuje si, jak dlouho trval úsek, který prošel bez chyby; z posledních se bere obvyklá doba (medián).</summary>
        void NoteDuration(double ms)
        {
            if (!adaptiveSlow) return;
            recentMs[recentAt] = ms;
            recentAt = (recentAt + 1) % recentMs.Length;
            if (recentCount < recentMs.Length) recentCount++;
            if (recentCount < 8 || (recentCount == recentMs.Length && recentAt % 8 != 0)) return;
            double[] s = new double[recentCount];
            Array.Copy(recentMs, s, recentCount);
            Array.Sort(s);
            typicalMs = s[recentCount / 2];
        }

        /// <summary>
        /// Ověření našlo jiná data, než jaká se na místo zapsala. Když jsou to přesně data zapsaná jinam, ukládá disk
        /// zápisy na jiná místa, než kam patří: tak se chová disk s nepravdivou kapacitou.
        /// </summary>
        void NoteAlias(long pos, int n)
        {
            TestResult r = Result;
            int sector = Math.Max(1, Disk.LogicalSector);
            // Každý zapsaný úsek začíná svou adresou. Cizí úsek nemusí v přečtených datech začínat na jejich začátku
            // (skutečná kapacita padělku nebývá násobkem velikosti úseku), proto se jeho začátek hledá na hranici
            // každého sektoru. Že jde opravdu o zapsaný úsek, potvrdí 64 bajtů náhodných dat, která za adresou následují.
            for (int o = 0; o + 72 <= n; o += sector)
            {
                long got = Marshal.ReadInt64(buffer, o);
                long here = pos + o;
                if (got == here || got < 0 || got >= r.TotalBytes || got % sector != 0) continue;
                if (Native.RtlCompareMemory(Native.Add(buffer, o + 8), Native.Add(PoolSlot(got), 8), (UIntPtr)64).ToUInt64() != 64) continue;
                long step = Math.Abs(got - here);
                if (r.AliasCount == 0) { r.AliasPos = here; r.AliasGot = got; }
                if (r.AliasStep == 0 || step < r.AliasStep) r.AliasStep = step;
                long g = r.AliasGcd, h = step;
                while (h != 0) { long t = g % h; g = h; h = t; }
                r.AliasGcd = g;
                r.AliasCount++;
                return;
            }
        }

        /// <summary>
        /// Po ověření: když se zapsaná data nevrátila od určitého místa až do konce disku a před ním se vracela, zahazuje
        /// disk zápisy za svou skutečnou kapacitou. Jednotlivá vadná místa takhle nevypadají.
        /// </summary>
        void JudgeLost()
        {
            TestResult r = Result;
            if (r.MismatchFrom <= 0 || r.AliasCount >= 3) return;
            long tail = r.TotalBytes - r.MismatchFrom;
            if (tail * 50 < r.TotalBytes) return;                           // méně než 2 % disku: to mohou být i vadná místa na konci
            if (matchAfterBytes * 20 > mismatchBytes) return;               // za tím místem se data ještě z valné části vracela
            if (mismatchBytes < 8L * r.ChunkBytes) return;                  // pár úseků je málo na takový závěr
            r.LostFrom = r.MismatchFrom;
        }

        IntPtr PoolSlot(long pos)
        {
            int slot = (int)(pos / Result.ChunkBytes % PoolChunks);
            return Native.Add(pool, slot * Result.ChunkBytes);
        }

        /// <summary>Přečte jeden dříve zapsaný úsek a porovná jej s tím, co se zapisovalo.</summary>
        bool VerifyChunk(long pos, int n, int firstCell, int lastCell)
        {
            TestResult r = Result;
            r.CurrentCell = firstCell;
            r.Position = pos;

            if (failedWrites.Contains(pos)) lastState = BlockState.Bad;      // úsek, který se nepodařilo zapsat, je už započten jako chyba zápisu
            else
            {
                bool ok;
                int err;
                double sec;
                if (!Transfer(pos, n, false, out ok, out err, out sec))
                {
                    Mark(firstCell, lastCell, BlockState.Bad);
                    return false;
                }

                bool same = ok;
                if (ok)
                {
                    same = Marshal.ReadInt64(buffer, 0) == pos;
                    int head = 8;
                    if (same && r.IsRetest) { same = Marshal.ReadInt64(buffer, 8) == r.RetestPass; head = 16; }      // data právě tohoto pokusu
                    if (same && n > head)
                    {
                        ulong rest = (ulong)(n - head);
                        same = Native.RtlCompareMemory(Native.Add(buffer, head), Native.Add(PoolSlot(pos), head), (UIntPtr)rest).ToUInt64() == rest;
                    }
                }
                if (Simulate && same)
                {
                    uint hsh = (uint)(pos / Math.Max(1, r.ChunkBytes)) * 2246822519u;
                    if ((hsh >> 7) % 3000 < 2) same = false;
                }

                if (Hits(SimVerifyBadAt, pos, n)) same = false;
                lastState = same ? BlockState.Ok : BlockState.Bad;
                if (!r.IsRetest && ok)
                {
                    // Podklady pro rozpoznání disku s nepravdivou kapacitou (viz NoteAlias a JudgeLost).
                    if (!same)
                    {
                        NoteAlias(pos, n);
                        if (r.MismatchFrom < 0) r.MismatchFrom = pos;
                        mismatchBytes += n;
                    }
                    else if (r.MismatchFrom >= 0) matchAfterBytes += n;
                }
                if (!same)
                {
                    r.VerifyErrors++;
                    r.BadChunks++;
                    if (!r.IsRetest) r.AddProblem(pos, n, BlockState.Bad);
                    if (r.Errors.Count < 500)
                    {
                        TestError e = new TestError();
                        e.Offset = pos; e.Length = n; e.Code = err; e.Verify = true;
                        lock (r.Errors) r.Errors.Add(e);
                    }
                    Mark(firstCell, lastCell, BlockState.Bad);
                    if (!ok)
                    {
                        bool dropped = IsDropout(err);      // odpojil se i při opakovaném pokusu; úsek zůstane chybný
                        if (IsFatal(err) && !dropped) { r.FatalError = FatalText(err); return false; }
                        if (dropped || sec >= 0.05) fastFailures = 0;
                        else if (++fastFailures >= 64)
                        {
                            r.FatalError = L.T("Disk přestal odpovídat (dlouhá řada okamžitých chyb) na pozici ", "The disk stopped responding (a long run of instant errors) at position ") + Fmt.Bytes(pos) +
                                           L.T(". Poslední chyba: ", ". Last error: ") + Native.ErrorText(err);
                            return false;
                        }
                    }
                }
                else fastFailures = 0;
            }

            r.VerifyBytes += n;
            windowBytes += n;
            if (window.ElapsedMilliseconds >= 500)
            {
                r.CurrentSpeed = windowBytes / window.Elapsed.TotalSeconds;
                windowBytes = 0;
                Native.Restart(window);
                r.Phase = L.T("ověřuji zapsaná data zpětným čtením – ", "verifying the written data by reading it back – ") +
                          (100.0 * r.VerifyBytes / Math.Max(1, r.WorkBytes)).ToString("0.0") + " %   ·   " + Fmt.Speed(r.CurrentSpeed) +
                          L.T("   ·   chybné bloky: ", "   ·   bad blocks: ") + r.BadChunks;
            }
            r.Elapsed = total.Elapsed;
            if (ThrottleMs > 0) Thread.Sleep(ThrottleMs);
            return true;
        }

        // ------------------------------------------------------------------ odpojení disku během testu

        /// <summary>Chyby, kterými Windows při čtení nebo zápisu hlásí, že disk zmizel.</summary>
        static bool IsDropout(int code)
        {
            return code == 21 || code == 55 || code == 433 || code == 1167;
        }

        bool SimDropHere(long pos, int n)
        {
            long[] at = verifying ? SimDropVerifyAt : SimDropAt;
            if (at == null) return false;
            foreach (long p in at)
                if (p >= pos && p < pos + n) return true;
            return false;
        }

        /// <summary>Jeden požadavek na disk bez dalšího ošetření. Jeho trvání zůstane ve stopkách op.</summary>
        bool RawTransfer(long pos, int n, bool write, out int err)
        {
            err = 0;
            if (write && SimCylinderBytes > 0 && SimWriteFails(pos))
            {
                Native.Restart(op);
                op.Stop();
                err = 1167;
                return false;
            }
            long newPos;
            int got = 0;
            // Vývojový režim: disk s nepravdivou kapacitou. Za svou skutečnou kapacitou buď zápisy zahazuje,
            // nebo je ukládá znovu od začátku; chybu při tom nehlásí.
            long at = pos;
            bool dropped = false;
            if (SimFakeBytes > 0 && pos >= SimFakeBytes)
            {
                if (SimFakeDrop) dropped = write;
                else at = pos % SimFakeBytes;
            }
            Native.Restart(op);
            bool ok = dropped || Native.SetFilePointerEx(handle, at, out newPos, 0);
            if (ok && !dropped)
                ok = write ? Native.WriteFile(handle, buffer, n, out got, IntPtr.Zero)
                           : Native.ReadFile(handle, buffer, n, out got, IntPtr.Zero);
            if (!ok) err = Marshal.GetLastWin32Error();
            else if (!dropped && got != n) { ok = false; err = 38; }      // neúplný přenos
            op.Stop();
            if (ok && SimCylinderBytes > 0)
            {
                simHeadCyl = (write ? pos + n - 1 : pos) / SimCylinderBytes;
                simReadEnd = write ? -1 : pos + n;
            }
            return ok;
        }

        /// <summary>
        /// Zápis na disk, který pracuje po malých částech. Conner CP-344 z roku 1989 pod Windows 7 na zápis odpověděl
        /// hned chybou 1167 (zařízení není připojeno), kdykoli v tu chvíli neměl hlavy v klidu na správném válci:
        ///  – při zápisu na jiný válec, než kde hlavy byly, i když je tam mezitím odvedl někdo jiný (v prvních vteřinách
        ///    po přípravě disku selhal i zápis navazující na předchozí, nejspíš si Windows disk znovu prohlížely),
        ///  – při zápisu těsně po čtení místa 2 až 4 sektory před koncem stopy nebo válce: disk po čtení čte napřed
        ///    a zápis ho zastihl při přechodu jinam. Tohle se ve třech bězích opakovalo na stejných místech.
        /// Zápis hned po čtení místa dál od konce stopy prošel pokaždé. Před každým zápisem se proto přečte první
        /// sektor stopy, na které zápis leží: hlavy se přesunou při čtení, které přesun snese, a čtení napřed je
        /// v tu chvíli teprve na začátku stopy. Zápis bez čtení se nepoužívá vůbec.
        /// Když zápis přesto selže, zopakuje se po pauze: stejně, pak po přečtení samotného místa a nakonec po
        /// přečtení místa o 8 sektorů dřív. Když velikost stopy není známá, čte se místo samo a místo o 8 sektorů dřív.
        /// </summary>
        bool WriteWithSeek(long pos, int n, out int err)
        {
            long first = trackBytes > 0 ? pos - pos % trackBytes : pos;
            long earlier = Math.Max(0, pos - 8L * Math.Max(1, Disk.LogicalSector));
            err = 0;
            bool ok = false;
            int t;
            // Osm pokusů ve dvou stejných kolech. Na disku Conner CP-344 stačily nejvýš čtyři, a to jen na jednom místě
            // z asi 42 000. Druhé kolo je rezerva, aby takové místo neskončilo zbytečně v ošetření odpojeného disku.
            for (t = 0; t < 8; t++)
            {
                if (t > 0)
                {
                    writeRetries++;
                    Thread.Sleep(t == 1 ? RetryPauseMs : 3 * RetryPauseMs);     // po neúspěšném požadavku Windows disk znovu připravují
                    if (stop) break;
                }
                int k = t % 4;
                long readAt = trackBytes > 0 ? (k < 2 ? first : k == 2 ? pos : earlier) : (t % 2 == 0 ? pos : earlier);
                SeekRead(readAt);
                if (SimForeignEvery > 0 && t == 0 && ++simWrites % SimForeignEvery == 0) simHeadCyl = -1;
                ok = RawTransfer(pos, n, true, out err);
                if (ok || !IsDropout(err) || stop) break;
            }
            if (ok && t + 1 > maxTries) maxTries = t + 1;
            if (ok && t > 0 && retryNotes++ < 8)
                Result.Say(L.T("  zápis na pozici ", "  the write at position ") + Fmt.Bytes(pos) + " (LBA " + pos / Math.Max(1, Disk.LogicalSector) + ")" +
                           L.T(" se povedl až na ", " succeeded only on attempt ") + (t + 1) + L.T(". pokus.", "."));
            return ok;
        }

        /// <summary>Přečte jeden sektor, aby se hlavy přesunuly na jeho stopu.</summary>
        void SeekRead(long pos)
        {
            long newPos;
            int got;
            if (Native.SetFilePointerEx(handle, pos, out newPos, 0)) Native.ReadFile(handle, seekBuf, seekLen, out got, IntPtr.Zero);
            if (SimCylinderBytes > 0) { simHeadCyl = pos / SimCylinderBytes; simReadEnd = pos + seekLen; }
        }

        /// <summary>
        /// Vývojový režim: chování Conneru CP-344 pod Windows 7. Zápis selže, když hlavy nejsou na jeho válci, a také
        /// když přijde těsně po čtení, které skončilo nejvýš 4 sektory před koncem válce nebo 2 až 4 sektory před
        /// začátkem jeho poslední stopy (ze čtyř). Po neúspěšném zápisu se neví, kde hlavy jsou.
        /// </summary>
        bool SimWriteFails(long pos)
        {
            int sector = Math.Max(1, Disk.LogicalSector);
            bool fails = simHeadCyl != pos / SimCylinderBytes;
            if (!fails && simReadEnd >= 0)
            {
                long cylStart = (simReadEnd - 1) / SimCylinderBytes * SimCylinderBytes;
                long toEnd = (cylStart + SimCylinderBytes - simReadEnd) / sector;
                long toLastTrack = (cylStart + SimCylinderBytes / 4 * 3 - simReadEnd) / sector;
                fails = toEnd <= 4 || (toLastTrack >= 2 && toLastTrack <= 4);
            }
            if (fails) { simHeadCyl = -1; simReadEnd = -1; }
            return fails;
        }

        /// <summary>
        /// Provede jednu operaci čtení nebo zápisu. Když se při ní disk odpojí, počká na jeho návrat a operaci jednou
        /// zopakuje. Úsek, na kterém se disk odpojil, tak dostane druhou šanci a nezůstane zbytečně označený jako chybný.
        /// Vrací false, jen když test nemůže pokračovat (příčina je v FatalError, nebo test zastavil uživatel).
        /// </summary>
        bool Transfer(long pos, int n, bool write, out bool ok, out int err, out double sec)
        {
            for (int attempt = 0; ; attempt++)
            {
                if (write && seekBuf != IntPtr.Zero) ok = WriteWithSeek(pos, n, out err);
                else ok = RawTransfer(pos, n, write, out err);
                sec = op.Elapsed.TotalSeconds;
                if (SimMaxRequest > 0 && n > SimMaxRequest) { ok = false; err = 1117; }
                if ((attempt == 0 || SimDropTwice) && SimDropHere(pos, n)) { ok = false; err = 55; }

                if (ok || !IsDropout(err))
                {
                    if (attempt > 0 && ok)
                        Result.Say(L.T("Místo, na kterém se disk odpojil (", "The place where the disk was disconnected (") + Fmt.Bytes(pos) +
                                   (write ? L.T("), se po jeho návratu podařilo zapsat.", ") was written successfully after the disk returned.")
                                          : L.T("), se po jeho návratu podařilo přečíst.", ") was read successfully after the disk returned.")));
                    return true;
                }
                if (!Reconnect(pos, err)) return false;
                if (attempt > 0) return true;     // odpojil se i při opakování: úsek zůstane chybný a test jde dál
            }
        }

        /// <summary>
        /// Disk se během testu odpojil. Počká, až se vrátí, ověří, že jde o tentýž disk, a znovu ho otevře.
        /// Vrací false, když test pokračovat nemůže: disk se nevrátil, nejde ho bezpečně poznat nebo se odpojuje
        /// příliš často (důvod je pak v FatalError), anebo test mezitím zastavil uživatel.
        /// </summary>
        bool Reconnect(long pos, int err)
        {
            TestResult r = Result;
            string where = Fmt.Bytes(pos) + " (" + (100.0 * pos / Math.Max(1, r.TotalBytes)).ToString("0.0") + " %)";
            Dropout d = new Dropout();
            d.Offset = pos;
            d.Code = err;
            int count;
            lock (r.Dropouts) { r.Dropouts.Add(d); count = r.Dropouts.Count; }
            r.DropoutCount = count;
            Detach();
            if (SimOnDrop != null) SimOnDrop();

            string hint = L.T(" Disk je vadný, nebo je špatně připojený (kabel, rámeček, port).", " The disk is faulty or badly connected (cable, enclosure, port).");
            if (count > MaxDropouts)
            {
                r.FatalError = L.T("Disk se během testu odpojil už ", "The disk was disconnected ") + count + L.T("×, naposledy na pozici ", " times during the test, most recently at position ") + where +
                               L.T(". Test proto skončil.", ". The test therefore ended.") + hint;
                return false;
            }
            r.Say(L.T("Disk se odpojil na pozici ", "The disk was disconnected at position ") + where + ": " + Native.ErrorText(err) +
                  L.T(". Čekám na jeho návrat, nejdéle ", ". Waiting for it to return, at most ") + ReturnWaitSeconds + " s.");

            string before = Disk.DevicePath;
            string oldPhase = r.Phase;
            Stopwatch wait = Stopwatch.StartNew();
            try
            {
                while (!stop)
                {
                    int left = ReturnWaitSeconds - (int)wait.Elapsed.TotalSeconds;
                    if (left <= 0)
                    {
                        r.FatalError = L.T("Disk se odpojil na pozici ", "The disk was disconnected at position ") + where + L.T(" a do ", " and did not return within ") + ReturnWaitSeconds +
                                       L.T(" s se nevrátil (", " s (") + Native.ErrorText(err) + ")." + hint;
                        return false;
                    }
                    r.Phase = L.T("disk se odpojil, čekám na jeho návrat (ještě ", "the disk was disconnected, waiting for it to return (") + left + L.T(" s)…", " s left)…");
                    string fail;
                    int res = TryReattach(out fail);
                    if (res > 0)
                    {
                        d.Seconds = wait.Elapsed.TotalSeconds;
                        d.Returned = true;
                        string moved = !Disk.IsImageFile && Disk.DevicePath != before ? L.T(" (teď jako Disk ", " (now as Disk ") + Disk.Number + ")" : "";
                        r.Say(L.T("Disk se po ", "The disk returned after ") + Math.Max(1, (int)Math.Round(d.Seconds)) + L.T(" s vrátil", " s") + moved + L.T("; test pokračuje.", "; the test continues."));
                        return true;
                    }
                    if (res < 0)
                    {
                        r.FatalError = L.T("Disk se odpojil na pozici ", "The disk was disconnected at position ") + where + ". " + fail;
                        return false;
                    }
                    for (int i = 0; i < 4 && !stop; i++) Thread.Sleep(250);
                }
                return false;       // test zastavil uživatel
            }
            finally { r.Phase = oldPhase; }
        }

        /// <summary>Jeden pokus najít odpojený disk a znovu ho otevřít. 1 = povedlo se, 0 = disk tu ještě není, -1 = pokračovat nejde.</summary>
        int TryReattach(out string fail)
        {
            fail = null;
            TestResult r = Result;
            if (SimDropGone) return 0;
            DiskInfo target = Disk;
            if (Disk.IsImageFile)
            {
                if (!System.IO.File.Exists(Disk.DevicePath)) return 0;
            }
            else
            {
                // Disk se hledá podle modelu, sériového čísla a kapacity, ne podle čísla: to mu Windows mohly dát jiné.
                bool ambiguous;
                DiskInfo found = DiskIdentity.Find(Disk, out ambiguous);
                if (ambiguous)
                {
                    fail = L.T("Teď je připojeno víc disků se stejným označením, takže nejde bezpečně poznat, který z nich je ten testovaný. Test proto nepokračuje.",
                               "Several disks with the same identification are connected now, so the tested one cannot be told apart safely. The test therefore does not continue.");
                    return -1;
                }
                if (found == null) return 0;
                if (r.Kind == TestKind.Write && !DiskIdentity.HasSerial(Disk))
                {
                    fail = L.T("Disk nehlásí sériové číslo, podle kterého by ho šlo po návratu bezpečně poznat. Test zápisu proto nepokračuje.",
                               "The disk reports no serial number by which it could be recognised safely after it returns. The write test therefore does not continue.");
                    return -1;
                }
                target = found;
            }

            // Nejdřív jen pro čtení: je na disku to, co na něm bylo před odpojením?
            const uint flags = Native.FILE_FLAG_NO_BUFFERING | Native.FILE_FLAG_SEQUENTIAL_SCAN;
            SafeFileHandle h = Native.Open(target.DevicePath, Native.GENERIC_READ, flags);
            if (h.IsInvalid) { h.Dispose(); return 0; }
            int same = CheckFingerprint(h);
            if (same <= 0)
            {
                h.Dispose();
                if (same == 0) return 0;      // disk ještě neodpovídá
                fail = L.T("Po návratu na něm program nenašel data, která tam byla před odpojením, takže si nemůže být jistý, že jde o tentýž disk. Test proto nepokračuje.",
                           "After it returned, the program did not find the data that was on it before the disconnection, so it cannot be sure this is the same disk. The test therefore does not continue.");
                return -1;
            }

            if (r.Kind == TestKind.Read) handle = h;
            else
            {
                h.Dispose();
                if (!Disk.IsImageFile)
                {
                    string err;
                    target.NoLba = Disk.NoLba;      // čerstvě nalezený disk tenhle údaj ještě nemá a příprava se podle něj řídí
                    volumes = DiskPrep.PrepareForWrite(target, out err);
                    if (volumes == null)
                    {
                        fail = L.T("Po návratu se ho nepodařilo znovu připravit k zápisu: ", "After it returned, it could not be prepared for writing again: ") + err;
                        return -1;
                    }
                }
                SafeFileHandle hw = Native.Open(target.DevicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, flags);
                if (hw.IsInvalid)
                {
                    hw.Dispose();
                    if (volumes != null) { volumes.Dispose(); volumes = null; }
                    return 0;
                }
                handle = hw;
            }
            if (target != Disk) DiskIdentity.Adopt(Disk, target);
            return 1;
        }

        /// <summary>Zapamatuje si první úsek, který prošel bez chyby, aby šlo po odpojení poznat tentýž disk.</summary>
        void TakeFingerprint(long pos, int n)
        {
            fpPos = pos;
            fpLen = n;
            if (Result.Kind == TestKind.Read) fpHash = Hash(buffer, Math.Min(n, FpHashBytes));
        }

        /// <summary>
        /// Porovná zapamatovaný úsek s tím, co na něm bylo před odpojením disku: u testu čtení otisk přečtených dat,
        /// u testu zápisu přímo zapsaná data. 1 = souhlasí (nebo ještě není s čím porovnat), 0 = disk zatím nejde číst, -1 = nesouhlasí.
        /// </summary>
        int CheckFingerprint(SafeFileHandle h)
        {
            if (fpPos < 0) return 1;
            IntPtr tmp = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)fpLen, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (tmp == IntPtr.Zero) return 0;
            try
            {
                long np;
                int got;
                if (!Native.SetFilePointerEx(h, fpPos, out np, 0) || !Native.ReadFile(h, tmp, fpLen, out got, IntPtr.Zero) || got != fpLen) return 0;
                if (Result.Kind == TestKind.Read) return Hash(tmp, Math.Min(fpLen, FpHashBytes)) == fpHash ? 1 : -1;
                if (pool != IntPtr.Zero)
                {
                    // SSD: náhodná data označená adresou úseku
                    if (Marshal.ReadInt64(tmp, 0) != fpPos) return -1;
                    int head = Result.IsRetest ? 16 : 8;      // při opakování je za adresou ještě číslo pokusu, které se mění
                    ulong rest = (ulong)(fpLen - head);
                    return Native.RtlCompareMemory(Native.Add(tmp, head), Native.Add(PoolSlot(fpPos), head), (UIntPtr)rest).ToUInt64() == rest ? 1 : -1;
                }
                for (int i = 0; i + 8 <= fpLen; i += 8)
                    if (Marshal.ReadInt64(tmp, i) != 0) return -1;      // plotnový disk: zapisovaly se nuly
                return 1;
            }
            finally { Native.VirtualFree(tmp, UIntPtr.Zero, Native.MEM_RELEASE); }
        }

        static ulong Hash(IntPtr p, int n)
        {
            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            unchecked
            {
                ulong h = 14695981039346656037UL;
                for (int i = 0; i < n; i++) { h ^= b[i]; h *= 1099511628211UL; }
                return h;
            }
        }

        /// <summary>Zavře popisovač disku i odpojené svazky; po odpojení disku už k ničemu nejsou.</summary>
        void Detach()
        {
            if (handle != null)
            {
                try { handle.Dispose(); } catch (Exception) { }
                handle = null;
            }
            if (volumes != null) { volumes.Dispose(); volumes = null; }
        }

        void Mark(int first, int last, byte state)
        {
            byte[] cells = Result.Cells;
            for (int c = first; c <= last && c < cells.Length; c++)
                if (cells[c] < state) cells[c] = state;
        }

        static bool IsFatal(int code)
        {
            switch (code)
            {
                case 2:      // zařízení nenalezeno
                case 5:      // přístup odepřen
                case 6:      // neplatný popisovač
                case 19:     // ochrana proti zápisu
                case 21:     // zařízení není připraveno
                case 55:     // zařízení už není dostupné
                case 433:    // zařízení neexistuje
                case 1006:   // svazek byl změněn
                case 1167:   // zařízení není připojeno
                    return true;
                default:
                    return false;
            }
        }

        static string FatalText(int code)
        {
            switch (code)
            {
                case 5: return L.T("Windows zápis na disk nepovolily (přístup odepřen). Některý svazek na disku se nepodařilo odpojit.", "Windows did not allow writing to the disk (access denied). A volume on the disk could not be dismounted.");
                case 19: return L.T("Disk je chráněn proti zápisu.", "The disk is write-protected.");
                case 21:
                case 55:
                case 433:
                case 1167: return L.T("Disk se během testu odpojil nebo přestal odpovídat: ", "The disk was disconnected or stopped responding during the test: ") + Native.ErrorText(code);
                default: return L.T("Test nemůže pokračovat: ", "The test cannot continue: ") + Native.ErrorText(code);
            }
        }
    }
}
