using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    internal enum Health { Unknown = 0, Good = 1, Caution = 2, Bad = 3 }

    internal sealed class SmartAttr
    {
        public int Id = -1;               // -1 = údaj bez čísla (NVMe)
        public string Name = "";
        public int Value = -1, Worst = -1, Threshold = -1;
        public ulong Raw;
        /// <summary>Počet chyb, který atribut udává: zpravidla spodních 32 bitů naměřeného údaje (viz ParseAta).</summary>
        public long Count;
        public string RawText = "";
        public Health Status = Health.Good;
        /// <summary>Vysvětlení běžnou řečí: co údaj znamená a kdy je důvod se znepokojit. Ukazuje se u řádku tabulky.</summary>
        public string Help = "";
    }

    /// <summary>
    /// Vysvětlení údajů SMART pro člověka, který je vidí poprvé. Jiné programy ukážou jen název a číslo,
    /// a nejčastější otázka pak zní „co to znamená a mám se bát?“.
    /// </summary>
    internal static class SmartHelp
    {
        public static string Realloc() { return L.T("Místa, která disk už nedokázal používat a nahradil je rezervními. Zdravý disk má 0. Když číslo roste, disk dosluhuje: zálohujte data a počítejte s výměnou.", "Places the disk could no longer use and has replaced with spare ones. A healthy disk has 0. A number that keeps growing means the disk is wearing out: back up your data and plan a replacement."); }
        public static string Pending() { return L.T("Místa, která se disku nepodařilo přečíst a která si poznamenal. Příští zápis je buď opraví, nebo nahradí rezervními. Cokoli nad 0 znamená, že část dat může být nečitelná; úplný test zápisu ukáže, jestli se místa vzpamatují.", "Places the disk could not read and has set aside. The next write to them either repairs them or replaces them with spare ones. Anything above 0 means that some data may be unreadable; a full write test shows whether the places recover."); }
        public static string OfflineBad() { return L.T("Nečitelná místa, která disk našel při vlastní kontrole na pozadí. Mohou znamenat ztracená data; úplný test zápisu ukáže, jestli se vzpamatují.", "Unreadable places the disk found during its own background check. They may mean lost data; a full write test shows whether they recover."); }
        public static string Uncorrectable() { return L.T("Kolikrát se disku nepodařilo data přečíst nebo zapsat ani s vlastní opravou chyb. Počítadlo se nikdy nesnižuje, takže malé číslo může být léta staré. Když roste, je to špatné znamení.", "How many times the disk failed to read or write data even with its own error correction. The counter never goes back down, so a small number may be years old. A number that grows is a bad sign."); }
        public static string Crc() { return L.T("Chyby na cestě mezi diskem a počítačem, ne na disku samotném. Obvyklou příčinou je špatný nebo uvolněný kabel, rámeček či port. Počítadlo se nikdy nenuluje; pokud dál roste, vyměňte kabel.", "Errors on the way between the disk and the computer, not on the disk itself. The usual cause is a poor or loose cable, enclosure or port. The counter never resets; if it keeps growing, replace the cable."); }
        public static string MakerFigure() { return L.T("Tenhle údaj počítá každý výrobce po svém a velké naměřené číslo bývá normální, například u disků Seagate. Tady rozhodují jen sloupce Hodnota a Práh.", "Every maker counts this figure in its own way and a large raw number is often normal, on Seagate disks for example. Only the Value and Threshold columns matter here."); }
        public static string Unknown() { return L.T("Výrobce nezveřejňuje, co tohle číslo znamená. Tady rozhodují jen sloupce Hodnota a Práh.", "The maker does not publish what this number means. Only the Value and Threshold columns matter here."); }
        public static string Hours() { return L.T("Jak dlouho byl disk za celý život zapnutý. Vypovídá o stáří disku, ne o jeho zdraví.", "How long the disk has been switched on in its whole life. It tells you how old the disk is, not how healthy."); }
        public static string Cycles() { return L.T("Kolikrát byl disk zapnut nebo roztočen.", "How many times the disk has been switched on or started spinning."); }
        public static string SpinRetry() { return L.T("Kolikrát disk potřeboval víc pokusů, aby roztočil plotny. Cokoli nad 0 ukazuje na opotřebený motor nebo slabý zdroj.", "How many times the disk needed more than one attempt to get its platters up to speed. Anything above 0 points to a worn motor or a weak power supply."); }
        public static string Parking() { return L.T("Kolikrát disk zaparkoval hlavy. Disky jsou stavěné na statisíce takových cyklů, takže vysoké číslo samo o sobě není závada.", "How many times the heads have parked. Disks are built for hundreds of thousands of such cycles, so a high number alone is not a fault."); }
        public static string PowerLoss() { return L.T("Kolikrát disk přišel o napájení bez řádného vypnutí. Není to závada disku, ale data, která se v tu chvíli zapisovala, se mohou ztratit.", "How many times the disk lost power without being shut down properly. It is not a fault of the disk, but data being written at that moment can be lost."); }
        public static string Temperature() { return L.T("Současná teplota disku. Dlouhodobé teplo zkracuje životnost disku; pomáhá dobré proudění vzduchu kolem něj.", "The temperature of the disk now. Long-term heat shortens a disk's life; good airflow around the disk helps."); }
        public static string Life() { return L.T("Kolik z životnosti, na kterou je SSD navržené co do zápisů, je spotřebováno nebo zbývá. SSD obvykle funguje i potom, ale mělo by se vyměnit.", "How much of the life in writes that the SSD was designed for is used up or left. An SSD usually keeps working past the end of it, but then it should be replaced."); }
        public static string Cells() { return L.T("Paměťové buňky, které selhaly, nebo rezervní, které je zastupují. Pár selhání za léta je normální. Rychle rostoucí číslo nebo docházející rezerva znamená, že SSD dosluhuje.", "Memory cells that have failed, or the spare ones that stand in for them. A few failures over the years are normal. A number that grows quickly, or a reserve that is running out, means the SSD is wearing out."); }
        public static string Totals() { return L.T("Kolik toho disk za celý život přečetl nebo zapsal. Je to míra používání, ne zdraví.", "How much the disk has read or written in its whole life. It is a measure of use, not of health."); }
        public static string Timeout() { return L.T("Příkazy, které disk nestihl dokončit včas. Příčinou bývá kabel nebo napájení; spolu s dalšími chybami ukazuje na disk samotný.", "Commands the disk did not finish in time. The cause is often a cable or the power supply; together with other errors it points to the disk itself."); }
        public static string EndToEnd() { return L.T("Data, která se poškodila uvnitř disku cestou na plotny nebo z nich. Cokoli nad 0 je vážná závada disku.", "Data that got damaged inside the disk on its way to or from the platters. Anything above 0 is a serious fault of the disk."); }
        public static string Shocks() { return L.T("Otřesy nebo pády, které disk zaznamenal za chodu.", "Shocks or falls the disk registered while it was running."); }
        public static string CriticalWarning() { return L.T("Varování, která SSD hlásí samo o sobě: málo rezervy, přehřátí, snížená spolehlivost, režim jen pro čtení nebo selhání zálohy paměti. Každé varování je důvod hned zálohovat.", "Warnings the SSD raises about itself: little spare capacity, overheating, lost reliability, read-only mode or a failed backup of its memory. Any warning is a reason to back up at once."); }
        public static string ErrorLog() { return L.T("Kolik záznamů má SSD v protokolu chyb. Řada z nich je neškodná, například příkaz, který SSD nepodporuje, takže číslo samo říká málo.", "How many entries the SSD has in its error log. Many of them are harmless, such as a command the SSD does not support, so the number alone says little."); }

        /// <summary>Vysvětlení atributu SATA disku podle jeho čísla. U SSD mají některá čísla jiný význam.</summary>
        public static string Ata(int id, bool ssd, bool named)
        {
            if (ssd)
                switch (id)
                {
                    case 0x05: case 0xAA: case 0xAB: case 0xAC: case 0xB3: case 0xB4: case 0xB5: case 0xB6: case 0xB7: return Cells();
                    case 0xC0: case 0xAE: case 0xEB: return PowerLoss();
                    case 0xCA: case 0xE6: case 0xE7: case 0xE8: case 0xE9: case 0xAD: case 0xB1: return Life();
                    case 0xC3: case 0xCE: return MakerFigure();
                    case 0xF6: case 0xF7: case 0xF8: return Totals();
                }
            switch (id)
            {
                case 0x05: case 0xC4: return Realloc();
                case 0xC5: return Pending();
                case 0xC6: return OfflineBad();
                case 0xBB: return Uncorrectable();
                case 0xC7: return Crc();
                case 0x09: case 0xDE: case 0xF0: return Hours();
                case 0x04: case 0x0C: return Cycles();
                case 0x0A: case 0x0B: return SpinRetry();
                case 0xC1: return Parking();
                case 0xC0: case 0xAE: return PowerLoss();
                case 0xC2: case 0xBE: return Temperature();
                case 0xF1: case 0xF2: return Totals();
                case 0xBC: return Timeout();
                case 0xB8: return EndToEnd();
                case 0xBF: case 0xFE: return Shocks();
                case 0xAA: case 0xAB: case 0xAC: case 0xB3: case 0xB4: case 0xB5: case 0xB6: return Cells();
                case 0xAD: case 0xB1: case 0xE7: case 0xE8: case 0xE9: return Life();
            }
            return named ? MakerFigure() : Unknown();
        }
    }

    internal sealed class SmartData
    {
        public bool Available;
        public string Source = "";
        public string Error;
        public List<SmartAttr> Attrs = new List<SmartAttr>();
        public int Temperature = int.MinValue;
        public long PowerOnHours = -1;
        public long PowerCycles = -1;
        public int LifePercent = -1;          // zbývající životnost SSD v %, -1 = neznámá
        public string LifeSource = "";        // odkud údaj o životnosti pochází
        public double BytesWritten = -1;      // celkem zapsáno hostitelem v bajtech, -1 = neznámé
        public long MediaErrors = -1;         // NVMe: chyby integrity dat, -1 = neznámé
        public Health Health = Health.Unknown;
        public SelfTestInfo SelfTest;         // vlastní test disku; null = nezjišťoval se
        public List<string> Notes = new List<string>();
        public List<string> Details = new List<string>();   // delší vysvětlení k poznámkám (bublina u dlaždice, zpráva)

        public bool HasTemperature { get { return Temperature != int.MinValue; } }

        public SmartAttr Find(int id)
        {
            foreach (SmartAttr a in Attrs) if (a.Id == id) return a;
            return null;
        }

        public static string HealthText(Health h)
        {
            switch (h)
            {
                case Health.Good: return L.T("Dobrý", "Good");
                case Health.Caution: return L.T("Pozor", "Caution");
                case Health.Bad: return L.T("Špatný", "Bad");
                default: return L.T("Neznámý", "Unknown");
            }
        }
    }

    /// <summary>Čte SMART data disku: ATA (SATA), ATA přes USB můstek (SAT) a NVMe.</summary>
    internal sealed class SmartReader
    {
        const int M_NONE = -1, M_UNKNOWN = 0, M_ATA = 1, M_RCV = 2, M_SAT16 = 3, M_SAT12 = 4, M_NVME = 5;

        readonly DiskInfo disk;
        int method = M_UNKNOWN;
        bool identifyDone;
        int identifyTries;
        byte[] thresholds;              // prahy výrobce, čtou se jen jednou
        bool provenNoSmart;             // disk sám odpověděl (IDENTIFY DEVICE), takže je jasné, proč SMART nedává
        int probeFailures;
        readonly System.Diagnostics.Stopwatch retryWatch = new System.Diagnostics.Stopwatch();
        const int RetrySeconds = 60, MaxRetries = 5;
        string noSmart;                 // proč disk údaje SMART nedává; zjišťuje se jednou

        public SmartReader(DiskInfo d) { disk = d; }

        /// <summary>Zjišťovat i stav vlastního testu disku. Přehled stavu ostatních disků ho nepotřebuje.</summary>
        public bool WithSelfTest = true;

        readonly object gate = new object();    // čtení údajů a příkazy vlastního testu se na disku nesmějí potkat
        byte[] selfLog;                 // protokol vlastních testů disku ATA
        byte[] selfLogExt;              // rozšířený protokol 07h; čte se, jen když běžný nic neříká
        bool selfExtTried;              // rozšířený protokol se zkoušel přečíst
        bool gpl;                       // disk umí číst protokoly příkazem READ LOG EXT
        /// <summary>Vývojová zkouška: výsledky testů se berou jen z rozšířeného protokolu.</summary>
        public static bool ForceExtLog;
        int selfLogFor = -1;            // pro jaký stavový bajt je přečtený
        int selfLogAgain;               // kolikrát ho po změně stavu ještě přečíst znovu
        int selfRanKind;                // druh testu spuštěného odsud (1 krátký, 2 rozšířený)
        bool selfThrottled;             // Windows příkaz nepustily: příliš brzy po minulém testu
        string selfDetail;              // technický důvod odmítnutí posledního příkazu (do protokolu)
        bool? nvmeSelf;                 // umí disk NVMe vlastní test (Identify Controller, OACS bit 4)
        int nvmeIdTries;
        int nvmeExtMinutes;

        static readonly Dictionary<int, string> Names = new Dictionary<int, string>
        {
            { 0x01, "Chybovost čtení (Raw Read Error Rate)" },
            { 0x02, "Propustnost (Throughput Performance)" },
            { 0x03, "Doba roztočení ploten (Spin-Up Time)" },
            { 0x04, "Počet roztočení a zastavení (Start/Stop Count)" },
            { 0x05, "Přemapované sektory (Reallocated Sectors Count)" },
            { 0x07, "Chybovost vystavení hlav (Seek Error Rate)" },
            { 0x08, "Výkon vystavení hlav (Seek Time Performance)" },
            { 0x09, "Hodiny provozu (Power-On Hours)" },
            { 0x0A, "Opakované pokusy o roztočení (Spin Retry Count)" },
            { 0x0B, "Opakované kalibrace (Calibration Retry Count)" },
            { 0x0C, "Počet zapnutí (Power Cycle Count)" },
            { 0x16, "Hladina helia (Helium Level)" },
            { 0xAA, "Dostupné rezervní bloky (Available Reserved Space)" },
            { 0xAB, "Selhání programování (Program Fail Count)" },
            { 0xAC, "Selhání mazání (Erase Fail Count)" },
            { 0xAD, "Opotřebení buněk (Wear Leveling Count)" },
            { 0xAE, "Neočekávané výpadky napájení (Unexpected Power Loss)" },
            { 0xB1, "Opotřebení buněk (Wear Leveling Count)" },
            { 0xB3, "Využité rezervní bloky (Used Reserved Block Count)" },
            { 0xB4, "Nevyužité rezervní bloky (Unused Reserved Block Count)" },
            { 0xB5, "Selhání programování (Program Fail Count)" },
            { 0xB6, "Selhání mazání (Erase Fail Count)" },
            { 0xB7, "Chyby rozhraní SATA / vadné bloky za běhu (Runtime Bad Block)" },
            { 0xB8, "Chyby přenosu end-to-end (End-to-End Error)" },
            { 0xBB, "Hlášené neopravitelné chyby (Reported Uncorrectable Errors)" },
            { 0xBC, "Vypršení časového limitu příkazů (Command Timeout)" },
            { 0xBD, "Zápisy s hlavou příliš vysoko (High Fly Writes)" },
            { 0xBE, "Teplota proudícího vzduchu (Airflow Temperature)" },
            { 0xBF, "Chyby způsobené otřesy (G-Sense Error Rate)" },
            { 0xC0, "Nouzová zaparkování hlav (Power-Off Retract Count)" },
            { 0xC1, "Počet zaparkování hlav (Load/Unload Cycle Count)" },
            { 0xC2, "Teplota (Temperature)" },
            { 0xC3, "Chyby opravené ECC (Hardware ECC Recovered)" },
            { 0xC4, "Události přemapování (Reallocation Event Count)" },
            { 0xC5, "Sektory čekající na přemapování (Current Pending Sector Count)" },
            { 0xC6, "Neopravitelné sektory (Offline Uncorrectable)" },
            { 0xC7, "Chyby CRC při přenosu – kabel (UltraDMA CRC Error Count)" },
            { 0xC8, "Chybovost zápisu (Write Error Rate)" },
            { 0xC9, "Chybovost čtení – opravitelné (Soft Read Error Rate)" },
            { 0xCA, "Chyby adresních značek (Data Address Mark Errors)" },
            { 0xDC, "Posun ploten (Disk Shift)" },
            { 0xDE, "Hodiny s naloženými hlavami (Loaded Hours)" },
            { 0xDF, "Opakované pokusy o naložení hlav (Load/Unload Retry Count)" },
            { 0xE0, "Tření při nakládání hlav (Load Friction)" },
            { 0xE2, "Doba naložení hlav (Load-in Time)" },
            { 0xE7, "Zbývající životnost SSD (SSD Life Left)" },
            { 0xE8, "Zbývající výdrž (Endurance Remaining)" },
            { 0xE9, "Opotřebení média (Media Wearout Indicator)" },
            { 0xF0, "Hodiny s hlavami nad plotnami (Head Flying Hours)" },
            { 0xF1, "Celkem zapsáno (Total LBAs Written)" },
            { 0xF2, "Celkem přečteno (Total LBAs Read)" },
            { 0xFE, "Ochrana při volném pádu (Free Fall Protection)" }
        };

        // U SSD mají některá čísla atributů jiný význam než u plotnových disků.
        static readonly Dictionary<int, string> SsdNames = new Dictionary<int, string>
        {
            { 0x05, "Přemapované bloky (Reallocated Block Count)" },
            { 0xB7, "Vadné bloky za běhu / snížení rychlosti SATA (Runtime Bad Block)" },
            { 0xBB, "Neopravitelné chyby (Uncorrectable Error Count)" },
            { 0xC0, "Nekorektní vypnutí (Unsafe Shutdown Count)" },
            { 0xC3, "Chybovost ECC (ECC Error Rate)" },
            { 0xC5, "Bloky čekající na přemapování (Current Pending Count)" },
            { 0xCA, "Zbývající životnost (Percent Lifetime Remaining)" },
            { 0xCE, "Chybovost zápisu (Write Error Rate)" },
            { 0xD2, "Úspěšná zotavení RAIN (RAIN Recovery Count)" },
            { 0xE2, "Atribut výrobce (Vendor Specific)" },
            { 0xE6, "Opotřebení média (Media Wearout Indicator)" },
            { 0xE9, "Opotřebení média nebo zápisy do paměti NAND – podle výrobce (Media Wearout / NAND Writes)" },
            { 0xEB, "Zotavení po výpadku napájení (POR Recovery Count)" },
            { 0xF1, "Celkem zapsáno (Total Host Writes)" },
            { 0xF2, "Celkem přečteno (Total Host Reads)" },
            { 0xF6, "Celkem zapsáno sektorů (Total Host Sector Writes)" },
            { 0xF7, "Stránky zapsané počítačem (Host Program Page Count)" },
            { 0xF8, "Stránky zapsané údržbou disku (FTL Program Page Count)" }
        };

        public SmartData Read()
        {
            SmartData sd = new SmartData();
            if (disk.IsImageFile)
            {
                sd.Error = L.T("Soubor nemá SMART data.", "A file has no SMART data.");
                return sd;
            }
            try { lock (gate) ReadCore(sd); }
            catch (Exception ex) { sd.Available = false; sd.Error = ex.Message; }
            disk.SmartProbed = true;
            // Flash disk nebo karta: až po prvním pokusu je jisté, že o sobě zařízení nic neřeklo (viz DiskInfo.IsFlash).
            if (!sd.Available && disk.KnownFlash) sd.Error = FlashNoSmart();
            if (!sd.HasTemperature) TryGenericTemperature(sd);
            return sd;
        }

        void ReadCore(SmartData sd)
        {
            if (disk.IsNvme || method == M_NVME)
            {
                if (ReadNvme(sd)) { method = M_NVME; return; }
                if (disk.IsNvme) { sd.Error = L.T("Disk NVMe neposkytl údaje o stavu.", "The NVMe disk did not provide health data."); return; }
            }
            // Když čtení selhalo, aniž disk sám řekl, že SMART nemá, zkusí se to po minutě znovu (nejvýš pětkrát):
            // uspaný disk v rámečku se nemusel stihnout roztočit a můstek USB občas napoprvé neodpoví.
            if (method == M_NONE && retryWatch.IsRunning && retryWatch.Elapsed.TotalSeconds >= RetrySeconds)
            {
                retryWatch.Reset();
                method = M_UNKNOWN;
            }
            if (method == M_NONE)
            {
                sd.Error = noSmart ?? NoSmartText(disk.BusType, null);
                return;
            }

            using (SafeFileHandle h = Native.Open(disk.DevicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, 0))
            {
                if (h.IsInvalid)
                {
                    int err = Marshal.GetLastWin32Error();
                    sd.Error = err == 5 ? L.T("Čtení SMART vyžaduje spuštění jako správce.", "Reading SMART requires running as administrator.") : Native.ErrorText(err);
                    return;
                }

                int[] order;
                if (method > 0) order = new int[] { method };
                else if (disk.BusType == 7) order = new int[] { M_SAT16, M_SAT12, M_ATA };
                else order = new int[] { M_ATA, M_RCV, M_SAT16, M_SAT12 };

                // Disk na portu IDE, který neumí adresování LBA, vznikl dřív než SMART (Conner CP-344 z roku 1989,
                // Maxtor 7080AT z roku 1991). Příkaz SMART je pro něj neznámý a takhle starý disk po neznámém příkazu
                // nemusí odpovědět vůbec, proto ho nedostane. IDENTIFY DEVICE znají i tyto disky.
                if (method == M_UNKNOWN && (disk.BusType == 3 || disk.BusType == 11))
                {
                    byte[] id = AtaIn(h, M_ATA, 0x00, 0x00, 0x00, 0xEC);
                    if (PredatesSmart(id))
                    {
                        disk.NoLba = true;      // test povrchu takovému disku neposílá velké požadavky
                        IdentifyGeometry(id, disk);
                        noSmart = NoSmartText(disk.BusType, id);
                        method = M_NONE;
                        sd.Error = noSmart;
                        return;
                    }
                }

                foreach (int m in order)
                {
                    byte[] data = AtaIn(h, m, 0xD0, 0x4F, 0xC2, 0xB0);
                    if (data == null || !LooksLikeSmart(data)) continue;
                    // Prahy výrobce se nemění, stačí je přečíst jednou. Disk tak při průběžném sledování dostává o příkaz méně.
                    if (thresholds == null) thresholds = AtaIn(h, m, 0xD1, 0x4F, 0xC2, 0xB0);
                    byte[] thr = thresholds;
                    method = m;
                    if (!identifyDone)
                    {
                        // Můstek USB občas na IDENTIFY napoprvé neodpoví. Bez odpovědi by se disk nepoznal jako SSD
                        // a zůstal by mu název můstku, proto se to zkusí až třikrát.
                        byte[] id = AtaIn(h, m, 0x00, 0x00, 0x00, 0xEC);
                        if (id != null) { identifyDone = true; ParseIdentify(id); }
                        else if (++identifyTries >= 3) identifyDone = true;
                    }
                    ParseAta(sd, data, thr);
                    if (WithSelfTest) sd.SelfTest = AtaSelfTest(h, m, data);
                    sd.Source = MethodName(m);
                    return;
                }

                // Žádný způsob čtení neuspěl. Odpověď IDENTIFY DEVICE řekne proč: disky starší než SMART tu funkci vůbec nemají.
                if (method == M_UNKNOWN)
                {
                    byte[] id = null;
                    foreach (int m in order)
                    {
                        id = AtaIn(h, m, 0x00, 0x00, 0x00, 0xEC);
                        if (id != null && AtaString(id, 54, 40).Length > 0) break;
                        id = null;
                    }
                    noSmart = NoSmartText(disk.BusType, id);
                    provenNoSmart = id != null;
                }
            }

            if (method > 0)
            {
                sd.Error = L.T("SMART data se teď nepodařilo načíst.", "SMART data could not be read right now.");   // přechodná chyba, zkusí se znovu
                return;
            }
            if (ReadNvme(sd)) { method = M_NVME; return; }
            method = M_NONE;
            // provenNoSmart: disk na IDENTIFY odpověděl a je tedy jasné, proč údaje nedává. Flash disk se znovu nezkouší.
            if (!provenNoSmart && !disk.RemovableMedia && probeFailures++ < MaxRetries) { retryWatch.Reset(); retryWatch.Start(); }
            sd.Error = noSmart ?? NoSmartText(disk.BusType, null);
        }

        /// <summary>Co říká odpověď IDENTIFY DEVICE o funkci SMART: 0 = disk ji nemá, 1 = má ji vypnutou, 2 = má ji zapnutou.</summary>
        internal static int SmartSupportFromIdentify(byte[] id)
        {
            if (id == null || id.Length < 176) return 0;
            int w82 = id[164] | (id[165] << 8), w83 = id[166] | (id[167] << 8);
            int w85 = id[170] | (id[171] << 8), w87 = id[174] | (id[175] << 8);
            // Disky z doby před SMART (například Maxtor 7080AT z roku 1991) mají tato slova prázdná.
            if ((w83 & 0xC000) != 0x4000 || (w82 & 0x01) == 0) return 0;
            if ((w87 & 0xC000) == 0x4000 && (w85 & 0x01) == 0) return 1;
            return 2;
        }

        /// <summary>
        /// Disk, který podle odpovědi IDENTIFY DEVICE neumí adresování LBA (slovo 49, bit 9) a nehlásí SMART, vznikl dřív
        /// než SMART. Každý disk se SMART adresování LBA umí, takže se tím o údaje žádný nepřipraví.
        /// </summary>
        internal static bool PredatesSmart(byte[] id)
        {
            if (id == null || id.Length < 176 || AtaString(id, 54, 40).Length == 0) return false;
            int w49 = id[98] | (id[99] << 8);
            return (w49 & 0x0200) == 0 && SmartSupportFromIdentify(id) == 0;
        }

        /// <summary>
        /// Geometrie disku podle jeho odpovědi IDENTIFY DEVICE (slova 1, 3 a 6, případně platná slova 54 až 56). Bere se
        /// jen tehdy, když dává velikost disku, kterou hlásí Windows: u disku bez LBA podle ní Windows disk adresují.
        /// </summary>
        internal static void IdentifyGeometry(byte[] id, DiskInfo d)
        {
            if (id == null || id.Length < 120 || d == null || d.Size <= 0) return;
            int sector = Math.Max(1, d.LogicalSector);
            int[] first = { 1, 54 }, heads = { 3, 55 }, sectors = { 6, 56 };
            for (int k = 0; k < 2; k++)
            {
                if (k == 1 && ((id[106] | (id[107] << 8)) & 1) == 0) break;      // slovo 53, bit 0: slova 54 až 56 platí
                long c = id[2 * first[k]] | (id[2 * first[k] + 1] << 8);
                int hd = id[2 * heads[k]] | (id[2 * heads[k] + 1] << 8), sp = id[2 * sectors[k]] | (id[2 * sectors[k] + 1] << 8);
                if (c <= 0 || hd <= 0 || hd > 16 || sp <= 0 || sp > 255) continue;
                long total = c * hd * sp * sector;
                if (Math.Abs(total - d.Size) * 50 > d.Size) continue;             // liší se o víc než 2 %: tahle geometrie disk nepopisuje
                d.IdCylinders = c; d.IdHeads = hd; d.IdSectors = sp;
                return;
            }
        }

        /// <summary>Vysvětlení, proč disk údaje SMART nedává. id = odpověď IDENTIFY DEVICE, nebo null, když ji disk nedal.</summary>
        internal static string NoSmartText(int busType, byte[] id)
        {
            if (id != null)
            {
                int s = SmartSupportFromIdentify(id);
                if (s == 0) return L.T("Disk funkci SMART nemá. Jeho stav ukáže jen test povrchu.", "The disk has no SMART function. Only a surface test can show its condition.");
                if (s == 1) return L.T("Disk má funkci SMART vypnutou. Zapíná se obvykle v nastavení BIOSu.", "SMART is switched off on this disk. It is usually switched on in the BIOS setup.");
            }
            switch (busType)
            {
                case 7: return L.T("Disk nebo jeho USB adaptér neumožňuje čtení SMART.", "The disk or its USB adapter does not allow reading SMART.");
                case 8: return L.T("Disk je připojen přes řadič RAID (například Intel RST) a jeho ovladač údaje SMART programu nepředává. Stav disku ukáže nástroj výrobce řadiče.",
                                   "The disk is connected through a RAID controller (for example Intel RST) and its driver does not pass SMART data on to the program. The controller maker's tool shows the disk's condition.");
                case 10: return L.T("Disky SAS mají vlastní obdobu SMART, kterou tento program nečte.", "SAS disks have their own counterpart of SMART, which this program does not read.");
                case 12: case 13: return FlashNoSmart();
                case 14: case 15: case 16: return L.T("Virtuální disk údaje SMART nemá.", "A virtual disk has no SMART data.");
            }
            return L.T("Disk údaje SMART neposkytuje.", "The disk does not provide SMART data.");
        }

        internal static string FlashNoSmart()
        {
            return L.T("Flash disky a paměťové karty údaje SMART neposkytují. Jejich stav ukáže jen test povrchu.",
                       "Flash drives and memory cards do not provide SMART data. Only a surface test can show their condition.");
        }

        static string MethodName(int m)
        {
            switch (m)
            {
                case M_ATA: return "ATA";
                case M_RCV: return L.T("ATA (starší rozhraní)", "ATA (legacy interface)");
                case M_SAT16: return L.T("ATA přes USB (SAT 16)", "ATA over USB (SAT 16)");
                case M_SAT12: return L.T("ATA přes USB (SAT 12)", "ATA over USB (SAT 12)");
                case M_NVME: return "NVMe";
                default: return "";
            }
        }

        static bool LooksLikeSmart(byte[] d)
        {
            int n = 0;
            for (int i = 0; i < 30; i++) if (d[2 + i * 12] != 0) n++;
            return n >= 1;
        }

        /// <summary>Pošle disku příkaz ATA, který vrací 512 bajtů dat.</summary>
        byte[] AtaIn(SafeFileHandle h, int m, byte feature, byte lbaMid, byte lbaHigh, byte command, byte lbaLow = 1)
        {
            int ret;
            byte[] data = new byte[512];
            if (m == M_ATA)
            {
                // ATA_PASS_THROUGH_EX + data. Struktura obsahuje ukazatel (DataBufferOffset), takže ve 32bitovém procesu
                // je o 8 bajtů kratší a registry příkazu leží jinde. Platí to i pro 32bitový proces na 64bitových Windows.
                bool wide = IntPtr.Size == 8;
                int HDR = wide ? 48 : 40, tf = wide ? 40 : 32;   // délka hlavičky, začátek registrů příkazu (CurrentTaskFile)
                byte[] b = new byte[HDR + 512];
                Native.Put16(b, 0, HDR);
                Native.Put16(b, 2, 0x01 | 0x02);          // DRDY_REQUIRED | DATA_IN
                Native.Put32(b, 8, 512);
                Native.Put32(b, 12, 5);                   // časový limit v sekundách
                if (wide) Native.Put64(b, 24, (ulong)HDR); else Native.Put32(b, 20, (uint)HDR);
                b[tf] = feature; b[tf + 1] = 1; b[tf + 2] = lbaLow; b[tf + 3] = lbaMid; b[tf + 4] = lbaHigh; b[tf + 5] = 0xA0; b[tf + 6] = command;
                if (!Native.Ioctl(h, Native.IOCTL_ATA_PASS_THROUGH, b, b, out ret)) return null;
                if ((b[tf + 6] & 0x01) != 0) return null; // disk ohlásil chybu
                Buffer.BlockCopy(b, HDR, data, 0, 512);
                return data;
            }
            if (m == M_RCV)
            {
                byte[] inb = new byte[32];
                Native.Put32(inb, 0, 512);
                inb[4] = feature; inb[5] = 1; inb[6] = lbaLow; inb[7] = lbaMid; inb[8] = lbaHigh; inb[9] = 0xA0; inb[10] = command;
                inb[12] = (byte)disk.Number;
                byte[] outb = new byte[16 + 512];
                if (!Native.Ioctl(h, Native.SMART_RCV_DRIVE_DATA, inb, outb, out ret)) return null;
                if (outb[4] != 0) return null;
                Buffer.BlockCopy(outb, 16, data, 0, 512);
                return data;
            }
            if (m == M_SAT16 || m == M_SAT12)
            {
                // SCSI_PASS_THROUGH + sense + data. I tato struktura obsahuje ukazatel, ve 32bitovém procesu má 44 bajtů
                // místo 56 a příkaz (CDB) začíná na bajtu 28 místo 36.
                bool wide = IntPtr.Size == 8;
                int SPT = wide ? 56 : 44;
                const int SENSE = 32;
                byte[] b = new byte[SPT + SENSE + 512];
                Native.Put16(b, 0, SPT);
                b[6] = (byte)(m == M_SAT16 ? 16 : 12);
                b[7] = SENSE;
                b[8] = 1;                                  // data ze zařízení
                Native.Put32(b, 12, 512);
                Native.Put32(b, 16, 5);
                if (wide) { Native.Put64(b, 24, (ulong)(SPT + SENSE)); Native.Put32(b, 32, (uint)SPT); }
                else { Native.Put32(b, 20, (uint)(SPT + SENSE)); Native.Put32(b, 24, (uint)SPT); }
                int c = wide ? 36 : 28;
                if (m == M_SAT16)
                {
                    b[c] = 0x85; b[c + 1] = 0x08; b[c + 2] = 0x0E;
                    b[c + 4] = feature; b[c + 6] = 1; b[c + 8] = lbaLow; b[c + 10] = lbaMid; b[c + 12] = lbaHigh;
                    b[c + 13] = 0xA0; b[c + 14] = command;
                }
                else
                {
                    b[c] = 0xA1; b[c + 1] = 0x08; b[c + 2] = 0x0E;
                    b[c + 3] = feature; b[c + 4] = 1; b[c + 5] = lbaLow; b[c + 6] = lbaMid; b[c + 7] = lbaHigh;
                    b[c + 8] = 0xA0; b[c + 9] = command;
                }
                if (!Native.Ioctl(h, Native.IOCTL_SCSI_PASS_THROUGH, b, b, out ret)) return null;
                if (b[2] != 0) return null;                // SCSI status
                Buffer.BlockCopy(b, SPT + SENSE, data, 0, 512);
                return data;
            }
            return null;
        }

        void ParseIdentify(byte[] id)
        {
            IdentifyGeometry(id, disk);
            // Slova 84 a 87, bit 5: disk umí protokoly čtené příkazem READ LOG EXT. Slovo platí, když má bit 14 a nemá bit 15.
            int w84 = id[168] | (id[169] << 8), w87 = id[174] | (id[175] << 8);
            gpl = ((w84 & 0xC020) == 0x4020) || ((w87 & 0xC020) == 0x4020);
            int rate = id[434] | (id[435] << 8);           // slovo 217: jmenovité otáčky
            if (rate == 1) disk.Rotational = false;
            else if (rate >= 0x0401 && rate <= 0xFFFE) { disk.Rotational = true; disk.RotationRate = rate; }

            // Údaje přímo z disku jsou spolehlivější než to, co hlásí USB rámeček (ten často vrací své vlastní sériové číslo).
            string model = AtaString(id, 54, 40);
            if (model.Length == 0) return;
            disk.Model = model;
            string serial = AtaString(id, 20, 20);
            if (serial.Length > 0) disk.Serial = serial;
            string firmware = AtaString(id, 46, 8);
            if (firmware.Length > 0) disk.Firmware = firmware;
            disk.AtaIdentified = true;
            disk.WriteCache = WriteCacheFromIdentify(id);
        }

        /// <summary>Z odpovědi IDENTIFY DEVICE: má disk zapnutou vyrovnávací paměť zápisu? null = disk ji nemá nebo údaj není platný.</summary>
        internal static bool? WriteCacheFromIdentify(byte[] id)
        {
            if (id == null || id.Length < 176) return null;
            int w82 = id[164] | (id[165] << 8), w83 = id[166] | (id[167] << 8);
            int w85 = id[170] | (id[171] << 8), w87 = id[174] | (id[175] << 8);
            // Slova 83 a 87 mají v nejvyšších dvou bitech 01, jen když jsou sady příznaků ve slovech 82 až 87 platné.
            if ((w83 & 0xC000) != 0x4000 || (w87 & 0xC000) != 0x4000) return null;
            if ((w82 & 0x20) == 0) return null;            // disk vyrovnávací paměť zápisu nemá
            return (w85 & 0x20) != 0;
        }

        /// <summary>Text z odpovědi IDENTIFY DEVICE (znaky jsou po dvojicích prohozené).</summary>
        static string AtaString(byte[] id, int offset, int length)
        {
            char[] c = new char[length];
            for (int i = 0; i + 1 < length; i += 2)
            {
                c[i] = (char)id[offset + i + 1];
                c[i + 1] = (char)id[offset + i];
            }
            string s = new string(c).Trim(' ', '\0');
            foreach (char ch in s)
                if (ch < 32 || ch > 126) return "";
            return s;
        }

        /// <summary>Vyhodnotí stránku SMART bez přístupu k disku (pro zkoušky vyhodnocení).</summary>
        public SmartData ParseForTest(byte[] data, byte[] thrData)
        {
            SmartData sd = new SmartData();
            ParseAta(sd, data, thrData);
            sd.Source = L.T("zkušební data", "test data");
            return sd;
        }

        void ParseAta(SmartData sd, byte[] data, byte[] thrData)
        {
            bool ssd = disk.IsSsd;
            Dictionary<int, int> thr = new Dictionary<int, int>();
            if (thrData != null)
                for (int i = 0; i < 30; i++)
                {
                    int tid = thrData[2 + i * 12];
                    if (tid != 0) thr[tid] = thrData[3 + i * 12];
                }

            for (int i = 0; i < 30; i++)
            {
                int o = 2 + i * 12;
                int id = data[o];
                if (id == 0) continue;
                SmartAttr a = new SmartAttr();
                a.Id = id;
                int flags = data[o + 1] | (data[o + 2] << 8);
                a.Value = data[o + 3];
                a.Worst = data[o + 4];
                ulong raw = 0;
                for (int k = 5; k >= 0; k--) raw = (raw << 8) | data[o + 5 + k];
                a.Raw = raw;
                string name;
                bool named = true;
                if (ssd && SsdNames.TryGetValue(id, out name)) a.Name = name;
                else if (Names.TryGetValue(id, out name)) a.Name = name;
                else { a.Name = "Atribut výrobce (Vendor Specific)"; named = false; }
                if (a.Name.StartsWith("Atribut výrobce")) named = false;
                a.Help = SmartHelp.Ata(id, ssd, named);
                a.Name = L.Attr(a.Name);
                int t;
                if (thr.TryGetValue(id, out t)) a.Threshold = t;
                uint low32 = (uint)(raw & 0xFFFFFFFF);
                bool prefail = (flags & 1) != 0;

                // Řadiče SandForce (například SSD Intel 520) pod BB nehlásí počet chyb, ale četnost chyb čtení:
                // výrobce k ní dává práh a v naměřeném údaji je dole počet sektorů přečtených od zapnutí
                // (změřeno na disku Intel 520: po přečtení celého disku tam bylo právě tolik sektorů, kolik
                // disk má), počet chyb je až v horních bajtech. Běžné disky mají BB jako prosté počitadlo bez prahu.
                bool readErrorRate = id == 0xBB && prefail && a.Threshold >= 1;

                // Některé starší disky ukládají do BB dvě čísla vedle sebe. Změřeno na disku Samsung SP2514N: naměřený údaj
                // 2 293 764 = 35 × 65 536 + 4. Jako prostý počet chyb to nesedí: disk tento atribut sám hodnotí 97 body
                // ze 100, celý povrch se zapsal i přečetl bez chyby a údaj se při tom nezměnil. Když se tedy údaj nevejde
                // do 16 bitů a disk přitom atribut sám hodnotí skoro plným počtem bodů, bere se jako počet chyb jen spodních
                // 16 bitů. Disků, které chyby opravdu počítají do desetitisíců, se to netýká: jejich hodnota nebo nejhorší
                // hodnota je dávno na dně (Seagate 1, WD nejhorší 1). Celý údaj zůstává vidět v tabulce i ve vysvětlení.
                bool packed = id == 0xBB && !readErrorRate && raw > 0xFFFF &&
                              a.Value >= 90 && a.Value <= 253 && a.Worst >= 90 && a.Worst <= 253;
                a.Count = readErrorRate ? (long)(raw >> 32) : packed ? (long)(raw & 0xFFFF) : low32;

                // Teplotní atributy se prahem nehodnotí: jejich práh znamená „příliš horko“ (u disků Seagate vyjde při 55 °C),
                // ne vadu, a hlášení „pod prahem výrobce“ by mátlo. Teplotu hlídá dlaždice teploty.
                // Hodnota 0 u atributu, který výrobce označil jako předzvěst selhání, je pod každým prahem a počítá se také.
                bool temperature = id == 0xBE || id == 0xC2;
                bool valueKnown = a.Value <= 253 && (a.Value >= 1 || prefail);
                bool belowThreshold = !temperature && a.Threshold >= 1 && a.Threshold <= 253 && valueKnown && a.Value <= a.Threshold;
                if (belowThreshold)
                {
                    a.Status = prefail ? Health.Bad : Health.Caution;
                    sd.Notes.Add(ShortName(a.Name) + L.T(" pod prahem výrobce", " below the manufacturer's threshold"));
                }
                else if (id == 0xBB && a.Count > 0)
                {
                    // Hlášené neopravitelné chyby se hodnotí stejně jako chyby integrity dat u NVMe (viz MediaErrorsCaution):
                    // počitadlo se nikdy nenuluje, takže ojedinělá chyba může být stará událost. Stav pak zůstává Dobrý,
                    // údaj je ale vidět. Opakované chyby a chyby, které přibývají během sledování, znamenají Pozor.
                    string count = L.T("Počet případů za celou dobu provozu, kdy disk ohlásil chybu čtení, kterou nedokázal opravit: ",
                                       "Number of times in its whole life that the disk reported a read error it could not correct: ") + a.Count.ToString("N0") + ". ";
                    if (packed)
                        count += L.T("Disk sem ukládá dvě čísla vedle sebe (celý údaj je ", "The disk stores two numbers side by side here (the whole value is ") + raw.ToString("N0") +
                                 L.T("). Za počet chyb program bere první z nich, protože disk sám tento údaj hodnotí ", "). The program takes the first of them as the number of errors, because the disk itself rates this attribute at ") + a.Value +
                                 L.T(" body ze 100, a to tak velkému počtu chyb neodpovídá. ", " points out of 100, which does not fit so large a number of errors. ");
                    if (firstReported >= 0 && a.Count > firstReported)
                    {
                        a.Status = Health.Caution;
                        sd.Notes.Add(L.T("Neopravitelné chyby přibývají: ", "Uncorrectable errors are growing: ") + firstReported + " → " + a.Count);
                        sd.Details.Add(count + L.T("Od chvíle, kdy program disk sleduje, další přibyly. To je známka poškození: zálohujte data a počítejte s výměnou disku.",
                                                   "More have been added since the program started watching the disk. That is a sign of damage: back up your data and plan a replacement."));
                    }
                    else if (a.Count >= MediaErrorsCaution)
                    {
                        a.Status = Health.Caution;
                        sd.Notes.Add(ShortName(a.Name) + ": " + a.Count);
                        sd.Details.Add(count + L.T("Opakované chyby jsou známkou poškození: zálohujte data a počítejte s výměnou disku.",
                                                   "Repeated errors are a sign of damage: back up your data and plan a replacement."));
                    }
                    else
                    {
                        sd.Notes.Add(L.T("Ojedinělé neopravitelné chyby: ", "Isolated uncorrectable errors: ") + a.Count);
                        sd.Details.Add(count + L.T("Počitadlo se nikdy nenuluje, takže může jít o starou událost. Ojedinělá chyba není důvod disk měnit; důležité je, jestli číslo roste. Mějte zálohu a spusťte úplný test čtení.",
                                                   "The counter never resets, so this may be an old event. An isolated error is no reason to replace the disk; what matters is whether the number grows. Keep a backup and run a full read test."));
                    }
                }
                else if (a.Count > 0 && (id == 0xC6 || id == 0xB8 || (!ssd && (id == 0x05 || id == 0xC5))))
                {
                    // Přemapované, čekající a neopravitelné sektory mají být nulové.
                    // U SSD je spotřeba rezervních bloků běžná (05) a C5 u některých modelů falešně kolísá, proto se tam nehlídají.
                    a.Status = Health.Caution;
                    sd.Notes.Add(ShortName(a.Name) + ": " + a.Count);
                }
                if (id == 0xBB && firstReported < 0) firstReported = a.Count;

                switch (id)
                {
                    case 0xC2:
                    case 0xBE:
                        a.RawText = data[o + 5] + " °C";
                        break;
                    case 0x09:
                        {
                            long h = HoursFromRaw(raw, disk.Model);
                            a.RawText = h >= 0 ? h.ToString("N0") + " h" : raw.ToString();
                        }
                        break;
                    case 0xF0:
                        a.RawText = low32.ToString("N0") + " h";
                        break;
                    case 0x03:
                        a.RawText = (raw & 0xFFFF).ToString();   // vyšší bajty obsahují průměry, ne aktuální hodnotu
                        break;
                    case 0xC0:
                        a.RawText = low32.ToString();            // některé disky WD mají ve vyšších bajtech druhé počitadlo
                        break;
                    default:
                        a.RawText = raw.ToString();
                        break;
                }
                if (readErrorRate) a.RawText = a.Count + " (" + L.T("přečteno sektorů: ", "sectors read: ") + low32 + ")";
                if (packed) a.RawText = a.Count + " (" + L.T("celý údaj: ", "whole value: ") + raw + ")";
                sd.Attrs.Add(a);
            }

            SmartAttr at = sd.Find(0xC2);
            if (at != null)
            {
                int tc = (int)(at.Raw & 0xFF);
                if (tc > 0 && tc < 120) sd.Temperature = tc;
            }
            if (!sd.HasTemperature)
            {
                at = sd.Find(0xBE);
                if (at != null)
                {
                    int tc = (int)(at.Raw & 0xFF);
                    if (tc <= 0 || tc >= 120) tc = 100 - at.Value;
                    if (tc > 0 && tc < 120) sd.Temperature = tc;
                }
            }
            SmartAttr hours = sd.Find(0x09);
            if (hours != null) sd.PowerOnHours = HoursFromRaw(hours.Raw, disk.Model);
            SmartAttr flying = sd.Find(0xF0);
            if (flying != null)
            {
                // Hlavy nemohou být nad plotnami déle, než disk běží. Když to tak vychází, počítá disk tento
                // údaj v jiné jednotce než v hodinách (viděno u disku WD10SPZX) a číslo se uvede bez jednotky. Vyšší bajty
                // hodnoty drží u některých disků další čítač (viděno u Seagate ST3500413AS), proto se uvádí jen spodních 32 bitů.
                long limit = sd.PowerOnHours >= 0 ? sd.PowerOnHours + 24 : MaxHours;
                if ((long)(flying.Raw & 0xFFFFFFFF) > limit) flying.RawText = (flying.Raw & 0xFFFFFFFF).ToString();
            }
            SmartAttr cycles = sd.Find(0x0C);
            if (cycles != null) sd.PowerCycles = (long)(cycles.Raw & 0xFFFFFFFF);
            if (ssd) InterpretSsd(sd);

            sd.Available = sd.Attrs.Count > 0;
            sd.Health = Health.Good;
            foreach (SmartAttr a in sd.Attrs)
                if (a.Status > sd.Health) sd.Health = a.Status;
            if (sd.LifePercent >= 0 && sd.LifePercent <= LifeBad) sd.Health = Health.Bad;
            else if (sd.LifePercent >= 0 && sd.LifePercent <= LifeCaution && sd.Health < Health.Caution) sd.Health = Health.Caution;
        }

        /// <summary>Nejvyšší počet hodin provozu, který ještě dává smysl: 40 let bez přestávky.</summary>
        const long MaxHours = 350000;

        /// <summary>
        /// Hodiny provozu z atributu 09. SSD Intel s řadičem SandForce (například řada 520) k nim přičítají
        /// 894 803 (0xDA753), takže by vycházelo přes sto let provozu. Po odečtení vyšel na disku Intel 520
        /// stejný údaj, jaký ukazuje CrystalDiskInfo. Vrací -1, když číslo nedává smysl ani tak
        /// (některé staré disky tu místo hodin počítají minuty).
        /// </summary>
        static long HoursFromRaw(ulong raw, string model)
        {
            long h = (long)(raw & 0xFFFFFFFF);
            const long IntelOffset = 0xDA753;
            if (h >= IntelOffset && IsIntel(model)) h -= IntelOffset;
            // Starší disky Maxtor počítají v tomto atributu minuty a starší Fujitsu sekundy (podle databáze disků
            // nástroje smartmontools). Novější disky Maxtor vyráběné firmou Seagate (MAXTOR STM…) počítají hodiny.
            string m = (model ?? "").ToUpperInvariant();
            if (m.StartsWith("MAXTOR ") && !m.StartsWith("MAXTOR STM")) h /= 60;
            else if (m.StartsWith("FUJITSU MP") || (m.StartsWith("FUJITSU MH") && m.Length > 10 && m[10] >= 'G' && m[10] <= 'V')) h /= 3600;
            return h <= MaxHours ? h : -1;
        }

        /// <summary>
        /// Zbývající životnost SSD značek WD a SanDisk z atributu E6. Část firmwarů (například WD Blue 3D) v něm jako
        /// přepočtenou hodnotu neuvádí zbývající životnost, ale opotřebení: skoro nový disk má hodnotu 2 a program by
        /// ukázal „zbývá 2 %“. Opotřebení v procentech je u nich zároveň ve druhém bajtu naměřeného údaje, takže se to
        /// pozná podle shody obou čísel. Nízká hodnota vedle nízkého opotřebení znamená totéž (hodnota se zastavila na 1).
        /// Jinak platí přepočtená hodnota jako u ostatních značek. Na skutečném disku to ověřené není, vychází to ze
        /// zveřejněných výpisů SMART.
        /// </summary>
        internal static int WdLife(SmartAttr a)
        {
            int used = (int)((a.Raw >> 8) & 0xFF);
            if (used <= 100 && (Math.Abs(a.Value - used) <= 1 || (a.Value <= 10 && used < 30))) return 100 - used;
            return a.Value;
        }

        static bool IsIntel(string model)
        {
            string m = (model ?? "").ToUpperInvariant();
            return m.Contains("INTEL") || m.StartsWith("SSDSC");
        }

        /// <summary>Zbývající životnost SSD v procentech, od které je stav Pozor…</summary>
        public const int LifeCaution = 10;
        /// <summary>…a od které Špatný: životnost udaná výrobcem je prakticky vyčerpaná.</summary>
        public const int LifeBad = 5;

        static string LifeNote(int percent)
        {
            // Krátké znění: na dlaždici stavu se musí vejít i s dovětkem „(+1 další)“.
            return percent <= LifeBad
                ? L.T("Zbývá jen ", "Only ") + percent + L.T(" % životnosti", " % of life left")
                : L.T("Zbývající životnost: ", "Life remaining: ") + percent + " %";
        }

        /// <summary>
        /// Zbývající životnost a celkem zapsaná data u SSD se SATA. Výrobci je ukládají do různých atributů
        /// a v různých jednotkách, proto se postupuje podle značky; u neznámé značky se raději neuvede nic.
        /// </summary>
        void InterpretSsd(SmartData sd)
        {
            string m = disk.Model.ToUpperInvariant();
            bool samsung = m.Contains("SAMSUNG");
            bool crucial = m.Contains("CRUCIAL") || m.Contains("MICRON") || m.StartsWith("MTFD") ||
                           (m.StartsWith("CT") && m.Length > 2 && char.IsDigit(m[2]));
            bool intel = IsIntel(disk.Model);
            bool wd = m.Contains("SANDISK") || m.StartsWith("WDC") || m.StartsWith("WD ") || m.StartsWith("WDS") || m.StartsWith("SDSSD");
            bool kingston = m.Contains("KINGSTON");
            bool smi = m.Contains("ADATA") || m.Contains("PATRIOT") || m.Contains("SPCC") || m.Contains("SILICON POWER") ||
                       m.Contains("TEAM") || m.Contains("GOODRAM") || m.Contains("TRANSCEND");

            // --- zbývající životnost (přepočtená hodnota atributu, 100 = nový disk)
            int[] order;
            if (samsung) order = new int[] { 0xB1, 0xAD };      // AD: disky Samsung pro výrobce počítačů (řada PM), které B1 nemají
            else if (crucial) order = new int[] { 0xCA, 0xAD };
            else if (intel) order = new int[] { 0xE9 };
            else if (wd) order = new int[] { 0xE6 };
            else order = new int[] { 0xE7, 0xB1 };
            // Řadiče Silicon Motion (ADATA a další) udávají zbývající životnost přímo v procentech v atributu A9. Atributy
            // E7 a B1 u nich mohou zůstat na 100, proto má A9 přednost. Pozná se podle sady atributů, kterou tyto řadiče mají.
            bool smiSet = sd.Find(0xA4) != null && sd.Find(0xA7) != null && sd.Find(0xA8) != null;
            if (!samsung && !crucial && !intel && !wd && smiSet)
            {
                SmartAttr a = sd.Find(0xA9);
                if (a != null && a.Raw >= 1 && a.Raw <= 100)
                {
                    sd.LifePercent = (int)a.Raw;
                    sd.LifeSource = L.T("atribut A9", "attribute A9");
                }
            }
            foreach (int id in order)
            {
                if (sd.LifePercent >= 0) break;
                SmartAttr a = sd.Find(id);
                if (a == null || a.Value < 0 || a.Value > 100) continue;
                sd.LifePercent = id == 0xE6 ? WdLife(a) : a.Value;
                sd.LifeSource = L.T("atribut ", "attribute ") + id.ToString("X2");
                break;
            }
            if (sd.LifePercent < 0 && smi)
            {
                SmartAttr a = sd.Find(0xA9);     // řadiče Silicon Motion: zbývající životnost přímo v procentech
                if (a != null && a.Raw >= 1 && a.Raw <= 100)
                {
                    sd.LifePercent = (int)a.Raw;
                    sd.LifeSource = L.T("atribut A9", "attribute A9");
                }
            }
            if (sd.LifePercent < 0 && !samsung && !crucial && !intel && !wd && !kingston)
            {
                int inferred = LifeFromEraseCounts(sd);
                if (inferred >= 0)
                {
                    sd.LifePercent = inferred;
                    sd.LifeSource = L.T("atribut A9, souhlasí s počty přemazání buněk", "attribute A9, agrees with the erase counts");
                }
            }
            if (sd.LifePercent >= 0 && sd.LifePercent <= LifeBad) sd.Notes.Insert(0, LifeNote(sd.LifePercent));   // nejzávažnější důvod první
            else if (sd.LifePercent >= 0 && sd.LifePercent <= LifeCaution) sd.Notes.Add(LifeNote(sd.LifePercent));

            // --- celkem zapsáno
            SmartAttr w;
            double unit;
            if (crucial)
            {
                w = sd.Find(0xF6);
                if (w == null) w = sd.Find(0xF1);
                unit = 512;                                  // počet sektorů
            }
            else if (intel)
            {
                w = sd.Find(0xF1);
                if (w == null) w = sd.Find(0xE1);
                unit = 32.0 * 1048576;                       // jednotky po 32 MiB
            }
            else if (wd || kingston)
            {
                w = sd.Find(0xF1);
                unit = 1073741824.0;                         // gibibajty
            }
            else if (samsung)
            {
                w = sd.Find(0xF1);
                unit = w != null ? SamsungWrittenUnit(sd, w.Raw) : 0;
            }
            else
            {
                w = sd.Find(0xF1);
                // Počet sektorů, když je číslo tak velké, že nemůže jít o gigabajty. Jinak jen u disků s blokem
                // počtů přemazání, kde jednotku známe z měření a opotřebení jí neodporuje.
                if (w == null) unit = 0;
                else if (w.Raw > SectorsForSure) unit = 512;
                else unit = EraseCountWrittenUnit(sd, w.Raw);
            }
            if (w != null && unit > 0)
            {
                sd.BytesWritten = w.Raw * unit;
                w.RawText = w.Raw + " (" + Fmt.Bytes(sd.BytesWritten) + ")";
            }
        }

        /// <summary>
        /// Zbývající životnost u disků neznámé značky, které hlásí počty přemazání buněk: A3 = počet přemazání,
        /// na který jsou buňky stavěné, A4 = dosažený počet, A6 = nejnižší dosažený, a k tomu A9. U řadičů
        /// s takovým blokem atributů bývá A9 zbývající životnost v procentech, výrobci těchto disků to ale
        /// nedokumentují (příklad: 2-Power SSD2042B, který se hlásí jako SSDSW256GBS33QIRTH, a databáze
        /// smartmontools ho nezná). Údaj se proto převezme jen tehdy, když leží mezi životností vypočtenou
        /// z nejvíc a z nejméně opotřebených buněk; jinak se raději neuvede nic. Vrací -1, když to nesedí.
        /// </summary>
        static int LifeFromEraseCounts(SmartData sd)
        {
            SmartAttr rated = sd.Find(0xA3), reached = sd.Find(0xA4), lowest = sd.Find(0xA6), life = sd.Find(0xA9);
            if (rated == null || reached == null || lowest == null || life == null) return -1;
            if (sd.Find(0xA5) != null) return -1;                      // rozložení Silicon Motion: tam A3 a A4 znamenají něco jiného
            if (rated.Raw < 300 || rated.Raw > 100000) return -1;       // tolik přemazání žádné buňky nevydrží, nebo je to jiný údaj
            if (life.Raw > 100 || lowest.Raw > reached.Raw) return -1;
            double lowestLife = 100.0 - 100.0 * reached.Raw / rated.Raw;    // podle nejvíc opotřebených buněk
            double highestLife = 100.0 - 100.0 * lowest.Raw / rated.Raw;    // podle nejméně opotřebených
            const double Tolerance = 3;                                      // procentní body na zaokrouhlení
            if (life.Raw < lowestLife - Tolerance || life.Raw > highestLife + Tolerance) return -1;
            return (int)life.Raw;
        }

        /// <summary>
        /// Jednotka atributu F1 u disků neznámé značky s blokem počtů přemazání (viz LifeFromEraseCounts).
        /// Na disku 2-Power SSD2042B (SSDSW256GBS33QIRTH) je změřeno, že F1 počítá gibibajty: při zápisu celé
        /// kapacity (238,5 GiB) úplným testem zápisu vzrostl o 238. U jiného disku se stejným rozložením
        /// atributů se jednotka převezme jen tehdy, když jí neodporuje opotřebení:
        ///  – všechny buňky už byly aspoň jednou přemazány (jinak by malé číslo mohlo být i počet sektorů),
        ///  – disk nemá zapsáno víckrát svou kapacitu, než kolikrát byly přemazány jeho nejvíc opotřebené buňky
        ///    (s rezervou na skryté náhradní místo); to vyloučí disky, které počítají v menších jednotkách.
        /// Vrací 0, když se jednotka nedá určit; údaj se pak raději neuvede.
        /// </summary>
        double EraseCountWrittenUnit(SmartData sd, ulong raw)
        {
            const double GiB = 1073741824.0;
            if (raw == 0 || disk.Size <= 0) return 0;
            if (LifeFromEraseCounts(sd) < 0) return 0;
            SmartAttr reached = sd.Find(0xA4), lowest = sd.Find(0xA6);
            if (reached == null || lowest == null || lowest.Raw < 1) return 0;
            double fills = raw * GiB / disk.Size;                    // kolikrát by se tím zapsala celá kapacita
            if (fills > reached.Raw * 1.25 + 1) return 0;
            return GiB;
        }

        /// <summary>Číslo tak velké, že nemůže jít o gigabajty (byly by to 2 PB), takže jde o počet sektorů.</summary>
        const ulong SectorsForSure = 2000000;

        /// <summary>
        /// Jednotka atributu F1 u disků Samsung. Běžné modely počítají zapsané sektory (512 B), některé disky
        /// pro výrobce počítačů (například MZ7LN128HAHQ) gibibajty. Malé číslo proto může znamenat obojí a rozhodne
        /// opotřebení: jakmile byly buňky aspoň jednou přemazány, zapsalo se nejméně tolik dat, kolik má disk
        /// kapacity, což malému počtu sektorů (do 1 GB) odporuje. Bez takového vodítka se údaj raději neuvede.
        /// Vrací 0, když se jednotka nedá určit.
        /// </summary>
        static double SamsungWrittenUnit(SmartData sd, ulong raw)
        {
            if (raw == 0 || raw > SectorsForSure) return 512;
            SmartAttr wear = sd.Find(0xB1);
            if (wear == null) wear = sd.Find(0xAD);
            if (wear != null && (wear.Raw & 0xFFFFFFFF) >= 1) return 1073741824.0;    // průměrný počet přemazání buněk
            return raw >= 4096 ? 512 : 0;
        }

        static string ShortName(string name)
        {
            int i = name.IndexOf(" (");
            return i > 0 ? name.Substring(0, i) : name;
        }

        // ---------- NVMe ----------

        /// <summary>
        /// Od kolika chyb integrity dat je stav disku NVMe „Pozor“. Norma NVMe žádnou mez neurčuje, je to
        /// pravidlo tohoto programu: několik ojedinělých chyb za celou dobu života disku (počitadlo se nikdy
        /// nenuluje) není důvod k poplachu, opakované ano. Bez ohledu na počet je „Pozor“ i tehdy, když
        /// chyby přibývají během sledování.
        /// </summary>
        public const long MediaErrorsCaution = 10;

        long firstMediaErrors = -1;     // první hodnota počitadla, kterou tento čtenář u disku viděl
        long firstReported = -1;        // totéž pro hlášené neopravitelné chyby (atribut BB) u disků ATA

        bool ReadNvme(SmartData sd)
        {
            byte[] log = NvmeLog(0);
            if (log == null) log = NvmeLog(Native.GENERIC_READ | Native.GENERIC_WRITE);
            if (log == null) return false;
            ParseNvme(sd, log);
            if (WithSelfTest) sd.SelfTest = NvmeSelfInfo();
            return true;
        }

        /// <summary>Vyhodnotí stránku SMART disku NVMe bez přístupu k disku (pro zkoušky vyhodnocení).</summary>
        public SmartData ParseNvmeForTest(byte[] log)
        {
            SmartData sd = new SmartData();
            ParseNvme(sd, log);
            sd.Source = L.T("zkušební data", "test data");
            return sd;
        }

        void ParseNvme(SmartData sd, byte[] log)
        {
            int crit = log[0];
            int kelvin = log[1] | (log[2] << 8);
            int spare = log[3], spareThr = log[4], used = log[5];
            ulong unitsRead = BitConverter.ToUInt64(log, 32);
            ulong unitsWritten = BitConverter.ToUInt64(log, 48);
            ulong readCmds = BitConverter.ToUInt64(log, 64);
            ulong writeCmds = BitConverter.ToUInt64(log, 80);
            ulong busy = BitConverter.ToUInt64(log, 96);
            ulong cycles = BitConverter.ToUInt64(log, 112);
            ulong hours = BitConverter.ToUInt64(log, 128);
            ulong unsafeShutdowns = BitConverter.ToUInt64(log, 144);
            ulong mediaErrors = BitConverter.ToUInt64(log, 160);
            ulong errorEntries = BitConverter.ToUInt64(log, 176);

            disk.Rotational = false;      // NVMe je vždy SSD, i když je připojen přes USB rámeček
            if (kelvin > 200 && kelvin < 500) sd.Temperature = kelvin - 273;
            sd.PowerOnHours = (long)hours;
            sd.PowerCycles = (long)cycles;
            sd.LifePercent = Math.Max(0, 100 - used);
            sd.LifeSource = L.T("údaj Percentage Used", "Percentage Used value");
            sd.BytesWritten = unitsWritten * 512000.0;
            sd.MediaErrors = mediaErrors > long.MaxValue ? long.MaxValue : (long)mediaErrors;

            Health critStatus = Health.Good;
            string critText = L.T("žádná", "none");
            if (crit != 0)
            {
                List<string> parts = new List<string>();
                if ((crit & 1) != 0) parts.Add(L.T("dochází rezervní kapacita", "spare capacity is running out"));
                if ((crit & 2) != 0) parts.Add(L.T("teplota mimo meze", "temperature out of limits"));
                if ((crit & 4) != 0) parts.Add(L.T("snížená spolehlivost", "reduced reliability"));
                if ((crit & 8) != 0) parts.Add(L.T("disk je jen pro čtení", "disk is read-only"));
                if ((crit & 16) != 0) parts.Add(L.T("selhala záloha paměti", "memory backup failed"));
                critText = string.Join(", ", parts.ToArray());
                critStatus = (crit & ~2) != 0 ? Health.Bad : Health.Caution;
                sd.Notes.Add(L.T("Kritické varování: ", "Critical warning: ") + critText);
            }
            Add(sd, "Kritická varování (Critical Warning)", critText, critStatus, SmartHelp.CriticalWarning());
            Add(sd, "Teplota (Composite Temperature)", sd.HasTemperature ? sd.Temperature + " °C" : "—", Health.Good, SmartHelp.Temperature());
            Health spareStatus = spare < spareThr ? Health.Bad : Health.Good;
            if (spareStatus == Health.Bad) sd.Notes.Add(L.T("Rezervní kapacita pod prahem", "Spare capacity below the threshold"));
            Add(sd, "Dostupná rezerva (Available Spare)", spare + " %", spareStatus, SmartHelp.Cells());
            Add(sd, "Práh dostupné rezervy (Available Spare Threshold)", spareThr + " %", Health.Good, SmartHelp.Cells());
            Health usedStatus = sd.LifePercent <= LifeBad ? Health.Bad : sd.LifePercent <= LifeCaution ? Health.Caution : Health.Good;
            if (usedStatus == Health.Bad) sd.Notes.Insert(0, LifeNote(sd.LifePercent));
            else if (usedStatus == Health.Caution) sd.Notes.Add(LifeNote(sd.LifePercent));
            Add(sd, "Opotřebení (Percentage Used)", used + " %", usedStatus, SmartHelp.Life());
            Add(sd, "Přečtená data (Data Units Read)", Fmt.Bytes(unitsRead * 512000.0), Health.Good, SmartHelp.Totals());
            Add(sd, "Zapsaná data (Data Units Written)", Fmt.Bytes(unitsWritten * 512000.0), Health.Good, SmartHelp.Totals());
            Add(sd, "Příkazy čtení (Host Read Commands)", readCmds.ToString("N0"), Health.Good, SmartHelp.Totals());
            Add(sd, "Příkazy zápisu (Host Write Commands)", writeCmds.ToString("N0"), Health.Good, SmartHelp.Totals());
            Add(sd, "Doba zatížení řadiče (Controller Busy Time)", busy.ToString("N0") + " min", Health.Good, SmartHelp.Totals());
            Add(sd, "Počet zapnutí (Power Cycles)", cycles.ToString("N0"), Health.Good, SmartHelp.Cycles());
            Add(sd, "Hodiny provozu (Power On Hours)", hours.ToString("N0") + " h", Health.Good, SmartHelp.Hours());
            Add(sd, "Nekorektní vypnutí (Unsafe Shutdowns)", unsafeShutdowns.ToString("N0"), Health.Good, SmartHelp.PowerLoss());
            Health mediaStatus = Health.Good;
            if (sd.MediaErrors > 0)
            {
                string count = L.T("Počet případů za celou dobu provozu, kdy disk nedokázal data přečíst správně: ",
                                   "Number of times in its whole life that the disk could not read data back correctly: ") + sd.MediaErrors.ToString("N0") + ". ";
                if (firstMediaErrors >= 0 && sd.MediaErrors > firstMediaErrors)
                {
                    mediaStatus = Health.Caution;
                    sd.Notes.Add(L.T("Chyby integrity dat přibývají: ", "Data integrity errors are growing: ") + firstMediaErrors + " → " + sd.MediaErrors);
                    sd.Details.Add(count + L.T("Od chvíle, kdy program disk sleduje, další přibyly. To je známka poškození: zálohujte data a počítejte s výměnou disku.",
                                               "More have been added since the program started watching the disk. That is a sign of damage: back up your data and plan a replacement."));
                }
                else if (sd.MediaErrors >= MediaErrorsCaution)
                {
                    mediaStatus = Health.Caution;
                    sd.Notes.Add(L.T("Chyby integrity dat: ", "Data integrity errors: ") + sd.MediaErrors);
                    sd.Details.Add(count + L.T("Opakované chyby jsou známkou poškození: zálohujte data a počítejte s výměnou disku.",
                                               "Repeated errors are a sign of damage: back up your data and plan a replacement."));
                }
                else
                {
                    // Stav zůstává Dobrý, ale údaj se nesmí ztratit: je vidět na dlaždici i ve zprávě.
                    sd.Notes.Add(L.T("Ojedinělé chyby integrity dat: ", "Isolated data integrity errors: ") + sd.MediaErrors);
                    sd.Details.Add(count + L.T("Počitadlo se nikdy nenuluje, takže může jít o starou událost. Ojedinělá chyba není důvod disk měnit; důležité je, jestli číslo roste. Mějte zálohu a spusťte úplný test čtení.",
                                               "The counter never resets, so this may be an old event. An isolated error is no reason to replace the disk; what matters is whether the number grows. Keep a backup and run a full read test."));
                }
            }
            if (firstMediaErrors < 0) firstMediaErrors = sd.MediaErrors;
            Add(sd, "Chyby integrity dat (Media and Data Integrity Errors)", mediaErrors.ToString("N0"), mediaStatus, SmartHelp.Uncorrectable());
            Add(sd, "Záznamy v protokolu chyb (Error Log Entries)", errorEntries.ToString("N0"), Health.Good, SmartHelp.ErrorLog());

            sd.Available = true;
            sd.Source = "NVMe";
            sd.Health = Health.Good;
            foreach (SmartAttr a in sd.Attrs)
                if (a.Status > sd.Health) sd.Health = a.Status;
        }

        static void Add(SmartData sd, string name, string value, Health status, string help)
        {
            SmartAttr a = new SmartAttr();
            a.Help = help;
            a.Name = L.Attr(name);
            a.RawText = value;
            a.Status = status;
            sd.Attrs.Add(a);
        }

        byte[] NvmeLog(uint access)
        {
            using (SafeFileHandle h = Native.Open(disk.DevicePath, access, 0))
            {
                if (h.IsInvalid) return null;
                uint[] subValues = new uint[] { 0, 0xFFFFFFFF };
                foreach (uint sub in subValues)
                {
                    byte[] b = new byte[8 + 40 + 512 + 16];
                    Native.Put32(b, 0, 50);        // StorageDeviceProtocolSpecificProperty
                    Native.Put32(b, 4, 0);         // PropertyStandardQuery
                    Native.Put32(b, 8, 3);         // ProtocolTypeNvme
                    Native.Put32(b, 12, 2);        // NVMeDataTypeLogPage
                    Native.Put32(b, 16, 2);        // SMART / Health Information
                    Native.Put32(b, 20, sub);
                    Native.Put32(b, 24, 40);       // posun dat
                    Native.Put32(b, 28, 512);      // délka dat
                    int ret;
                    if (!Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, b, b, out ret)) continue;
                    int off = 8 + BitConverter.ToInt32(b, 24);
                    int len = BitConverter.ToInt32(b, 28);
                    if (len < 512 || off < 48 || off + 512 > b.Length) continue;
                    byte[] log = new byte[512];
                    Buffer.BlockCopy(b, off, log, 0, 512);
                    int kelvin = log[1] | (log[2] << 8);
                    if (kelvin == 0 && BitConverter.ToUInt64(log, 128) == 0) continue;   // prázdná odpověď
                    return log;
                }
            }
            return null;
        }

        // ---------- Vlastní test disku (self-test) ----------

        SelfTestInfo AtaSelfTest(SafeFileHandle h, int m, byte[] data)
        {
            if ((data[367] & 0x10) == 0) return new SelfTestInfo();
            // Protokol testů se čte jen po změně stavového bajtu (a ještě dvakrát potom, kdyby disk záznam dopisoval).
            if (selfLogFor != data[363]) { selfLogFor = data[363]; selfLogAgain = 3; }
            if (selfLogAgain > 0)
            {
                selfLogAgain--;
                byte[] log = AtaIn(h, m, 0xD5, 0x4F, 0xC2, 0xB0, 0x06);     // SMART READ LOG, adresa 06h
                if (log != null) selfLog = log;
                // Některé disky běžný protokol nevedou (SSD Intel 520 ho vrací celý prázdný). Výsledky pak mohou být
                // v rozšířeném protokolu 07h, který se čte jiným příkazem; zkouší se, jen když běžný nic neřekl.
                selfExtTried = false;
                if (gpl && (m == M_ATA || m == M_SAT16) && (ForceExtLog || SelfTestInfo.AtaLogEntries(selfLog) == 0))
                {
                    selfExtTried = true;
                    byte[] ext = AtaLogExt(h, m, 0x07);
                    if (ext != null) selfLogExt = ext;
                }
            }
            SelfTestInfo info = SelfTestInfo.FromAta(data, ForceExtLog ? null : selfLog, selfRanKind, selfLogExt);
            if (selfExtTried && selfLogExt == null && info.Note != null) info.Note += " 07h -";
            return info;
        }

        /// <summary>Přečte jeden sektor protokolu příkazem READ LOG EXT (48bitový příkaz, data z disku).</summary>
        byte[] AtaLogExt(SafeFileHandle h, int m, byte address)
        {
            int ret;
            bool wide = IntPtr.Size == 8;
            byte[] data = new byte[512];
            if (m == M_ATA)
            {
                int HDR = wide ? 48 : 40, tf = wide ? 40 : 32;
                byte[] b = new byte[HDR + 512];
                Native.Put16(b, 0, HDR);
                Native.Put16(b, 2, 0x01 | 0x02 | 0x08);   // DRDY_REQUIRED | DATA_IN | 48BIT_COMMAND
                Native.Put32(b, 8, 512);
                Native.Put32(b, 12, 5);
                if (wide) Native.Put64(b, 24, (ulong)HDR); else Native.Put32(b, 20, (uint)HDR);
                // Horní poloviny registrů (PreviousTaskFile, osm bajtů před tf) zůstávají nulové.
                b[tf + 1] = 1; b[tf + 2] = address; b[tf + 5] = 0xE0; b[tf + 6] = 0x2F;
                if (!Native.Ioctl(h, Native.IOCTL_ATA_PASS_THROUGH, b, b, out ret)) return null;
                if ((b[tf + 6] & 0x01) != 0) return null;
                Buffer.BlockCopy(b, HDR, data, 0, 512);
                return data;
            }
            if (m == M_SAT16)
            {
                int SPT = wide ? 56 : 44;
                const int SENSE = 32;
                byte[] b = new byte[SPT + SENSE + 512];
                Native.Put16(b, 0, SPT);
                b[6] = 16;
                b[7] = SENSE;
                b[8] = 1;                                  // data ze zařízení
                Native.Put32(b, 12, 512);
                Native.Put32(b, 16, 5);
                if (wide) { Native.Put64(b, 24, (ulong)(SPT + SENSE)); Native.Put32(b, 32, (uint)SPT); }
                else { Native.Put32(b, 20, (uint)(SPT + SENSE)); Native.Put32(b, 24, (uint)SPT); }
                int c = wide ? 36 : 28;
                b[c] = 0x85; b[c + 1] = 0x09; b[c + 2] = 0x0E;      // PIO data-in, 48bitový příkaz
                b[c + 6] = 1; b[c + 8] = address; b[c + 13] = 0xE0; b[c + 14] = 0x2F;
                if (!Native.Ioctl(h, Native.IOCTL_SCSI_PASS_THROUGH, b, b, out ret)) return null;
                if (b[2] != 0) return null;
                Buffer.BlockCopy(b, SPT + SENSE, data, 0, 512);
                return data;
            }
            return null;
        }

        /// <summary>Pošle disku příkaz ATA bez dat (spuštění nebo zastavení vlastního testu).</summary>
        bool AtaNoData(SafeFileHandle h, int m, byte feature, byte lbaLow, byte lbaMid, byte lbaHigh, byte command)
        {
            int ret;
            bool wide = IntPtr.Size == 8;
            if (m == M_ATA)
            {
                int HDR = wide ? 48 : 40, tf = wide ? 40 : 32;
                byte[] b = new byte[HDR];
                Native.Put16(b, 0, HDR);
                Native.Put16(b, 2, 0x01);                 // DRDY_REQUIRED, bez dat
                Native.Put32(b, 12, 10);
                b[tf] = feature; b[tf + 1] = 1; b[tf + 2] = lbaLow; b[tf + 3] = lbaMid; b[tf + 4] = lbaHigh; b[tf + 5] = 0xA0; b[tf + 6] = command;
                if (!Native.Ioctl(h, Native.IOCTL_ATA_PASS_THROUGH, b, b, out ret)) return false;
                return (b[tf + 6] & 0x01) == 0;           // disk neohlásil chybu
            }
            if (m == M_RCV)
            {
                byte[] inb = new byte[32];
                inb[4] = feature; inb[5] = 1; inb[6] = lbaLow; inb[7] = lbaMid; inb[8] = lbaHigh; inb[9] = 0xA0; inb[10] = command;
                inb[12] = (byte)disk.Number;
                byte[] outb = new byte[16];
                if (!Native.Ioctl(h, 0x0007C084, inb, outb, out ret)) return false;     // SMART_SEND_DRIVE_COMMAND
                return outb[4] == 0;
            }
            if (m == M_SAT16 || m == M_SAT12)
            {
                int SPT = wide ? 56 : 44;
                const int SENSE = 32;
                byte[] b = new byte[SPT + SENSE];
                Native.Put16(b, 0, SPT);
                b[6] = (byte)(m == M_SAT16 ? 16 : 12);
                b[7] = SENSE;
                b[8] = 2;                                  // bez dat
                Native.Put32(b, 16, 10);
                if (wide) Native.Put32(b, 32, (uint)SPT); else Native.Put32(b, 24, (uint)SPT);
                int c = wide ? 36 : 28;
                if (m == M_SAT16)
                {
                    b[c] = 0x85; b[c + 1] = 0x06;          // protokol 3: příkaz bez dat
                    b[c + 4] = feature; b[c + 6] = 1; b[c + 8] = lbaLow; b[c + 10] = lbaMid; b[c + 12] = lbaHigh;
                    b[c + 13] = 0xA0; b[c + 14] = command;
                }
                else
                {
                    b[c] = 0xA1; b[c + 1] = 0x06;
                    b[c + 3] = feature; b[c + 4] = 1; b[c + 5] = lbaLow; b[c + 6] = lbaMid; b[c + 7] = lbaHigh;
                    b[c + 8] = 0xA0; b[c + 9] = command;
                }
                if (!Native.Ioctl(h, Native.IOCTL_SCSI_PASS_THROUGH, b, b, out ret)) return false;
                return b[2] == 0;                          // SCSI status
            }
            return false;
        }

        /// <summary>
        /// Spustí vlastní test disku (kind 1 = krátký, 2 = rozšířený) nebo běžící test zastaví (kind 0).
        /// Test jen čte a běží uvnitř disku na pozadí. Vrací null při úspěchu, jinak důvod.
        /// </summary>
        public string SelfTestCommand(int kind)
        {
            string refused = L.T("Disk nebo jeho adaptér příkaz odmítl.", "The disk or its adapter refused the command.");
            try
            {
                lock (gate)
                {
                    if (method == M_NVME)
                    {
                        if (!NvmeSelfCommand(kind))
                            return selfThrottled
                                // Windows 10 od verze 2004 vracejí „požadavek omezen“ (stav 8), dokud od minulého testu neuplyne asi deset minut.
                                ? L.T("Windows dovolí další vlastní test disku NVMe až asi deset minut po předchozím. Zkuste to za chvíli.", "Windows allows the next self-test of an NVMe disk only about ten minutes after the previous one. Try again in a while.")
                                : L.T("Disk příkaz odmítl. U disků NVMe ho Windows dovolují až od verze 10 1903.", "The disk refused the command. For NVMe disks Windows allows it only from version 10 1903.") + (selfDetail != null ? " [" + selfDetail + "]" : "");
                        return null;
                    }
                    if (method != M_ATA && method != M_RCV && method != M_SAT16 && method != M_SAT12) return refused;
                    using (SafeFileHandle h = Native.Open(disk.DevicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, 0))
                    {
                        if (h.IsInvalid) return Native.ErrorText(Marshal.GetLastWin32Error());
                        // SMART EXECUTE OFF-LINE IMMEDIATE: 01h krátký, 02h rozšířený (oba na pozadí), 7Fh zastavit
                        bool ok = AtaNoData(h, method, 0xD4, (byte)(kind == 0 ? 0x7F : kind), 0x4F, 0xC2, 0xB0);
                        selfLogFor = -1;
                        if (!ok) return refused;
                        if (kind != 0) selfRanKind = kind;
                        return null;
                    }
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        SelfTestInfo NvmeSelfInfo()
        {
            if (nvmeSelf == null && nvmeIdTries < 3)
            {
                nvmeIdTries++;
                byte[] id = NvmeGet(49, 1, 1, 4096);            // Identify Controller přes řadič
                if (id == null) id = NvmeGet(50, 1, 1, 4096);
                if (id != null)
                {
                    nvmeSelf = (id[256] & 0x10) != 0;           // OACS bit 4: Device Self-test
                    nvmeExtMinutes = id[316] | (id[317] << 8);  // EDSTT
                }
            }
            if (nvmeSelf != true) return new SelfTestInfo();
            byte[] log = NvmeGet(50, 2, 6, 564);                // stránka protokolu 06h: Device Self-test
            if (log == null) log = NvmeGet(49, 2, 6, 564);
            return SelfTestInfo.FromNvme(true, nvmeExtMinutes, log);
        }

        /// <summary>Dotaz na data disku NVMe (Identify nebo stránka protokolu) přes dotaz Windows na vlastnosti úložiště.</summary>
        byte[] NvmeGet(uint property, uint dataType, uint value, int length)
        {
            uint[] accesses = new uint[] { 0, Native.GENERIC_READ | Native.GENERIC_WRITE };
            foreach (uint access in accesses)
                using (SafeFileHandle h = Native.Open(disk.DevicePath, access, 0))
                {
                    if (h.IsInvalid) continue;
                    byte[] b = new byte[8 + 40 + length + 16];
                    Native.Put32(b, 0, property);       // 49 = řadič, 50 = zařízení
                    Native.Put32(b, 4, 0);              // PropertyStandardQuery
                    Native.Put32(b, 8, 3);              // ProtocolTypeNvme
                    Native.Put32(b, 12, dataType);      // 1 = Identify, 2 = stránka protokolu
                    Native.Put32(b, 16, value);
                    Native.Put32(b, 20, 0);
                    Native.Put32(b, 24, 40);
                    Native.Put32(b, 28, (uint)length);
                    int ret;
                    if (!Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, b, b, out ret)) continue;
                    int off = 8 + BitConverter.ToInt32(b, 24);
                    int len = BitConverter.ToInt32(b, 28);
                    if (len < length || off < 48 || off + length > b.Length) continue;
                    byte[] data = new byte[length];
                    Buffer.BlockCopy(b, off, data, 0, length);
                    return data;
                }
            return null;
        }

        /// <summary>
        /// Příkaz Device Self-test (14h) disku NVMe. Windows ho aplikacím dovolují od verze 10 1903
        /// (IOCTL_STORAGE_PROTOCOL_COMMAND); starší systémy ho odmítnou.
        /// </summary>
        bool NvmeSelfCommand(int kind)
        {
            using (SafeFileHandle h = Native.Open(disk.DevicePath, Native.GENERIC_READ | Native.GENERIC_WRITE, 0))
            {
                selfDetail = null;
                selfThrottled = false;
                if (h.IsInvalid) { selfDetail = "Windows " + Marshal.GetLastWin32Error(); return false; }
                uint[] spaces = new uint[] { 0xFFFFFFFF, 1 };     // všechny jmenné prostory; kdyby to disk nevzal, první z nich
                foreach (uint nsid in spaces)
                {
                    const int HDR = 80, CMD = 64, ERR = 64;
                    byte[] b = new byte[HDR + CMD + ERR];
                    Native.Put32(b, 0, 1);                  // STORAGE_PROTOCOL_STRUCTURE_VERSION
                    Native.Put32(b, 4, 84);                 // sizeof(STORAGE_PROTOCOL_COMMAND)
                    Native.Put32(b, 8, 3);                  // ProtocolTypeNvme
                    Native.Put32(b, 12, 0x80000000);        // STORAGE_PROTOCOL_COMMAND_FLAG_ADAPTER_REQUEST
                    Native.Put32(b, 24, CMD);               // délka příkazu NVMe
                    Native.Put32(b, 28, ERR);
                    Native.Put32(b, 40, 10);                // časový limit v sekundách
                    Native.Put32(b, 44, HDR + CMD);         // kam se vrátí záznam o chybě
                    Native.Put32(b, 56, 1);                 // STORAGE_PROTOCOL_SPECIFIC_NVME_ADMIN_COMMAND
                    b[HDR] = 0x14;                          // Device Self-test
                    Native.Put32(b, HDR + 4, nsid);
                    Native.Put32(b, HDR + 40, (uint)(kind == 0 ? 0x0F : kind));    // 1 krátký, 2 rozšířený, Fh zastavit
                    int ret;
                    if (!Native.Ioctl(h, 0x002DD3C0, b, b, out ret)) { selfDetail = "Windows " + Marshal.GetLastWin32Error(); continue; }
                    if (BitConverter.ToUInt32(b, 16) == 1) return true;    // STORAGE_PROTOCOL_STATUS_SUCCESS
                    selfDetail = "status " + BitConverter.ToUInt32(b, 16) + ", NVMe 0x" + BitConverter.ToUInt32(b, 20).ToString("X");
                    if (BitConverter.ToUInt32(b, 16) == 8) { selfThrottled = true; break; }    // STORAGE_PROTOCOL_STATUS_THROTTLED_REQUEST
                }
            }
            return false;
        }

        // ---------- Teplota obecným dotazem Windows (když SMART není k dispozici) ----------

        void TryGenericTemperature(SmartData sd)
        {
            try
            {
                using (SafeFileHandle h = Native.Open(disk.DevicePath, 0, 0))
                {
                    if (h.IsInvalid) return;
                    byte[] q = new byte[12];
                    Native.Put32(q, 0, 52);        // StorageDeviceTemperatureProperty
                    byte[] o = new byte[256];
                    int ret;
                    if (!Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, o, out ret) || ret < 40) return;
                    int count = BitConverter.ToUInt16(o, 12);
                    if (count < 1) return;
                    int t = BitConverter.ToInt16(o, 24 + 2);
                    if (t > 0 && t < 120) sd.Temperature = t;
                }
            }
            catch (Exception) { }
        }
    }
}
