using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    internal sealed class VolumeInfo
    {
        public string GuidPath = "";
        public List<string> MountPoints = new List<string>();

        public string Label
        {
            get { return MountPoints.Count > 0 ? MountPoints[0].TrimEnd('\\') : L.T("(bez písmene)", "(no letter)"); }
        }
    }

    internal sealed class DiskInfo
    {
        public int Number = -1;
        public string DevicePath = "";
        public bool IsImageFile;
        public string Model = "";
        public string Serial = "";
        public string Firmware = "";
        // Jak disk popisují samy Windows (za disk v USB rámečku odpovídá můstek rámečku). Na rozdíl od Model a Serial
        // se tyto dva údaje po načtení SMART nemění, takže podle nich jde disk znovu najít po odpojení a připojení.
        public string DescModel = "";
        public string DescSerial = "";
        public bool AtaIdentified;        // Model a Serial pocházejí přímo z disku (příkaz IDENTIFY DEVICE), ne od rámečku
        public int BusType;
        public long Size;
        public int LogicalSector = 512;
        public int PhysicalSector = 512;
        public bool? Rotational;          // true = plotnový disk, false = SSD, null = neznámé
        public int RotationRate;          // otáčky za minutu, 0 = neznámé
        public bool IsSystem;             // disk s Windows
        public bool HostsProgram;         // disk, ze kterého běží tento program
        public UsbLink Usb;               // null = disk není připojen přes USB (nebo se rychlost nepodařilo zjistit)
        public List<VolumeInfo> Volumes = new List<VolumeInfo>();

        /// <summary>Popis rozhraní včetně skutečné rychlosti USB.</summary>
        public string InterfaceName
        {
            get
            {
                if (Usb != null && Usb.Speed >= 0) return Usb.Name;
                return BusName.Length > 0 ? BusName : L.T("neznámé", "unknown");
            }
        }

        public bool? TrimSupported;       // jen u SSD: umí disk uvolňovat bloky příkazem TRIM?

        public bool IsNvme { get { return BusType == 17; } }
        public bool IsSsd { get { return Rotational == false; } }

        public string BusName
        {
            get
            {
                switch (BusType)
                {
                    case 1: return "SCSI";
                    case 2: return "ATAPI";
                    case 3: return "ATA";
                    case 7: return "USB";
                    case 8: return "RAID";
                    case 9: return "iSCSI";
                    case 10: return "SAS";
                    case 11: return "SATA";
                    case 12: return "SD";
                    case 13: return "MMC";
                    case 14: return L.T("virtuální", "virtual");
                    case 15: return L.T("virtuální", "virtual");
                    case 16: return L.T("Prostory úložišť", "Storage Spaces");
                    case 17: return "NVMe";
                    default: return "";
                }
            }
        }

        public string KindName
        {
            get
            {
                if (IsImageFile) return L.T("soubor", "file");
                if (IsNvme) return "SSD";
                if (Rotational == true) return RotationRate > 0 ? "HDD " + RotationRate + L.T(" ot./min", " rpm") : "HDD";
                if (Rotational == false) return "SSD";
                return "disk";
            }
        }

        public string VolumeList
        {
            get
            {
                if (Volumes.Count == 0) return L.T("žádné", "none");
                List<string> names = new List<string>();
                int hidden = 0;
                foreach (VolumeInfo v in Volumes)
                {
                    if (v.MountPoints.Count > 0) names.Add(v.Label); else hidden++;
                }
                if (hidden > 0) names.Add((names.Count > 0 ? "+ " : "") + hidden + L.T(" bez písmene", " without a letter"));
                return string.Join(", ", names.ToArray());
            }
        }

        public string Title
        {
            get
            {
                if (IsImageFile) return L.T("Soubor: ", "File: ") + Model + "  –  " + Fmt.Bytes(Size);
                string s = "Disk " + Number + "  –  " + Model + "  –  " + Fmt.Bytes(Size) + "  –  " + KindName;
                if (BusName.Length > 0 || Usb != null) s += ", " + InterfaceName;
                if (Volumes.Count > 0) s += "  –  " + VolumeList;
                if (IsSystem) s += L.T("  (systémový)", "  (system)");
                return s;
            }
        }

        public override string ToString() { return Title; }

        /// <summary>Změní se, kdykoli se upřesní zobrazované údaje o disku.</summary>
        public string Signature { get { return Title + "|" + Serial + "|" + Firmware; } }

        public static DiskInfo FromImage(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return null;
                DiskInfo d = new DiskInfo();
                d.IsImageFile = true;
                d.DevicePath = fi.FullName;
                d.Model = fi.Name;
                d.LogicalSector = 4096;
                d.PhysicalSector = 4096;
                d.Size = fi.Length / 4096 * 4096;
                d.BusType = -1;
                return d.Size > 0 ? d : null;
            }
            catch (Exception) { return null; }
        }
    }

    internal static class DiskEnumerator
    {
        public static List<DiskInfo> Enumerate()
        {
            List<DiskInfo> list = new List<DiskInfo>();
            for (int n = 0; n < 64; n++)
            {
                DiskInfo d = Probe(n);
                if (d == null) continue;
                d.Usb = UsbProbe.Query(d);
                list.Add(d);
            }
            AssignVolumes(list);
            return list;
        }

        /// <summary>Jen základní údaje o připojených discích, bez rychlosti USB a bez svazků. Slouží k hledání disku po jeho odpojení.</summary>
        public static List<DiskInfo> ProbeAll()
        {
            List<DiskInfo> list = new List<DiskInfo>();
            for (int n = 0; n < 64; n++)
            {
                DiskInfo d = Probe(n);
                if (d != null) list.Add(d);
            }
            return list;
        }

        /// <summary>Základní údaje o disku s daným číslem; null, když tam žádný disk není.</summary>
        public static DiskInfo ProbeNumber(int n)
        {
            return n < 0 ? null : Probe(n);
        }

        static string Str(byte[] b, int off, int limit)
        {
            if (off <= 0 || off >= limit) return "";
            int end = off;
            while (end < limit && b[end] != 0) end++;
            return Encoding.ASCII.GetString(b, off, end - off);
        }

        static DiskInfo Probe(int n)
        {
            string path = @"\\.\PhysicalDrive" + n;
            using (SafeFileHandle h = Native.Open(path, 0, 0))
            {
                if (h.IsInvalid) return null;
                DiskInfo d = new DiskInfo();
                d.Number = n;
                d.DevicePath = path;
                int ret;

                // Popis zařízení (model, sériové číslo, sběrnice)
                byte[] q = new byte[12];
                byte[] o = new byte[1024];
                if (Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, o, out ret) && ret >= 36)
                {
                    string vendorRaw = Str(o, BitConverter.ToInt32(o, 12), ret);
                    string productRaw = Str(o, BitConverter.ToInt32(o, 16), ret);
                    string vendor = vendorRaw.Trim();
                    if (vendor.Length == 0 || vendor == "NVMe" || vendor == "ATA")
                        d.Model = productRaw.Trim();
                    else if (vendorRaw.Length >= 8 && vendorRaw[7] != ' ')
                        d.Model = (vendorRaw + productRaw).Trim();   // USB můstek rozdělil název modelu po 8 znacích
                    else
                        d.Model = vendor + " " + productRaw.Trim();
                    d.Firmware = Str(o, BitConverter.ToInt32(o, 20), ret).Trim();
                    d.Serial = Str(o, BitConverter.ToInt32(o, 24), ret).Trim();
                    d.BusType = BitConverter.ToInt32(o, 28);
                    // Přes USB hlásí verzi firmwaru můstek v rámečku, ne disk. Skutečnou verzi doplní až čtení SMART.
                    if (d.BusType == 7) d.Firmware = "";
                }
                d.DescModel = d.Model;
                d.DescSerial = d.Serial;
                if (d.Model.Length == 0) d.Model = L.T("Neznámý disk", "Unknown disk");

                // Velikost
                byte[] g = new byte[64];
                if (Native.Ioctl(h, Native.IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, g, out ret) && ret >= 32)
                {
                    d.LogicalSector = BitConverter.ToInt32(g, 20);
                    d.Size = BitConverter.ToInt64(g, 24);
                }
                if (d.Size <= 0) return null;   // např. prázdná čtečka karet
                if (d.LogicalSector <= 0) d.LogicalSector = 512;
                d.PhysicalSector = d.LogicalSector;

                // Velikost fyzického sektoru
                q = new byte[12];
                Native.Put32(q, 0, 6);
                if (Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, o, out ret) && ret >= 24)
                {
                    int phys = BitConverter.ToInt32(o, 20);
                    if (phys >= d.LogicalSector && phys <= 65536) d.PhysicalSector = phys;
                }

                // Plotnový disk, nebo SSD?
                q = new byte[12];
                Native.Put32(q, 0, 7);
                if (Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, o, out ret) && ret >= 9)
                    d.Rotational = o[8] != 0;
                if (d.IsNvme) d.Rotational = false;

                // Podpora TRIM
                q = new byte[12];
                Native.Put32(q, 0, 8);
                if (Native.Ioctl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, q, o, out ret) && ret >= 9)
                    d.TrimSupported = o[8] != 0;
                return d;
            }
        }

        /// <summary>Zjistí, které svazky (písmena jednotek) leží na kterém disku.</summary>
        public static void AssignVolumes(List<DiskInfo> disks)
        {
            foreach (DiskInfo d in disks)
            {
                d.Volumes = new List<VolumeInfo>();
                d.IsSystem = false;
                d.HostsProgram = false;
            }
            string sysRoot = "", exeRoot = "";
            try { sysRoot = Path.GetPathRoot(Environment.SystemDirectory).ToUpperInvariant(); } catch (Exception) { }
            try { exeRoot = Path.GetPathRoot(Application.ExecutablePath).ToUpperInvariant(); } catch (Exception) { }

            StringBuilder sb = new StringBuilder(300);
            IntPtr find = Native.FindFirstVolume(sb, sb.Capacity);
            if (find == Native.INVALID_HANDLE_VALUE) return;
            try
            {
                do
                {
                    string vol = sb.ToString();
                    VolumeInfo v = new VolumeInfo();
                    v.GuidPath = vol;
                    v.MountPoints = GetMountPoints(vol);
                    foreach (int num in GetVolumeDisks(vol.TrimEnd('\\')))
                    {
                        foreach (DiskInfo d in disks)
                        {
                            if (d.Number != num) continue;
                            d.Volumes.Add(v);
                            foreach (string mp in v.MountPoints)
                            {
                                string up = mp.ToUpperInvariant();
                                if (sysRoot.Length > 0 && up == sysRoot) d.IsSystem = true;
                                if (exeRoot.Length > 0 && up == exeRoot) d.HostsProgram = true;
                            }
                        }
                    }
                }
                while (Native.FindNextVolume(find, sb, sb.Capacity));
            }
            finally { Native.FindVolumeClose(find); }

            foreach (DiskInfo d in disks)
                d.Volumes.Sort(delegate(VolumeInfo a, VolumeInfo b) { return string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase); });
        }

        static List<string> GetMountPoints(string volume)
        {
            List<string> res = new List<string>();
            char[] buf = new char[2048];
            int len;
            if (!Native.GetVolumePathNamesForVolumeName(volume, buf, buf.Length, out len)) return res;
            string all = new string(buf, 0, Math.Min(len, buf.Length));
            foreach (string s in all.Split('\0'))
                if (s.Length > 0) res.Add(s);
            return res;
        }

        static List<int> GetVolumeDisks(string volumeNoSlash)
        {
            List<int> res = new List<int>();
            using (SafeFileHandle h = Native.Open(volumeNoSlash, 0, 0))
            {
                if (h.IsInvalid) return res;
                byte[] o = new byte[8 + 24 * 32];
                int ret;
                if (!Native.Ioctl(h, Native.IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, o, out ret) || ret < 8) return res;
                int count = BitConverter.ToInt32(o, 0);
                for (int i = 0; i < count && 8 + i * 24 + 24 <= ret; i++)
                {
                    int num = BitConverter.ToInt32(o, 8 + i * 24);
                    if (!res.Contains(num)) res.Add(num);
                }
            }
            return res;
        }
    }

    /// <summary>
    /// Pozná tentýž fyzický disk i poté, co se odpojil a znovu připojil. Windows mu při tom mohou dát jiné číslo
    /// a jeho původní číslo může dostat jiný disk, proto se disk nikdy nehledá podle čísla.
    /// </summary>
    internal static class DiskIdentity
    {
        /// <summary>Shoduje se to, co o disku hlásí Windows: model, sériové číslo, kapacita, velikost sektoru a sběrnice.</summary>
        static bool SameDescriptor(DiskInfo d, DiskInfo c)
        {
            return c.Size == d.Size && c.LogicalSector == d.LogicalSector && c.BusType == d.BusType &&
                   c.DescModel == d.DescModel && c.DescSerial == d.DescSerial;
        }

        /// <summary>Shoduje se i to, co o sobě říká přímo disk (model a sériové číslo z příkazu IDENTIFY DEVICE).</summary>
        static bool SameAta(DiskInfo d, DiskInfo c)
        {
            if (!c.AtaIdentified) new SmartReader(c).Read();
            return c.AtaIdentified && c.Model == d.Model && c.Serial == d.Serial;
        }

        /// <summary>Je <paramref name="c"/> (čerstvě zjištěný disk) tímtéž diskem jako <paramref name="d"/>?</summary>
        public static bool Same(DiskInfo d, DiskInfo c)
        {
            if (!SameDescriptor(d, c)) return false;
            return !d.AtaIdentified || SameAta(d, c);
        }

        /// <summary>
        /// Najde mezi připojenými disky ten, který je tímtéž diskem jako <paramref name="d"/>. Vrací null, když
        /// připojený není. Když by vyhovovalo víc disků, vrací také null a nastaví <paramref name="ambiguous"/>.
        /// </summary>
        public static DiskInfo Find(DiskInfo d, out bool ambiguous)
        {
            ambiguous = false;
            DiskInfo found = null;
            foreach (DiskInfo c in DiskEnumerator.ProbeAll())
            {
                if (!Same(d, c)) continue;
                if (found != null) { ambiguous = true; return null; }
                found = c;
            }
            if (found != null) found.Usb = UsbProbe.Query(found);
            return found;
        }

        /// <summary>Je disk pořád tam, kde ho program naposledy viděl?</summary>
        public static bool StillThere(DiskInfo d)
        {
            if (d.IsImageFile) return File.Exists(d.DevicePath);
            DiskInfo c = DiskEnumerator.ProbeNumber(d.Number);
            return c != null && Same(d, c);
        }

        /// <summary>Jde disk poznat podle sériového čísla? Bez něj se po odpojení nepokračuje v zápisu.</summary>
        public static bool HasSerial(DiskInfo d)
        {
            return d.AtaIdentified ? d.Serial.Length > 0 : d.DescSerial.Length > 0;
        }

        /// <summary>Převezme adresu (číslo a cestu), kterou disku daly Windows po opětovném připojení.</summary>
        public static void Adopt(DiskInfo d, DiskInfo found)
        {
            d.Number = found.Number;
            d.DevicePath = found.DevicePath;
            d.Usb = found.Usb;
        }

        /// <summary>Chyby, kterými Windows hlásí, že zařízení zmizelo.</summary>
        public static bool GoneCode(int code)
        {
            return code == 2 || code == 3 || code == 6 || code == 21 || code == 55 || code == 433 || code == 1006 || code == 1167;
        }
    }

    /// <summary>Drží odpojené svazky po dobu testu zápisu.</summary>
    internal sealed class DiskLock : IDisposable
    {
        readonly List<SafeFileHandle> handles = new List<SafeFileHandle>();
        public void Add(SafeFileHandle h) { handles.Add(h); }
        public void Dispose()
        {
            foreach (SafeFileHandle h in handles)
                try { h.Dispose(); } catch (Exception) { }
            handles.Clear();
        }
    }

    internal static class DiskPrep
    {
        /// <summary>
        /// Připraví disk na přímý zápis: odpojí všechny svazky a smaže tabulku oddílů.
        /// Windows jinak zápis do oblasti připojeného svazku odmítnou.
        /// </summary>
        public static DiskLock PrepareForWrite(DiskInfo disk, out string error)
        {
            error = null;
            List<DiskInfo> one = new List<DiskInfo>();
            one.Add(disk);
            DiskEnumerator.AssignVolumes(one);
            if (disk.IsSystem) { error = L.T("Na tomto disku je systém Windows – test zápisu na něm nelze spustit.", "This disk holds Windows – a write test cannot be run on it."); return null; }
            if (disk.HostsProgram) { error = L.T("Z tohoto disku je spuštěn tento program – test zápisu na něm nelze spustit.", "This program runs from this disk – a write test cannot be run on it."); return null; }

            DiskLock lk = new DiskLock();
            const uint rw = Native.GENERIC_READ | Native.GENERIC_WRITE;
            int ret;
            foreach (VolumeInfo v in disk.Volumes)
            {
                SafeFileHandle h = Native.Open(v.GuidPath.TrimEnd('\\'), rw, 0);
                if (h.IsInvalid)
                {
                    error = L.T("Svazek ", "Volume ") + v.Label + L.T(" se nepodařilo otevřít: ", " could not be opened: ") + Native.ErrorText(Marshal.GetLastWin32Error());
                    lk.Dispose();
                    return null;
                }
                lk.Add(h);
                Native.Ioctl(h, Native.FSCTL_LOCK_VOLUME, null, null, out ret);   // nepovinné, když se nepodaří, odpojíme vynuceně
                if (!Native.Ioctl(h, Native.FSCTL_DISMOUNT_VOLUME, null, null, out ret))
                {
                    error = L.T("Svazek ", "Volume ") + v.Label + L.T(" se nepodařilo odpojit (pravděpodobně jej používá systém): ", " could not be dismounted (it is probably in use by the system): ")
                        + Native.ErrorText(Marshal.GetLastWin32Error());
                    lk.Dispose();
                    return null;
                }
            }

            using (SafeFileHandle hd = Native.Open(disk.DevicePath, rw, 0))
            {
                if (hd.IsInvalid)
                {
                    error = L.T("Disk se nepodařilo otevřít pro zápis: ", "The disk could not be opened for writing: ") + Native.ErrorText(Marshal.GetLastWin32Error());
                    lk.Dispose();
                    return null;
                }
                Native.Ioctl(hd, Native.IOCTL_DISK_DELETE_DRIVE_LAYOUT, null, null, out ret);
                Native.Ioctl(hd, Native.IOCTL_DISK_UPDATE_PROPERTIES, null, null, out ret);
            }
            return lk;
        }

        public static void UpdateProperties(SafeFileHandle disk)
        {
            int ret;
            Native.Ioctl(disk, Native.IOCTL_DISK_UPDATE_PROPERTIES, null, null, out ret);
        }
    }

    /// <summary>Měří vytížení disku (aktivní čas v %) stejně jako Správce úloh.</summary>
    internal sealed class LoadSampler : IDisposable
    {
        readonly DiskInfo disk;
        SafeFileHandle handle;
        string openedPath;
        long lastIdle, lastQuery, lastRead, lastWritten;
        bool hasLast;

        public float ActivePercent = -1;
        public double ReadBps, WriteBps;
        /// <summary>Poslední měření se nepovedlo, protože disk není připojen (nebo se právě připojuje znovu).</summary>
        public bool Lost;

        public LoadSampler(DiskInfo d)
        {
            disk = d;
        }

        void Close()
        {
            if (handle != null) { handle.Dispose(); handle = null; }
            hasLast = false;
        }

        public bool Sample()
        {
            if (disk.IsImageFile) return false;
            // Po odpojení disku je starý popisovač k ničemu a disk může mít jiné číslo, proto se otevírá znovu.
            string path = disk.DevicePath;
            if (handle == null || path != openedPath)
            {
                Close();
                openedPath = path;
                handle = Native.Open(path, 0, 0);
                if (handle.IsInvalid)
                {
                    Lost = DiskIdentity.GoneCode(Marshal.GetLastWin32Error());
                    Close();
                    return false;
                }
            }
            byte[] o = new byte[96];
            int ret;
            if (!Native.Ioctl(handle, Native.IOCTL_DISK_PERFORMANCE, null, o, out ret) || ret < 64)
            {
                Lost = DiskIdentity.GoneCode(Marshal.GetLastWin32Error());
                if (Lost) Close();
                return false;
            }
            Lost = false;
            long read = BitConverter.ToInt64(o, 0);
            long written = BitConverter.ToInt64(o, 8);
            long idle = BitConverter.ToInt64(o, 32);
            long query = BitConverter.ToInt64(o, 56);
            bool ok = false;
            if (hasLast && query > lastQuery)
            {
                double dq = query - lastQuery;
                double active = 100.0 * (1.0 - (idle - lastIdle) / dq);
                if (active < 0) active = 0;
                if (active > 100) active = 100;
                ActivePercent = (float)active;
                double sec = dq / 1e7;
                ReadBps = Math.Max(0, (read - lastRead) / sec);
                WriteBps = Math.Max(0, (written - lastWritten) / sec);
                ok = true;
            }
            lastIdle = idle; lastQuery = query; lastRead = read; lastWritten = written;
            hasLast = true;
            return ok;
        }

        public void Dispose()
        {
            Close();
        }
    }
}
