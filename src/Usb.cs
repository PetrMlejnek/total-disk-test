using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TotalDiskTest
{
    /// <summary>Skutečně vyjednaná rychlost USB připojení disku.</summary>
    internal sealed class UsbLink
    {
        public int Speed = -1;              // 0 = low, 1 = full, 2 = high (USB 2.0), 3 = SuperSpeed, 4 = SuperSpeed+
        public bool CapabilityKnown;
        public bool SuperSpeedCapable;      // zařízení umí USB 3, i když teď běží pomaleji
        public string DeviceId;             // identifikátor zařízení USB (čipu rámečku); dva disky se stejným sdílejí jeden rámeček. Nezobrazuje se, obsahuje sériové číslo.

        public bool IsSlow { get { return Speed >= 0 && Speed < 3; } }

        public string Name
        {
            get
            {
                switch (Speed)
                {
                    case 0: return L.T("USB 1.x (1,5 Mb/s)", "USB 1.x (1.5 Mb/s)");
                    case 1: return "USB 1.1 (12 Mb/s)";
                    case 2: return "USB 2.0 (480 Mb/s)";
                    case 3: return "USB 3 (5 Gb/s)";
                    case 4: return L.T("USB 3.1/3.2 (10 Gb/s a více)", "USB 3.1/3.2 (10 Gb/s or more)");
                    default: return "USB";
                }
            }
        }

        /// <summary>
        /// Přibližná přenosová rychlost dosažitelná v praxi (bajty za sekundu). U USB 2.0 je to odhad, ne strop:
        /// teoreticky se vejde asi 53 MB/s, běžné můstky dávají 30 až 45 MB/s (změřeno 42 MB/s při zápisu na pevný
        /// disk přes adaptér IDE na USB 2.0). Texty proto říkají „kolem“, ne „nejvýš“.
        /// </summary>
        public double PracticalSpeed
        {
            get
            {
                switch (Speed)
                {
                    case 0: return 0.15e6;
                    case 1: return 1e6;
                    case 2: return 40e6;
                    default: return 0;
                }
            }
        }
    }

    internal static class UsbProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_Size(out int pulLen, ref Guid interfaceClassGuid, string pDeviceID, int ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List(ref Guid interfaceClassGuid, string pDeviceID, [Out] char[] buffer, int bufferLen, int ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_Property(string pszDeviceInterface, ref DEVPROPKEY propertyKey,
            out int propertyType, [Out] byte[] propertyBuffer, ref int propertyBufferSize, int ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNode(out int pdnDevInst, string pDeviceID, int ulFlags);

        [DllImport("cfgmgr32.dll")]
        static extern int CM_Get_Parent(out int pdnDevInst, int dnDevInst, int ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID(int dnDevInst, [Out] char[] buffer, int bufferLen, int ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_Registry_Property(int dnDevInst, int ulProperty, out int pulRegDataType,
            [Out] byte[] buffer, ref int pulLength, int ulFlags);

        static Guid GuidDisk = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");
        static Guid GuidHub = new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");

        const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
        const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX = 0x00220448;
        const uint IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 = 0x0022045C;
        const int CM_DRP_ADDRESS = 0x1D;

        /// <summary>Vrátí údaje o USB připojení disku, nebo null, když disk přes USB připojen není.</summary>
        public static UsbLink Query(DiskInfo d)
        {
            if (d.IsImageFile || d.IsNvme && d.BusType != 7) return null;
            try { return QueryCore(d); }
            catch (Exception) { return null; }
        }

        static UsbLink QueryCore(DiskInfo d)
        {
            string iface = FindDiskInterface(d.Number);
            if (iface == null) return null;
            string inst = InstanceIdOf(iface);
            if (inst == null) return null;
            int dn;
            if (CM_Locate_DevNode(out dn, inst, 0) != 0) return null;

            // Stoupáme stromem zařízení, dokud nenarazíme na uzel, jehož rodičem je USB rozbočovač.
            for (int depth = 0; depth < 12; depth++)
            {
                int parent;
                if (CM_Get_Parent(out parent, dn, 0) != 0) return null;
                string parentId = DeviceId(parent);
                if (parentId == null) return null;
                string hub = FirstInterface(ref GuidHub, parentId);
                if (hub != null)
                {
                    int port = Address(dn);
                    if (port <= 0) return null;
                    UsbLink link = QueryHub(hub, port);
                    if (link != null) link.DeviceId = DeviceId(dn);
                    return link;
                }
                dn = parent;
            }
            return null;
        }

        static string[] Interfaces(ref Guid guid, string deviceId)
        {
            int len;
            if (CM_Get_Device_Interface_List_Size(out len, ref guid, deviceId, 0) != 0 || len <= 1) return new string[0];
            char[] buf = new char[len + 2];
            if (CM_Get_Device_Interface_List(ref guid, deviceId, buf, buf.Length, 0) != 0) return new string[0];
            return new string(buf).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static string FirstInterface(ref Guid guid, string deviceId)
        {
            string[] list = Interfaces(ref guid, deviceId);
            return list.Length > 0 ? list[0] : null;
        }

        static string FindDiskInterface(int diskNumber)
        {
            foreach (string path in Interfaces(ref GuidDisk, null))
            {
                using (SafeFileHandle h = Native.Open(path, 0, 0))
                {
                    if (h.IsInvalid) continue;
                    byte[] o = new byte[12];
                    int ret;
                    if (!Native.Ioctl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, o, out ret) || ret < 12) continue;
                    if (BitConverter.ToInt32(o, 4) == diskNumber) return path;
                }
            }
            return null;
        }

        static string InstanceIdOf(string iface)
        {
            DEVPROPKEY key = new DEVPROPKEY();
            key.fmtid = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57");
            key.pid = 256;                                   // DEVPKEY_Device_InstanceId
            byte[] buf = new byte[1024];
            int size = buf.Length, type;
            try
            {
                if (CM_Get_Device_Interface_Property(iface, ref key, out type, buf, ref size, 0) == 0 && size >= 4)
                {
                    string s = System.Text.Encoding.Unicode.GetString(buf, 0, size).TrimEnd('\0');
                    if (s.Length > 0) return s;
                }
            }
            catch (EntryPointNotFoundException) { }      // Windows 7 tuto funkci nemají; poslouží záložní postup níže
            // Záložní postup: identifikátor zařízení se dá odvodit z cesty rozhraní.
            string p = iface;
            if (p.StartsWith(@"\\?\")) p = p.Substring(4);
            int i = p.LastIndexOf("#{");
            if (i <= 0) return null;
            return p.Substring(0, i).Replace('#', '\\');
        }

        static string DeviceId(int devInst)
        {
            char[] buf = new char[512];
            if (CM_Get_Device_ID(devInst, buf, buf.Length, 0) != 0) return null;
            string s = new string(buf);
            int z = s.IndexOf('\0');
            return z >= 0 ? s.Substring(0, z) : s;
        }

        static int Address(int devInst)
        {
            byte[] buf = new byte[4];
            int len = 4, type;
            if (CM_Get_DevNode_Registry_Property(devInst, CM_DRP_ADDRESS, out type, buf, ref len, 0) != 0) return -1;
            return BitConverter.ToInt32(buf, 0);
        }

        static UsbLink QueryHub(string hubPath, int port)
        {
            using (SafeFileHandle h = Native.Open(hubPath, Native.GENERIC_WRITE, 0))
            {
                if (h.IsInvalid) return null;
                byte[] b = new byte[35 + 11 * 32];
                Native.Put32(b, 0, (uint)port);
                int ret;
                if (!Native.Ioctl(h, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX, b, b, out ret) || ret < 35) return null;
                UsbLink link = new UsbLink();
                link.Speed = b[23];

                byte[] v2 = new byte[16];
                Native.Put32(v2, 0, (uint)port);
                Native.Put32(v2, 4, 16);
                Native.Put32(v2, 8, 4);                      // rozumíme protokolu USB 3
                if (Native.Ioctl(h, IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2, v2, v2, out ret) && ret >= 16)
                {
                    uint flags = BitConverter.ToUInt32(v2, 12);
                    link.CapabilityKnown = true;
                    link.SuperSpeedCapable = (flags & 2) != 0;
                    if ((flags & 4) != 0) link.Speed = 4;
                    else if ((flags & 1) != 0 && link.Speed < 3) link.Speed = 3;
                }
                return link;
            }
        }
    }
}
