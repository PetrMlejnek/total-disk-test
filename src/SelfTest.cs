using System;

namespace TotalDiskTest
{
    internal enum SelfTestOutcome { None, Passed, Aborted, Interrupted, Unfinished, Failed }

    /// <summary>
    /// Vlastní test disku (self-test): kontrola, kterou disk provádí sám svou elektronikou.
    /// Tady je, co disk umí, co právě běží a jak dopadl poslední test. Údaje pocházejí z disku, program je jen čte.
    /// </summary>
    internal sealed class SelfTestInfo
    {
        public bool Supported;
        public bool Running;
        public int PercentDone = -1;            // -1 = disk průběh neuvádí
        public int RunningKind;                 // 1 krátký, 2 rozšířený, 0 = disk to neříká
        public int ShortMinutes;                // doba podle výrobce, 0 = neznámá
        public int ExtendedMinutes;
        public SelfTestOutcome Last = SelfTestOutcome.None;
        public int LastKind;                    // 1 krátký, 2 rozšířený, 0 jiný nebo neznámý
        public long LastHours = -1;             // hodiny provozu, při kterých poslední test skončil
        public bool HoursWrap;                  // disk ATA si pamatuje jen spodních 16 bitů hodin
        public long LastLba = -1;               // první nečitelné místo, -1 = disk ho neuvedl
        public bool LogRead;                    // protokol testů se z disku podařilo přečíst
        public string Note;                     // technický údaj o protokolu pro hlášení chyb, null = žádný

        /// <summary>
        /// Která část testu selhala: 0 disk neuvedl, 1 elektronika, 2 mechanika, 3 čtení dat, 4 známky nárazu,
        /// 5 paměť řadiče, 6 údaje SMART, 7 zálohování paměti, 8 vnitřní záznamy, 9 životnost.
        /// </summary>
        public int LastPart;

        /// <summary>Stavový kód ATA (horní půlbajt bajtu 363 nebo záznamu v protokolu testů).</summary>
        static SelfTestOutcome AtaOutcome(int status, out int part)
        {
            part = 0;
            switch (status)
            {
                case 0: return SelfTestOutcome.Passed;
                case 1: return SelfTestOutcome.Aborted;
                case 2: return SelfTestOutcome.Interrupted;
                case 4: return SelfTestOutcome.Failed;
                case 5: part = 1; return SelfTestOutcome.Failed;
                case 6: part = 2; return SelfTestOutcome.Failed;
                case 7: part = 3; return SelfTestOutcome.Failed;
                case 8: part = 4; return SelfTestOutcome.Failed;
                default: return SelfTestOutcome.Unfinished;
            }
        }

        /// <summary>Kolik z 21 záznamů protokolu 06h není prázdných; 0 i tehdy, když se protokol nepřečetl.</summary>
        public static int AtaLogEntries(byte[] log)
        {
            int entries = 0;
            if (log != null && log.Length >= 512)
                for (int e = 0; e < 21; e++)
                    for (int i = 0; i < 24; i++) if (log[2 + e * 24 + i] != 0) { entries++; break; }
            return entries;
        }

