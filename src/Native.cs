using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    /// <summary>Volání Windows API pro přímý přístup k diskům.</summary>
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

    /// <summary>Barvy rozhraní.</summary>
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(243, 245, 248);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(208, 214, 221);
        public static readonly Color Grid = Color.FromArgb(232, 235, 239);
        public static readonly Color Text = Color.FromArgb(32, 36, 42);
        public static readonly Color Muted = Color.FromArgb(100, 108, 119);
        public static readonly Color Good = Color.FromArgb(43, 150, 64);
        public static readonly Color Warn = Color.FromArgb(214, 143, 0);
        public static readonly Color Bad = Color.FromArgb(208, 44, 45);
        public static readonly Color Gray = Color.FromArgb(134, 142, 150);
        public static readonly Color Accent = Color.FromArgb(28, 126, 214);
        public static readonly Color CellNone = Color.FromArgb(225, 229, 234);
        public static readonly Color CellOk = Color.FromArgb(64, 192, 87);
        public static readonly Color CellSlow = Color.FromArgb(250, 176, 5);
        public static readonly Color CellBad = Color.FromArgb(224, 49, 49);
        public static readonly Color CellNow = Color.FromArgb(28, 126, 214);
        public static readonly Color RowWarn = Color.FromArgb(255, 244, 204);
        public static readonly Color RowBad = Color.FromArgb(255, 221, 221);
    }
}
