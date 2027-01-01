// SPDX-License-Identifier: MIT
// Access to the keyboard's 64-byte feature report through hid.dll.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Rk71
{
    /// <summary>One 64-byte feature report in each direction. Implemented by the real keyboard and by the demo one.</summary>
    public interface ITransport : IDisposable
    {
        string Name { get; }
        bool IsDemo { get; }
        /// <summary>Firmware revision from the USB descriptor (BCD), or 0.</summary>
        int Revision { get; }
        void Set(byte[] report64);
        byte[] Get();
        void Pause(int ms);
    }

    public sealed class HidInfo
    {
        public string Path;
        public ushort Vid, Pid, Revision, UsagePage, Usage, FeatureLength;
    }

    public sealed class HidTransport : ITransport
    {
        public const ushort Vid = 0x0C45;
        public const ushort Pid = 0x8008;

        readonly SafeFileHandle handle;
        readonly HidInfo info;

        HidTransport(SafeFileHandle h, HidInfo i) { handle = h; info = i; }

        public string Name { get { return "RK71 (0C45:8008)"; } }
        public bool IsDemo { get { return false; } }
        public int Revision { get { return info.Revision; } }

        /// <summary>
        /// The configuration interface is the keyboard collection that has a 65-byte feature report.
        /// Windows owns keyboards, so it is opened without read or write access; feature reports still work,
        /// and typed keys cannot be read through this handle.
        /// </summary>
        public static HidTransport Open()
        {
            foreach (HidInfo i in Enumerate(Vid, Pid))
            {
                if (i.FeatureLength != 65) continue;
                SafeFileHandle h = CreateFile(i.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!h.IsInvalid) return new HidTransport(h, i);
                h.Dispose();
            }
            return null;
        }

        public static bool IsPresent()
        {
            foreach (HidInfo i in Enumerate(Vid, Pid)) if (i.FeatureLength == 65) return true;
            return false;
        }

        public void Set(byte[] report64)
        {
            if (report64 == null || report64.Length != 64) throw new ArgumentException("A report is 64 bytes.");
            byte[] b = new byte[65];
            Buffer.BlockCopy(report64, 0, b, 1, 64);
            if (!HidD_SetFeature(handle, b, 65)) throw new KeyboardException("The keyboard did not take a report: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public byte[] Get()
        {
            byte[] b = new byte[65];
            if (!HidD_GetFeature(handle, b, 65)) throw new KeyboardException("The keyboard did not answer: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            byte[] r = new byte[64];
            Buffer.BlockCopy(b, 1, r, 0, 64);
            return r;
        }

        public void Pause(int ms) { System.Threading.Thread.Sleep(ms); }
        public void Dispose() { handle.Dispose(); }

        public static List<HidInfo> Enumerate(ushort vid, ushort pid)
        {
            List<HidInfo> found = new List<HidInfo>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return found;
            try
            {
                InterfaceData d = new InterfaceData();
                d.Size = Marshal.SizeOf(typeof(InterfaceData));
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    int need;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    string path;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, need, out need, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (path.IndexOf(string.Format("vid_{0:x4}&pid_{1:x4}", vid, pid), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    HidInfo info = Describe(path);
                    if (info != null) found.Add(info);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return found;
        }

        static HidInfo Describe(string path)
        {
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                Attributes a = new Attributes(); a.Size = Marshal.SizeOf(typeof(Attributes));
                IntPtr p;
                if (!HidD_GetAttributes(h, ref a) || !HidD_GetPreparsedData(h, out p)) return null;
                Caps c; HidP_GetCaps(p, out c); HidD_FreePreparsedData(p);
                HidInfo i = new HidInfo();
                i.Path = path; i.Vid = a.Vid; i.Pid = a.Pid; i.Revision = a.Version;
                i.Usage = c.Usage; i.UsagePage = c.UsagePage; i.FeatureLength = c.FeatureLength;
                return i;
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct Attributes { public int Size; public ushort Vid, Pid, Version; }
        [StructLayout(LayoutKind.Sequential)]
        struct Caps
        {
            public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attributes a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out Caps c);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref InterfaceData o);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref InterfaceData d, IntPtr b, int n, out int need, IntPtr x);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr s, uint mode, uint flags, IntPtr t);
    }
}