        /// <summary>
        /// Projde kruhový protokol testů od nejnovějšího záznamu dozadu a prázdné záznamy přeskočí: ne každý disk vede
        /// ukazatel na poslední záznam správně. Vrátí true, když našel dokončený test.
        /// </summary>
        static bool WalkAtaLog(SelfTestInfo s, byte[] log, int first, int size, int count, int index, bool wideLba, int statusNow)
        {
            if (index < 1 || index > count) index = count;
            bool newest = true;
            for (int n = 0; n < count; n++, index = index == 1 ? count : index - 1)
            {
                int o = first + (index - 1) * size;
                bool empty = true;
                for (int i = 0; i < size; i++) if (log[o + i] != 0) { empty = false; break; }
                if (empty) continue;
                int st = log[o + 1] >> 4;
                bool isNewest = newest;
                newest = false;
                bool stale = false;
                if (st == 15)       // záznam běžícího testu: řekne jeho druh, výsledek je až v dalším záznamu
                {
                    int running = log[o] & 0x7F;
                    if (s.Running && isNewest && (running == 1 || running == 2)) s.RunningKind = running;
                    // Disk žádný test neprovádí, a přesto nejnovější záznam zůstal ve stavu „běží“: SSD Intel 520 ho po
                    // dokončení nepřepíše. Druh a čas testu jsou v záznamu, výsledek je ve stavovém bajtu disku, který
                    // vždy popisuje poslední test.
                    if (s.Running || !isNewest) continue;
                    stale = true;
                    st = statusNow;
                }
                int part;
                s.Last = AtaOutcome(st, out part);
                s.LastPart = part;
                int kind = log[o] & 0x7F;
                s.LastKind = kind == 1 ? 1 : kind == 2 ? 2 : 0;
                s.LastHours = log[o + 2] | (log[o + 3] << 8);
                // Disk, který záznam nedokončí, do něj nepíše ani použitelný čas: SSD Intel 520 uvedl u dvou testů
                // dvanáct minut po sobě hodnoty 9 655 a 9 678 při 9 670 a 9 671 hodinách provozu. Stáří se proto neuvádí.
                if (stale) s.LastHours = -1;
                long lba = 0;
                for (int b = wideLba ? 5 : 3; b >= 0; b--) lba = (lba << 8) | log[o + 5 + b];
                if (st == 7 && !stale && lba != 0 && lba != (wideLba ? 0xFFFFFFFFFFFFL : 0xFFFFFFFFL)) s.LastLba = lba;
                return true;
            }
            return false;
        }

        /// <param name="data">512 bajtů odpovědi SMART READ DATA.</param>
        /// <param name="log">Protokol vlastních testů (SMART READ LOG, adresa 06h), nebo null, když ho disk či adaptér nedal.</param>
        /// <param name="ranKind">Druh testu spuštěného tímto programem (1, 2), 0 = žádný. Bez protokolu jinak nejde poznat, zda test vůbec běžel.</param>
        /// <param name="ext">Rozšířený protokol testů 07h (READ LOG EXT), nebo null. Použije se, když 06h nic neříká.</param>
        public static SelfTestInfo FromAta(byte[] data, byte[] log, int ranKind, byte[] ext = null)
        {
            SelfTestInfo s = new SelfTestInfo();
            if (data == null || data.Length < 512) return s;
            s.Supported = (data[367] & 0x10) != 0;
            if (!s.Supported) return s;
            s.HoursWrap = true;
            s.ShortMinutes = data[372];
            s.ExtendedMinutes = data[373] == 0xFF ? data[375] | (data[376] << 8) : data[373];
            int status = data[363] >> 4;
            if (status == 15)
            {
                s.Running = true;
                s.RunningKind = ranKind;
                s.PercentDone = Math.Max(0, Math.Min(100, 100 - (data[363] & 0x0F) * 10));
            }

            s.LogRead = log != null && log.Length >= 512;
            s.Note = "06h " + (s.LogRead ? "rev " + (log[0] | (log[1] << 8)) + " idx " + log[508] + " n " + AtaLogEntries(log) : "-") + " st " + data[363].ToString("X2");
            bool extRead = ext != null && ext.Length >= 512;
            if (extRead)
            {
                int used = 0;
                for (int e = 0; e < 19; e++)
                    for (int i = 0; i < 26; i++) if (ext[4 + e * 26 + i] != 0) { used++; break; }
                int xi = ext[2] | (ext[3] << 8);
                s.Note += " 07h rev " + ext[0] + " idx " + xi + " n " + used;
                if (xi >= 1 && xi <= 19)        // začátek nejnovějšího záznamu: druh, stav, hodiny, kontrolní bod, tři bajty čísla sektoru
                    s.Note += " e " + BitConverter.ToString(ext, 4 + (xi - 1) * 26, 8).Replace("-", "");
            }

            // Nejnovější dokončený záznam v protokolu: 21 záznamů po 24 bajtech v kruhu, bajt 508 ukazuje na poslední zapsaný.
            // Ne každý disk vede ukazatel správně, proto se od něj projde celý kruh dozadu a prázdné záznamy se přeskočí.
            bool found = s.LogRead && WalkAtaLog(s, log, 2, 24, 21, log[508], false, status);
            // Rozšířený protokol 07h: 19 záznamů po 26 bajtech, ukazatel má dva bajty a číslo sektoru šest.
            if (!found && extRead)
            {
                found = WalkAtaLog(s, ext, 4, 26, 19, ext[2] | (ext[3] << 8), true, status);
                s.LogRead = true;
            }
            // Bez protokolu zbývá stavový bajt. Jeho nula znamená „bez chyby“ i „nikdy neběžel“, proto se počítá jen po testu spuštěném odsud.
            if (!found && !s.Running && (status != 0 || ranKind != 0))
            {
                int part;
                s.Last = AtaOutcome(status, out part);
                s.LastPart = part;
                s.LastKind = ranKind;
            }
            return s;
        }

