using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RedragonM917Pro
{
    public enum ConnectionMode
    {
        Disconnected,
        Wired,
        Wireless24G
    }

    public class BatteryInfo
    {
        public ConnectionMode Mode;
        public bool Online;
        public int Percent;
        public bool Charging;
        public int VoltageMv;
        public string RawHex;
    }

    public class DpiStage
    {
        public int DpiX;
        public int DpiY;
        public Color Color;
    }

    public class ButtonMapping
    {
        public byte Type;
        public byte Param1;
        public byte Param2;

        public ButtonMapping(byte t, byte p1, byte p2)
        {
            Type = t; Param1 = p1; Param2 = p2;
        }

        public bool SameAs(ButtonMapping o)
        {
            return o != null && Type == o.Type && Param1 == o.Param1 && Param2 == o.Param2;
        }

        public ButtonMapping Clone()
        {
            return new ButtonMapping(Type, Param1, Param2);
        }
    }

    public class MouseConfig
    {
        public byte[] RawEeprom = new byte[0xC0];
        public int PollingRateHz = 1000;
        public int DpiCount = 5;
        public int ActiveDpiIndex = 0;
        public int LodMm = 1;
        public DpiStage[] Stages = new DpiStage[8];

        public int DpiLedMode = 2;       // 0=Off, 1=Steady, 2=Breathing
        public int DpiLedBrightness = 128;
        public int DpiLedSpeed = 3;
        public bool DpiLedEnabled = true;

        public int DebounceMs = 8;
        public bool MotionSync = true;
        public int SleepSeconds = 180;
        public bool AngleSnapping = false;
        public bool RippleControl = false;

        // First 6 physical buttons (0..5) + DPI/extra slots
        public ButtonMapping[] Buttons = new ButtonMapping[11];

        public MouseConfig()
        {
            for (int i = 0; i < 8; i++)
                Stages[i] = new DpiStage { DpiX = 1000, DpiY = 1000, Color = Color.Red };
            for (int i = 0; i < Buttons.Length; i++)
                Buttons[i] = new ButtonMapping(0, 0, 0);
        }
    }

    public static class HidMouse
    {
        public const ushort VID = 0x3554;
        public const ushort PID_WIRED = 0xF55E;
        public const ushort PID_24G = 0xF5D5;
        public const ushort USAGE_PAGE = 0xFF02;
        public const ushort USAGE_ID = 0x0002;
        public const byte REPORT_ID = 0x08;
        public const int PACKET_LEN = 17;

        private static readonly object _ioLock = new object();

        #region Win32 P/Invoke
        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attrs);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr ppd);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr ppd);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr ppd, out HIDP_CAPS caps);

        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr devInfo, IntPtr devInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA devInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr devInfo, ref SP_DEVICE_INTERFACE_DATA devInterfaceData, IntPtr detailData, uint detailDataSize, out uint requiredSize, IntPtr devInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfo);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint n, out uint written, IntPtr ov);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr h, byte[] buf, uint n, out uint read, ref OVERLAPPED ov);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResult(IntPtr h, ref OVERLAPPED ov, out uint xfer, bool wait);

        [DllImport("kernel32.dll")]
        private static extern bool CancelIoEx(IntPtr h, IntPtr ov);

        [DllImport("kernel32.dll")]
        private static extern IntPtr CreateEvent(IntPtr sa, bool manualReset, bool initialState, string name);

        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(IntPtr h, uint ms);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public uint Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }
        #endregion

        private class DeviceEndpoint
        {
            public string Path;
            public ConnectionMode Mode;
        }

        private static DeviceEndpoint FindEndpoint()
        {
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr info = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (info == (IntPtr)(-1)) return null;

            DeviceEndpoint wired = null;
            DeviceEndpoint wireless = null;

            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                uint idx = 0;

                while (SetupDiEnumDeviceInterfaces(info, IntPtr.Zero, ref hidGuid, idx++, ref did))
                {
                    uint req = 0;
                    SetupDiGetDeviceInterfaceDetail(info, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req == 0) continue;

                    IntPtr buf = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(info, ref did, buf, req, out req, IntPtr.Zero))
                            continue;

                        string path = Marshal.PtrToStringAuto(IntPtr.Add(buf, 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        string lower = path.ToLowerInvariant();
                        if (!lower.Contains("vid_3554")) continue;

                        IntPtr h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == (IntPtr)(-1)) continue;
                        try
                        {
                            var attr = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                            if (!HidD_GetAttributes(h, ref attr)) continue;
                            if (attr.VendorID != VID) continue;
                            if (attr.ProductID != PID_WIRED && attr.ProductID != PID_24G) continue;

                            IntPtr ppd;
                            if (!HidD_GetPreparsedData(h, out ppd)) continue;
                            try
                            {
                                HIDP_CAPS caps;
                                HidP_GetCaps(ppd, out caps);
                                if (caps.UsagePage == USAGE_PAGE && caps.Usage == USAGE_ID &&
                                    caps.InputReportByteLength == PACKET_LEN && caps.OutputReportByteLength == PACKET_LEN)
                                {
                                    var ep = new DeviceEndpoint
                                    {
                                        Path = path,
                                        Mode = (attr.ProductID == PID_WIRED) ? ConnectionMode.Wired : ConnectionMode.Wireless24G
                                    };
                                    if (ep.Mode == ConnectionMode.Wired) wired = ep;
                                    else wireless = ep;
                                }
                            }
                            finally
                            {
                                HidD_FreePreparsedData(ppd);
                            }
                        }
                        finally
                        {
                            CloseHandle(h);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(info);
            }

            return wired ?? wireless;
        }

        public static byte ComputeChecksum(byte[] pkt)
        {
            int sum = 0;
            for (int i = 0; i < 16; i++) sum += pkt[i];
            return (byte)((0x55 - sum) & 0xFF);
        }

        public static byte ValCrc(byte v)
        {
            return (byte)((0x55 - v) & 0xFF);
        }

        public static byte BlockCrc(params byte[] vals)
        {
            int s = 0;
            for (int i = 0; i < vals.Length; i++) s += vals[i];
            return (byte)((0x55 - s) & 0xFF);
        }

        private static byte[] Exchange(IntPtr h, byte[] pkt, int timeoutMs)
        {
            pkt[0] = REPORT_ID;
            pkt[16] = ComputeChecksum(pkt);

            IntPtr evR = CreateEvent(IntPtr.Zero, true, false, null);
            IntPtr evW = CreateEvent(IntPtr.Zero, true, false, null);
            try
            {
                var ovR = new OVERLAPPED { hEvent = evR };
                byte[] rbuf = new byte[PACKET_LEN];
                uint rd = 0;
                ReadFile(h, rbuf, PACKET_LEN, out rd, ref ovR);

                uint wr = 0;
                var ovW = new OVERLAPPED { hEvent = evW };
                IntPtr pOvW = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(OVERLAPPED)));
                try
                {
                    Marshal.StructureToPtr(ovW, pOvW, false);
                    bool wok = WriteFile(h, pkt, PACKET_LEN, out wr, pOvW);
                    if (!wok && Marshal.GetLastWin32Error() == 997)
                    {
                        WaitForSingleObject(evW, 500);
                        var ovW2 = (OVERLAPPED)Marshal.PtrToStructure(pOvW, typeof(OVERLAPPED));
                        GetOverlappedResult(h, ref ovW2, out wr, false);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pOvW);
                }

                if (WaitForSingleObject(evR, (uint)timeoutMs) == 0)
                {
                    GetOverlappedResult(h, ref ovR, out rd, false);
                    if (rd >= PACKET_LEN) return rbuf;
                }
                else
                {
                    CancelIoEx(h, IntPtr.Zero);
                }
                return null;
            }
            finally
            {
                CloseHandle(evR);
                CloseHandle(evW);
            }
        }

        private static IntPtr OpenHandle(string path)
        {
            return CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        }

        public static BatteryInfo QueryBattery()
        {
            lock (_ioLock)
            {
                var ep = FindEndpoint();
                if (ep == null)
                    return new BatteryInfo { Mode = ConnectionMode.Disconnected, Online = false };

                IntPtr h = OpenHandle(ep.Path);
                if (h == (IntPtr)(-1))
                    return new BatteryInfo { Mode = ep.Mode, Online = false };

                try
                {
                    // Check online status first (cmd 0x03)
                    byte[] onlinePkt = new byte[PACKET_LEN];
                    onlinePkt[1] = 0x03;
                    byte[] onlineRep = Exchange(h, onlinePkt, 600);
                    if (onlineRep == null || onlineRep[1] != 0x03 || onlineRep[2] != 0x00)
                        return new BatteryInfo { Mode = ep.Mode, Online = false };

                    bool isOnline = (ep.Mode == ConnectionMode.Wired) || (onlineRep[6] == 0x01);
                    if (!isOnline)
                        return new BatteryInfo { Mode = ep.Mode, Online = false };

                    Thread.Sleep(15);

                    // Query battery (cmd 0x04)
                    byte[] batPkt = new byte[PACKET_LEN];
                    batPkt[1] = 0x04;
                    byte[] batRep = Exchange(h, batPkt, 800);
                    if (batRep == null || batRep[1] != 0x04 || batRep[2] != 0x00)
                        return new BatteryInfo { Mode = ep.Mode, Online = isOnline, Percent = -1 };

                    int pct = batRep[6];
                    if (pct > 100) pct = 100;
                    bool charging = (batRep[7] != 0) || (ep.Mode == ConnectionMode.Wired && pct < 100);
                    int mv = (batRep[8] << 8) | batRep[9];

                    return new BatteryInfo
                    {
                        Mode = ep.Mode,
                        Online = true,
                        Percent = pct,
                        Charging = charging,
                        VoltageMv = mv,
                        RawHex = BitConverter.ToString(batRep)
                    };
                }
                finally
                {
                    CloseHandle(h);
                }
            }
        }

        public static MouseConfig ReadConfig(out ConnectionMode mode, out string error)
        {
            mode = ConnectionMode.Disconnected;
            error = null;

            lock (_ioLock)
            {
                var ep = FindEndpoint();
                if (ep == null)
                {
                    error = "Mouse Redragon M917-PRO não encontrado (conecte via Cabo USB ou Dongle 2.4 GHz).";
                    return null;
                }
                mode = ep.Mode;

                IntPtr h = OpenHandle(ep.Path);
                if (h == (IntPtr)(-1))
                {
                    error = "Não foi possível abrir o dispositivo HID (erro " + Marshal.GetLastWin32Error() + ").";
                    return null;
                }

                try
                {
                    // Check online
                    byte[] op = new byte[PACKET_LEN];
                    op[1] = 0x03;
                    byte[] or = Exchange(h, op, 600);
                    if (or == null || (ep.Mode == ConnectionMode.Wireless24G && or[6] != 0x01))
                    {
                        error = "Mouse em repouso ou desconectado do receptor 2.4 GHz. Mexa ou clique no mouse e tente novamente.";
                        return null;
                    }

                    byte[] eeprom = new byte[0xC0];
                    for (int addr = 0; addr < eeprom.Length; addr += 8)
                    {
                        byte len = (byte)Math.Min(8, eeprom.Length - addr);
                        byte[] pkt = new byte[PACKET_LEN];
                        pkt[1] = 0x08; // Read EEPROM
                        pkt[3] = (byte)((addr >> 8) & 0xFF);
                        pkt[4] = (byte)(addr & 0xFF);
                        pkt[5] = len;

                        byte[] rep = null;
                        for (int retry = 0; retry < 2 && rep == null; retry++)
                        {
                            rep = Exchange(h, pkt, 800);
                            if (rep != null && (rep[1] != 0x08 || rep[2] != 0x00)) rep = null;
                        }
                        if (rep == null)
                        {
                            error = string.Format("Falha ao ler EEPROM em 0x{0:X4}.", addr);
                            return null;
                        }
                        Array.Copy(rep, 6, eeprom, addr, len);
                        Thread.Sleep(12);
                    }

                    return ParseEeprom(eeprom);
                }
                finally
                {
                    CloseHandle(h);
                }
            }
        }

        public static MouseConfig ParseEeprom(byte[] e)
        {
            var cfg = new MouseConfig();
            Array.Copy(e, cfg.RawEeprom, Math.Min(e.Length, cfg.RawEeprom.Length));

            // Polling rate at 0x0000
            switch (e[0x00])
            {
                case 0x01: cfg.PollingRateHz = 1000; break;
                case 0x02: cfg.PollingRateHz = 500; break;
                case 0x04: cfg.PollingRateHz = 250; break;
                case 0x08: cfg.PollingRateHz = 125; break;
                default: cfg.PollingRateHz = 1000; break;
            }

            cfg.DpiCount = Math.Max(1, Math.Min(8, (int)e[0x02]));
            cfg.ActiveDpiIndex = Math.Max(0, Math.Min(cfg.DpiCount - 1, (int)e[0x04]));
            cfg.LodMm = (e[0x0A] == 0x02) ? 2 : 1;

            // DPI stages 0x000C..0x002B
            for (int i = 0; i < 8; i++)
            {
                int o = 0x0C + i * 4;
                int loX = e[o];
                int loY = e[o + 1];
                int hi = e[o + 2];
                int rawX = loX | (((hi >> 2) & 0x03) << 8);
                int rawY = loY | (((hi >> 6) & 0x03) << 8);
                int dpiX = Math.Max(50, Math.Min(26000, (rawX + 1) * 50));
                int dpiY = Math.Max(50, Math.Min(26000, (rawY + 1) * 50));

                int co = 0x2C + i * 4;
                Color col = Color.FromArgb(e[co], e[co + 1], e[co + 2]);
                cfg.Stages[i] = new DpiStage { DpiX = dpiX, DpiY = dpiY, Color = col };
            }

            // DPI LED at 0x004C..0x0053
            cfg.DpiLedMode = Math.Max(0, Math.Min(2, (int)e[0x4C]));
            cfg.DpiLedBrightness = e[0x4E];
            cfg.DpiLedSpeed = Math.Max(1, Math.Min(5, (int)e[0x50]));
            cfg.DpiLedEnabled = (e[0x52] != 0);

            // Key Matrix at 0x0060..0x008B
            for (int i = 0; i < cfg.Buttons.Length; i++)
            {
                int ko = 0x60 + i * 4;
                cfg.Buttons[i] = new ButtonMapping(e[ko], e[ko + 1], e[ko + 2]);
            }

            // Advanced sensor settings at 0x00A9..0x00B2
            cfg.DebounceMs = Math.Max(0, Math.Min(20, (int)e[0xA9]));
            cfg.MotionSync = (e[0xAB] != 0);
            cfg.SleepSeconds = Math.Max(10, Math.Min(1800, e[0xAD] * 10));
            cfg.AngleSnapping = (e[0xAF] != 0);
            cfg.RippleControl = (e[0xB1] != 0);

            return cfg;
        }

        public static byte[] BuildEeprom(MouseConfig cfg)
        {
            byte[] e = new byte[0xC0];
            Array.Copy(cfg.RawEeprom, e, 0xC0);

            byte pr = 0x01;
            if (cfg.PollingRateHz == 500) pr = 0x02;
            else if (cfg.PollingRateHz == 250) pr = 0x04;
            else if (cfg.PollingRateHz == 125) pr = 0x08;
            e[0x00] = pr; e[0x01] = ValCrc(pr);

            byte dc = (byte)Math.Max(1, Math.Min(8, cfg.DpiCount));
            e[0x02] = dc; e[0x03] = ValCrc(dc);

            byte act = (byte)Math.Max(0, Math.Min(dc - 1, cfg.ActiveDpiIndex));
            e[0x04] = act; e[0x05] = ValCrc(act);

            byte lod = (byte)(cfg.LodMm == 2 ? 0x02 : 0x01);
            e[0x0A] = lod; e[0x0B] = ValCrc(lod);

            for (int i = 0; i < 8; i++)
            {
                int dpiX = Math.Max(50, Math.Min(26000, (cfg.Stages[i].DpiX / 50) * 50));
                int dpiY = Math.Max(50, Math.Min(26000, (cfg.Stages[i].DpiY / 50) * 50));
                int rawX = (dpiX / 50) - 1;
                int rawY = (dpiY / 50) - 1;
                byte loX = (byte)(rawX & 0xFF);
                byte loY = (byte)(rawY & 0xFF);
                byte hi = (byte)((((rawX >> 8) & 0x03) << 2) | (((rawY >> 8) & 0x03) << 6));

                int o = 0x0C + i * 4;
                e[o] = loX; e[o + 1] = loY; e[o + 2] = hi; e[o + 3] = BlockCrc(loX, loY, hi);

                Color c = cfg.Stages[i].Color;
                int co = 0x2C + i * 4;
                e[co] = c.R; e[co + 1] = c.G; e[co + 2] = c.B; e[co + 3] = BlockCrc(c.R, c.G, c.B);
            }

            byte lm = (byte)Math.Max(0, Math.Min(2, cfg.DpiLedMode));
            e[0x4C] = lm; e[0x4D] = ValCrc(lm);

            byte lb = (byte)Math.Max(0, Math.Min(255, cfg.DpiLedBrightness));
            e[0x4E] = lb; e[0x4F] = ValCrc(lb);

            byte ls = (byte)Math.Max(1, Math.Min(5, cfg.DpiLedSpeed));
            e[0x50] = ls; e[0x51] = ValCrc(ls);

            byte le = (byte)(cfg.DpiLedEnabled ? 0x01 : 0x00);
            e[0x52] = le; e[0x53] = ValCrc(le);

            for (int i = 0; i < cfg.Buttons.Length; i++)
            {
                int ko = 0x60 + i * 4;
                var b = cfg.Buttons[i];
                e[ko] = b.Type; e[ko + 1] = b.Param1; e[ko + 2] = b.Param2;
                e[ko + 3] = BlockCrc(b.Type, b.Param1, b.Param2);
            }

            byte deb = (byte)Math.Max(0, Math.Min(20, cfg.DebounceMs));
            e[0xA9] = deb; e[0xAA] = ValCrc(deb);

            byte ms = (byte)(cfg.MotionSync ? 0x01 : 0x00);
            e[0xAB] = ms; e[0xAC] = ValCrc(ms);

            byte sl = (byte)Math.Max(1, Math.Min(180, cfg.SleepSeconds / 10));
            e[0xAD] = sl; e[0xAE] = ValCrc(sl);

            byte ang = (byte)(cfg.AngleSnapping ? 0x01 : 0x00);
            e[0xAF] = ang; e[0xB0] = ValCrc(ang);

            byte rip = (byte)(cfg.RippleControl ? 0x01 : 0x00);
            e[0xB1] = rip; e[0xB2] = ValCrc(rip);

            return e;
        }

        public static bool WriteConfigDiff(byte[] oldEeprom, byte[] newEeprom, out int blocksWritten, out string error)
        {
            blocksWritten = 0;
            error = null;

            // Collect contiguous modified spans (max 8 bytes each)
            var writes = new List<Tuple<int, byte[]>>();
            int i = 0;
            while (i < newEeprom.Length)
            {
                if (oldEeprom != null && i < oldEeprom.Length && oldEeprom[i] == newEeprom[i])
                {
                    i++;
                    continue;
                }
                // Align to even or 4-byte pair safely: find end of changed region (up to 8 bytes)
                int start = i;
                int len = 0;
                while (len < 8 && (start + len) < newEeprom.Length)
                {
                    if (oldEeprom != null && (start + len) < oldEeprom.Length && oldEeprom[start + len] == newEeprom[start + len])
                    {
                        // Stop if next byte is also unchanged (keep writes tight)
                        if (start + len + 1 >= newEeprom.Length || oldEeprom[start + len + 1] == newEeprom[start + len + 1])
                            break;
                    }
                    len++;
                }
                if (len == 0) len = 1;
                byte[] chunk = new byte[len];
                Array.Copy(newEeprom, start, chunk, 0, len);
                writes.Add(Tuple.Create(start, chunk));
                i = start + len;
            }

            if (writes.Count == 0) return true;

            lock (_ioLock)
            {
                var ep = FindEndpoint();
                if (ep == null)
                {
                    error = "Mouse desconectado.";
                    return false;
                }

                IntPtr h = OpenHandle(ep.Path);
                if (h == (IntPtr)(-1))
                {
                    error = "Não foi possível abrir o dispositivo HID.";
                    return false;
                }

                try
                {
                    foreach (var w in writes)
                    {
                        int addr = w.Item1;
                        byte[] chunk = w.Item2;
                        byte[] pkt = new byte[PACKET_LEN];
                        pkt[1] = 0x07; // Write EEPROM
                        pkt[3] = (byte)((addr >> 8) & 0xFF);
                        pkt[4] = (byte)(addr & 0xFF);
                        pkt[5] = (byte)chunk.Length;
                        Array.Copy(chunk, 0, pkt, 6, chunk.Length);

                        byte[] rep = Exchange(h, pkt, 1000);
                        if (rep == null || rep[1] != 0x07 || rep[2] != 0x00)
                        {
                            error = string.Format("Erro ao gravar EEPROM em 0x{0:X4}.", addr);
                            return false;
                        }
                        blocksWritten++;
                        Thread.Sleep(20);
                    }
                    return true;
                }
                finally
                {
                    CloseHandle(h);
                }
            }
        }
    }
}
