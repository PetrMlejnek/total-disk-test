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

        public SmartReader(DiskInfo d) { disk = d; }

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
            try { ReadCore(sd); }
            catch (Exception ex) { sd.Available = false; sd.Error = ex.Message; }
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
            if (method == M_NONE)
            {
                sd.Error = L.T("Disk nebo jeho USB adaptér neumožňuje čtení SMART.", "The disk or its USB adapter does not allow reading SMART.");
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

                foreach (int m in order)
                {
                    byte[] data = AtaIn(h, m, 0xD0, 0x4F, 0xC2, 0xB0);
                    if (data == null || !LooksLikeSmart(data)) continue;
                    byte[] thr = AtaIn(h, m, 0xD1, 0x4F, 0xC2, 0xB0);
                    method = m;
                    if (!identifyDone)
                    {
                        identifyDone = true;
                        byte[] id = AtaIn(h, m, 0x00, 0x00, 0x00, 0xEC);
                        if (id != null) ParseIdentify(id);
                    }
                    ParseAta(sd, data, thr);
                    sd.Source = MethodName(m);
                    return;
                }
            }

            if (method > 0)
            {
                sd.Error = L.T("SMART data se teď nepodařilo načíst.", "SMART data could not be read right now.");   // přechodná chyba, zkusí se znovu
                return;
            }
            if (ReadNvme(sd)) { method = M_NVME; return; }
            method = M_NONE;
            sd.Error = L.T("Disk nebo jeho USB adaptér neumožňuje čtení SMART.", "The disk or its USB adapter does not allow reading SMART.");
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
        byte[] AtaIn(SafeFileHandle h, int m, byte feature, byte lbaMid, byte lbaHigh, byte command)
        {
            int ret;
            byte[] data = new byte[512];
            if (m == M_ATA)
            {
                // ATA_PASS_THROUGH_EX (64bitové rozložení) + data
                const int HDR = 48;
                byte[] b = new byte[HDR + 512];
                Native.Put16(b, 0, HDR);
                Native.Put16(b, 2, 0x01 | 0x02);          // DRDY_REQUIRED | DATA_IN
                Native.Put32(b, 8, 512);
                Native.Put32(b, 12, 5);                   // časový limit v sekundách
                Native.Put64(b, 24, HDR);
                b[40] = feature; b[41] = 1; b[42] = 1; b[43] = lbaMid; b[44] = lbaHigh; b[45] = 0xA0; b[46] = command;
                if (!Native.Ioctl(h, Native.IOCTL_ATA_PASS_THROUGH, b, b, out ret)) return null;
                if ((b[46] & 0x01) != 0) return null;     // disk ohlásil chybu
                Buffer.BlockCopy(b, HDR, data, 0, 512);
                return data;
            }
            if (m == M_RCV)
            {
                byte[] inb = new byte[32];
                Native.Put32(inb, 0, 512);
                inb[4] = feature; inb[5] = 1; inb[6] = 1; inb[7] = lbaMid; inb[8] = lbaHigh; inb[9] = 0xA0; inb[10] = command;
                inb[12] = (byte)disk.Number;
                byte[] outb = new byte[16 + 512];
                if (!Native.Ioctl(h, Native.SMART_RCV_DRIVE_DATA, inb, outb, out ret)) return null;
                if (outb[4] != 0) return null;
                Buffer.BlockCopy(outb, 16, data, 0, 512);
                return data;
            }
            if (m == M_SAT16 || m == M_SAT12)
            {
                // SCSI_PASS_THROUGH (64bitové rozložení) + sense + data
                const int SPT = 56, SENSE = 32;
                byte[] b = new byte[SPT + SENSE + 512];
                Native.Put16(b, 0, SPT);
                b[6] = (byte)(m == M_SAT16 ? 16 : 12);
                b[7] = SENSE;
                b[8] = 1;                                  // data ze zařízení
                Native.Put32(b, 12, 512);
                Native.Put32(b, 16, 5);
                Native.Put64(b, 24, SPT + SENSE);
                Native.Put32(b, 32, SPT);
                int c = 36;
                if (m == M_SAT16)
                {
                    b[c] = 0x85; b[c + 1] = 0x08; b[c + 2] = 0x0E;
                    b[c + 4] = feature; b[c + 6] = 1; b[c + 8] = 1; b[c + 10] = lbaMid; b[c + 12] = lbaHigh;
                    b[c + 13] = 0xA0; b[c + 14] = command;
                }
                else
                {
                    b[c] = 0xA1; b[c + 1] = 0x08; b[c + 2] = 0x0E;
                    b[c + 3] = feature; b[c + 4] = 1; b[c + 5] = 1; b[c + 6] = lbaMid; b[c + 7] = lbaHigh;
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
                if (ssd && SsdNames.TryGetValue(id, out name)) a.Name = name;
                else a.Name = Names.TryGetValue(id, out name) ? name : "Atribut výrobce (Vendor Specific)";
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
                a.Count = readErrorRate ? (long)(raw >> 32) : low32;

                bool belowThreshold = a.Threshold >= 1 && a.Threshold <= 253 && a.Value >= 1 && a.Value <= 253 && a.Value <= a.Threshold;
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
                // údaj v jiné jednotce než v hodinách (viděno u disku WD10SPZX) a číslo se uvede bez jednotky.
                long limit = sd.PowerOnHours >= 0 ? sd.PowerOnHours + 24 : MaxHours;
                if ((long)(flying.Raw & 0xFFFFFFFF) > limit) flying.RawText = flying.Raw.ToString();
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
            return h <= MaxHours ? h : -1;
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
            foreach (int id in order)
            {
                SmartAttr a = sd.Find(id);
                if (a == null || a.Value < 0 || a.Value > 100) continue;
                sd.LifePercent = a.Value;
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
            Add(sd, "Kritická varování (Critical Warning)", critText, critStatus);
            Add(sd, "Teplota (Composite Temperature)", sd.HasTemperature ? sd.Temperature + " °C" : "—", Health.Good);
            Health spareStatus = spare < spareThr ? Health.Bad : Health.Good;
            if (spareStatus == Health.Bad) sd.Notes.Add(L.T("Rezervní kapacita pod prahem", "Spare capacity below the threshold"));
            Add(sd, "Dostupná rezerva (Available Spare)", spare + " %", spareStatus);
            Add(sd, "Práh dostupné rezervy (Available Spare Threshold)", spareThr + " %", Health.Good);
            Health usedStatus = sd.LifePercent <= LifeBad ? Health.Bad : sd.LifePercent <= LifeCaution ? Health.Caution : Health.Good;
            if (usedStatus == Health.Bad) sd.Notes.Insert(0, LifeNote(sd.LifePercent));
            else if (usedStatus == Health.Caution) sd.Notes.Add(LifeNote(sd.LifePercent));
            Add(sd, "Opotřebení (Percentage Used)", used + " %", usedStatus);
            Add(sd, "Přečtená data (Data Units Read)", Fmt.Bytes(unitsRead * 512000.0), Health.Good);
            Add(sd, "Zapsaná data (Data Units Written)", Fmt.Bytes(unitsWritten * 512000.0), Health.Good);
            Add(sd, "Příkazy čtení (Host Read Commands)", readCmds.ToString("N0"), Health.Good);
            Add(sd, "Příkazy zápisu (Host Write Commands)", writeCmds.ToString("N0"), Health.Good);
            Add(sd, "Doba zatížení řadiče (Controller Busy Time)", busy.ToString("N0") + " min", Health.Good);
            Add(sd, "Počet zapnutí (Power Cycles)", cycles.ToString("N0"), Health.Good);
            Add(sd, "Hodiny provozu (Power On Hours)", hours.ToString("N0") + " h", Health.Good);
            Add(sd, "Nekorektní vypnutí (Unsafe Shutdowns)", unsafeShutdowns.ToString("N0"), Health.Good);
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
            Add(sd, "Chyby integrity dat (Media and Data Integrity Errors)", mediaErrors.ToString("N0"), mediaStatus);
            Add(sd, "Záznamy v protokolu chyb (Error Log Entries)", errorEntries.ToString("N0"), Health.Good);

            sd.Available = true;
            sd.Source = "NVMe";
            sd.Health = Health.Good;
            foreach (SmartAttr a in sd.Attrs)
                if (a.Status > sd.Health) sd.Health = a.Status;
        }

        static void Add(SmartData sd, string name, string value, Health status)
        {
            SmartAttr a = new SmartAttr();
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