        /// <param name="log">Stránka protokolu 06h (Device Self-test), 564 bajtů, nebo null.</param>
        public static SelfTestInfo FromNvme(bool supported, int extendedMinutes, byte[] log)
        {
            SelfTestInfo s = new SelfTestInfo();
            s.Supported = supported;
            if (!supported) return s;
            s.ShortMinutes = 2;                 // norma NVMe: krátký test trvá nejvýš dvě minuty
            s.ExtendedMinutes = extendedMinutes;
            s.LogRead = log != null && log.Length >= 564;
            s.Note = "06h -";
            if (s.LogRead)
            {
                int used = 0;
                for (int i = 0; i < 20; i++) if ((log[4 + i * 28] & 0x0F) != 0x0F) used++;
                s.Note = "06h op " + (log[0] & 0x0F) + " n " + used;
            }
            if (!s.LogRead) return s;
            int op = log[0] & 0x0F;
            if (op != 0)
            {
                s.Running = true;
                s.RunningKind = op == 1 ? 1 : op == 2 ? 2 : 0;
                s.PercentDone = Math.Min(100, log[1] & 0x7F);
            }
            for (int i = 0; i < 20; i++)        // záznamy jsou od nejnovějšího
            {
                int o = 4 + i * 28;
                int result = log[o] & 0x0F, code = log[o] >> 4;
                if (result == 0x0F) continue;   // nepoužitý záznam
                s.LastKind = code == 1 ? 1 : code == 2 ? 2 : 0;
                s.LastHours = (long)BitConverter.ToUInt64(log, o + 4);
                if (result == 0) s.Last = SelfTestOutcome.Passed;
                else if (result == 2) s.Last = SelfTestOutcome.Interrupted;
                else if (result == 5) s.Last = SelfTestOutcome.Unfinished;
                else if (result == 6 || result == 7)
                {
                    s.Last = SelfTestOutcome.Failed;
                    if (result == 7)
                    {
                        int seg = log[o + 1];
                        s.LastPart = seg == 1 ? 5 : seg == 2 || seg == 9 ? 6 : seg == 3 ? 7 : seg == 4 ? 8 : seg >= 5 && seg <= 7 ? 3 : seg == 8 ? 9 : 0;
                    }
                    if ((log[o + 2] & 0x02) != 0) s.LastLba = (long)BitConverter.ToUInt64(log, o + 16);
                }
                else s.Last = SelfTestOutcome.Aborted;     // zastaven příkazem, formátováním, odebráním oddílu…
                break;
            }
            return s;
        }
    }

    /// <summary>Texty k vlastnímu testu disku pro okno, protokol a zprávu.</summary>
    internal static class SelfTestText
    {
        public static string Minutes(int m)
        {
            return m < 90 ? m + " min" : m % 60 == 0 ? (m / 60) + " h" : (m / 60) + " h " + (m % 60) + " min";
        }

        public static string ShortButton(SelfTestInfo s)
        {
            return s != null && s.Supported && s.ShortMinutes > 0
                ? string.Format(L.T("Krátký (asi {0})", "Short (about {0})"), Minutes(s.ShortMinutes))
                : L.T("Krátký", "Short");
        }

        public static string ExtendedButton(SelfTestInfo s)
        {
            return s != null && s.Supported && s.ExtendedMinutes > 0
                ? string.Format(L.T("Rozšířený (asi {0})", "Extended (about {0})"), Minutes(s.ExtendedMinutes))
                : L.T("Rozšířený", "Extended");
        }

        static string Part(int part)
        {
            switch (part)
            {
                case 1: return L.T("elektronika", "electronics");
                case 2: return L.T("mechanika disku", "the disk's mechanics");
                case 3: return L.T("čtení dat", "reading data");
                case 4: return L.T("disk nese známky nárazu nebo pádu", "the disk shows signs of a knock or a fall");
                case 5: return L.T("paměť řadiče", "controller memory");
                case 6: return L.T("údaje SMART", "SMART data");
                case 7: return L.T("zálohování paměti", "memory backup");
                case 8: return L.T("vnitřní záznamy disku", "the disk's internal records");
                case 9: return L.T("životnost", "remaining life");
                default: return L.T("disk neuvedl, která část", "the disk did not say which part");
            }
        }

