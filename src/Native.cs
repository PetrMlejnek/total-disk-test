using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    /// <summary>Volání Windows API pro přímý přístup k diskům.</summary>
    /// <summary>Průběh testu na tlačítku programu v hlavním panelu (Windows 7 a novější) a jeho zablikání po doběhnutí.</summary>
    internal static class Taskbar
    {
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
            void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
            void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
            void SetProgressState(IntPtr hwnd, int flags);
        }

        [ComImport, Guid("56fdf344-fd6d-11d0-958a-006097c9a090"), ClassInterface(ClassInterfaceType.None)]
        class TaskbarList { }

        [StructLayout(LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

        [DllImport("user32.dll")]
        static extern bool FlashWindowEx(ref FLASHWINFO info);

        static ITaskbarList3 list;
        static bool failed;
        static int lastState = -1, lastValue = -1;

        /// <summary>Stav: 0 = bez ukazatele, 2 = běží (zeleně), 4 = běží a našly se chyby (červeně). Hodnota je 0 až 1000.</summary>
        public static void Progress(IntPtr hwnd, int state, int value)
        {
            if (failed || (state == lastState && value == lastValue)) return;
            try
            {
                if (list == null) { list = (ITaskbarList3)new TaskbarList(); list.HrInit(); }
                if (state != lastState) list.SetProgressState(hwnd, state);
                if (state != 0) list.SetProgressValue(hwnd, (ulong)Math.Max(0, Math.Min(1000, value)), 1000);
                lastState = state; lastValue = value;
            }
            catch (Exception) { failed = true; }      // starší Windows nebo prostředí bez hlavního panelu: ukazatel se prostě nezobrazí
        }

        /// <summary>Tlačítko v hlavním panelu bliká, dokud se uživatel k oknu nevrátí. Je-li okno v popředí, nestane se nic.</summary>
        public static void Flash(IntPtr hwnd)
        {
            try
            {
                FLASHWINFO f = new FLASHWINFO();
                f.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
                f.hwnd = hwnd;
                f.dwFlags = 3 | 12;         // titulek i tlačítko, do návratu okna do popředí
                f.uCount = uint.MaxValue;
                FlashWindowEx(ref f);
            }
            catch (Exception) { }
        }
    }

    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_NO_BUFFERING = 0x20000000;
        public const uint FILE_FLAG_SEQUENTIAL_SCAN = 0x08000000;

        public const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        public const uint IOCTL_STORAGE_MANAGE_DATA_SET_ATTRIBUTES = 0x002D9404;
        public const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0;
        public const uint IOCTL_DISK_PERFORMANCE = 0x00070020;
        public const uint IOCTL_DISK_DELETE_DRIVE_LAYOUT = 0x0007C100;
        public const uint IOCTL_DISK_UPDATE_PROPERTIES = 0x00070140;
        public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
        public const uint IOCTL_ATA_PASS_THROUGH = 0x0004D02C;
        public const uint IOCTL_SCSI_PASS_THROUGH = 0x0004D004;
        public const uint SMART_RCV_DRIVE_DATA = 0x0007C088;
        public const uint FSCTL_LOCK_VOLUME = 0x00090018;
        public const uint FSCTL_DISMOUNT_VOLUME = 0x00090020;

        public const uint MEM_COMMIT = 0x1000;
        public const uint MEM_RESERVE = 0x2000;
        public const uint MEM_RELEASE = 0x8000;
        public const uint PAGE_READWRITE = 0x04;

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;

        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode,
            byte[] lpInBuffer, int nInBufferSize, byte[] lpOutBuffer, int nOutBufferSize,
            out int lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ReadFile(SafeFileHandle hFile, IntPtr lpBuffer, int nNumberOfBytesToRead,
            out int lpNumberOfBytesRead, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WriteFile(SafeFileHandle hFile, IntPtr lpBuffer, int nNumberOfBytesToWrite,
            out int lpNumberOfBytesWritten, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetFilePointerEx(SafeFileHandle hFile, long liDistanceToMove,
            out long lpNewFilePointer, uint dwMoveMethod);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FlushFileBuffers(SafeFileHandle hFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll")]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        public static extern void CopyMemory(IntPtr dest, IntPtr src, UIntPtr count);

        /// <summary>Vrací počet bajtů od začátku, které se v obou oblastech shodují.</summary>
        [DllImport("ntdll.dll")]
        public static extern UIntPtr RtlCompareMemory(IntPtr a, IntPtr b, UIntPtr count);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern uint GetFinalPathNameByHandle(SafeFileHandle hFile, [Out] StringBuilder lpszFilePath, int cchFilePath, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr FindFirstVolume([Out] StringBuilder lpszVolumeName, int cchBufferLength);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FindNextVolume(IntPtr hFindVolume, [Out] StringBuilder lpszVolumeName, int cchBufferLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FindVolumeClose(IntPtr hFindVolume);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetVolumePathNamesForVolumeName(string lpszVolumeName,
            [Out] char[] lpszVolumePathNames, int cchBufferLength, out int lpcchReturnLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadImage(IntPtr hInstance, IntPtr name, uint type, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Otevře zařízení nebo soubor se sdílením pro čtení i zápis.</summary>
        public static SafeFileHandle Open(string path, uint access, uint flags)
        {
            return CreateFile(path, access, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, flags, IntPtr.Zero);
        }

        public static bool Ioctl(SafeFileHandle h, uint code, byte[] input, byte[] output, out int returned)
        {
            return DeviceIoControl(h, code, input, input == null ? 0 : input.Length,
                output, output == null ? 0 : output.Length, out returned, IntPtr.Zero);
        }

        public static string ErrorText(int code)
        {
            return new Win32Exception(code).Message + L.T(" (kód ", " (code ") + code + ")";
        }

        public static void Put16(byte[] b, int o, int v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8);
        }

        public static void Put32(byte[] b, int o, uint v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
        }

        public static void Put64(byte[] b, int o, ulong v)
        {
            Put32(b, o, (uint)v); Put32(b, o + 4, (uint)(v >> 32));
        }

        /// <summary>Posune ukazatel o daný počet bajtů. Náhrada za IntPtr.Add, které .NET Framework 3.5 (varianta pro Windows 7) nemá.</summary>
        public static IntPtr Add(IntPtr p, int offset)
        {
            return IntPtr.Size == 8 ? new IntPtr(p.ToInt64() + offset) : new IntPtr(p.ToInt32() + offset);
        }

        /// <summary>Vynuluje stopky a znovu je spustí. Náhrada za Stopwatch.Restart, které .NET Framework 3.5 nemá.</summary>
        public static void Restart(System.Diagnostics.Stopwatch sw)
        {
            sw.Reset();
            sw.Start();
        }
    }

    /// <summary>
    /// Ikona programu v okně. Bere se z ikony vložené do souboru exe (app.ico), aby v něm nebyla dvakrát.
    /// Windows ji načtou zvlášť v malé velikosti (záhlaví okna) a ve velké (hlavní panel, přepínání oken),
    /// takže se nikde nezmenšuje a zůstává ostrá.
    /// </summary>
    internal static class AppIcon
    {
        static IntPtr small, big;
        static bool loaded;

        /// <summary>
        /// Nastaví oknu ikonu programu. Volá se až po vytvoření okna (po base.CreateHandle), protože Windows Forms
        /// při vytvoření nastavují svou výchozí ikonu. Když program ikonu vloženou nemá, nestane se nic.
        /// </summary>
        public static void Apply(IntPtr window)
        {
            if (!loaded)
            {
                loaded = true;
                IntPtr module = Native.GetModuleHandle(null);
                IntPtr id = new IntPtr(32512);      // pod tímto číslem ukládá překladač C# ikonu z přepínače /win32icon
                const uint ImageIcon = 1;
                small = Native.LoadImage(module, id, ImageIcon, Native.GetSystemMetrics(49), Native.GetSystemMetrics(50), 0);    // SM_CXSMICON, SM_CYSMICON
                big = Native.LoadImage(module, id, ImageIcon, Native.GetSystemMetrics(11), Native.GetSystemMetrics(12), 0);      // SM_CXICON, SM_CYICON
            }
            if (small == IntPtr.Zero || big == IntPtr.Zero || window == IntPtr.Zero) return;
            const int WmSetIcon = 0x0080;
            Native.SendMessage(window, WmSetIcon, IntPtr.Zero, small);      // ICON_SMALL
            Native.SendMessage(window, WmSetIcon, new IntPtr(1), big);      // ICON_BIG
        }
    }

    /// <summary>Formátování velikostí, rychlostí a časů.</summary>
    internal static class Fmt
    {
        public static string Bytes(double b)
        {
            if (b >= 1e12) return (b / 1e12).ToString("0.00") + " TB";
            if (b >= 1e9) return (b / 1e9).ToString("0.0") + " GB";
            if (b >= 1e6) return (b / 1e6).ToString("0") + " MB";
            if (b >= 1e3) return (b / 1e3).ToString("0") + " kB";
            return b.ToString("0") + " B";
        }

        public static string Speed(double bytesPerSecond)
        {
            double mb = bytesPerSecond / 1e6;
            // Velmi pomalý disk (Conner CP-344 zapisoval 33 kB/s) by jinak ukazoval 0,0 MB/s.
            if (bytesPerSecond > 0 && mb < 0.095) return (bytesPerSecond / 1e3).ToString(bytesPerSecond >= 950 ? "0" : "0.0") + " kB/s";
            return mb.ToString(mb >= 100 ? "0" : "0.0") + " MB/s";
        }

        public static string Duration(TimeSpan t)
        {
            if (t.Ticks < 0) t = TimeSpan.Zero;
            int h = (int)t.TotalHours;
            return h + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        /// <summary>Zalomí delší text po slovech na řádky nejvýše dané délky (bubliny a zprávy se samy nezalamují).</summary>
        public static string Wrap(string text, int width)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int col = 0;
            foreach (string word in text.Split(' '))
            {
                if (word.Length == 0) continue;
                if (col > 0 && col + 1 + word.Length > width) { sb.Append("\r\n"); col = 0; }
                if (col > 0) { sb.Append(' '); col++; }
                sb.Append(word);
                col += word.Length;
            }
            return sb.ToString();
        }
    }
}
