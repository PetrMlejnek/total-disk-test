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

    /// <summary>Průběh a výsledek jednoho testu povrchu. Zapisuje pracovní vlákno, čte okno programu.</summary>
    internal sealed class TestResult
    {
        public readonly TestKind Kind;
        public readonly bool Quick;            // rychlý test = jen vzorky rozložené po disku
        public readonly long TotalBytes;       // velikost disku
        public readonly long WorkBytes;        // kolik bajtů test skutečně projde
        public readonly int CellCount;
        public readonly int ChunkBytes;        // velikost jedné operace čtení/zápisu
        public readonly int SampleBytes;       // rychlý test: velikost vzorku v jednom bloku mapy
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

        // Jak moc je disk poškozený – počítáno po blocích mapy, tedy tak, jak to uživatel vidí.
        public int TestedCells;                // bloky mapy, které už test celé prošel
        public int ProblemCells;               // z nich pomalé nebo chybné
        public int BadCells;                   // z nich chybné
        public long SkippedBytes;              // rychlý test čtení: zbytek vzorku přeskočený po pomalé odezvě nebo chybě
        public volatile bool GaveUp;           // rychlý test ukončil program sám, protože disk je zjevně vadný
        public volatile bool Hopeless;         // úplný test: disk je zjevně vadný, test ale běží dál (uživatel chtěl celý povrch)
        public bool HopelessLogged;            // okno už na to upozornilo v protokolu
        public Dictionary<int, long> SmartBefore, SmartAfter;   // počitadla chyb ze SMART na začátku a na konci testu (vyplňuje okno)

        /// <summary>Rychlý test se vzdá, když je vadná aspoň polovina z nejméně tolika prošlých bloků…</summary>
        public const int GiveUpMinCells = 20;
        /// <summary>…nebo když je nečitelných bloků aspoň tolik.</summary>
        public const int GiveUpBadCells = 50;

        public TestResult(TestKind kind, bool quick, long totalBytes, int cells, int sector, bool ssd)
        {
            Kind = kind;
            Ssd = ssd;
            Verify = kind == TestKind.Write && ssd;
            TotalBytes = totalBytes;
            CellCount = cells;
            Cells = new byte[cells];
            CellSpeed = new float[cells];
            for (int i = 0; i < cells; i++) CellSpeed[i] = float.NaN;
            if (sector <= 0) sector = 512;
            long cellBytes = Math.Max(sector, totalBytes / cells);
            const int MiB = 1 << 20;

            if (quick)
            {
                // Vzorek na začátku každého bloku mapy: nejvýše 4 MiB u plotnových disků, 16 MiB u SSD
                // (SSD je řádově rychlejší, takže větší vzorek test neprodlouží nad pár minut).
                long sample = Math.Min((ssd ? 16L : 4L) * MiB, cellBytes / 4 / sector * sector);
                long chunk = Math.Min(MiB, sample / 4 / sector * sector);
                if (chunk >= sector)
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

        public string KindName { get { return Kind == TestKind.Read ? "čtení" : "zápisu"; } }
        public string ScopeName { get { return Quick ? L.T("Rychlý", "Quick") : L.T("Úplný", "Full"); } }
        public bool Clean { get { return Finished && !Aborted && !GaveUp && FatalError == null && BadChunks == 0; } }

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
                if (L.Czech) return ScopeName + " test " + KindName;
                return ScopeName + (Kind == TestKind.Read ? " read test" : " write test");
            }
        }

        public string TitleLower
        {
            get { string t = Title; return char.ToLower(t[0]) + t.Substring(1); }
        }

        /// <summary>Podíl hotové práce 0–1; u zápisu s ověřením tvoří zápis první polovinu a ověření druhou.</summary>
        public double Progress
        {
            get
            {
                double w = Math.Max(1, WorkBytes);
                return Verify ? (DoneBytes + VerifyBytes) / (2 * w) : PassFraction;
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
        }

        public void Start()
        {
            Thread t = new Thread(Run);
            t.IsBackground = true;
            t.Name = "Test povrchu";
            t.Start();
        }

        public void Stop() { stop = true; }

        void Run()
        {
            TestResult r = Result;
            r.Started = DateTime.Now;
            DiskLock volumes = null;
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED);
            try
            {
                if (r.Kind == TestKind.Write && !Disk.IsImageFile)
                {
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

                buffer = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)r.ChunkBytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                if (buffer == IntPtr.Zero) { r.FatalError = L.T("Nedostatek paměti.", "Out of memory."); return; }

                if (r.Verify)
                {
                    // Nuly umí některé řadiče SSD zkomprimovat a do paměti pak skoro nic nezapíšou.
                    // Proto se na SSD zapisují náhodná data, připravená předem, aby jejich tvorba test nebrzdila.
                    r.Phase = L.T("připravuji náhodná data…", "preparing random data…");
                    pool = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)((ulong)r.ChunkBytes * PoolChunks),
                        Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                    if (pool == IntPtr.Zero) { r.FatalError = L.T("Nedostatek paměti.", "Out of memory."); return; }
                    byte[] rnd = new byte[r.ChunkBytes];
                    using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
                    {
                        for (int i = 0; i < PoolChunks; i++)
                        {
                            rng.GetBytes(rnd);
                            Marshal.Copy(rnd, 0, IntPtr.Add(pool, i * r.ChunkBytes), rnd.Length);
                        }
                    }
                }

                WarmUp();
                r.Phase = null;
                total.Start();
                window.Start();
                if (r.Quick) RunQuick(); else RunFull();

                if (r.Verify && r.FatalError == null && !Halted)
                {
                    // Druhý průchod: zapsaná data přečíst a porovnat. SSD totiž vadnou buňku často
                    // přijme bez chyby při zápisu a problém se ukáže až při čtení.
                    r.Phase = L.T("ověřuji zapsaná data zpětným čtením…", "verifying the written data by reading it back…");
                    Native.FlushFileBuffers(handle);
                    verifying = true;
                    fastFailures = 0;
                    windowBytes = 0;
                    window.Restart();
                    verifyWatch.Start();
                    if (r.Quick) RunQuick(); else RunFull();
                    verifyWatch.Stop();
                    verifying = false;
                    double vs = verifyWatch.Elapsed.TotalSeconds;
                    if (vs > 0) r.VerifySpeed = r.VerifyBytes / vs;
                }
                total.Stop();
                // Velmi krátký test (zlomek sekundy) by jinak zůstal bez průměrné rychlosti.
                double passSeconds = total.Elapsed.TotalSeconds - verifyWatch.Elapsed.TotalSeconds;
                if (r.AverageSpeed <= 0 && r.DoneBytes > 0 && passSeconds > 0) r.AverageSpeed = r.DoneBytes / passSeconds;

                if (r.Kind == TestKind.Write && r.FatalError == null)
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

        /// <summary>Jedno čtení naprázdno, aby se uspaný disk roztočil a nezkreslil měření.</summary>
        void WarmUp()
        {
            TestResult r = Result;
            r.Phase = L.T("probouzím disk…", "waking the disk…");
            int size = Math.Max(Disk.LogicalSector, 4096);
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
        /// Úklid po zápisu na SSD: uvolnit celý disk příkazem TRIM (jinak by si SSD myslelo, že je plné,
        /// a zapisovalo pomaleji) a vynulovat začátek a konec, kde Windows hledají tabulku oddílů.
        /// Provádí se i po přerušeném testu – data na disku jsou v tu chvíli stejně ztracena.
        /// </summary>
        void FinishSsd()
        {
            TestResult r = Result;
            if (!Disk.IsImageFile)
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

        void RunQuick()
        {
            TestResult r = Result;
            int cells = r.CellCount;
            int sector = Math.Max(1, Disk.LogicalSector);
            long cellBytes = r.TotalBytes / cells;
            for (int c = 0; c < cells && !Halted; c++)
            {
                long start = cellBytes * c / sector * sector;
                if (start + r.SampleBytes > r.TotalBytes)
                    start = Math.Max(0, (r.TotalBytes - r.SampleBytes) / sector * sector);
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
            }

            op.Restart();
            long newPos;
            int got = 0, err = 0;
            bool ok = Native.SetFilePointerEx(handle, pos, out newPos, 0);
            if (ok)
            {
                ok = r.Kind == TestKind.Read
                    ? Native.ReadFile(handle, buffer, n, out got, IntPtr.Zero)
                    : Native.WriteFile(handle, buffer, n, out got, IntPtr.Zero);   // plotnový disk: buffer obsahuje nuly
            }
            if (!ok) err = Marshal.GetLastWin32Error();
            else if (got != n) { ok = false; err = 38; }      // neúplný přenos
            op.Stop();
            double sec = op.Elapsed.TotalSeconds;

            if (Simulate)
            {
                uint hsh = (uint)(pos / Math.Max(1, r.ChunkBytes)) * 2654435761u;
                uint v = (hsh >> 9) % 2000;
                if (v < 3) { ok = false; err = 23; sec = 0.3; }
                else if (v < 12) sec = 0.9;
            }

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
                if (IsFatal(err))
                {
                    r.FatalError = FatalText(err);
                    Mark(firstCell, lastCell, state);
                    return false;
                }
                // Skutečně vadný sektor disk zkouší číst i několik sekund. Dlouhá řada okamžitých chyb znamená, že disk přestal odpovídat.
                if (sec < 0.05)
                {
                    if (++fastFailures >= 64)
                    {
                        r.FatalError = L.T("Disk přestal odpovídat (dlouhá řada okamžitých chyb). Poslední chyba: ", "The disk stopped responding (a long run of instant errors). Last error: ") + Native.ErrorText(err);
                        Mark(firstCell, lastCell, state);
                        return false;
                    }
                }
                else fastFailures = 0;
            }
            else
            {
                fastFailures = 0;
                if (sec * 1000.0 > SlowMs) { state = BlockState.Slow; r.SlowChunks++; }
                else state = BlockState.Ok;
                if (r.Kind == TestKind.Write && !firstWriteDone)
                {
                    firstWriteDone = true;
                    if (!Disk.IsImageFile) DiskPrep.UpdateProperties(handle);   // Windows zapomenou starou tabulku oddílů
                }
            }
            Mark(firstCell, lastCell, state);

            // Rychlost v jednotlivých blocích mapy
            if (firstCell != accCell) { accCell = firstCell; accBytes = 0; accSeconds = 0; }
            // Pomalý úsek se započte vždy, i když je ve vzorku první – jinak by blok v grafu rychlosti chyběl.
            if (countSpeed || state == BlockState.Slow) { accBytes += n; accSeconds += sec; }
            if (accSeconds > 0)
            {
                float mbps = (float)(accBytes / accSeconds / 1e6);
                for (int c = firstCell; c <= lastCell; c++) r.CellSpeed[c] = mbps;
            }

            r.DoneBytes += n;
            if (!r.Quick && !r.Hopeless)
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
                window.Restart();
            }
            double el = total.Elapsed.TotalSeconds;
            if (el > 0.2) r.AverageSpeed = r.DoneBytes / el;
            r.Elapsed = total.Elapsed;
            if (ThrottleMs > 0) Thread.Sleep(ThrottleMs);
            return true;
        }

        IntPtr PoolSlot(long pos)
        {
            int slot = (int)(pos / Result.ChunkBytes % PoolChunks);
            return IntPtr.Add(pool, slot * Result.ChunkBytes);
        }

        /// <summary>Přečte jeden dříve zapsaný úsek a porovná jej s tím, co se zapisovalo.</summary>
        bool VerifyChunk(long pos, int n, int firstCell, int lastCell)
        {
            TestResult r = Result;
            r.CurrentCell = firstCell;
            r.Position = pos;

            if (!failedWrites.Contains(pos))      // úsek, který se nepodařilo zapsat, je už započten jako chyba zápisu
            {
                op.Restart();
                long newPos;
                int got = 0, err = 0;
                bool ok = Native.SetFilePointerEx(handle, pos, out newPos, 0) &&
                          Native.ReadFile(handle, buffer, n, out got, IntPtr.Zero);
                if (!ok) err = Marshal.GetLastWin32Error();
                else if (got != n) { ok = false; err = 38; }
                op.Stop();
                double sec = op.Elapsed.TotalSeconds;

                bool same = ok;
                if (ok)
                {
                    same = Marshal.ReadInt64(buffer, 0) == pos;
                    if (same && n > 8)
                    {
                        ulong rest = (ulong)(n - 8);
                        same = Native.RtlCompareMemory(IntPtr.Add(buffer, 8), IntPtr.Add(PoolSlot(pos), 8), (UIntPtr)rest).ToUInt64() == rest;
                    }
                }
                if (Simulate && same)
                {
                    uint hsh = (uint)(pos / Math.Max(1, r.ChunkBytes)) * 2246822519u;
                    if ((hsh >> 7) % 3000 < 2) same = false;
                }

                if (!same)
                {
                    r.VerifyErrors++;
                    r.BadChunks++;
                    if (r.Errors.Count < 500)
                    {
                        TestError e = new TestError();
                        e.Offset = pos; e.Length = n; e.Code = err; e.Verify = true;
                        lock (r.Errors) r.Errors.Add(e);
                    }
                    Mark(firstCell, lastCell, BlockState.Bad);
                    if (!ok)
                    {
                        if (IsFatal(err)) { r.FatalError = FatalText(err); return false; }
                        if (sec >= 0.05) fastFailures = 0;
                        else if (++fastFailures >= 64)
                        {
                            r.FatalError = L.T("Disk přestal odpovídat (dlouhá řada okamžitých chyb). Poslední chyba: ", "The disk stopped responding (a long run of instant errors). Last error: ") + Native.ErrorText(err);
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
                window.Restart();
                r.Phase = L.T("ověřuji zapsaná data zpětným čtením – ", "verifying the written data by reading it back – ") +
                          (100.0 * r.VerifyBytes / Math.Max(1, r.WorkBytes)).ToString("0.0") + " %   ·   " + Fmt.Speed(r.CurrentSpeed) +
                          L.T("   ·   chybné bloky: ", "   ·   bad blocks: ") + r.BadChunks;
            }
            r.Elapsed = total.Elapsed;
            if (ThrottleMs > 0) Thread.Sleep(ThrottleMs);
            return true;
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