        /// <summary>Jedna věta o stavu vlastního testu: co běží, nebo jak dopadl poslední.</summary>
        /// <param name="powerOnHours">Hodiny provozu disku, -1 = neznámé.</param>
        public static string Status(SelfTestInfo s, long powerOnHours)
        {
            if (s == null || !s.Supported) return L.T("Tento disk nebo jeho adaptér vlastní test nenabízí.", "This disk or its adapter offers no self-test.");
            if (s.Running)
            {
                string pct = s.PercentDone >= 0 ? s.PercentDone.ToString() : "?";
                return string.Format(s.RunningKind == 1 ? L.T("Běží krátký test: hotovo {0} %.", "Short test running: {0} % done.")
                                   : s.RunningKind == 2 ? L.T("Běží rozšířený test: hotovo {0} %.", "Extended test running: {0} % done.")
                                   : L.T("Běží test: hotovo {0} %.", "Test running: {0} % done."), pct);
            }
            // Nula ve stavu disku znamená „bez chyby“ i „nikdy neběžel“, proto se tu netvrdí, že žádný test neproběhl.
            if (s.Last == SelfTestOutcome.None)
                return s.LogRead ? L.T("Disk nemá zaznamenaný žádný test.", "The disk has no test on record.")
                                 : L.T("Výsledky dřívějších testů se z tohoto disku nedají přečíst.", "Results of earlier tests cannot be read from this disk.");

            string text = s.LastKind == 1 ? L.T("Poslední krátký test: ", "Last short test: ")
                        : s.LastKind == 2 ? L.T("Poslední rozšířený test: ", "Last extended test: ")
                        : L.T("Poslední test: ", "Last test: ");
            switch (s.Last)
            {
                case SelfTestOutcome.Passed: text += L.T("bez chyb", "no errors"); break;
                case SelfTestOutcome.Aborted: text += L.T("zastaven před dokončením", "stopped before it finished"); break;
                case SelfTestOutcome.Interrupted: text += L.T("přerušen vypnutím nebo restartem", "interrupted by a power-off or a reset"); break;
                case SelfTestOutcome.Unfinished: text += L.T("disk ho nedokázal dokončit", "the disk could not finish it"); break;
                default: text += string.Format(L.T("SELHAL – {0}", "FAILED – {0}"), Part(s.LastPart)); break;
            }
            long ago = -1;
            if (powerOnHours >= 0 && s.LastHours >= 0)
                ago = s.HoursWrap ? (powerOnHours - s.LastHours) & 0xFFFF : powerOnHours - s.LastHours;
            // Test nemůže být starší než celý provoz disku: takové stáří znamená, že čas v záznamu neodpovídá hodinám provozu.
            if (ago > powerOnHours) ago = -1;
            if (ago == 0) text += " (" + L.T("v poslední hodině provozu", "within the last power-on hour") + ")";
            else if (ago > 0) text += " (" + string.Format(L.T("před {0} h provozu", "{0} power-on hours ago"), ago.ToString("N0")) + ")";
            text += ".";
            if (s.Last == SelfTestOutcome.Failed && s.LastLba >= 0)
                text += " " + string.Format(L.T("První nečitelné místo: sektor {0}.", "First unreadable place: sector {0}."), s.LastLba.ToString("N0"));
            return text;
        }

        public static string Explain()
        {
            return L.T("Vlastní test (self-test) provádí disk sám svou elektronikou a výsledek si zapíše do vlastní paměti. Krátký prověří elektroniku, mechaniku a malou část povrchu. Rozšířený přečte celý povrch. Data na disku se nemění. Test běží uvnitř disku: program můžete zavřít, ale vypnutí počítače test přeruší. Nespouštějte ho zároveň s testem povrchu, jen by se navzájem zdržovaly.", "The disk runs the self-test itself, with its own electronics, and stores the result in its own memory. The short test checks the electronics, the mechanics and a small part of the surface. The extended test reads the whole surface. The data on the disk is not changed. The test runs inside the disk: you can close the program, but switching the computer off interrupts the test. Do not run it together with a surface test, they would only slow each other down.");
        }
    }
}
