using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PeripheralBatteryWidget
{
    enum DeviceKind
    {
        Mouse,
        Keyboard,
        Headset,
        Gamepad,
        Other
    }

    enum PinMode
    {
        Bottom = 0,
        TopMost = 1,
        Normal = 2
    }

    enum ColorTheme
    {
        Emerald = 0,  // 翡翠绿 (默认)
        Obsidian = 1, // 曜石黑
        Crimson = 2,  // 烈焰红
        Sunset = 3,   // 落日橙
        Amber = 4,    // 琥珀黄
        Cyan = 5,     // 冰川青
        Sky = 6,      // 晴空蓝
        Violet = 7    // 极光紫
    }

    class BatteryItem
    {
        public string Id;
        public string Name;
        public string ShortName;
        public string SubText;
        public string Detail;
        public string BackLabel; // secondary metric shown inside ring on 0.4s hover (e.g. "2.8d", "3.66v", "BT")
        public int VoltageMv;
        public int Percent;
        public bool IsCharging;
        public bool IsOffline;
        public DeviceKind Kind;
        public int SortOrder;
    }

    static class Native
    {
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x00000008;

        public const int GWL_HWNDPARENT = -8;
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_DEVICECHANGE = 0x0219;
        public const int WM_POWERBROADCAST = 0x0218;
        public const int WM_SETTINGCHANGE = 0x001A;
        public const int SPI_SETDESKWALLPAPER = 0x0014;
        public const uint SPI_GETDESKWALLPAPER = 0x0073;
        public const int DBT_DEVNODES_CHANGED = 0x0007;
        public const int DBT_DEVICEARRIVAL = 0x8000;
        public const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
        public const int PBT_APMRESUMESUSPEND = 0x0007;
        public const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        public const uint DN_STARTED = 0x00000008;
        public const uint DN_HAS_PROBLEM = 0x00000400;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;
        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const uint ERROR_IO_PENDING = 997;
        public const uint DIGCF_PRESENT = 0x02;
        public const uint DIGCF_DEVICEINTERFACE = 0x10;
        public const uint CM_GETIDLIST_FILTER_PRESENT = 0x100;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices;
            public ushort NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;
            [MarshalAs(UnmanagedType.U1)] public bool IsAlias;
            public ushort BitField, LinkCollection, LinkUsage, LinkUsagePage;
            [MarshalAs(UnmanagedType.U1)] public bool IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull;
            public byte Reserved;
            public ushort BitSize, ReportCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)] public ushort[] Reserved2;
            public uint UnitsExp, Units;
            public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
            public ushort UsageMin, UsageMax, StringMin, StringMax, DesignatorMin, DesignatorMax, DataIndexMin, DataIndexMax;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_BATTERY_INFORMATION { public byte BatteryType, BatteryLevel; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public int dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated, fReturnRemembered, fReturnUnknown, fReturnConnected, fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEMTIME { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct BLUETOOTH_DEVICE_INFO
        {
            public int dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected, fRemembered, fAuthenticated;
            public SYSTEMTIME stLastSeen, stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, StringBuilder pvParam, uint fWinIni);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] public static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        public static IntPtr SetOwner(IntPtr hWnd, IntPtr owner)
        {
            return IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, GWL_HWNDPARENT, owner) : SetWindowLong32(hWnd, GWL_HWNDPARENT, owner);
        }
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObj);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr h, byte[] buf, uint len, out uint written, ref NativeOverlapped ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr h, byte[] buf, uint len, out uint read, ref NativeOverlapped ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, ref NativeOverlapped ov, out uint transferred, bool wait);
        [DllImport("kernel32.dll")] public static extern bool CancelIo(IntPtr h);
        [DllImport("kernel32.dll")] public static extern IntPtr CreateEvent(IntPtr sec, bool manual, bool init, string name);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern int CM_Get_Device_ID_List_Size(out uint pulLen, string pszFilter, uint ulFlags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern int CM_Get_Device_ID_List(string pszFilter, char[] buffer, uint bufferLen, uint ulFlags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern int CM_Locate_DevNode(out uint pdnDevInst, string pDeviceID, uint ulFlags);
        [DllImport("cfgmgr32.dll")]
        public static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint dnDevInst, uint ulFlags);
        [DllImport("cfgmgr32.dll")]
        public static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern int CM_Get_DevNode_Property(uint dnDevInst, ref DEVPROPKEY key, out uint propType, byte[] buf, ref uint size, uint ulFlags);

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll")] public static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attr);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(IntPtr h, StringBuilder buf, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetManufacturerString(IntPtr h, StringBuilder buf, int len);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS caps);
        [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int reportType, [Out] HIDP_VALUE_CAPS[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);
        [DllImport("hid.dll")] public static extern bool HidD_GetFeature(IntPtr h, byte[] report, int len);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr hw, uint flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int req, IntPtr dev);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("xinput1_4.dll")]
        public static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XINPUT_BATTERY_INFORMATION pBatteryInfo);

        [DllImport("bthprops.cpl", SetLastError = true)]
        public static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS pbtsp, ref BLUETOOTH_DEVICE_INFO pbtdi);
        [DllImport("bthprops.cpl", SetLastError = true)]
        public static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO pbtdi);
        [DllImport("bthprops.cpl", SetLastError = true)]
        public static extern bool BluetoothFindDeviceClose(IntPtr hFind);
    }

    static class BatteryScanner
    {
        static readonly Native.DEVPROPKEY DEVPKEY_Battery = new Native.DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        static readonly Native.DEVPROPKEY DEVPKEY_NAME = new Native.DEVPROPKEY { fmtid = new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"), pid = 10 };
        static readonly Native.DEVPROPKEY DEVPKEY_FriendlyName = new Native.DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        static readonly Native.DEVPROPKEY DEVPKEY_Class = new Native.DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 9 };
        static readonly Native.DEVPROPKEY DEVPKEY_ContainerId = new Native.DEVPROPKEY { fmtid = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), pid = 2 };
        static readonly Native.DEVPROPKEY DEVPKEY_BtAddress = new Native.DEVPROPKEY { fmtid = new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"), pid = 1 };
        static readonly Native.DEVPROPKEY DEVPKEY_IsConnected = new Native.DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 15 };

        static readonly Dictionary<string, BatteryItem> _cache = new Dictionary<string, BatteryItem>();
        static readonly object _scanLock = new object();

        public static List<BatteryItem> ScanAll()
        {
            lock (_scanLock)
            {
                List<BatteryItem> items = new List<BatteryItem>();
                bool hasXboxFromBt = AddBluetoothDevices(items);
                AddHidDevices(items);
                AddXInputControllers(items, hasXboxFromBt);

                items.Sort(delegate(BatteryItem a, BatteryItem b)
                {
                    int c = a.SortOrder.CompareTo(b.SortOrder);
                    if (c != 0) return c;
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
                return items;
            }
        }

        static Dictionary<string, bool> GetClassicBtConnectedMap()
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Native.BLUETOOTH_DEVICE_SEARCH_PARAMS sp = new Native.BLUETOOTH_DEVICE_SEARCH_PARAMS();
                sp.dwSize = Marshal.SizeOf(sp);
                sp.fReturnAuthenticated = true;
                sp.fReturnRemembered = true;
                sp.fReturnConnected = true;
                Native.BLUETOOTH_DEVICE_INFO info = new Native.BLUETOOTH_DEVICE_INFO();
                info.dwSize = Marshal.SizeOf(info);
                IntPtr h = Native.BluetoothFindFirstDevice(ref sp, ref info);
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        do { map[info.Address.ToString("X12")] = info.fConnected; }
                        while (Native.BluetoothFindNextDevice(h, ref info));
                    }
                    finally { Native.BluetoothFindDeviceClose(h); }
                }
            }
            catch { }
            return map;
        }

        static bool IsBleAddressTrulyConnected(string hexAddr)
        {
            if (string.IsNullOrEmpty(hexAddr)) return false;
            try
            {
                ulong addr;
                if (!ulong.TryParse(hexAddr, System.Globalization.NumberStyles.HexNumber, null, out addr) || addr == 0)
                    return false;
                Type bleType = Type.GetType("Windows.Devices.Bluetooth.BluetoothLEDevice, Windows.Devices.Bluetooth, ContentType=WindowsRuntime");
                if (bleType == null) return false;
                System.Reflection.MethodInfo fromAddr = bleType.GetMethod("FromBluetoothAddressAsync", new Type[] { typeof(ulong) });
                if (fromAddr == null) return false;

                object asyncOp = fromAddr.Invoke(null, new object[] { addr });
                if (asyncOp == null) return false;

                // Wait cleanly without referencing WinRT metadata assemblies
                Type winRtExt = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                if (winRtExt == null) return false;
                System.Reflection.MethodInfo asTask = null;
                foreach (System.Reflection.MethodInfo mi in winRtExt.GetMethods())
                {
                    if (mi.Name == "AsTask" && mi.IsGenericMethodDefinition && mi.GetParameters().Length == 1 && mi.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                    { asTask = mi; break; }
                }
                if (asTask == null) return false;

                System.Threading.Tasks.Task task = (System.Threading.Tasks.Task)asTask.MakeGenericMethod(bleType).Invoke(null, new object[] { asyncOp });
                if (!task.Wait(1500)) return false;
                object bleDev = task.GetType().GetProperty("Result").GetValue(task, null);
                if (bleDev == null) return false;
                try
                {
                    object status = bleType.GetProperty("ConnectionStatus").GetValue(bleDev, null);
                    // BluetoothConnectionStatus.Connected == 1
                    return status != null && Convert.ToInt32(status) == 1;
                }
                finally
                {
                    IDisposable disp = bleDev as IDisposable;
                    if (disp != null) disp.Dispose();
                }
            }
            catch { return false; }
        }

        static bool HasActiveXInputWirelessGamepad()
        {
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    Native.XINPUT_BATTERY_INFORMATION bi;
                    if (Native.XInputGetBatteryInformation(i, 0, out bi) == 0 && bi.BatteryType != 0 && bi.BatteryType != 1)
                        return true;
                }
            }
            catch { }
            return false;
        }

        static bool AddBluetoothDevices(List<BatteryItem> items)
        {
            bool foundXbox = false;
            try
            {
                Dictionary<string, bool> btConn = GetClassicBtConnectedMap();
                bool hasXInputWireless = HasActiveXInputWirelessGamepad();
                uint len;
                if (Native.CM_Get_Device_ID_List_Size(out len, null, Native.CM_GETIDLIST_FILTER_PRESENT) != 0 || len == 0)
                    return false;
                char[] buf = new char[len];
                if (Native.CM_Get_Device_ID_List(null, buf, len, Native.CM_GETIDLIST_FILTER_PRESENT) != 0)
                    return false;

                string[] ids = new string(buf).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                Dictionary<string, BatteryItem> seen = new Dictionary<string, BatteryItem>(StringComparer.OrdinalIgnoreCase);

                foreach (string id in ids)
                {
                    uint dn;
                    if (Native.CM_Locate_DevNode(out dn, id, 0) != 0) continue;
                    int? bat = GetDevInt(dn, DEVPKEY_Battery);
                    if (!bat.HasValue || bat.Value < 0 || bat.Value > 100) continue;

                    // Require healthy started devnode
                    uint status = 0, problem = 0;
                    if (Native.CM_Get_DevNode_Status(out status, out problem, dn, 0) != 0) continue;
                    if ((status & Native.DN_STARTED) == 0 || (status & Native.DN_HAS_PROBLEM) != 0) continue;

                    bool isBle = id.StartsWith("BTHLE", StringComparison.OrdinalIgnoreCase);
                    bool isClassicBt = id.StartsWith("BTHENUM", StringComparison.OrdinalIgnoreCase) || id.StartsWith("BTHHFENUM", StringComparison.OrdinalIgnoreCase);

                    string addr = GetDevStr(dn, DEVPKEY_BtAddress);
                    if (string.IsNullOrEmpty(addr))
                    {
                        Match m = Regex.Match(id, @"Dev_([0-9A-Fa-f]{12})");
                        if (m.Success) addr = m.Groups[1].Value;
                        else
                        {
                            Match m2 = Regex.Match(id, @"&([0-9A-Fa-f]{12})_");
                            if (m2.Success) addr = m2.Groups[1].Value;
                        }
                    }

                    string rawName = GetDevStr(dn, DEVPKEY_FriendlyName) ?? GetDevStr(dn, DEVPKEY_NAME) ?? "蓝牙外设";
                    string name = CleanBtName(rawName);

                    if (isBle)
                    {
                        // Strict BLE real-time connection verification (prevents ghost paired Xbox / earbuds when BT turns on!)
                        int? isConnProp = GetDevBool(dn, DEVPKEY_IsConnected);
                        if (isConnProp.HasValue && isConnProp.Value == 0) continue;

                        bool isXbox = name.IndexOf("xbox", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("045E", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isXbox && !hasXInputWireless) continue;
                        if (!IsBleAddressTrulyConnected(addr)) continue;
                    }
                    else if (isClassicBt)
                    {
                        // Strict Classic BT connection verification (never assume unknown == connected)
                        bool conn;
                        if (!string.IsNullOrEmpty(addr) && btConn.TryGetValue(addr, out conn))
                        {
                            if (!conn) continue;
                        }
                        else
                        {
                            int? isConnProp = GetDevBool(dn, DEVPKEY_IsConnected);
                            if (!isConnProp.HasValue || isConnProp.Value == 0) continue;
                        }
                    }
                    else
                    {
                        // Any other PnP device reporting battery must explicitly report connected
                        int? isConnProp = GetDevBool(dn, DEVPKEY_IsConnected);
                        if (isConnProp.HasValue && isConnProp.Value == 0) continue;
                    }

                    string cls = GetDevStr(dn, DEVPKEY_Class) ?? "";
                    string key = GetDevGuidStr(dn, DEVPKEY_ContainerId) ?? name;

                    if (seen.ContainsKey(key))
                    {
                        if (name.Length < seen[key].Name.Length && name.Length >= 2)
                        {
                            seen[key].Name = name;
                            seen[key].ShortName = MakeShortName(name);
                        }
                        continue;
                    }

                    DeviceKind kind = GuessKind(name, cls, id);
                    if (name.IndexOf("xbox", StringComparison.OrdinalIgnoreCase) >= 0) foundXbox = true;
                    string mode = isBle ? "蓝牙 LE" : "蓝牙";

                    BatteryItem item = new BatteryItem
                    {
                        Id = "bt-" + key,
                        Name = name,
                        ShortName = MakeShortName(name),
                        SubText = mode,
                        Detail = string.Format("{0} · {1}%\n{2}", name, bat.Value, mode),
                        Percent = bat.Value,
                        Kind = kind,
                        SortOrder = (int)kind
                    };
                    seen[key] = item;
                    items.Add(item);
                }
            }
            catch { }
            return foundXbox;
        }

        static void AddXInputControllers(List<BatteryItem> items, bool skipIfBtXbox)
        {
            if (skipIfBtXbox) return;
            try
            {
                for (uint i = 0; i < 4; i++)
                {
                    Native.XINPUT_BATTERY_INFORMATION bi;
                    if (Native.XInputGetBatteryInformation(i, 0, out bi) != 0) continue;
                    if (bi.BatteryType == 0 || bi.BatteryType == 1) continue;
                    int pct; string lvl;
                    switch (bi.BatteryLevel)
                    {
                        case 0: pct = 5; lvl = "极低"; break;
                        case 1: pct = 30; lvl = "低电量"; break;
                        case 2: pct = 65; lvl = "中等"; break;
                        case 3: pct = 95; lvl = "充足"; break;
                        default: continue;
                    }
                    string name = i == 0 ? "Xbox 手柄" : string.Format("手柄 #{0}", i + 1);
                    items.Add(new BatteryItem
                    {
                        Id = "xinput-" + i,
                        Name = name,
                        ShortName = name,
                        SubText = lvl,
                        Detail = string.Format("{0} · {1}\nXInput 无线", name, lvl),
                        Percent = pct,
                        Kind = DeviceKind.Gamepad,
                        SortOrder = (int)DeviceKind.Gamepad
                    });
                }
            }
            catch { }
        }

        static void AddHidDevices(List<BatteryItem> items)
        {
            HashSet<string> logitechSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> compxSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> stdHidSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Guid hidGuid;
            Native.HidD_GetHidGuid(out hidGuid);
            IntPtr set = Native.SetupDiGetClassDevs(ref hidGuid, null, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return;

            try
            {
                Native.SP_DEVICE_INTERFACE_DATA data = new Native.SP_DEVICE_INTERFACE_DATA();
                data.cbSize = Marshal.SizeOf(data);
                for (uint i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref data); i++)
                {
                    int req;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 0) continue;
                    IntPtr det = Marshal.AllocHGlobal(req);
                    try
                    {
                        Marshal.WriteInt32(det, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, det, req, out req, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(det.ToInt64() + 4));

                        IntPtr hInfo = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
                        if (hInfo == new IntPtr(-1)) continue;

                        Native.HIDD_ATTRIBUTES attr = new Native.HIDD_ATTRIBUTES();
                        attr.Size = Marshal.SizeOf(attr);
                        Native.HIDP_CAPS caps = new Native.HIDP_CAPS();
                        string prod = "", mfg = "";
                        bool hasCaps = false;
                        try
                        {
                            if (!Native.HidD_GetAttributes(hInfo, ref attr)) continue;
                            StringBuilder sbP = new StringBuilder(256);
                            if (Native.HidD_GetProductString(hInfo, sbP, 512)) prod = sbP.ToString().Trim();
                            StringBuilder sbM = new StringBuilder(256);
                            if (Native.HidD_GetManufacturerString(hInfo, sbM, 512)) mfg = sbM.ToString().Trim();
                            IntPtr pp;
                            if (Native.HidD_GetPreparsedData(hInfo, out pp))
                            {
                                hasCaps = Native.HidP_GetCaps(pp, out caps) == 0x00110000;
                                Native.HidD_FreePreparsedData(pp);
                            }
                        }
                        finally { Native.CloseHandle(hInfo); }

                        if (!hasCaps) continue;

                        if ((attr.VendorID == 0x373B || attr.VendorID == 0x3554) &&
                            caps.UsagePage == 0xFF02 && caps.InputReportByteLength == 17 && caps.OutputReportByteLength == 17)
                        {
                            string ck = string.Format("{0:X4}:{1:X4}", attr.VendorID, attr.ProductID);
                            if (!compxSeen.Contains(ck))
                            {
                                compxSeen.Add(ck);
                                BatteryItem mouse = QueryCompxBattery(path, attr.VendorID, attr.ProductID, mfg, prod);
                                if (mouse != null) items.Add(mouse);
                            }
                            continue;
                        }

                        if (attr.VendorID == 0x046D && caps.UsagePage == 0xFF00 && caps.OutputReportByteLength == 20)
                        {
                            string lk = string.Format("{0:X4}:{1:X4}", attr.VendorID, attr.ProductID);
                            if (!logitechSeen.Contains(lk))
                            {
                                logitechSeen.Add(lk);
                                QueryLogitechHidPP(path, attr.VendorID, attr.ProductID, items);
                            }
                            continue;
                        }

                        if (caps.NumberFeatureValueCaps > 0 && attr.VendorID != 0x06CB)
                        {
                            string sk = string.Format("{0:X4}:{1:X4}", attr.VendorID, attr.ProductID);
                            if (!stdHidSeen.Contains(sk))
                            {
                                BatteryItem std = QueryStandardHidBattery(path, attr.VendorID, attr.ProductID, prod);
                                if (std != null) { stdHidSeen.Add(sk); items.Add(std); }
                            }
                        }
                    }
                    finally { Marshal.FreeHGlobal(det); }
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
        }

        // SAFETY: NEVER send CMD 0x01 or any config/FW-identification command to Compx/2.4G dongles!
        // On some ATK/VXE/Compx firmwares, CMD 0x01 triggers an RF renegotiation / brief mouse disconnect.
        // Only passive USB/PnP metadata, safe VID:PID mappings, and user aliases.ini are allowed.
        static string ResolveCompxModelName(ushort vid, ushort pid, string prod)
        {
            // 1) Known unambiguous VID:PID mapping for Compx / ATK / VXE / VGN wireless mice
            string vp = string.Format("{0:X4}:{1:X4}", vid, pid);
            switch (vp)
            {
                case "373B:102E":
                case "373B:1031": return "ATK F1";
                case "373B:103F":
                case "373B:104D": return "VXE MAD R";
                case "373B:1085": return "VXE R1 SE+";
                case "373B:1116": return "ATK A9";
                case "373B:11B6":
                case "373B:11D9": return "ATK A9 Ult";
                case "373B:1223": return "ATK A9";
            }

            // 2) Trust real product string when it isn't a generic Compx receiver label
            if (!string.IsNullOrEmpty(prod) &&
                prod.IndexOf("NK mouse", StringComparison.OrdinalIgnoreCase) < 0 &&
                prod.IndexOf("NANO dongle", StringComparison.OrdinalIgnoreCase) < 0 &&
                prod.IndexOf("USB Receiver", StringComparison.OrdinalIgnoreCase) < 0 &&
                prod.IndexOf("2.4G", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return CleanHidName(prod);
            }
            return string.IsNullOrEmpty(prod) ? "无线鼠标" : CleanHidName(prod);
        }

        static string LookupAlias(string deviceId)
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryWidget", "aliases.ini");
                if (!File.Exists(p)) return null;
                foreach (string line in File.ReadAllLines(p))
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t.StartsWith("#") || t.StartsWith(";")) continue;
                    int eq = t.IndexOf('='); if (eq <= 0) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();
                    if (v.Length == 0) continue;
                    if (string.Equals(k, deviceId, StringComparison.OrdinalIgnoreCase)) return v;
                }
            }
            catch { }
            return null;
        }

        static BatteryItem QueryCompxBattery(string path, ushort vid, ushort pid, string mfg, string prod)
        {
            string cacheKey = string.Format("compx-{0:X4}-{1:X4}", vid, pid);

            IntPtr h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h == new IntPtr(-1))
                return _cache.ContainsKey(cacheKey) ? MarkOffline(_cache[cacheKey]) : null;

            try
            {
                // Strictly send ONLY the proven read-only battery status query (CMD 0x04)
                byte[] tx = new byte[17];
                tx[0] = 0x08; tx[1] = 0x04;
                int sum = 0; for (int i = 0; i < 16; i++) sum += tx[i];
                tx[16] = (byte)((0x55 - sum) & 0xFF);
                if (!HidWrite(h, tx, 300))
                    return _cache.ContainsKey(cacheKey) ? MarkOffline(_cache[cacheKey]) : null;

                byte[] rx = new byte[17];
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    int n = HidRead(h, rx, 350);
                    if (n < 10) break;
                    if (rx[0] == 0x08 && rx[1] == 0x04)
                    {
                        bool online = rx[5] != 0;
                        int pct = rx[6];
                        bool charging = rx[7] != 0;
                        int mv = (rx[8] << 8) | rx[9];
                        if (!online || pct == 0 || pct > 100)
                            return _cache.ContainsKey(cacheKey) ? MarkOffline(_cache[cacheKey]) : null;

                        string displayName = LookupAlias(cacheKey) ?? ResolveCompxModelName(vid, pid, prod);
                        string shortName = MakeShortName(displayName);
                        string sub = charging ? "充电中" : "2.4G 无线";
                        int validMv = (mv > 2500 && mv < 5000) ? mv : 0;
                        string detail = string.Format("{0} · {1}%{2}\n{3} · {4} ({5:X4}:{6:X4})",
                            displayName, pct,
                            validMv > 0 ? string.Format(" · {0:F2} V", validMv / 1000.0) : "",
                            string.IsNullOrEmpty(mfg) ? "Compx" : mfg, sub, vid, pid);

                        BatteryItem item = new BatteryItem
                        {
                            Id = cacheKey, Name = displayName, ShortName = shortName, SubText = sub, Detail = detail,
                            VoltageMv = validMv,
                            Percent = pct, IsCharging = charging,
                            Kind = displayName.IndexOf("键盘") >= 0 ? DeviceKind.Keyboard : DeviceKind.Mouse,
                            SortOrder = (int)DeviceKind.Mouse
                        };
                        _cache[cacheKey] = CloneItem(item);
                        return item;
                    }
                }
            }
            catch { }
            finally { Native.CloseHandle(h); }
            return _cache.ContainsKey(cacheKey) ? MarkOffline(_cache[cacheKey]) : null;
        }

        static void QueryLogitechHidPP(string path, ushort vid, ushort pid, List<BatteryItem> items)
        {
            IntPtr h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h == new IntPtr(-1)) return;
            try
            {
                const int len = 20;
                const byte reportId = 0x11;
                for (byte idx = 1; idx <= 6; idx++)
                {
                    byte[] ping = new byte[len];
                    ping[0] = reportId; ping[1] = idx; ping[3] = 0x1A; ping[6] = 0x5A;
                    byte[] resp = HidPPTransact(h, ping, len, 140);
                    if (resp == null || (resp[2] == 0x8F && resp[3] == 0x00)) continue;

                    int pct = -1; bool charging = false;
                    byte featIdx = FindHidPPFeature(h, reportId, idx, len, 0x1004);
                    if (featIdx > 0)
                    {
                        byte[] q = new byte[len]; q[0] = reportId; q[1] = idx; q[2] = featIdx; q[3] = 0x1A;
                        byte[] r = HidPPTransact(h, q, len, 180);
                        if (r != null && r[2] == featIdx) { pct = r[4]; charging = (r[6] >= 1 && r[6] <= 3); }
                    }
                    else
                    {
                        featIdx = FindHidPPFeature(h, reportId, idx, len, 0x1000);
                        if (featIdx > 0)
                        {
                            byte[] q = new byte[len]; q[0] = reportId; q[1] = idx; q[2] = featIdx; q[3] = 0x0A;
                            byte[] r = HidPPTransact(h, q, len, 180);
                            if (r != null && r[2] == featIdx) { pct = r[4]; charging = (r[6] >= 1 && r[6] <= 3); }
                        }
                    }
                    if (pct < 0 || pct > 100) continue;
                    string devName = GetHidPPDeviceName(h, reportId, idx, len) ?? "罗技外设";
                    DeviceKind kind = GuessKind(devName, "", "");
                    if (kind == DeviceKind.Other) kind = DeviceKind.Mouse;
                    items.Add(new BatteryItem
                    {
                        Id = string.Format("logi-{0:X4}-{1:X4}-{2}", vid, pid, idx),
                        Name = devName, ShortName = MakeShortName(devName),
                        SubText = charging ? "充电中" : "LIGHTSPEED",
                        Detail = string.Format("{0} · {1}%\nLogitech ({2:X4}:{3:X4})", devName, pct, vid, pid),
                        Percent = pct, IsCharging = charging, Kind = kind, SortOrder = (int)kind
                    });
                }
            }
            catch { }
            finally { Native.CloseHandle(h); }
        }

        static byte FindHidPPFeature(IntPtr h, byte reportId, byte devIdx, int len, ushort featId)
        {
            byte[] q = new byte[len];
            q[0] = reportId; q[1] = devIdx; q[3] = 0x0A;
            q[4] = (byte)(featId >> 8); q[5] = (byte)(featId & 0xFF);
            byte[] r = HidPPTransact(h, q, len, 150);
            return (r != null && r[2] == 0x00) ? r[4] : (byte)0;
        }

        static string GetHidPPDeviceName(IntPtr h, byte reportId, byte devIdx, int len)
        {
            byte nameIdx = FindHidPPFeature(h, reportId, devIdx, len, 0x0005);
            if (nameIdx == 0) return null;
            byte[] q = new byte[len]; q[0] = reportId; q[1] = devIdx; q[2] = nameIdx; q[3] = 0x0A;
            byte[] r = HidPPTransact(h, q, len, 150);
            if (r == null || r[2] != nameIdx) return null;
            int total = r[4]; if (total <= 0 || total > 64) return null;
            byte[] nb = new byte[total]; int got = 0;
            while (got < total)
            {
                byte[] q2 = new byte[len]; q2[0] = reportId; q2[1] = devIdx; q2[2] = nameIdx; q2[3] = 0x1A; q2[4] = (byte)got;
                byte[] r2 = HidPPTransact(h, q2, len, 150);
                if (r2 == null || r2[2] != nameIdx) break;
                int chunk = Math.Min(total - got, len - 4);
                Array.Copy(r2, 4, nb, got, chunk); got += chunk;
            }
            string s = Encoding.UTF8.GetString(nb, 0, got).Trim('\0', ' ');
            return string.IsNullOrEmpty(s) ? null : s;
        }

        static byte[] HidPPTransact(IntPtr h, byte[] tx, int len, uint timeoutMs)
        {
            if (!HidWrite(h, tx, timeoutMs)) return null;
            byte[] rx = new byte[len];
            for (int i = 0; i < 4; i++)
            {
                int n = HidRead(h, rx, timeoutMs);
                if (n < 7) return null;
                if (rx[1] == tx[1] && (rx[2] == tx[2] || rx[2] == 0x8F || rx[2] == 0xFF)) return rx;
            }
            return null;
        }

        static BatteryItem QueryStandardHidBattery(string path, ushort vid, ushort pid, string prod)
        {
            IntPtr h = Native.CreateFile(path, Native.GENERIC_READ, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return null;
            IntPtr pp = IntPtr.Zero;
            try
            {
                if (!Native.HidD_GetPreparsedData(h, out pp)) return null;
                Native.HIDP_CAPS caps;
                if (Native.HidP_GetCaps(pp, out caps) != 0x00110000 || caps.NumberFeatureValueCaps == 0) return null;
                ushort count = caps.NumberFeatureValueCaps;
                Native.HIDP_VALUE_CAPS[] vcaps = new Native.HIDP_VALUE_CAPS[count];
                if (Native.HidP_GetValueCaps(2, vcaps, ref count, pp) != 0x00110000) return null;
                for (int i = 0; i < count; i++)
                {
                    if (vcaps[i].UsagePage == 0x85 && vcaps[i].UsageMin == 0x66 && caps.FeatureReportByteLength >= 2)
                    {
                        byte[] rep = new byte[caps.FeatureReportByteLength];
                        rep[0] = vcaps[i].ReportID;
                        if (Native.HidD_GetFeature(h, rep, rep.Length) && rep[1] <= 100)
                        {
                            string name = string.IsNullOrEmpty(prod) ? "HID 外设" : CleanHidName(prod);
                            DeviceKind kind = GuessKind(name, "", "");
                            return new BatteryItem
                            {
                                Id = string.Format("hid-{0:X4}-{1:X4}", vid, pid),
                                Name = name, ShortName = MakeShortName(name), SubText = "HID",
                                Detail = string.Format("{0} · {1}% ({2:X4}:{3:X4})", name, rep[1], vid, pid),
                                Percent = rep[1], Kind = kind, SortOrder = (int)kind
                            };
                        }
                    }
                }
            }
            catch { }
            finally { if (pp != IntPtr.Zero) Native.HidD_FreePreparsedData(pp); Native.CloseHandle(h); }
            return null;
        }

        static bool HidWrite(IntPtr h, byte[] data, uint timeoutMs)
        {
            IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
            GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                NativeOverlapped ov = new NativeOverlapped { EventHandle = ev };
                uint written;
                if (!Native.WriteFile(h, data, (uint)data.Length, out written, ref ov))
                {
                    if (Marshal.GetLastWin32Error() != Native.ERROR_IO_PENDING) return false;
                    if (Native.WaitForSingleObject(ev, timeoutMs) != 0)
                    {
                        Native.CancelIo(h);
                        Native.GetOverlappedResult(h, ref ov, out written, true);
                        return false;
                    }
                    if (!Native.GetOverlappedResult(h, ref ov, out written, false)) return false;
                }
                return written > 0;
            }
            finally { pin.Free(); Native.CloseHandle(ev); }
        }

        static int HidRead(IntPtr h, byte[] buf, uint timeoutMs)
        {
            IntPtr ev = Native.CreateEvent(IntPtr.Zero, true, false, null);
            GCHandle pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
            try
            {
                NativeOverlapped ov = new NativeOverlapped { EventHandle = ev };
                uint read;
                if (!Native.ReadFile(h, buf, (uint)buf.Length, out read, ref ov))
                {
                    if (Marshal.GetLastWin32Error() != Native.ERROR_IO_PENDING) return 0;
                    if (Native.WaitForSingleObject(ev, timeoutMs) != 0)
                    {
                        Native.CancelIo(h);
                        Native.GetOverlappedResult(h, ref ov, out read, true);
                        return 0;
                    }
                    if (!Native.GetOverlappedResult(h, ref ov, out read, false)) return 0;
                }
                return (int)read;
            }
            finally { pin.Free(); Native.CloseHandle(ev); }
        }

        static BatteryItem CloneItem(BatteryItem s)
        {
            return new BatteryItem { Id = s.Id, Name = s.Name, ShortName = s.ShortName, SubText = s.SubText, Detail = s.Detail, BackLabel = s.BackLabel, VoltageMv = s.VoltageMv, Percent = s.Percent, IsCharging = s.IsCharging, IsOffline = s.IsOffline, Kind = s.Kind, SortOrder = s.SortOrder };
        }

        static BatteryItem MarkOffline(BatteryItem cached)
        {
            BatteryItem c = CloneItem(cached); c.IsOffline = true; c.IsCharging = false; c.SubText = "休眠"; return c;
        }

        static string GetDevStr(uint dn, Native.DEVPROPKEY key)
        {
            uint type, size = 512; byte[] buf = new byte[size];
            return (Native.CM_Get_DevNode_Property(dn, ref key, out type, buf, ref size, 0) == 0 && size > 2)
                ? Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0') : null;
        }

        static string GetDevGuidStr(uint dn, Native.DEVPROPKEY key)
        {
            uint type, size = 16; byte[] buf = new byte[size];
            return (Native.CM_Get_DevNode_Property(dn, ref key, out type, buf, ref size, 0) == 0 && size == 16)
                ? new Guid(buf).ToString("N") : null;
        }

        static int? GetDevInt(uint dn, Native.DEVPROPKEY key)
        {
            uint type, size = 16; byte[] buf = new byte[size];
            if (Native.CM_Get_DevNode_Property(dn, ref key, out type, buf, ref size, 0) == 0 && size >= 1)
            {
                if (type == 3) return buf[0];
                if (type == 7 && size >= 4) return BitConverter.ToInt32(buf, 0);
            }
            return null;
        }

        static int? GetDevBool(uint dn, Native.DEVPROPKEY key)
        {
            uint type, size = 8; byte[] buf = new byte[size];
            if (Native.CM_Get_DevNode_Property(dn, ref key, out type, buf, ref size, 0) == 0 && size >= 1 && (type == 17 || type == 3))
                return buf[0] != 0 ? 1 : 0;
            uint parent;
            if (Native.CM_Get_Parent(out parent, dn, 0) == 0)
            {
                size = 8;
                if (Native.CM_Get_DevNode_Property(parent, ref key, out type, buf, ref size, 0) == 0 && size >= 1 && (type == 17 || type == 3))
                    return buf[0] != 0 ? 1 : 0;
            }
            return null;
        }

        static string CleanBtName(string raw)
        {
            string s = raw;
            if (s.Contains(";(") && s.EndsWith(")")) s = s.Substring(s.IndexOf(";(") + 2).TrimEnd(')');
            s = Regex.Replace(s, @"\s*(Hands-Free AG|Avrcp 传输|Avrcp Transport|Stereo|LE)$", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrEmpty(s) ? raw : s;
        }

        static string CleanHidName(string raw)
        {
            string s = Regex.Replace(raw, @"\s*((NANO\s+)?dongle|receiver)$", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrEmpty(s) ? raw : s;
        }

        static string MakeShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "外设";
            string s = name.Trim();
            s = Regex.Replace(s, @"^OPPO\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^Xiaomi\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"^Logitech\s+", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+Wireless\s+Controller$", " 手柄", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s+LIGHTSPEED$", "", RegexOptions.IgnoreCase);
            return s.Trim();
        }

        static DeviceKind GuessKind(string name, string cls, string id)
        {
            string s = (name + " " + cls + " " + id).ToLowerInvariant();
            if (s.Contains("mouse") || s.Contains("鼠标")) return DeviceKind.Mouse;
            if (s.Contains("keyboard") || s.Contains("键盘")) return DeviceKind.Keyboard;
            if (s.Contains("xbox") || s.Contains("controller") || s.Contains("gamepad") || s.Contains("手柄") || s.Contains("xinput")) return DeviceKind.Gamepad;
            if (s.Contains("enco") || s.Contains("buds") || s.Contains("pod") || s.Contains("head") || s.Contains("audio") || s.Contains("ear") || s.Contains("wh-") || s.Contains("wf-") || s.Contains("耳机") || s.Contains("hecate")) return DeviceKind.Headset;
            return DeviceKind.Other;
        }
    }

    class WidgetConfig
    {
        public int X = -1, Y = -1;
        public PinMode Pin = PinMode.Bottom;
        public ColorTheme Theme = ColorTheme.Emerald;
        public bool ClickThrough = false;

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryWidget"); } }
        static string FilePath { get { return Path.Combine(Dir, "config.ini"); } }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "PeripheralBatteryWidget";

        public static WidgetConfig Load()
        {
            WidgetConfig c = new WidgetConfig();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('='); if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim(); int n;
                    if (k == "X" && int.TryParse(v, out n)) c.X = n;
                    else if (k == "Y" && int.TryParse(v, out n)) c.Y = n;
                    else if (k == "Pin" && int.TryParse(v, out n) && n >= 0 && n <= 2) c.Pin = (PinMode)n;
                    else if (k == "ColorTheme" && int.TryParse(v, out n) && n >= 0 && n <= 7) c.Theme = (ColorTheme)n;
                    else if (k == "ClickThrough") c.ClickThrough = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, string.Format("X={0}\r\nY={1}\r\nPin={2}\r\nColorTheme={3}\r\nClickThrough={4}\r\n",
                    X, Y, (int)Pin, (int)Theme, ClickThrough ? "1" : "0"));
            }
            catch { }
        }

        public static bool IsAutoStartEnabled()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false)) return k != null && k.GetValue(RunName) != null; }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (enable) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }

        public bool ResolveSystemIsDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                    if (k != null && k.GetValue("AppsUseLightTheme") is int) return ((int)k.GetValue("AppsUseLightTheme")) == 0;
            }
            catch { }
            return true;
        }

        // Sample actual desktop wallpaper luminance behind the given screen rectangle.
        // Returns true when bright/white text should be used (dark or mid-tone wallpaper),
        // and false only for genuinely bright/light wallpapers (Lum >= 182).
        public bool ResolveIsDarkBehindRect(Rectangle screenRect)
        {
            try
            {
                string wpPath = null;
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    if (Native.SystemParametersInfo(Native.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
                        wpPath = sb.ToString().Trim();
                }
                catch { }
                if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath))
                {
                    string trans = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                    if (File.Exists(trans)) wpPath = trans;
                }
                if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath))
                    return ResolveSystemIsDark();

                byte[] bytes = File.ReadAllBytes(wpPath);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                using (Bitmap bmp = new Bitmap(img))
                {
                    Screen scr = Screen.FromRectangle(screenRect);
                    Rectangle b = scr.Bounds;
                    if (b.Width <= 0 || b.Height <= 0 || bmp.Width <= 0 || bmp.Height <= 0)
                        return ResolveSystemIsDark();

                    // Compute Fill (cover) crop mapping — Windows 10/11 default WallpaperStyle=10
                    double scaleX = (double)bmp.Width / b.Width;
                    double scaleY = (double)bmp.Height / b.Height;
                    double scale = Math.Min(scaleX, scaleY);
                    double cropW = b.Width * scale;
                    double cropH = b.Height * scale;
                    double offX = (bmp.Width - cropW) * 0.5;
                    double offY = (bmp.Height - cropH) * 0.5;

                    int x0 = Math.Max(0, (int)Math.Floor(offX + (screenRect.Left - b.Left) * scale));
                    int y0 = Math.Max(0, (int)Math.Floor(offY + (screenRect.Top - b.Top) * scale));
                    int x1 = Math.Min(bmp.Width - 1, (int)Math.Ceiling(offX + (screenRect.Right - b.Left) * scale));
                    int y1 = Math.Min(bmp.Height - 1, (int)Math.Ceiling(offY + (screenRect.Bottom - b.Top) * scale));
                    if (x1 <= x0 || y1 <= y0) return ResolveSystemIsDark();

                    int stepX = Math.Max(1, (x1 - x0) / 14);
                    int stepY = Math.Max(1, (y1 - y0) / 14);
                    double lumSum = 0.0;
                    int count = 0;
                    for (int y = y0; y <= y1; y += stepY)
                    {
                        for (int x = x0; x <= x1; x += stepX)
                        {
                            Color c = bmp.GetPixel(x, y);
                            lumSum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                            count++;
                        }
                    }
                    if (count == 0) return ResolveSystemIsDark();
                    double avgLum = lumSum / count;
                    return avgLum < 182.0;
                }
            }
            catch { return ResolveSystemIsDark(); }
        }
    }

    static class BatteryHistory
    {
        struct Sample { public long UnixSec; public int Pct; public bool Charging; public int VoltageMv; }
        static readonly Dictionary<string, List<Sample>> _data = new Dictionary<string, List<Sample>>(StringComparer.OrdinalIgnoreCase);
        static bool _loaded = false;
        static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryWidget", "history.ini"); } }

        static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 4) continue;
                    long ts; int pct; int mv = 0;
                    if (!long.TryParse(p[1], out ts) || !int.TryParse(p[2], out pct)) continue;
                    if (p.Length >= 5) int.TryParse(p[4], out mv);
                    List<Sample> list;
                    if (!_data.TryGetValue(p[0], out list)) { list = new List<Sample>(); _data[p[0]] = list; }
                    list.Add(new Sample { UnixSec = ts, Pct = pct, Charging = (p[3] == "1"), VoltageMv = mv });
                }
            }
            catch { }
        }

        static void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, List<Sample>> kv in _data)
                {
                    foreach (Sample s in kv.Value)
                        sb.AppendFormat("{0}\t{1}\t{2}\t{3}\t{4}\r\n", kv.Key, s.UnixSec, s.Pct, s.Charging ? "1" : "0", s.VoltageMv);
                }
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public static void RecordAndEnrich(List<BatteryItem> items)
        {
            EnsureLoaded();
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            bool changed = false;

            foreach (BatteryItem it in items)
            {
                if (!it.IsOffline)
                {
                    List<Sample> list;
                    if (!_data.TryGetValue(it.Id, out list)) { list = new List<Sample>(); _data[it.Id] = list; }

                    if (list.Count == 0)
                    {
                        list.Add(new Sample { UnixSec = now, Pct = it.Percent, Charging = it.IsCharging, VoltageMv = it.VoltageMv });
                        changed = true;
                    }
                    else
                    {
                        Sample last = list[list.Count - 1];
                        bool stateChanged = (last.Pct != it.Percent) || (last.Charging != it.IsCharging);
                        bool gotFirstMv = (it.VoltageMv > 0 && last.VoltageMv == 0);
                        bool halfHourPassed = (now - last.UnixSec >= 1800);
                        bool mvShifted = (halfHourPassed && it.VoltageMv > 0 && last.VoltageMv > 0 && Math.Abs(it.VoltageMv - last.VoltageMv) >= 5);
                        bool hourPassed = (now - last.UnixSec >= 3600);

                        if (stateChanged || gotFirstMv || mvShifted)
                        {
                            list.Add(new Sample { UnixSec = now, Pct = it.Percent, Charging = it.IsCharging, VoltageMv = it.VoltageMv });
                            changed = true;
                        }
                        else if (hourPassed)
                        {
                            // Keep plateau endpoints instead of wasting history slots with duplicates
                            if (list.Count >= 2 && list[list.Count - 2].Pct == last.Pct && list[list.Count - 2].Charging == last.Charging && Math.Abs(list[list.Count - 2].VoltageMv - last.VoltageMv) < 5)
                                list[list.Count - 1] = new Sample { UnixSec = now, Pct = it.Percent, Charging = it.IsCharging, VoltageMv = it.VoltageMv > 0 ? it.VoltageMv : last.VoltageMv };
                            else
                                list.Add(new Sample { UnixSec = now, Pct = it.Percent, Charging = it.IsCharging, VoltageMv = it.VoltageMv > 0 ? it.VoltageMv : last.VoltageMv });
                            changed = true;
                        }

                        if (list.Count > 336) list.RemoveRange(0, list.Count - 336);
                    }
                }

                string estNote;
                string est = EstimateRemaining(it, out estNote);
                it.BackLabel = it.IsCharging ? "充电" : (!string.IsNullOrEmpty(est) ? est : "计算中");

                if (!it.IsCharging && !it.IsOffline && it.Detail.IndexOf("预计续航") < 0)
                {
                    if (!string.IsNullOrEmpty(estNote))
                        it.Detail = it.Detail + "\n预计续航 · " + estNote;
                    else
                        it.Detail = it.Detail + "\n预计续航 · 正在累积电量记录（约 1-2 小时后显示）";
                }
            }
            if (changed) Save();
        }

        static string FormatDuration(double remHours, bool isLowerBound)
        {
            string prefix = isLowerBound ? ">" : "";
            if (remHours >= 24.0 * 10.0) return prefix + string.Format("{0:F0}天", Math.Floor(remHours / 24.0));
            if (remHours >= 24.0) return prefix + (isLowerBound ? string.Format("{0:F0}天", Math.Floor(remHours / 24.0)) : string.Format("{0:F1}天", remHours / 24.0));
            if (remHours >= 1.0) return prefix + string.Format("{0:F0}h", isLowerBound ? Math.Floor(remHours) : Math.Round(remHours));
            return prefix + string.Format("{0:F0}m", Math.Max(1, Math.Round(remHours * 60)));
        }

        static string EstimateRemaining(BatteryItem it, out string note)
        {
            note = null;
            if (it.IsCharging || it.IsOffline) return null;
            List<Sample> list;
            if (!_data.TryGetValue(it.Id, out list) || list.Count < 2) return null;

            Sample newest = list[list.Count - 1];

            // Tier 1: Real percentage discharge slope (works for all peripherals, allows 2% bounce)
            Sample oldestPct = newest;
            for (int i = list.Count - 2; i >= 0; i--)
            {
                Sample s = list[i];
                if (s.Charging) break;
                if (s.Pct < oldestPct.Pct - 2) break; // real charge jump
                if (s.Pct >= oldestPct.Pct) oldestPct = s;
            }
            double pctHours = (newest.UnixSec - oldestPct.UnixSec) / 3600.0;
            int pctDrop = oldestPct.Pct - newest.Pct;
            if (pctHours >= 1.0 && pctDrop >= 1)
            {
                double remHours = it.Percent / (pctDrop / pctHours);
                if (remHours > 0 && remHours <= 24.0 * 90.0)
                {
                    string lbl = FormatDuration(remHours, false);
                    note = string.Format("约 {0}（按 {1:F1}h 掉电 {2}% 估算）", lbl, pctHours, pctDrop);
                    return lbl;
                }
            }

            // Tier 2: Real Li-ion voltage slope (smoothed endpoints, ignores +-7mV radio-load ripple!)
            if (it.VoltageMv > 3320 && it.VoltageMv < 4500)
            {
                List<Sample> cycle = new List<Sample>();
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    Sample s = list[i];
                    if (s.Charging) break;
                    if (s.VoltageMv <= 3000 || s.VoltageMv >= 4500) continue;
                    if (cycle.Count > 0 && s.VoltageMv < cycle[cycle.Count - 1].VoltageMv - 35) break; // recharged
                    cycle.Add(s);
                }
                if (cycle.Count >= 2)
                {
                    cycle.Reverse(); // chronological
                    int win = Math.Min(3, Math.Max(1, cycle.Count / 3));
                    double sumOldMv = 0, sumOldTs = 0, sumNewMv = 0, sumNewTs = 0;
                    for (int k = 0; k < win; k++) { sumOldMv += cycle[k].VoltageMv; sumOldTs += cycle[k].UnixSec; }
                    for (int k = cycle.Count - win; k < cycle.Count; k++) { sumNewMv += cycle[k].VoltageMv; sumNewTs += cycle[k].UnixSec; }
                    double oldMv = sumOldMv / win, newMv = sumNewMv / win;
                    double mvHours = ((sumNewTs / win) - (sumOldTs / win)) / 3600.0;
                    double mvDrop = oldMv - newMv;
                    if (mvHours >= 2.0 && mvDrop >= 15.0)
                    {
                        double remMv = Math.Max(0.0, newMv - 3300.0);
                        double remHours = remMv / (mvDrop / mvHours);
                        if (remHours > 0 && remHours <= 24.0 * 60.0)
                        {
                            string lbl = FormatDuration(remHours, false);
                            note = string.Format("约 {0}（按 {1:F1}h 电压降 {2:F0}mV 估算）", lbl, mvHours, mvDrop);
                            return lbl;
                        }
                    }
                }
            }

            // Tier 3: Conservative lower bound when firmware % has stayed completely flat for >= 5 hours
            // (Assumes up to 5% coarse step quantization so we never exaggerate remaining runtime)
            if (pctHours >= 5.0 && pctDrop <= 0 && it.Percent > 0)
            {
                double minHours = Math.Min(24.0 * 15.0, (it.Percent / 5.0) * pctHours);
                if (minHours >= 2.0)
                {
                    string lbl = FormatDuration(minHours, true);
                    note = string.Format("{0}（{1:F1}h 未掉电，保守估计）", lbl, pctHours);
                    return lbl;
                }
            }

            return null;
        }
    }

    enum AnimMode
    {
        EaseRefresh,
        RaindropReveal,
        SpringDamped
    }

    class AnimState
    {
        public string ItemId;
        public AnimMode Mode;
        public double StartPct;
        public double CurrentPct;
        public double Velocity;
        public double TargetPct;
        public int Phase;
        public long LastTicks;
        public double PhaseElapsed;
        public double PhaseDuration;
        public bool ScanDone;

        // Visual choreography channels read directly by renderer
        public double DropProgress;   // -1 = no drop, 0..0.36 = slowly emerge inside crest, 0.36..0.66 = plump linger & tremble, 0.66..1.0 = fall to 6 o'clock
        public double SplashProgress; // 0 = off, >0..1 = inside-out blooming splash crown arcing up to half ring height then falling back down
        public double BottomSurge;    // 0 = flat, >0..1 = subtle sloshing water swell at 6 o'clock pool
        public double WrapProgress;   // -1 = normal arc, 0..1 = dual streams rising 6 -> 12 o'clock
        public double RippleProgress; // 0 = off, >0..1 = expanding merge/refresh halo
        public double TrackAlpha = 1.0;
        public double NumAlpha = 1.0;
        public double NameAlpha = 1.0;
        public double BadgeAlpha = 1.0;
        public double StrokeBoost;    // subtle breathing swell at peak
    }

    static class LiquidGlassRenderer
    {
        public const float PadDip = 11f; // comfortable room for inside-out blooming splash crown without clipping
        public const float RingDip = 32f;
        public const float StrokeDip = 3.2f; // Apple iOS accessoryCircularCapacity exact 1:10 ratio
        public const float StartDeg = -90f;
        public const float MaxSweep = 360f;
        public const float CellWDip = 56f;
        public const float CellHDip = 53f;
        public const float GapDip = 8f;
        public const int MaxPerRow = 4;

        // Keep PrivateFontCollections alive for process lifetime
        static readonly PrivateFontCollection _pfcNum = LoadPrivateFont("MiSans-Demibold.ttf");
        static readonly PrivateFontCollection _pfcLbl = LoadPrivateFont("MiSans-Medium.ttf");
        static readonly FontFamily NumFamily = (_pfcNum != null && _pfcNum.Families.Length > 0)
            ? _pfcNum.Families[0] : new FontFamily(PickFont(new string[] { "Segoe UI Variable Display", "Bahnschrift", "Segoe UI" }, "Segoe UI"));
        internal static readonly FontFamily LabelFamily = (_pfcLbl != null && _pfcLbl.Families.Length > 0)
            ? _pfcLbl.Families[0] : new FontFamily(PickFont(new string[] { "Noto Sans SC Medium", "Noto Sans SC", "Microsoft YaHei UI" }, "Microsoft YaHei UI"));
        internal static readonly FontFamily MenuFamily = new FontFamily(PickFont(new string[] { "Noto Sans SC Medium", "Segoe UI Variable Text Semibold", "Microsoft YaHei UI" }, LabelFamily.Name));
        static readonly bool NumUsesPrivate = (_pfcNum != null && _pfcNum.Families.Length > 0);
        static readonly bool LblUsesPrivate = (_pfcLbl != null && _pfcLbl.Families.Length > 0);

        static PrivateFontCollection LoadPrivateFont(string fileName)
        {
            try
            {
                string baseDir = Application.StartupPath;
                if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string p = Path.Combine(baseDir, "fonts", fileName);
                if (!File.Exists(p)) return null;
                PrivateFontCollection pfc = new PrivateFontCollection();
                pfc.AddFontFile(p);
                return pfc;
            }
            catch { return null; }
        }

        static string PickFont(string[] candidates, string fallback)
        {
            try
            {
                using (InstalledFontCollection col = new InstalledFontCollection())
                {
                    HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (FontFamily ff in col.Families) installed.Add(ff.Name);
                    foreach (string c in candidates) if (installed.Contains(c)) return c;
                }
            }
            catch { }
            return fallback;
        }

        public static Bitmap Render(List<BatteryItem> items, bool dark, ColorTheme theme, float scale, int hoverIndex, bool refreshing, Dictionary<string, AnimState> anims, string backId, float backReveal, out List<RectangleF> cellRects, out List<RectangleF> nameRects)
        {
            cellRects = new List<RectangleF>();
            nameRects = new List<RectangleF>();

            int count = Math.Max(1, items.Count);
            int cols = Math.Min(MaxPerRow, count);
            int rows = (count + MaxPerRow - 1) / MaxPerRow;

            float padPx = (float)Math.Round(PadDip * scale);
            float cellW = (float)Math.Round(CellWDip * scale);
            float cellH = (float)Math.Round(CellHDip * scale);
            float gapPx = (float)Math.Round(GapDip * scale);
            float ringPx = (float)Math.Round(RingDip * scale);
            if (((int)ringPx % 2) != 0) ringPx += 1f;

            int outW = (int)(padPx * 2 + cols * cellW + (cols - 1) * gapPx);
            int outH = (int)(padPx * 2 + rows * cellH + (rows - 1) * gapPx);

            if (items.Count > 0)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    int col = i % MaxPerRow;
                    int row = i / MaxPerRow;
                    cellRects.Add(new RectangleF(padPx + col * (cellW + gapPx), padPx + row * (cellH + gapPx), cellW, cellH));
                }
            }

            // Step 1: 2x supersampled open-bottom 260° watchOS-style gradient gauge arcs
            const int ss = 2;
            Bitmap finalBmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
            using (Bitmap ringsHi = new Bitmap(outW * ss, outH * ss, PixelFormat.Format32bppArgb))
            using (Graphics gr = Graphics.FromImage(ringsHi))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gr.Clear(Color.Transparent);

                if (items.Count == 0)
                {
                    float rx = (float)Math.Round((outW - ringPx) * 0.5f) * ss;
                    float ry = (padPx + 2f * scale) * ss;
                    float rSz = ringPx * ss;
                    float st = (float)Math.Max(4.0, Math.Round(StrokeDip * scale)) * ss;
                    RectangleF rr = new RectangleF(rx, ry, rSz, rSz);
                    Color trk = dark ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(38, 15, 23, 42);
                    using (Pen tp = new Pen(trk, st))
                        gr.DrawEllipse(tp, rr);
                }
                else
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        BatteryItem item = items[i];
                        RectangleF cell = cellRects[i];
                        bool isHover = (i == hoverIndex);

                        double dispPct = item.Percent;
                        AnimState stAnim = null;
                        if (anims != null) anims.TryGetValue(item.Id, out stAnim);
                        if (stAnim != null) dispPct = Math.Max(0.0, Math.Min(100.0, stAnim.CurrentPct));

                        double trackA = stAnim != null ? stAnim.TrackAlpha : 1.0;
                        double badgeA = stAnim != null ? stAnim.BadgeAlpha : 1.0;
                        double ripple = stAnim != null ? stAnim.RippleProgress : 0.0;
                        double boost = stAnim != null ? stAnim.StrokeBoost : 0.0;

                        // Invisible hit region (alpha 2/255) covering ring AND widened name label band so hover events never drop
                        using (SolidBrush hit = new SolidBrush(Color.FromArgb(2, 0, 0, 0)))
                            gr.FillRectangle(hit, (cell.X - 4f) * ss, cell.Y * ss, (cell.Width + 8f) * ss, (cell.Height + 2f * scale) * ss);

                        float rx = (float)Math.Round(cell.X + (cell.Width - ringPx) * 0.5f) * ss;
                        float ry = (float)Math.Round(cell.Y + 2f * scale) * ss;
                        float rSz = ringPx * ss;
                        float st = (float)Math.Max(3.0, Math.Round((isHover ? StrokeDip + 0.35f : StrokeDip + boost) * scale)) * ss;
                        RectangleF rr = new RectangleF(rx, ry, rSz, rSz);

                        double colorPct = (stAnim != null && stAnim.Mode == AnimMode.RaindropReveal && stAnim.Phase <= 2)
                            ? stAnim.TargetPct : dispPct;
                        Color[] pal = GetGradientPalette(colorPct, item.IsCharging, dark, theme);
                        bool isObsidianArc = (theme == ColorTheme.Obsidian && !item.IsCharging && colorPct > 10.0 && !item.IsOffline);
                        Color c1 = item.IsOffline ? (dark ? Color.FromArgb(145, 160, 174, 192) : Color.FromArgb(145, 100, 116, 139)) : pal[0];
                        Color c2 = item.IsOffline ? (dark ? Color.FromArgb(165, 203, 213, 225) : Color.FromArgb(165, 148, 163, 184)) : pal[1];

                        // Expanding luminous merge / refresh ripple halo
                        if (ripple > 0.001 && ripple < 1.0 && !item.IsOffline)
                        {
                            float expand = (float)(ripple * 6.5 * scale) * ss;
                            int rAlpha = (int)Math.Round((1.0 - ripple) * (1.0 - ripple) * (dark ? 115 : 85));
                            float rStroke = (float)((1.0 - ripple * 0.65) * 2.2 * scale) * ss;
                            if (rAlpha > 1)
                            {
                                using (Pen rp = new Pen(Color.FromArgb(rAlpha, c2.R, c2.G, c2.B), Math.Max(0.8f, rStroke)))
                                    gr.DrawEllipse(rp, rr.X - expand, rr.Y - expand, rr.Width + expand * 2f, rr.Height + expand * 2f);
                            }
                        }

                        // Whisper-soft translucent full 360° track (fades in smoothly during raindrop reveal)
                        if (trackA > 0.01)
                        {
                            Color trk = dark ? Color.FromArgb((int)(54 * trackA), 255, 255, 255) : Color.FromArgb((int)(42 * trackA), 15, 23, 42);
                            Color trkSh = dark ? Color.FromArgb((int)(28 * trackA), 0, 0, 0) : Color.FromArgb((int)(20 * trackA), 255, 255, 255);
                            using (Pen tsp = new Pen(trkSh, st + 0.4f * ss))
                                gr.DrawEllipse(tsp, rr.X, rr.Y + 0.5f * ss, rr.Width, rr.Height);
                            using (Pen tp = new Pen(trk, st))
                                gr.DrawEllipse(tp, rr);
                        }

                        // Special choreography: Reverse raindrop falling to 6 o'clock -> splash -> dual streams rising 6 -> 12 o'clock
                        if (stAnim != null && stAnim.Mode == AnimMode.RaindropReveal && stAnim.Phase <= 2)
                        {
                            float rMid = rr.Width * 0.5f;
                            float rcx = rr.X + rMid;
                            float rcy = rr.Y + rMid;
                            float bottomY = rr.Bottom;

                            if (stAnim.Phase == 1 && stAnim.DropProgress >= 0.0)
                            {
                                float p = (float)Math.Max(0.0, Math.Min(1.0, stAnim.DropProgress));
                                float unit = scale * ss;
                                // Classic pure emerald 💧 teardrop anchored at its pointed tip inside 12 o'clock — ZERO ball, ZERO white shell!
                                float anchorY = rr.Y + st * 0.22f;
                                float dR = st * 0.80f;

                                if (p < 0.80f)
                                {
                                    float scX = 1.0f;
                                    float scY = 1.0f;
                                    float dAlphaF = 1.0f;
                                    float stretch = 0f;

                                    if (p < 0.48f)
                                    {
                                        // Stage 1a (0.00..0.48): calm, steady near-linear swell from tiny 💧 to full plump 💧
                                        float u = p / 0.48f;
                                        float smooth = u * u * (3.0f - 2.0f * u);
                                        float grow = 0.78f * u + 0.22f * smooth;
                                        float sc = 0.14f + 0.86f * grow;
                                        scX = sc;
                                        scY = sc;
                                        dAlphaF = Math.Min(1.0f, u * 3.0f);
                                    }
                                    else
                                    {
                                        // Stage 1b (0.48..0.80): steadily stretches downward to MAXIMUM elongation right before release!
                                        float w = (p - 0.48f) / 0.32f;
                                        stretch = (float)Math.Pow(w, 1.45) * 0.56f;
                                        scX = 1.0f - stretch * 0.26f;
                                        scY = 1.0f + stretch;
                                    }

                                    float rxD = Math.Max(0.55f, dR * 1.24f * scX);
                                    float ryD = Math.Max(0.75f, dR * 1.38f * scY);
                                    int dAlpha = (int)Math.Max(0, Math.Min(255, Math.Round(dAlphaF * 255f)));

                                    if (dAlpha > 2)
                                    {
                                        // Anchored cleanly at the pointed tip (rcx, anchorY) with a rich, plump teardrop contour
                                        System.Drawing.Drawing2D.GraphicsState gs = gr.Save();
                                        try
                                        {
                                            gr.TranslateTransform(rcx, anchorY);

                                            using (GraphicsPath dp = new GraphicsPath())
                                            {
                                                float cyL = ryD * 1.56f;
                                                dp.AddBezier(0f, 0f,
                                                             rxD * 1.30f, cyL - ryD * 0.22f,
                                                             rxD * 1.24f, cyL + ryD * 0.90f,
                                                             0f, cyL + ryD * 0.96f);
                                                dp.AddBezier(0f, cyL + ryD * 0.96f,
                                                            -rxD * 1.24f, cyL + ryD * 0.90f,
                                                            -rxD * 1.30f, cyL - ryD * 0.22f,
                                                             0f, 0f);
                                                dp.CloseFigure();

                                                RectangleF bounds = dp.GetBounds();
                                                if (bounds.Height < 1.0f) bounds.Height = 1.0f;
                                                if (bounds.Width < 1.0f) bounds.Width = 1.0f;
                                                using (LinearGradientBrush db = new LinearGradientBrush(bounds,
                                                    Color.FromArgb(dAlpha, c2), Color.FromArgb(dAlpha, c1), 90f))
                                                    gr.FillPath(db, dp);
                                            }
                                            // Tiny crisp internal pinpoint glint on lower-left belly (zero white outer shell!)
                                            if (dAlpha > 110 && scX > 0.42f)
                                            {
                                                float gSz = Math.Max(0.75f, rxD * 0.26f);
                                                using (SolidBrush sp = new SolidBrush(Color.FromArgb((int)(130 * dAlphaF), 255, 255, 255)))
                                                    gr.FillEllipse(sp, -rxD * 0.34f, ryD * 1.38f, gSz, gSz * 1.2f);
                                            }
                                        }
                                        finally
                                        {
                                            gr.Restore(gs);
                                        }
                                    }
                                }
                                else
                                {
                                    // Stage 1c (0.80..1.00): crisp, fast stretched fall straight into 6 o'clock — ZERO stall before splash!
                                    float t = (p - 0.80f) / 0.20f;
                                    float fallStart = anchorY + dR * 2.85f;
                                    float cy = fallStart + (bottomY - fallStart) * (float)Math.Pow(t, 1.9);
                                    float stretchY = 1.56f + 0.28f * t;
                                    float stretchX = 0.80f - 0.10f * t;

                                    // Two tiny pure-green micro-droplets trailing behind during fall
                                    if (t > 0.10f && t < 0.90f)
                                    {
                                        float trailA = Math.Min(1f, (t - 0.10f) / 0.14f) * (1f - Math.Max(0f, (t - 0.70f) / 0.20f));
                                        float y1 = Math.Max(anchorY, cy - dR * 2.65f * stretchY);
                                        float y2 = Math.Max(anchorY, cy - dR * 3.95f * stretchY);
                                        using (SolidBrush tb1 = new SolidBrush(Color.FromArgb((int)(205 * trailA), c2.R, c2.G, c2.B)))
                                            gr.FillEllipse(tb1, rcx - dR * 0.24f, y1, dR * 0.48f, dR * 0.74f);
                                        if (y2 > anchorY + 0.5f * unit)
                                            using (SolidBrush tb2 = new SolidBrush(Color.FromArgb((int)(135 * trailA), c2.R, c2.G, c2.B)))
                                                gr.FillEllipse(tb2, rcx - dR * 0.16f, y2, dR * 0.32f, dR * 0.44f);
                                    }

                                    using (GraphicsPath dp = new GraphicsPath())
                                    {
                                        float rxD = dR * stretchX;
                                        float ryD = dR * stretchY;
                                        dp.AddBezier(rcx, cy - ryD * 1.78f,
                                                     rcx + rxD * 1.16f, cy - ryD * 0.22f,
                                                     rcx + rxD * 1.10f, cy + ryD * 0.90f,
                                                     rcx, cy + ryD * 0.96f);
                                        dp.AddBezier(rcx, cy + ryD * 0.96f,
                                                     rcx - rxD * 1.10f, cy + ryD * 0.90f,
                                                     rcx - rxD * 1.16f, cy - ryD * 0.22f,
                                                     rcx, cy - ryD * 1.78f);
                                        dp.CloseFigure();
                                        RectangleF bounds = dp.GetBounds();
                                        if (bounds.Height < 1.0f) bounds.Height = 1.0f;
                                        if (bounds.Width < 1.0f) bounds.Width = 1.0f;
                                        using (LinearGradientBrush db = new LinearGradientBrush(bounds, c2, c1, 90f))
                                            gr.FillPath(db, dp);
                                    }
                                    float gSz = Math.Max(0.75f, dR * 0.20f);
                                    using (SolidBrush sp = new SolidBrush(Color.FromArgb(128, 255, 255, 255)))
                                        gr.FillEllipse(sp, rcx - dR * 0.24f, cy - dR * 0.14f, gSz, gSz * 1.25f);
                                }
                            }
                            else if (stAnim.Phase == 2 && stAnim.WrapProgress >= 0.0)
                            {
                                float wp = (float)Math.Max(0.0, Math.Min(1.0, stAnim.WrapProgress));
                                float halfSweep = Math.Max(2f, 180f * wp);

                                // Soft ambient glow behind both rising liquid streams (clean theme green, zero white shell)
                                using (Pen gl = new Pen(Color.FromArgb(dark ? 28 : 18, c1.R, c1.G, c1.B), st + 2.8f * ss)
                                { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                {
                                    gr.DrawArc(gl, rr, 90f, halfSweep);
                                    gr.DrawArc(gl, rr, 90f, -halfSweep);
                                }

                                // Dual symmetric gradient arcs rising from 6 o'clock up to 12 o'clock
                                using (LinearGradientBrush lgb = new LinearGradientBrush(rr, c1, c2, -90f))
                                using (Pen ap = new Pen(lgb, st) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                {
                                    gr.DrawArc(ap, rr, 90f, halfSweep);
                                    gr.DrawArc(ap, rr, 90f, -halfSweep);
                                }

                                // Subtle liquid surge/swell pooling gently at 6 o'clock when splash water merges back!
                                if (stAnim.BottomSurge > 0.01)
                                {
                                    float sg = (float)stAnim.BottomSurge;
                                    float surgeSweep = 24f + 14f * sg;
                                    float surgeStroke = st + (1.15f * sg) * scale * ss;
                                    using (Pen spCore = new Pen(Color.FromArgb((int)(200 * sg), c2.R, c2.G, c2.B), surgeStroke)
                                    { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                        gr.DrawArc(spCore, rr, 90f - surgeSweep * 0.72f, surgeSweep * 1.44f);
                                }

                                // Delicate pure-green-bright tip meniscus beads riding both rising arcs
                                if (wp < 0.99f)
                                {
                                    double[] tips = new double[] { (90.0 + halfSweep) * Math.PI / 180.0, (90.0 - halfSweep) * Math.PI / 180.0 };
                                    float glint = st * 0.42f;
                                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(145, 255, 255, 255)))
                                    {
                                        foreach (double ang in tips)
                                        {
                                            float gx = rcx + (float)Math.Cos(ang) * rMid;
                                            float gy = rcy + (float)Math.Sin(ang) * rMid;
                                            gr.FillEllipse(gb, gx - glint * 0.5f, gy - glint * 0.5f, glint, glint);
                                        }
                                    }
                                }
                            }

                            // Strictly INSIDE-ONLY splash: arcs upward inside the ring, then merges seamlessly INTO the green ring!
                            if (stAnim.SplashProgress > 0.001 && stAnim.SplashProgress < 1.0)
                            {
                                float sp = (float)stAnim.SplashProgress;
                                float unit = scale * ss;
                                float clipRad = rMid + st * 0.12f;

                                using (GraphicsPath innerClip = new GraphicsPath())
                                {
                                    innerClip.AddEllipse(rcx - clipRad, rcy - clipRad, clipRad * 2f, clipRad * 2f);
                                    Region oldClip = gr.Clip;
                                    gr.SetClip(innerClip, CombineMode.Intersect);
                                    try
                                    {
                                        // Simultaneous crisp ~15% central rebound bead (Worthington jet) right at impact!
                                        if (sp < 0.30f)
                                        {
                                            float b = sp / 0.30f;
                                            float bounceH = rr.Width * 0.15f;
                                            float jy = (bottomY - st * 0.45f) - bounceH * (4.0f * b * (1.0f - b));
                                            float jr = (1.30f - 0.35f * b) * unit;
                                            int ja = (int)(Math.Min(1.0f, (1.0f - b) * 3.0f) * 238f);
                                            if (ja > 4)
                                            {
                                                using (SolidBrush jb = new SolidBrush(Color.FromArgb(ja, c2.R, c2.G, c2.B)))
                                                    gr.FillEllipse(jb, rcx - jr, jy - jr, jr * 2f, jr * 2f);
                                            }
                                        }

                                        // 6 ballistic droplets STRICTLY inside the circle, unmistakably fanning FROM INSIDE OUTWARD
                                        // (inner-low -> mid-wide -> outer-sweeping) and melting straight into the green ring!
                                        // { dirSign, x0 (DIP), vx (DIP), gravity (DIP), tLand (0..1), radius (DIP) }
                                        float[][] drops = new float[][]
                                        {
                                            new float[] { -1f, 0.5f,  8.5f, 110f, 0.56f, 0.85f },
                                            new float[] {  1f, 0.5f,  8.5f, 110f, 0.56f, 0.85f },
                                            new float[] { -1f, 1.0f, 15.2f, 140f, 0.72f, 1.12f },
                                            new float[] {  1f, 1.0f, 15.2f, 140f, 0.72f, 1.12f },
                                            new float[] { -1f, 1.5f, 21.5f, 166f, 0.84f, 1.32f },
                                            new float[] {  1f, 1.5f, 21.5f, 166f, 0.84f, 1.32f }
                                        };
                                        foreach (float[] d in drops)
                                        {
                                            float tLand = d[4];
                                            if (sp >= tLand) continue;
                                            float gAcc = d[3];
                                            float vy0 = 0.5f * gAcc * tLand;
                                            float dx = d[0] * (d[1] + d[2] * sp) * unit;
                                            float dy = (-vy0 * sp + 0.5f * gAcc * sp * sp) * unit;
                                            float px = rcx + dx;
                                            float py = (bottomY - st * 0.35f) + dy;

                                            // Merge cleanly into the green ring wall once reached (never float outside!)
                                            float dCenter = (float)Math.Sqrt((px - rcx) * (px - rcx) + (py - rcy) * (py - rcy));
                                            if (sp > 0.14f && dCenter >= rMid) continue;

                                            float life = sp / tLand;
                                            float wallFade = (sp > 0.14f && dCenter > rMid - st * 0.9f)
                                                ? Math.Max(0f, (rMid - dCenter) / (st * 0.9f)) : 1.0f;
                                            float fade = (life < 0.70f ? 1.0f : (1.0f - (life - 0.70f) / 0.30f)) * wallFade;
                                            float rad = d[5] * (1.0f - life * 0.22f) * unit;
                                            int alpha = (int)Math.Max(0, Math.Min(255, fade * 242));
                                            if (rad < 0.35f || alpha < 6) continue;

                                            // Pure green tangent streak (NO white halo!)
                                            float spPrev = Math.Max(0f, sp - 0.068f);
                                            float pdx = d[0] * (d[1] + d[2] * spPrev) * unit;
                                            float pdy = (-vy0 * spPrev + 0.5f * gAcc * spPrev * spPrev) * unit;
                                            using (Pen tail = new Pen(Color.FromArgb((int)(alpha * 0.55), c2.R, c2.G, c2.B), Math.Max(0.7f, rad * 1.15f))
                                            { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                                gr.DrawLine(tail, rcx + pdx, (bottomY - st * 0.35f) + pdy, px, py);

                                            using (SolidBrush db = new SolidBrush(Color.FromArgb(alpha, c2.R, c2.G, c2.B)))
                                                gr.FillEllipse(db, px - rad, py - rad, rad * 2f, rad * 2f);
                                            // Tiny crisp internal highlight pinpoint
                                            float gSz = Math.Max(0.6f, rad * 0.34f);
                                            using (SolidBrush dw = new SolidBrush(Color.FromArgb((int)(alpha * 0.48), 255, 255, 255)))
                                                gr.FillEllipse(dw, px - rad * 0.36f, py - rad * 0.34f, gSz, gSz);
                                        }
                                    }
                                    finally
                                    {
                                        gr.Clip = oldClip;
                                    }
                                }
                            }
                        }
                        else
                        {
                            float sweep = (float)Math.Max(0.0, Math.Min(MaxSweep, MaxSweep * (dispPct / 100.0)));

                            // Delicate colored ambient aura (for Obsidian, subtle silver rim keeps it readable on dark wallpapers)
                            if (sweep > 1.2f && !item.IsOffline)
                            {
                                if (isObsidianArc)
                                {
                                    using (Pen rim = new Pen(Color.FromArgb(dark ? 115 : 55, 226, 232, 240), st + 2.0f * ss)
                                    { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                        gr.DrawArc(rim, rr, StartDeg, sweep);
                                }
                                else
                                {
                                    int glowA = isHover ? 42 : (dark ? 26 : 18);
                                    if (boost > 0.01) glowA = Math.Min(90, glowA + (int)(boost * 65));
                                    using (Pen gl = new Pen(Color.FromArgb(glowA, c1.R, c1.G, c1.B), st + 2.6f * ss)
                                    { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                        gr.DrawArc(gl, rr, StartDeg, sweep);
                                }
                            }

                            // Rich smooth organic gradient active arc
                            if (sweep > 1.2f)
                            {
                                using (LinearGradientBrush lgb = new LinearGradientBrush(rr, c1, c2, 45f))
                                using (Pen ap = new Pen(lgb, st) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                    gr.DrawArc(ap, rr, StartDeg, sweep);
                            }
                        }

                        // Sleek charging lightning micro-badge tucked cleanly at bottom-right of ring
                        if (item.IsCharging && badgeA > 0.02)
                        {
                            float bs = (float)Math.Round(10.0f * scale) * ss;
                            RectangleF badge = new RectangleF(rr.Right - bs + 2.4f * ss, rr.Bottom - bs + 2.0f * ss, bs, bs);
                            using (SolidBrush bgb = new SolidBrush(Color.FromArgb((int)((dark ? 245 : 248) * badgeA), dark ? 16 : 255, dark ? 20 : 255, dark ? 30 : 255)))
                                gr.FillEllipse(bgb, badge);
                            using (Pen bp = new Pen(Color.FromArgb((int)(255 * badgeA), dark ? c2 : c1), 1.0f * ss))
                                gr.DrawEllipse(bp, badge);
                            float bx = badge.X + bs * 0.28f, by = badge.Y + bs * 0.16f;
                            float bw = bs * 0.44f, bh = bs * 0.68f;
                            PointF[] bolt = new PointF[]
                            {
                                new PointF(bx + bw * 0.68f, by),
                                new PointF(bx, by + bh * 0.56f),
                                new PointF(bx + bw * 0.50f, by + bh * 0.56f),
                                new PointF(bx + bw * 0.30f, by + bh),
                                new PointF(bx + bw, by + bh * 0.43f),
                                new PointF(bx + bw * 0.52f, by + bh * 0.43f)
                            };
                            using (SolidBrush bb = new SolidBrush(Color.FromArgb((int)(255 * badgeA), dark ? c2 : c1)))
                                gr.FillPolygon(bb, bolt);
                        }
                    }
                }

                // Downsample ONLY vector arcs cleanly to exact 1:1 physical pixels
                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(ringsHi, new Rectangle(0, 0, outW, outH), new Rectangle(0, 0, ringsHi.Width, ringsHi.Height), GraphicsUnit.Pixel);

                    // Step 2: Native 1:1 pixel typography — clean watchOS proportions, NO cramped '%'
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.TextContrast = 0;

                    Color txtPrimary = dark ? Color.FromArgb(250, 252, 255) : Color.FromArgb(15, 23, 42);
                    Color txtName = dark ? Color.FromArgb(238, 243, 250) : Color.FromArgb(24, 32, 46);
                    Color txtShadow = dark ? Color.FromArgb(115, 0, 0, 0) : Color.FromArgb(105, 255, 255, 255);
                    Color txtHalo = dark ? Color.FromArgb(34, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255);

                    float fNumPx = (float)Math.Round(RingDip * 0.36f * scale);
                    float fNum100Px = (float)Math.Round(RingDip * 0.30f * scale);
                    float fNamePx = (float)Math.Round(10.2f * scale);

                    StringFormat sfCenter = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap
                    };

                    FontStyle numStyle = NumUsesPrivate ? FontStyle.Regular :
                        (NumFamily.Name.Equals("Bahnschrift", StringComparison.OrdinalIgnoreCase) ? FontStyle.Regular : FontStyle.Bold);
                    FontFamily nameFam = LabelFamily;
                    FontStyle nameStyle = FontStyle.Regular;

                    using (Font fNum = new Font(NumFamily, fNumPx, numStyle, GraphicsUnit.Pixel))
                    using (Font fNum100 = new Font(NumFamily, fNum100Px, numStyle, GraphicsUnit.Pixel))
                    using (Font fName = new Font(nameFam, fNamePx, nameStyle, GraphicsUnit.Pixel))
                    using (SolidBrush shb = new SolidBrush(txtShadow))
                    using (SolidBrush hlb = new SolidBrush(txtHalo))
                    using (SolidBrush pmb = new SolidBrush(txtPrimary))
                    using (SolidBrush nmb = new SolidBrush(txtName))
                    {
                        if (items.Count == 0)
                        {
                            int rx = (int)Math.Round((outW - ringPx) * 0.5f);
                            int ry = (int)Math.Round(padPx + 2f * scale);
                            Rectangle rRect = new Rectangle(rx, ry, (int)ringPx, (int)ringPx);
                            DrawCrispText(g, "--", fNum, pmb, shb, hlb, rRect, sfCenter);
                            Rectangle nmRect = new Rectangle(2, (int)(ry + ringPx + Math.Round(5.0f * scale)), outW - 4, (int)Math.Round(17f * scale));
                            DrawCrispText(g, "无外设", fName, nmb, shb, hlb, nmRect, sfCenter);
                        }
                        else
                        {
                            for (int i = 0; i < items.Count; i++)
                            {
                                BatteryItem item = items[i];
                                RectangleF cell = cellRects[i];
                                int rx = (int)Math.Round(cell.X + (cell.Width - ringPx) * 0.5f);
                                int ry = (int)Math.Round(cell.Y + 2f * scale);
                                Rectangle rr = new Rectangle(rx, ry + (int)Math.Round(0.5f * scale), (int)ringPx, (int)ringPx);

                                // Record generous hover target covering the device name directly underneath the ring
                                float nameHitTop = ry + ringPx + 1.5f * scale;
                                float nameHitBot = cell.Bottom + 2.0f * scale;
                                nameRects.Add(new RectangleF(cell.X - 4f, nameHitTop, cell.Width + 8f, Math.Max(14f * scale, nameHitBot - nameHitTop)));

                                int dispInt = item.Percent;
                                AnimState stAnim = null;
                                if (anims != null) anims.TryGetValue(item.Id, out stAnim);
                                if (stAnim != null)
                                    dispInt = (int)Math.Round(Math.Max(0.0, Math.Min(100.0, stAnim.CurrentPct)));

                                double numA = stAnim != null ? stAnim.NumAlpha : 1.0;
                                double nameA = stAnim != null ? stAnim.NameAlpha : 1.0;

                                Color[] pal = GetGradientPalette(dispInt, item.IsCharging, dark, theme);
                                Color numCol = item.IsOffline
                                    ? (dark ? Color.FromArgb(212, 222, 236) : Color.FromArgb(55, 65, 81))
                                    : (item.IsCharging ? (dark ? pal[1] : pal[0]) : txtPrimary);

                                float reveal = (backId != null && item.Id == backId) ? Math.Max(0f, Math.Min(1f, backReveal)) : 0f;
                                if (numA > 0.01 && reveal < 0.99f)
                                {
                                    int aFg = (int)Math.Round(255 * numA * (1f - reveal));
                                    int aSh = (int)Math.Round(txtShadow.A * numA * (1f - reveal));
                                    int aHl = (int)Math.Round(txtHalo.A * numA * (1f - reveal));
                                    using (SolidBrush nb = new SolidBrush(Color.FromArgb(aFg, numCol.R, numCol.G, numCol.B)))
                                    using (SolidBrush nsh = new SolidBrush(Color.FromArgb(aSh, txtShadow.R, txtShadow.G, txtShadow.B)))
                                    using (SolidBrush nhl = new SolidBrush(Color.FromArgb(aHl, txtHalo.R, txtHalo.G, txtHalo.B)))
                                    {
                                        Font nf = dispInt >= 100 ? fNum100 : fNum;
                                        DrawCrispText(g, dispInt.ToString(), nf, nb, nsh, nhl, rr, sfCenter);
                                    }
                                }
                                if (numA > 0.01 && reveal > 0.01f && !string.IsNullOrEmpty(item.BackLabel))
                                {
                                    int aFg = (int)Math.Round(255 * numA * reveal);
                                    int aSh = (int)Math.Round(txtShadow.A * numA * reveal);
                                    int aHl = (int)Math.Round(txtHalo.A * numA * reveal);
                                    string bl = item.BackLabel;
                                    bool hasCjk = Regex.IsMatch(bl, @"[\u4e00-\u9fff]");
                                    float bSize = hasCjk ? (bl.Length >= 4 ? (float)Math.Round(8.0f * scale) : (float)Math.Round(8.6f * scale)) : (float)Math.Round(9.6f * scale);
                                    FontFamily bFam = hasCjk ? nameFam : NumFamily;
                                    FontStyle bSty = (!NumUsesPrivate && !bFam.Name.Equals("Bahnschrift", StringComparison.OrdinalIgnoreCase)) ? FontStyle.Bold : FontStyle.Regular;
                                    Color backCol = dark ? pal[1] : pal[0];
                                    if (!item.IsCharging && !item.IsOffline) backCol = txtPrimary;
                                    using (Font fBack = new Font(bFam, bSize, bSty, GraphicsUnit.Pixel))
                                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(aFg, backCol.R, backCol.G, backCol.B)))
                                    using (SolidBrush bsh = new SolidBrush(Color.FromArgb(aSh, txtShadow.R, txtShadow.G, txtShadow.B)))
                                    using (SolidBrush bhl = new SolidBrush(Color.FromArgb(aHl, txtHalo.R, txtHalo.G, txtHalo.B)))
                                    {
                                        DrawCrispText(g, bl, fBack, bb, bsh, bhl, rr, sfCenter);
                                    }
                                }

                                // Device name cleanly centered underneath (Demibold + crisp anti-contrast halo!)
                                if (nameA > 0.01)
                                {
                                    string label = string.IsNullOrEmpty(item.ShortName) ? item.Name : item.ShortName;
                                    int riseY = (int)Math.Round((1.0 - nameA) * 3.0 * scale);
                                    Rectangle nmRect = new Rectangle((int)Math.Round(cell.X - 4f), (int)(ry + ringPx + Math.Round(5.0f * scale)) + riseY, (int)Math.Round(cell.Width + 8f), (int)Math.Round(17f * scale));
                                    Color nBase = item.IsOffline ? Color.FromArgb(205, txtName.R, txtName.G, txtName.B) : txtName;
                                    using (SolidBrush nmF = new SolidBrush(Color.FromArgb((int)Math.Round(nBase.A * nameA), nBase.R, nBase.G, nBase.B)))
                                    using (SolidBrush nmSh = new SolidBrush(Color.FromArgb((int)Math.Round(txtShadow.A * nameA), txtShadow.R, txtShadow.G, txtShadow.B)))
                                    using (SolidBrush nmHl = new SolidBrush(Color.FromArgb((int)Math.Round(txtHalo.A * nameA), txtHalo.R, txtHalo.G, txtHalo.B)))
                                        DrawCrispText(g, label, fName, nmF, nmSh, nmHl, nmRect, sfCenter);
                                }
                            }
                        }
                    }
                }
            }
            return finalBmp;
        }

        // Tight subtle 4-direction anti-contrast halo + 1px drop shadow so text stays razor-sharp on ANY wallpaper
        static void DrawCrispText(Graphics g, string text, Font font, Brush fg, Brush shadow, Brush halo, Rectangle rect, StringFormat sf)
        {
            g.DrawString(text, font, halo, new Rectangle(rect.X - 1, rect.Y, rect.Width, rect.Height), sf);
            g.DrawString(text, font, halo, new Rectangle(rect.X + 1, rect.Y, rect.Width, rect.Height), sf);
            g.DrawString(text, font, halo, new Rectangle(rect.X, rect.Y - 1, rect.Width, rect.Height), sf);
            g.DrawString(text, font, shadow, new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height), sf);
            g.DrawString(text, font, fg, rect, sf);
        }

        public static string GetThemeLabel(ColorTheme theme)
        {
            switch (theme)
            {
                case ColorTheme.Obsidian: return "曜石黑";
                case ColorTheme.Crimson:  return "烈焰红";
                case ColorTheme.Sunset:   return "落日橙";
                case ColorTheme.Amber:    return "琥珀黄";
                case ColorTheme.Emerald:  return "翡翠绿";
                case ColorTheme.Cyan:     return "冰川青";
                case ColorTheme.Sky:      return "晴空蓝";
                case ColorTheme.Violet:   return "极光紫";
                default:                  return "翡翠绿";
            }
        }

        public static Color[] GetThemeSwatch(ColorTheme theme)
        {
            switch (theme)
            {
                case ColorTheme.Obsidian: return new Color[] { Color.FromArgb(30, 35, 46), Color.FromArgb(100, 112, 134) };
                case ColorTheme.Crimson:  return new Color[] { Color.FromArgb(239, 68, 68), Color.FromArgb(251, 113, 133) };
                case ColorTheme.Sunset:   return new Color[] { Color.FromArgb(249, 115, 22), Color.FromArgb(253, 186, 116) };
                case ColorTheme.Amber:    return new Color[] { Color.FromArgb(234, 179, 8), Color.FromArgb(253, 224, 71) };
                case ColorTheme.Emerald:  return new Color[] { Color.FromArgb(16, 185, 129), Color.FromArgb(110, 231, 183) };
                case ColorTheme.Cyan:     return new Color[] { Color.FromArgb(6, 182, 212), Color.FromArgb(103, 232, 249) };
                case ColorTheme.Sky:      return new Color[] { Color.FromArgb(59, 130, 246), Color.FromArgb(147, 197, 253) };
                case ColorTheme.Violet:   return new Color[] { Color.FromArgb(139, 92, 246), Color.FromArgb(196, 181, 253) };
                default:                  return new Color[] { Color.FromArgb(16, 185, 129), Color.FromArgb(110, 231, 183) };
            }
        }

        public static Color[] GetGradientPalette(double pct, bool charging, bool dark, ColorTheme theme)
        {
            if (charging)
                return dark
                    ? new Color[] { Color.FromArgb(14, 165, 233), Color.FromArgb(125, 211, 252) }
                    : new Color[] { Color.FromArgb(2, 132, 199), Color.FromArgb(56, 189, 248) };
            if (pct <= 10.0)
                return dark
                    ? new Color[] { Color.FromArgb(239, 68, 68), Color.FromArgb(251, 113, 133) }
                    : new Color[] { Color.FromArgb(220, 38, 38), Color.FromArgb(244, 63, 94) };
            if (dark) return GetThemeSwatch(theme);
            switch (theme)
            {
                case ColorTheme.Obsidian: return new Color[] { Color.FromArgb(24, 28, 36), Color.FromArgb(74, 85, 104) };
                case ColorTheme.Crimson:  return new Color[] { Color.FromArgb(220, 38, 38), Color.FromArgb(244, 63, 94) };
                case ColorTheme.Sunset:   return new Color[] { Color.FromArgb(234, 88, 12), Color.FromArgb(249, 115, 22) };
                case ColorTheme.Amber:    return new Color[] { Color.FromArgb(202, 138, 4), Color.FromArgb(234, 179, 8) };
                case ColorTheme.Cyan:     return new Color[] { Color.FromArgb(8, 145, 178), Color.FromArgb(6, 182, 212) };
                case ColorTheme.Sky:      return new Color[] { Color.FromArgb(37, 99, 235), Color.FromArgb(59, 130, 246) };
                case ColorTheme.Violet:   return new Color[] { Color.FromArgb(124, 58, 237), Color.FromArgb(139, 92, 246) };
                default:                  return new Color[] { Color.FromArgb(5, 150, 105), Color.FromArgb(16, 185, 129) };
            }
        }

        public static Color GetAccentColor(double pct, bool charging, bool dark, ColorTheme theme)
        {
            return GetGradientPalette(pct, charging, dark, theme)[0];
        }

        public static Color GetAccentColor(BatteryItem item, ColorTheme theme)
        {
            return GetAccentColor(item.Percent, item.IsCharging, true, theme);
        }
    }

    class PopupMenuItem
    {
        public string Text;
        public bool IsSeparator;
        public bool Checked;
        public bool HasSwatch;
        public Color SwatchC1;
        public Color SwatchC2;
        public Action Click;
        public List<PopupMenuItem> SubItems;

        public static PopupMenuItem Separator()
        {
            return new PopupMenuItem { IsSeparator = true };
        }
    }

    class ModernPopupMenu : Form
    {
        readonly List<PopupMenuItem> _items;
        readonly float _scale;
        readonly Color _accent;
        readonly ModernPopupMenu _parent;
        readonly ModernPopupMenu _root;
        ModernPopupMenu _child;
        int _hoverIdx = -1;
        int _openSubIdx = -1;
        List<RectangleF> _itemRects = new List<RectangleF>();
        bool _closingTree = false;

        public ModernPopupMenu(List<PopupMenuItem> items, float scale, Color accent, ModernPopupMenu parent)
        {
            _items = items;
            _scale = scale;
            _accent = accent;
            _parent = parent;
            _root = parent != null ? parent._root : this;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            TopMost = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static Bitmap RenderMenuBitmap(List<PopupMenuItem> items, float scale, Color accent, int hoverIdx, int openSubIdx, out List<RectangleF> itemRects)
        {
            itemRects = new List<RectangleF>();
            float shadowPad = (float)Math.Round(12f * scale);
            float innerPadX = (float)Math.Round(5f * scale);
            float innerPadY = (float)Math.Round(5f * scale);
            float itemH = (float)Math.Round(27f * scale);
            float sepH = (float)Math.Round(9f * scale);
            float minW = (float)Math.Round(138f * scale);
            float fontPx = (float)Math.Round(12.0f * scale);
            bool hasAnyCheck = false;
            bool hasAnySwatch = false;
            bool hasAnySub = false;

            foreach (PopupMenuItem it in items)
            {
                if (it.Checked) hasAnyCheck = true;
                if (it.HasSwatch) hasAnySwatch = true;
                if (it.SubItems != null && it.SubItems.Count > 0) hasAnySub = true;
            }

            float gutterW = (float)Math.Round((hasAnySwatch ? 22f : (hasAnyCheck ? 20f : 11f)) * scale);
            float rightPad = (float)Math.Round((hasAnySub ? 24f : 14f) * scale);
            float maxTextW = 0f;

            using (Bitmap tmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
            using (Graphics tg = Graphics.FromImage(tmp))
            using (Font mf = new Font(LiquidGlassRenderer.MenuFamily, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                foreach (PopupMenuItem it in items)
                {
                    if (it.IsSeparator || string.IsNullOrEmpty(it.Text)) continue;
                    SizeF sz = tg.MeasureString(it.Text, mf);
                    if (sz.Width > maxTextW) maxTextW = sz.Width;
                }
            }

            float panelW = Math.Max(minW, (float)Math.Ceiling(innerPadX * 2f + gutterW + maxTextW + rightPad));
            float panelH = innerPadY * 2f;
            foreach (PopupMenuItem it in items) panelH += it.IsSeparator ? sepH : itemH;

            int bmpW = (int)Math.Ceiling(panelW + shadowPad * 2f);
            int bmpH = (int)Math.Ceiling(panelH + shadowPad * 2f);
            RectangleF panel = new RectangleF(shadowPad, shadowPad, panelW, panelH);

            float yCur = panel.Y + innerPadY;
            for (int i = 0; i < items.Count; i++)
            {
                float h = items[i].IsSeparator ? sepH : itemH;
                itemRects.Add(new RectangleF(panel.X + innerPadX, yCur, panel.Width - innerPadX * 2f, h));
                yCur += h;
            }

            const int ss = 2;
            Bitmap finalBmp = new Bitmap(bmpW, bmpH, PixelFormat.Format32bppArgb);
            using (Bitmap hi = new Bitmap(bmpW * ss, bmpH * ss, PixelFormat.Format32bppArgb))
            using (Graphics gr = Graphics.FromImage(hi))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gr.Clear(Color.Transparent);

                RectangleF pHi = new RectangleF(panel.X * ss, panel.Y * ss, panel.Width * ss, panel.Height * ss);
                float radHi = 9.5f * scale * ss;

                // Airy soft low-glare ambient shadow
                int[] shAlpha = new int[] { 7, 11, 16, 22 };
                float[] shExp = new float[] { 8.5f, 5.2f, 2.8f, 1.0f };
                float[] shOff = new float[] { 3.5f, 2.4f, 1.4f, 0.6f };
                for (int s = 0; s < shAlpha.Length; s++)
                {
                    float e = shExp[s] * scale * ss;
                    float o = shOff[s] * scale * ss;
                    RectangleF sr = new RectangleF(pHi.X - e, pHi.Y - e * 0.4f + o, pHi.Width + e * 2f, pHi.Height + e * 1.5f);
                    using (GraphicsPath sp = RoundedRect(sr, radHi + e * 0.55f))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(shAlpha[s], 15, 23, 42)))
                        gr.FillPath(sb, sp);
                }

                // Soft matte pearl-mist frosted glass surface (eye-friendly, zero glare on dark or light wallpapers)
                using (GraphicsPath pp = RoundedRect(pHi, radHi))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(pHi,
                        Color.FromArgb(236, 224, 228, 234), Color.FromArgb(242, 212, 217, 225), 90f))
                        gr.FillPath(bg, pp);

                    // Soft low-glare inner rim highlight
                    using (Pen innerHi = new Pen(Color.FromArgb(115, 255, 255, 255), 0.9f * scale * ss))
                        gr.DrawPath(innerHi, pp);
                }

                // Subtle slate outer hairline for crisp edge without harshness
                using (GraphicsPath ppOut = RoundedRect(new RectangleF(pHi.X - 0.45f * ss, pHi.Y - 0.45f * ss, pHi.Width + 0.9f * ss, pHi.Height + 0.9f * ss), radHi + 0.45f * ss))
                using (Pen outerPen = new Pen(Color.FromArgb(38, 15, 23, 42), 0.85f * scale * ss))
                    gr.DrawPath(outerPen, ppOut);

                // Understated hover wash, hairline separators, clean checkmarks & minimal color swatches
                for (int i = 0; i < items.Count; i++)
                {
                    PopupMenuItem it = items[i];
                    RectangleF r = itemRects[i];
                    RectangleF rHi = new RectangleF(r.X * ss, r.Y * ss, r.Width * ss, r.Height * ss);

                    if (it.IsSeparator)
                    {
                        float sy = (r.Y + r.Height * 0.5f) * ss;
                        using (Pen sep = new Pen(Color.FromArgb(26, 15, 23, 42), 0.9f * ss))
                            gr.DrawLine(sep, (r.X + 8f * scale) * ss, sy, (r.Right - 8f * scale) * ss, sy);
                        continue;
                    }

                    if (i == hoverIdx || i == openSubIdx)
                    {
                        int hA = (i == hoverIdx) ? 22 : 14;
                        using (GraphicsPath hp = RoundedRect(rHi, 5.5f * scale * ss))
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(hA, 15, 23, 42)))
                            gr.FillPath(hb, hp);
                    }

                    float cy = (r.Y + r.Height * 0.5f) * ss;
                    if (it.HasSwatch)
                    {
                        float dotD = 8.8f * scale * ss;
                        float dx = (r.X + 7.0f * scale) * ss;
                        RectangleF dotR = new RectangleF(dx, cy - dotD * 0.5f, dotD, dotD);
                        using (LinearGradientBrush db = new LinearGradientBrush(dotR, it.SwatchC1, it.SwatchC2, 45f))
                            gr.FillEllipse(db, dotR);
                        using (Pen rimP = new Pen(Color.FromArgb(34, 0, 0, 0), 0.7f * scale * ss))
                            gr.DrawEllipse(rimP, dotR);
                        if (it.Checked)
                        {
                            using (Pen selP = new Pen(Color.FromArgb(125, 36, 41, 47), 1.15f * scale * ss))
                                gr.DrawEllipse(selP, dotR.X - 2.0f * scale * ss, dotR.Y - 2.0f * scale * ss, dotR.Width + 4.0f * scale * ss, dotR.Height + 4.0f * scale * ss);
                        }
                    }
                    else if (it.Checked)
                    {
                        // Minimal crisp vector checkmark (gentle graphite ink)
                        float cx = (r.X + 10.2f * scale) * ss;
                        using (Pen ck = new Pen(Color.FromArgb(220, 36, 41, 47), 1.35f * scale * ss)
                        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            gr.DrawLines(ck, new PointF[]
                            {
                                new PointF(cx - 3.2f * scale * ss, cy - 0.1f * scale * ss),
                                new PointF(cx - 1.0f * scale * ss, cy + 2.2f * scale * ss),
                                new PointF(cx + 3.4f * scale * ss, cy - 2.6f * scale * ss)
                            });
                        }
                    }

                    if (it.SubItems != null && it.SubItems.Count > 0)
                    {
                        float ax = (r.Right - 9.5f * scale) * ss;
                        float aw = 3.0f * scale * ss;
                        float ah = 3.4f * scale * ss;
                        using (Pen ap = new Pen(Color.FromArgb(i == hoverIdx || i == openSubIdx ? 195 : 125, 36, 41, 47), 1.15f * scale * ss)
                        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            gr.DrawLines(ap, new PointF[]
                            {
                                new PointF(ax - aw * 0.5f, cy - ah),
                                new PointF(ax + aw * 0.5f, cy),
                                new PointF(ax - aw * 0.5f, cy + ah)
                            });
                        }
                    }
                }

                // Downsample vector chrome + render native 1:1 pixel refined typography
                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(hi, new Rectangle(0, 0, bmpW, bmpH), new Rectangle(0, 0, hi.Width, hi.Height), GraphicsUnit.Pixel);

                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.TextContrast = 0;

                    using (Font mf = new Font(LiquidGlassRenderer.MenuFamily, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(248, 28, 32, 38)))
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            PopupMenuItem it = items[i];
                            if (it.IsSeparator) continue;
                            RectangleF r = itemRects[i];
                            RectangleF tr = new RectangleF(r.X + gutterW, r.Y - 0.5f, r.Width - gutterW - rightPad + 8f * scale, r.Height);
                            g.DrawString(it.Text, mf, tb, tr, sf);
                        }
                    }
                }
            }
            return finalBmp;
        }

        void RenderLayered()
        {
            if (!IsHandleCreated) return;
            using (Bitmap bmp = RenderMenuBitmap(_items, _scale, _accent, _hoverIdx, _openSubIdx, out _itemRects))
            {
                Size = bmp.Size;
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero, oldBmp = IntPtr.Zero;
                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBmp = Native.SelectObject(memDc, hBitmap);
                    Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                    Native.POINT srcPt = new Native.POINT(0, 0);
                    Native.POINT dstPt = new Native.POINT(Left, Top);
                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                    {
                        BlendOp = Native.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = Native.AC_SRC_ALPHA
                    };
                    Native.UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, Native.ULW_ALPHA);
                }
                finally
                {
                    Native.ReleaseDC(IntPtr.Zero, screenDc);
                    if (hBitmap != IntPtr.Zero) { Native.SelectObject(memDc, oldBmp); Native.DeleteObject(hBitmap); }
                    Native.DeleteDC(memDc);
                }
            }
        }

        public void ShowAt(Point screenPt)
        {
            using (Bitmap probe = RenderMenuBitmap(_items, _scale, _accent, -1, -1, out _itemRects))
            {
                int w = probe.Width, h = probe.Height;
                int sp = (int)Math.Round(12f * _scale);
                Rectangle wa = Screen.FromPoint(screenPt).WorkingArea;
                int x = screenPt.X - sp;
                int y = screenPt.Y - h + sp;
                if (x + w > wa.Right + sp) x = wa.Right - w + sp;
                if (x < wa.Left - sp) x = wa.Left - sp;
                if (y < wa.Top - sp) y = screenPt.Y - sp;
                if (y + h > wa.Bottom + sp) y = wa.Bottom - h + sp;
                Location = new Point(x, y);
            }
            Show();
            RenderLayered();
            Native.SetForegroundWindow(Handle);
            Activate();
        }

        void ShowSubMenu(int idx)
        {
            if (_openSubIdx == idx && _child != null && !_child.IsDisposed) return;
            CloseChild();
            if (idx < 0 || idx >= _items.Count) return;
            PopupMenuItem it = _items[idx];
            if (it.SubItems == null || it.SubItems.Count == 0) return;

            _openSubIdx = idx;
            _child = new ModernPopupMenu(it.SubItems, _scale, _accent, this);
            List<RectangleF> tmpRects;
            using (Bitmap probe = RenderMenuBitmap(it.SubItems, _scale, _accent, -1, -1, out tmpRects))
            {
                int sp = (int)Math.Round(12f * _scale);
                RectangleF anchor = _itemRects[idx];
                Rectangle wa = Screen.FromPoint(Location).WorkingArea;
                int x = Left + (int)Math.Round(anchor.Right) + (int)Math.Round(6f * _scale) - sp;
                int y = Top + (int)Math.Round(anchor.Y) - (int)Math.Round(6f * _scale) - sp;
                if (x + probe.Width > wa.Right + sp)
                    x = Left + (int)Math.Round(anchor.Left) - probe.Width + sp - (int)Math.Round(6f * _scale);
                if (y + probe.Height > wa.Bottom + sp) y = wa.Bottom - probe.Height + sp;
                if (y < wa.Top - sp) y = wa.Top - sp;
                _child.Location = new Point(x, y);
            }
            _child.Show();
            _child.RenderLayered();
            RenderLayered();
        }

        void CloseChild()
        {
            if (_child != null && !_child.IsDisposed)
            {
                ModernPopupMenu c = _child;
                _child = null;
                c._closingTree = true;
                c.CloseChild();
                c.Close();
                c.Dispose();
            }
            _openSubIdx = -1;
        }

        public void CloseTree()
        {
            if (_root != this) { _root.CloseTree(); return; }
            if (_closingTree) return;
            _closingTree = true;
            CloseChild();
            Close();
            Dispose();
        }

        bool IsPartOfTree(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            ModernPopupMenu cur = _root;
            while (cur != null && !cur.IsDisposed)
            {
                if (cur.IsHandleCreated && cur.Handle == hwnd) return true;
                cur = cur._child;
            }
            return false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = -1;
            for (int i = 0; i < _itemRects.Count; i++)
            {
                if (!_items[i].IsSeparator && _itemRects[i].Contains(e.Location)) { idx = i; break; }
            }
            if (idx != _hoverIdx)
            {
                _hoverIdx = idx;
                if (idx >= 0 && _items[idx].SubItems != null && _items[idx].SubItems.Count > 0)
                {
                    ShowSubMenu(idx);
                }
                else if (_openSubIdx != -1)
                {
                    CloseChild();
                    RenderLayered();
                }
                else
                {
                    RenderLayered();
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIdx != -1)
            {
                _hoverIdx = -1;
                RenderLayered();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = -1;
            for (int i = 0; i < _itemRects.Count; i++)
            {
                if (!_items[i].IsSeparator && _itemRects[i].Contains(e.Location)) { idx = i; break; }
            }
            if (idx < 0) return;
            PopupMenuItem it = _items[idx];
            if (it.SubItems != null && it.SubItems.Count > 0)
            {
                ShowSubMenu(idx);
                return;
            }
            Action act = it.Click;
            CloseTree();
            if (act != null) act();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) CloseTree();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_closingTree) return;
            BeginInvoke(new Action(delegate
            {
                if (_closingTree || IsDisposed) return;
                if (!IsPartOfTree(Native.GetForegroundWindow()))
                    CloseTree();
            }));
        }
    }

    // Reliable, glare-free frosted glass device detail card shown after hovering a device name for 1.0s
    class ModernInfoCard : Form
    {
        public ModernInfoCard()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public static Bitmap RenderCardBitmap(BatteryItem item, Color accent, DateTime lastUpdate, float scale)
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            if (!string.IsNullOrEmpty(item.BackLabel))
                rows.Add(new KeyValuePair<string, string>("预计续航", item.BackLabel));
            if (item.VoltageMv > 0)
                rows.Add(new KeyValuePair<string, string>("电池电压", string.Format("{0:F2} V", item.VoltageMv / 1000.0)));
            if (!string.IsNullOrEmpty(item.SubText))
                rows.Add(new KeyValuePair<string, string>("连接状态", item.SubText));
            Match mVid = Regex.Match(item.Detail ?? "", @"\(([0-9A-F]{4}:[0-9A-F]{4})\)");
            if (mVid.Success)
                rows.Add(new KeyValuePair<string, string>("设备标识", mVid.Groups[1].Value));
            if (lastUpdate != DateTime.MinValue)
                rows.Add(new KeyValuePair<string, string>("更新时间", string.Format("{0:HH:mm:ss}", lastUpdate)));

            string title = string.IsNullOrEmpty(item.Name) ? item.ShortName : item.Name;
            string pctText = item.IsCharging ? (item.Percent + "% 充") : (item.IsOffline ? (item.Percent + "% 休眠") : (item.Percent + "%"));

            float shadowPad = (float)Math.Round(10f * scale);
            float padX = (float)Math.Round(13f * scale);
            float padY = (float)Math.Round(10f * scale);
            float fTitlePx = (float)Math.Round(12.2f * scale);
            float fRowPx = (float)Math.Round(11.0f * scale);
            float rowH = (float)Math.Round(19.5f * scale);
            float headerH = (float)Math.Round(22f * scale);
            float divH = (float)Math.Round(9f * scale);
            float dotD = (float)Math.Round(7.2f * scale);
            float dotGap = (float)Math.Round(7.0f * scale);
            float minW = (float)Math.Round(172f * scale);
            float maxContentW = minW - padX * 2f;

            using (Bitmap tmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
            using (Graphics tg = Graphics.FromImage(tmp))
            using (Font fTitle = new Font(LiquidGlassRenderer.MenuFamily, fTitlePx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font fRow = new Font(LiquidGlassRenderer.MenuFamily, fRowPx, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                float hw = dotD + dotGap + tg.MeasureString(title, fTitle).Width + 16f * scale + tg.MeasureString(pctText, fTitle).Width;
                if (hw > maxContentW) maxContentW = hw;
                foreach (KeyValuePair<string, string> kv in rows)
                {
                    float rw = tg.MeasureString(kv.Key, fRow).Width + 18f * scale + tg.MeasureString(kv.Value, fRow).Width;
                    if (rw > maxContentW) maxContentW = rw;
                }
            }

            float panelW = (float)Math.Ceiling(maxContentW + padX * 2f);
            float panelH = (float)Math.Ceiling(padY * 2f + headerH + (rows.Count > 0 ? divH + rows.Count * rowH : 0f));
            int bmpW = (int)Math.Ceiling(panelW + shadowPad * 2f);
            int bmpH = (int)Math.Ceiling(panelH + shadowPad * 2f);
            RectangleF panel = new RectangleF(shadowPad, shadowPad, panelW, panelH);

            const int ss = 2;
            Bitmap finalBmp = new Bitmap(bmpW, bmpH, PixelFormat.Format32bppArgb);
            using (Bitmap hi = new Bitmap(bmpW * ss, bmpH * ss, PixelFormat.Format32bppArgb))
            using (Graphics gr = Graphics.FromImage(hi))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gr.Clear(Color.Transparent);

                RectangleF pHi = new RectangleF(panel.X * ss, panel.Y * ss, panel.Width * ss, panel.Height * ss);
                float radHi = 9.5f * scale * ss;

                int[] shAlpha = new int[] { 7, 11, 16, 22 };
                float[] shExp = new float[] { 7.5f, 4.6f, 2.4f, 0.9f };
                float[] shOff = new float[] { 3.2f, 2.1f, 1.2f, 0.5f };
                for (int s = 0; s < shAlpha.Length; s++)
                {
                    float e = shExp[s] * scale * ss;
                    float o = shOff[s] * scale * ss;
                    RectangleF sr = new RectangleF(pHi.X - e, pHi.Y - e * 0.4f + o, pHi.Width + e * 2f, pHi.Height + e * 1.4f);
                    using (GraphicsPath sp = ModernPopupMenu.RoundedRect(sr, radHi + e * 0.5f))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(shAlpha[s], 15, 23, 42)))
                        gr.FillPath(sb, sp);
                }

                // Soft matte pearl-mist glass matching the tray menu aesthetic
                using (GraphicsPath pp = ModernPopupMenu.RoundedRect(pHi, radHi))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(pHi,
                        Color.FromArgb(240, 226, 230, 236), Color.FromArgb(244, 214, 219, 227), 90f))
                        gr.FillPath(bg, pp);
                    using (Pen innerHi = new Pen(Color.FromArgb(120, 255, 255, 255), 0.9f * scale * ss))
                        gr.DrawPath(innerHi, pp);
                }
                using (GraphicsPath ppOut = ModernPopupMenu.RoundedRect(new RectangleF(pHi.X - 0.45f * ss, pHi.Y - 0.45f * ss, pHi.Width + 0.9f * ss, pHi.Height + 0.9f * ss), radHi + 0.45f * ss))
                using (Pen outerPen = new Pen(Color.FromArgb(38, 15, 23, 42), 0.85f * scale * ss))
                    gr.DrawPath(outerPen, ppOut);

                // Status dot on title row
                float dotX = (panel.X + padX) * ss;
                float dotY = (panel.Y + padY + (headerH - dotD) * 0.5f) * ss;
                using (SolidBrush db = new SolidBrush(accent))
                    gr.FillEllipse(db, dotX, dotY, dotD * ss, dotD * ss);

                // Hairline separator between header and metric rows
                if (rows.Count > 0)
                {
                    float sy = (panel.Y + padY + headerH + divH * 0.5f) * ss;
                    using (Pen sep = new Pen(Color.FromArgb(28, 15, 23, 42), 0.9f * ss))
                        gr.DrawLine(sep, (panel.X + padX) * ss, sy, (panel.Right - padX) * ss, sy);
                }

                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(hi, new Rectangle(0, 0, bmpW, bmpH), new Rectangle(0, 0, hi.Width, hi.Height), GraphicsUnit.Pixel);

                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.TextContrast = 0;

                    using (Font fTitle = new Font(LiquidGlassRenderer.MenuFamily, fTitlePx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (Font fRow = new Font(LiquidGlassRenderer.MenuFamily, fRowPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush ink = new SolidBrush(Color.FromArgb(248, 28, 32, 38)))
                    using (SolidBrush muted = new SolidBrush(Color.FromArgb(175, 51, 60, 74)))
                    using (StringFormat sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (StringFormat sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        float tx = panel.X + padX + dotD + dotGap;
                        RectangleF hdrL = new RectangleF(tx, panel.Y + padY, panel.Width - padX * 2f - dotD - dotGap, headerH);
                        RectangleF hdrR = new RectangleF(panel.X + padX, panel.Y + padY, panel.Width - padX * 2f, headerH);
                        g.DrawString(title, fTitle, ink, hdrL, sfL);
                        g.DrawString(pctText, fTitle, ink, hdrR, sfR);

                        float y = panel.Y + padY + headerH + divH;
                        foreach (KeyValuePair<string, string> kv in rows)
                        {
                            RectangleF rr = new RectangleF(panel.X + padX, y, panel.Width - padX * 2f, rowH);
                            g.DrawString(kv.Key, fRow, muted, rr, sfL);
                            g.DrawString(kv.Value, fRow, ink, rr, sfR);
                            y += rowH;
                        }
                    }
                }
            }
            return finalBmp;
        }

        public void ShowForRect(BatteryItem item, Color accent, DateTime lastUpdate, Rectangle anchorScreenRect, float scale)
        {
            using (Bitmap bmp = RenderCardBitmap(item, accent, lastUpdate, scale))
            {
                int sp = (int)Math.Round(10f * scale);
                Rectangle wa = Screen.FromRectangle(anchorScreenRect).WorkingArea;
                int x = anchorScreenRect.Left + (anchorScreenRect.Width - bmp.Width) / 2;
                int y = anchorScreenRect.Bottom + (int)Math.Round(4f * scale) - sp;
                if (y + bmp.Height > wa.Bottom + sp)
                    y = anchorScreenRect.Top - bmp.Height - (int)Math.Round(4f * scale) + sp;
                if (x + bmp.Width > wa.Right + sp) x = wa.Right - bmp.Width + sp;
                if (x < wa.Left - sp) x = wa.Left - sp;
                if (y < wa.Top - sp) y = wa.Top - sp;

                Location = new Point(x, y);
                Size = bmp.Size;
                if (!Visible) Show();
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero, oldBmp = IntPtr.Zero;
                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBmp = Native.SelectObject(memDc, hBitmap);
                    Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                    Native.POINT srcPt = new Native.POINT(0, 0);
                    Native.POINT dstPt = new Native.POINT(x, y);
                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                    {
                        BlendOp = Native.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = Native.AC_SRC_ALPHA
                    };
                    Native.UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, Native.ULW_ALPHA);
                }
                finally
                {
                    Native.ReleaseDC(IntPtr.Zero, screenDc);
                    if (hBitmap != IntPtr.Zero) { Native.SelectObject(memDc, oldBmp); Native.DeleteObject(hBitmap); }
                    Native.DeleteDC(memDc);
                }
            }
        }
    }

    class BatteryWidgetForm : Form
    {
        readonly WidgetConfig _cfg;
        readonly NotifyIcon _tray;
        ModernPopupMenu _activeMenu = null;
        ModernInfoCard _infoCard = null;
        readonly System.Windows.Forms.Timer _pollTimer;
        readonly System.Windows.Forms.Timer _debounceTimer;
        readonly System.Windows.Forms.Timer _animTimer;
        readonly System.Windows.Forms.Timer _hoverDwellTimer;
        readonly System.Windows.Forms.Timer _detailDwellTimer;

        List<BatteryItem> _items = new List<BatteryItem>();
        List<RectangleF> _cellRects = new List<RectangleF>();
        List<RectangleF> _nameRects = new List<RectangleF>();
        readonly Dictionary<string, AnimState> _anims = new Dictionary<string, AnimState>();
        const double SpringStiffness = 180.0;      // critically damped ~0.78 for subtle tactile settle
        const double SpringDamping = 21.0;
        string _backId = null;
        float _backReveal = 0f;
        float _backRevealTarget = 0f;
        long _lastFadeTicks = 0;
        float _scale = 1.0f;
        bool _isRefreshing = false;
        bool _pendingRescan = false;
        bool _isDragging = false;
        bool _dragMoved = false;
        bool _cachedIsDark = true;
        Point _dragStartCursor, _dragStartWin;
        int _hoverIdx = -1;
        int _hoverNameIdx = -1;
        DateTime _lastUpdate = DateTime.MinValue;
        IntPtr _lastTrayIcon = IntPtr.Zero;
        Icon _lastTrayIconObj = null;

        public BatteryWidgetForm()
        {
            _cfg = WidgetConfig.Load();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "外设电量";

            using (Graphics g = CreateGraphics()) _scale = Math.Max(1.0f, g.DpiX / 96.0f);

            // All menu options live exclusively on the system tray icon (NO desktop right-click menu)
            _tray = new NotifyIcon { Text = "外设电量", Visible = true };
            _tray.MouseUp += delegate(object s, MouseEventArgs ev)
            {
                if (ev.Button == MouseButtons.Right) ShowTrayMenu();
            };
            _tray.DoubleClick += delegate { TriggerRefresh(); EnsureVisibleOnDesktop(); };

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (_cfg.X < 0 || _cfg.Y < 0 || !IsOnScreen(_cfg.X, _cfg.Y))
            {
                _cfg.X = wa.Right - (int)Math.Round(100 * _scale) - (int)(18 * _scale);
                _cfg.Y = wa.Top + (int)(18 * _scale);
            }
            Location = new Point(_cfg.X, _cfg.Y);
            RefreshWallpaperContrast();

            _debounceTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _debounceTimer.Tick += delegate { _debounceTimer.Stop(); TriggerRefresh(); };

            // Auto-refresh once every hour (3,600,000 ms)
            _pollTimer = new System.Windows.Forms.Timer { Interval = 3600000 };
            _pollTimer.Tick += delegate { TriggerRefresh(); };
            _pollTimer.Start();

            // 60 FPS animation timer (linear double-click + damped spring + 0.4s hover readout fade)
            _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _animTimer.Tick += OnAnimTick;

            // 0.4s hover dwell timer to flip ring readout to secondary metric (remaining time / voltage / mode)
            _hoverDwellTimer = new System.Windows.Forms.Timer { Interval = 400 };
            _hoverDwellTimer.Tick += delegate
            {
                _hoverDwellTimer.Stop();
                if (_hoverIdx >= 0 && _hoverIdx < _items.Count)
                {
                    _backId = _items[_hoverIdx].Id;
                    _backRevealTarget = 1f;
                    _lastFadeTicks = DateTime.UtcNow.Ticks;
                    if (!_animTimer.Enabled) _animTimer.Start();
                }
            };

            // 1.0s hover dwell timer strictly over the device NAME label to show crisp detail card
            _detailDwellTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _detailDwellTimer.Tick += delegate
            {
                _detailDwellTimer.Stop();
                if (_hoverNameIdx >= 0 && _hoverNameIdx < _items.Count && _hoverNameIdx < _nameRects.Count && !_isDragging)
                {
                    BatteryItem it = _items[_hoverNameIdx];
                    Color accent = LiquidGlassRenderer.GetAccentColor(it, _cfg.Theme);
                    RectangleF nr = _nameRects[_hoverNameIdx];
                    Rectangle anchor = new Rectangle(Left + (int)Math.Round(nr.X), Top + (int)Math.Round(nr.Y), (int)Math.Round(nr.Width), (int)Math.Round(nr.Height));
                    if (_infoCard == null || _infoCard.IsDisposed) _infoCard = new ModernInfoCard();
                    _infoCard.ShowForRect(it, accent, _lastUpdate, anchor, _scale);
                }
            };
        }

        void RefreshWallpaperContrast()
        {
            Rectangle r = new Rectangle(Left, Top, Math.Max(80, Width), Math.Max(64, Height));
            _cachedIsDark = _cfg.ResolveIsDarkBehindRect(r);
        }

        void HideInfoCard()
        {
            _detailDwellTimer.Stop();
            if (_infoCard != null && !_infoCard.IsDisposed && _infoCard.Visible)
                _infoCard.Hide();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyPinMode();
            RenderLayered();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            EnsureVisibleOnDesktop();
            TriggerRefresh();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                if (_cfg != null && _cfg.ClickThrough) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_SYSCOMMAND && (m.WParam.ToInt32() & 0xFFF0) == Native.SC_MINIMIZE)
            {
                // Ignore minimize commands (e.g. Win+D)
                return;
            }
            if (m.Msg == Native.WM_DEVICECHANGE)
            {
                int ev = m.WParam.ToInt32();
                if (ev == Native.DBT_DEVNODES_CHANGED || ev == Native.DBT_DEVICEARRIVAL || ev == Native.DBT_DEVICEREMOVECOMPLETE)
                {
                    if (_debounceTimer != null) { _debounceTimer.Stop(); _debounceTimer.Start(); }
                }
            }
            else if (m.Msg == Native.WM_POWERBROADCAST)
            {
                int ev = m.WParam.ToInt32();
                if (ev == Native.PBT_APMRESUMEAUTOMATIC || ev == Native.PBT_APMRESUMESUSPEND)
                {
                    if (_debounceTimer != null) { _debounceTimer.Stop(); _debounceTimer.Start(); }
                }
            }
            else if (m.Msg == Native.WM_SETTINGCHANGE)
            {
                // Immediately re-sample wallpaper luminance when user changes desktop wallpaper or theme!
                int spi = m.WParam.ToInt32();
                if (spi == Native.SPI_SETDESKWALLPAPER || spi == 0)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed) { RefreshWallpaperContrast(); RenderLayered(); }
                    }));
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                HideInfoCard();
                _isDragging = true; _dragMoved = false; _dragStartCursor = Cursor.Position; _dragStartWin = Location; Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isDragging)
            {
                Point cur = Cursor.Position;
                int dx = cur.X - _dragStartCursor.X;
                int dy = cur.Y - _dragStartCursor.Y;
                if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) < 4) return;
                _dragMoved = true;
                Location = new Point(_dragStartWin.X + dx, _dragStartWin.Y + dy);
                return;
            }
            int idx = -1;
            for (int i = 0; i < _cellRects.Count; i++)
                if (_cellRects[i].Contains(e.Location)) { idx = i; break; }

            int nameIdx = -1;
            for (int i = 0; i < _nameRects.Count; i++)
                if (_nameRects[i].Contains(e.Location)) { nameIdx = i; break; }

            if (nameIdx != _hoverNameIdx)
            {
                _hoverNameIdx = nameIdx;
                HideInfoCard();
                if (nameIdx >= 0 && nameIdx < _items.Count)
                    _detailDwellTimer.Start();
            }

            if (idx != _hoverIdx)
            {
                _hoverIdx = idx;
                Cursor = Cursors.SizeAll;
                _hoverDwellTimer.Stop();
                if (idx >= 0 && idx < _items.Count)
                {
                    // If already showing another device's back label, fade that one out cleanly
                    if (_backId != null && _backId != _items[idx].Id)
                    {
                        _backRevealTarget = 0f;
                        _lastFadeTicks = DateTime.UtcNow.Ticks;
                        if (!_animTimer.Enabled) _animTimer.Start();
                    }
                    _hoverDwellTimer.Start();
                }
                else if (_backReveal > 0f)
                {
                    _backRevealTarget = 0f;
                    _lastFadeTicks = DateTime.UtcNow.Ticks;
                    if (!_animTimer.Enabled) _animTimer.Start();
                }
                RenderLayered();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_isDragging)
            {
                bool moved = _dragMoved;
                _isDragging = false; _dragMoved = false; Capture = false;
                if (moved)
                {
                    ClampToWorkingArea();
                    _cfg.X = Location.X; _cfg.Y = Location.Y; _cfg.Save();
                    RefreshWallpaperContrast();
                    ApplyPinMode();
                    RenderLayered();
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverDwellTimer.Stop();
            _hoverNameIdx = -1;
            HideInfoCard();
            if (_backReveal > 0f || _backRevealTarget > 0f)
            {
                _backRevealTarget = 0f;
                _lastFadeTicks = DateTime.UtcNow.Ticks;
                if (!_animTimer.Enabled) _animTimer.Start();
            }
            if (_hoverIdx != -1) { _hoverIdx = -1; RenderLayered(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;

            // Snap back to numeric percentage so the linear 100% animation is crystal clear
            HideInfoCard();
            _hoverDwellTimer.Stop();
            _backReveal = 0f;
            _backRevealTarget = 0f;
            _backId = null;

            int idx = -1;
            for (int i = 0; i < _cellRects.Count; i++)
                if (_cellRects[i].Contains(e.Location)) { idx = i; break; }

            long nowTicks = DateTime.UtcNow.Ticks;
            if (idx >= 0 && idx < _items.Count)
            {
                BatteryItem it = _items[idx];
                double durUp = Math.Max(0.68, Math.Min(1.05, (100.0 - it.Percent) / 68.0));
                _anims[it.Id] = new AnimState { ItemId = it.Id, Mode = AnimMode.EaseRefresh, StartPct = it.Percent, CurrentPct = it.Percent, TargetPct = it.Percent, Phase = 0, PhaseElapsed = 0.0, PhaseDuration = durUp, LastTicks = nowTicks, ScanDone = false };
            }
            else
            {
                foreach (BatteryItem it in _items)
                {
                    double durUp = Math.Max(0.68, Math.Min(1.05, (100.0 - it.Percent) / 68.0));
                    _anims[it.Id] = new AnimState { ItemId = it.Id, Mode = AnimMode.EaseRefresh, StartPct = it.Percent, CurrentPct = it.Percent, TargetPct = it.Percent, Phase = 0, PhaseElapsed = 0.0, PhaseDuration = durUp, LastTicks = nowTicks, ScanDone = false };
                }
            }
            if (_anims.Count > 0 && !_animTimer.Enabled) _animTimer.Start();
            TriggerRefresh();
        }

        static double EaseOutCubic(double t)
        {
            double inv = 1.0 - Math.Max(0.0, Math.Min(1.0, t));
            return 1.0 - inv * inv * inv;
        }

        static double EaseOutQuart(double t)
        {
            double inv = 1.0 - Math.Max(0.0, Math.Min(1.0, t));
            double sq = inv * inv;
            return 1.0 - sq * sq;
        }

        static double EaseInOutCubic(double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5;
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            long now = DateTime.UtcNow.Ticks;
            bool needMore = false;

            // 1) Update smooth 0.4s hover back-readout cross-fade (~160 ms)
            if (Math.Abs(_backReveal - _backRevealTarget) > 0.005f)
            {
                double dtF = _lastFadeTicks > 0 ? Math.Max(0.0, Math.Min(0.08, (now - _lastFadeTicks) / 10000000.0)) : 0.016;
                _lastFadeTicks = now;
                float step = (float)(dtF * 6.5);
                if (_backReveal < _backRevealTarget) _backReveal = Math.Min(_backRevealTarget, _backReveal + step);
                else _backReveal = Math.Max(_backRevealTarget, _backReveal - step);
                if (Math.Abs(_backReveal - _backRevealTarget) > 0.005f) needMore = true;
                else if (_backRevealTarget <= 0f) { _backReveal = 0f; _backId = null; }
            }
            else if (_backRevealTarget <= 0f && _backId != null)
            {
                _backReveal = 0f;
                _backId = null;
            }

            // 2) Update per-device ring choreography
            List<string> done = null;
            foreach (KeyValuePair<string, AnimState> kv in _anims)
            {
                AnimState st = kv.Value;
                double dt = Math.Max(0.0, Math.Min(0.05, (now - st.LastTicks) / 10000000.0));
                st.LastTicks = now;

                if (st.Mode == AnimMode.RaindropReveal)
                {
                    st.PhaseElapsed += dt;
                    if (st.Phase == 0)
                    {
                        // Unhurried stagger delay before lotus dewdrop begins condensing
                        st.TrackAlpha = 0.0; st.NumAlpha = 0.0; st.NameAlpha = 0.0; st.BadgeAlpha = 0.0;
                        st.DropProgress = -1.0; st.WrapProgress = -1.0; st.SplashProgress = 0.0; st.BottomSurge = 0.0; st.RippleProgress = 0.0;
                        if (st.PhaseElapsed >= st.PhaseDuration)
                        {
                            st.Phase = 1; st.PhaseElapsed = 0.0; st.PhaseDuration = 1.55;
                            st.DropProgress = 0.0;
                        }
                    }
                    else if (st.Phase == 1)
                    {
                        // Phase 1 (1.55s): 0..0.48 steady swell; 0.48..0.80 max stretch; 0.80..1.00 crisp fast fall straight into splash!
                        double t = Math.Min(1.0, st.PhaseElapsed / st.PhaseDuration);
                        st.DropProgress = t;
                        st.TrackAlpha = t > 0.78 ? Math.Min(0.32, (t - 0.78) / 0.22 * 0.32) : 0.0;
                        st.NumAlpha = 0.0; st.NameAlpha = 0.0; st.BadgeAlpha = 0.0; st.SplashProgress = 0.0; st.BottomSurge = 0.0;
                        if (t >= 1.0)
                        {
                            st.Phase = 2; st.PhaseElapsed = 0.0; st.PhaseDuration = 0.78;
                            st.DropProgress = -1.0; st.WrapProgress = 0.0; st.SplashProgress = 0.001; st.BottomSurge = 0.90;
                        }
                    }
                    else if (st.Phase == 2)
                    {
                        // Phase 2: Splash arcs up to half ring height then falls back down while dual streams rise to 12 o'clock
                        double t = Math.Min(1.0, st.PhaseElapsed / st.PhaseDuration);
                        double ev = EaseInOutCubic(t);
                        st.WrapProgress = ev;
                        double sp = Math.Min(1.0, st.PhaseElapsed / 0.74);
                        st.SplashProgress = sp;
                        // Subtle bottom pool slosh: initial impact swell + gentle secondary ripple as droplets fall back!
                        double s1 = Math.Max(0.0, 1.0 - st.PhaseElapsed / 0.28);
                        double s2 = (sp > 0.58 && sp < 1.0) ? Math.Sin((sp - 0.58) / 0.42 * Math.PI) * 0.58 : 0.0;
                        st.BottomSurge = Math.Max(s1 * s1, s2);
                        st.TrackAlpha = 0.32 + 0.68 * ev;
                        st.NameAlpha = t > 0.50 ? (t - 0.50) / 0.50 : 0.0;
                        st.NumAlpha = 0.0; st.BadgeAlpha = 0.0;
                        if (t >= 1.0)
                        {
                            st.Phase = 3; st.PhaseElapsed = 0.0; st.PhaseDuration = Math.Max(0.75, Math.Min(1.10, (100.0 - st.TargetPct) / 62.0));
                            st.WrapProgress = -1.0; st.SplashProgress = 0.0; st.BottomSurge = 0.0; st.CurrentPct = 100.0;
                            st.TrackAlpha = 1.0; st.NameAlpha = 1.0;
                            st.RippleProgress = 0.001;
                        }
                    }
                    else
                    {
                        // Phase 3: Calm merge breath ripple at 12 o'clock + silky EaseInOutCubic settle to actual %
                        double elapsed = st.PhaseElapsed;
                        st.RippleProgress = Math.Min(1.0, elapsed / 0.48);
                        st.StrokeBoost = elapsed < 0.28 ? Math.Sin(elapsed / 0.28 * Math.PI) * 0.45 : 0.0;
                        double hold = 0.22;
                        if (elapsed < hold)
                        {
                            st.CurrentPct = 100.0;
                            st.NumAlpha = EaseOutCubic(elapsed / hold * 0.72);
                            st.BadgeAlpha = 0.0;
                        }
                        else
                        {
                            double t = Math.Min(1.0, (elapsed - hold) / st.PhaseDuration);
                            double ev = EaseInOutCubic(t);
                            st.CurrentPct = 100.0 - (100.0 - st.TargetPct) * ev;
                            st.NumAlpha = Math.Min(1.0, 0.72 + t * 1.4);
                            st.BadgeAlpha = t > 0.35 ? Math.Min(1.0, (t - 0.35) / 0.45) : 0.0;
                            if (t >= 1.0)
                            {
                                st.CurrentPct = st.TargetPct;
                                st.NumAlpha = 1.0; st.NameAlpha = 1.0; st.BadgeAlpha = 1.0; st.TrackAlpha = 1.0;
                                st.RippleProgress = 0.0; st.StrokeBoost = 0.0;
                                if (done == null) done = new List<string>();
                                done.Add(kv.Key);
                            }
                        }
                    }
                }
                else if (st.Mode == AnimMode.EaseRefresh)
                {
                    st.TrackAlpha = 1.0; st.NumAlpha = 1.0; st.NameAlpha = 1.0; st.BadgeAlpha = 1.0;
                    st.DropProgress = -1.0; st.WrapProgress = -1.0;
                    st.PhaseElapsed += dt;
                    if (st.Phase == 0)
                    {
                        // Smooth zero-jerk EaseInOutCubic fill up to 100%
                        double t = st.PhaseDuration > 0.0 ? Math.Min(1.0, st.PhaseElapsed / st.PhaseDuration) : 1.0;
                        st.CurrentPct = st.StartPct + (100.0 - st.StartPct) * EaseInOutCubic(t);
                        st.RippleProgress = 0.0; st.StrokeBoost = 0.0;
                        if (t >= 1.0)
                        {
                            st.CurrentPct = 100.0;
                            st.Phase = 1;
                            st.PhaseElapsed = 0.0;
                            st.RippleProgress = 0.001;
                        }
                    }
                    else if (st.Phase == 1)
                    {
                        // Calm luminous breath ripple at 100% while confirming refreshed reading
                        st.RippleProgress = Math.Min(1.0, st.PhaseElapsed / 0.46);
                        st.StrokeBoost = st.PhaseElapsed < 0.28 ? Math.Sin(st.PhaseElapsed / 0.28 * Math.PI) * 0.45 : 0.0;
                        if ((st.ScanDone && st.PhaseElapsed >= 0.28) || st.PhaseElapsed >= 2.5)
                        {
                            st.Phase = 2;
                            st.PhaseElapsed = 0.0;
                            st.StartPct = 100.0;
                            st.PhaseDuration = Math.Max(0.75, Math.Min(1.15, (100.0 - st.TargetPct) / 60.0));
                        }
                    }
                    else
                    {
                        // Smooth weighted EaseInOutCubic settle back to actual battery %
                        double t = st.PhaseDuration > 0.0 ? Math.Min(1.0, st.PhaseElapsed / st.PhaseDuration) : 1.0;
                        st.CurrentPct = 100.0 - (100.0 - st.TargetPct) * EaseInOutCubic(t);
                        st.RippleProgress = Math.Min(1.0, 0.60 + t * 0.6);
                        st.StrokeBoost = 0.0;
                        if (t >= 1.0)
                        {
                            st.CurrentPct = st.TargetPct;
                            st.RippleProgress = 0.0;
                            if (done == null) done = new List<string>();
                            done.Add(kv.Key);
                        }
                    }
                }
                else
                {
                    // Critically-damped harmonic spring: subtle mechanical-needle inertia & crisp settle
                    double force = SpringStiffness * (st.TargetPct - st.CurrentPct) - SpringDamping * st.Velocity;
                    st.Velocity += force * dt;
                    st.CurrentPct += st.Velocity * dt;
                    if (st.CurrentPct < 0.0) { st.CurrentPct = 0.0; if (st.Velocity < 0) st.Velocity = 0; }
                    if (st.CurrentPct > 100.0) { st.CurrentPct = 100.0; if (st.Velocity > 0) st.Velocity = 0; }

                    if (Math.Abs(st.TargetPct - st.CurrentPct) < 0.12 && Math.Abs(st.Velocity) < 0.6)
                    {
                        st.CurrentPct = st.TargetPct;
                        if (done == null) done = new List<string>();
                        done.Add(kv.Key);
                    }
                }
            }

            if (done != null)
                foreach (string k in done) _anims.Remove(k);

            if (_anims.Count > 0) needMore = true;

            RenderLayered();
            if (!needMore) _animTimer.Stop();
        }

        bool IsOnScreen(int x, int y)
        {
            Rectangle pt = new Rectangle(x, y, 48, 48);
            foreach (Screen s in Screen.AllScreens) if (s.WorkingArea.IntersectsWith(pt)) return true;
            return false;
        }

        void ClampToWorkingArea()
        {
            Screen target = Screen.FromPoint(new Point(Left + Width / 2, Top + Height / 2));
            Rectangle wa = target.WorkingArea;
            int nx = Math.Max(wa.Left - (int)(8 * _scale), Math.Min(wa.Right - Width + (int)(8 * _scale), Left));
            int ny = Math.Max(wa.Top - (int)(8 * _scale), Math.Min(wa.Bottom - Height + (int)(8 * _scale), Top));
            if (nx != Left || ny != Top) Location = new Point(nx, ny);
        }

        void EnsureVisibleOnDesktop()
        {
            if (!Visible) Show();
            ClampToWorkingArea();
            ApplyPinMode();
            RenderLayered();
        }

        void ApplyPinMode()
        {
            if (!IsHandleCreated) return;
            if (_cfg.Pin == PinMode.TopMost)
            {
                Native.SetOwner(Handle, IntPtr.Zero);
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            }
            else
            {
                // Own to Progman so Win+D ("Show Desktop") and desktop clicks NEVER hide the widget!
                // An owned window stays cleanly above the desktop wallpaper & icons, yet behind active apps.
                IntPtr progman = Native.FindWindow("Progman", null);
                Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                Native.SetOwner(Handle, progman);
                if (_cfg.Pin == PinMode.Bottom)
                {
                    Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                }
            }
        }

        void TriggerRefresh()
        {
            if (_isRefreshing) { _pendingRescan = true; return; }
            _isRefreshing = true;
            _pendingRescan = false;
            RenderLayered();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<BatteryItem> result;
                try { result = BatteryScanner.ScanAll(); }
                catch { result = new List<BatteryItem>(); }
                try
                {
                    if (!IsDisposed)
                        BeginInvoke(new Action(delegate
                        {
                            BatteryHistory.RecordAndEnrich(result);
                            Dictionary<string, int> oldPcts = new Dictionary<string, int>();
                            foreach (BatteryItem oldIt in _items) oldPcts[oldIt.Id] = oldIt.Percent;
                            HashSet<string> aliveIds = new HashSet<string>();
                            foreach (BatteryItem it in result) aliveIds.Add(it.Id);

                            // Prune stale animations & hover state for disconnected devices
                            List<string> staleAnims = null;
                            foreach (string k in _anims.Keys)
                                if (!aliveIds.Contains(k)) { if (staleAnims == null) staleAnims = new List<string>(); staleAnims.Add(k); }
                            if (staleAnims != null)
                                foreach (string k in staleAnims) _anims.Remove(k);
                            if (_backId != null && !aliveIds.Contains(_backId))
                            {
                                _backId = null; _backReveal = 0f; _backRevealTarget = 0f; _hoverDwellTimer.Stop();
                            }

                            _items = result; _lastUpdate = DateTime.Now; _isRefreshing = false;
                            long nowTicks = DateTime.UtcNow.Ticks;

                            // Trigger RaindropReveal on newly connected devices (staggered 0.12s apart),
                            // and damped spring on natural battery changes
                            int newIdx = 0;
                            foreach (BatteryItem it in _items)
                            {
                                AnimState existing;
                                if (_anims.TryGetValue(it.Id, out existing))
                                {
                                    existing.ScanDone = true;
                                    existing.TargetPct = it.Percent;
                                }
                                else
                                {
                                    int prev;
                                    bool hadOld = oldPcts.TryGetValue(it.Id, out prev);
                                    if (!hadOld)
                                    {
                                        double stagger = newIdx * 0.16;
                                        newIdx++;
                                        _anims[it.Id] = new AnimState
                                        {
                                            ItemId = it.Id,
                                            Mode = AnimMode.RaindropReveal,
                                            StartPct = 100.0,
                                            CurrentPct = 100.0,
                                            TargetPct = it.Percent,
                                            Phase = stagger > 0.001 ? 0 : 1,
                                            PhaseElapsed = 0.0,
                                            PhaseDuration = stagger > 0.001 ? stagger : 1.55,
                                            DropProgress = stagger > 0.001 ? -1.0 : 0.0,
                                            SplashProgress = 0.0,
                                            BottomSurge = 0.0,
                                            WrapProgress = -1.0,
                                            TrackAlpha = 0.0,
                                            NumAlpha = 0.0,
                                            NameAlpha = 0.0,
                                            BadgeAlpha = 0.0,
                                            LastTicks = nowTicks,
                                            ScanDone = true
                                        };
                                    }
                                    else if (prev != it.Percent)
                                    {
                                        _anims[it.Id] = new AnimState { ItemId = it.Id, Mode = AnimMode.SpringDamped, CurrentPct = prev, Velocity = 0.0, TargetPct = it.Percent, LastTicks = nowTicks, ScanDone = true };
                                    }
                                }
                            }
                            if (_anims.Count > 0 && !_animTimer.Enabled) _animTimer.Start();
                            RenderLayered(); UpdateTrayIcon();

                            if (_pendingRescan)
                            {
                                _pendingRescan = false;
                                _debounceTimer.Stop();
                                _debounceTimer.Start();
                            }
                        }));
                }
                catch { }
            });
        }

        void RenderLayered()
        {
            if (!IsHandleCreated) return;
            using (Bitmap bmp = LiquidGlassRenderer.Render(_items, _cachedIsDark, _cfg.Theme, _scale, _hoverIdx, _isRefreshing, _anims, _backId, _backReveal, out _cellRects, out _nameRects))
            {
                Size = bmp.Size;
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero, oldBmp = IntPtr.Zero;
                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBmp = Native.SelectObject(memDc, hBitmap);
                    Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                    Native.POINT srcPt = new Native.POINT(0, 0);
                    Native.POINT dstPt = new Native.POINT(Left, Top);
                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                    {
                        BlendOp = Native.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = Native.AC_SRC_ALPHA
                    };
                    Native.UpdateLayeredWindow(Handle, screenDc, ref dstPt, ref size, memDc, ref srcPt, 0, ref blend, Native.ULW_ALPHA);
                }
                finally
                {
                    Native.ReleaseDC(IntPtr.Zero, screenDc);
                    if (hBitmap != IntPtr.Zero) { Native.SelectObject(memDc, oldBmp); Native.DeleteObject(hBitmap); }
                    Native.DeleteDC(memDc);
                }
            }
        }

        void UpdateTrayIcon()
        {
            BatteryItem badge = null;
            StringBuilder tip = new StringBuilder();
            foreach (BatteryItem it in _items)
            {
                if (tip.Length > 0) tip.Append("\n");
                tip.AppendFormat("{0}: {1}%{2}", it.ShortName, it.Percent, it.IsCharging ? " (充)" : it.IsOffline ? " (休眠)" : "");
                if (!it.IsOffline && (badge == null || it.Percent < badge.Percent)) badge = it;
            }
            string tt = tip.Length > 0 ? tip.ToString() : "外设电量 · 暂无在线外设";
            _tray.Text = tt.Length > 63 ? tt.Substring(0, 62) + "…" : tt;

            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Color col = badge != null ? LiquidGlassRenderer.GetAccentColor(badge, _cfg.Theme) : Color.FromArgb(148, 163, 184);
                RectangleF rr = new RectangleF(4, 4, 24, 24);
                using (Pen tp = new Pen(Color.FromArgb(72, 255, 255, 255), 3.6f)) g.DrawEllipse(tp, rr);
                if (badge != null && _cfg.Theme == ColorTheme.Obsidian && !badge.IsCharging && badge.Percent > 10)
                    using (Pen rim = new Pen(Color.FromArgb(150, 226, 232, 240), 5.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(rim, rr, -90f, Math.Max(8f, badge.Percent * 3.6f));
                float sweep = badge != null ? Math.Max(8f, badge.Percent * 3.6f) : 360f;
                using (Pen ap = new Pen(col, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(ap, rr, -90f, sweep);

                IntPtr hIcon = bmp.GetHicon();
                Icon newIcon = Icon.FromHandle(hIcon);
                _tray.Icon = newIcon;
                if (_lastTrayIconObj != null) _lastTrayIconObj.Dispose();
                if (_lastTrayIcon != IntPtr.Zero) Native.DestroyIcon(_lastTrayIcon);
                _lastTrayIconObj = newIcon; _lastTrayIcon = hIcon;
            }
        }

        List<PopupMenuItem> BuildMenuModel()
        {
            List<PopupMenuItem> pinItems = new List<PopupMenuItem>
            {
                new PopupMenuItem { Text = "贴合桌面（Win+D 常显）", Checked = (_cfg.Pin == PinMode.Bottom), Click = delegate { _cfg.Pin = PinMode.Bottom; _cfg.Save(); ApplyPinMode(); } },
                new PopupMenuItem { Text = "普通窗口（Win+D 常显）", Checked = (_cfg.Pin == PinMode.Normal), Click = delegate { _cfg.Pin = PinMode.Normal; _cfg.Save(); ApplyPinMode(); } },
                new PopupMenuItem { Text = "始终置顶", Checked = (_cfg.Pin == PinMode.TopMost), Click = delegate { _cfg.Pin = PinMode.TopMost; _cfg.Save(); ApplyPinMode(); } },
                PopupMenuItem.Separator(),
                new PopupMenuItem
                {
                    Text = "重置到右上角",
                    Click = delegate
                    {
                        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                        _cfg.X = wa.Right - Width - (int)(18 * _scale);
                        _cfg.Y = wa.Top + (int)(18 * _scale);
                        _cfg.Save(); Location = new Point(_cfg.X, _cfg.Y);
                        EnsureVisibleOnDesktop();
                    }
                }
            };

            ColorTheme[] themeOrder = new ColorTheme[]
            {
                ColorTheme.Obsidian,
                ColorTheme.Crimson,
                ColorTheme.Sunset,
                ColorTheme.Amber,
                ColorTheme.Emerald,
                ColorTheme.Cyan,
                ColorTheme.Sky,
                ColorTheme.Violet
            };
            List<PopupMenuItem> themeItems = new List<PopupMenuItem>();
            foreach (ColorTheme th in themeOrder)
            {
                ColorTheme cap = th;
                Color[] sw = LiquidGlassRenderer.GetThemeSwatch(th);
                themeItems.Add(new PopupMenuItem
                {
                    Text = LiquidGlassRenderer.GetThemeLabel(th),
                    Checked = (_cfg.Theme == th),
                    HasSwatch = true,
                    SwatchC1 = sw[0],
                    SwatchC2 = sw[1],
                    Click = delegate { _cfg.Theme = cap; _cfg.Save(); RenderLayered(); UpdateTrayIcon(); }
                });
            }

            return new List<PopupMenuItem>
            {
                new PopupMenuItem { Text = "窗口层级", SubItems = pinItems },
                new PopupMenuItem { Text = "配色主题", SubItems = themeItems },
                new PopupMenuItem { Text = "锁定位置（穿透点击）", Checked = _cfg.ClickThrough, Click = delegate { _cfg.ClickThrough = !_cfg.ClickThrough; _cfg.Save(); RecreateHandle(); ApplyPinMode(); RenderLayered(); } },
                new PopupMenuItem { Text = "开机自启动", Checked = WidgetConfig.IsAutoStartEnabled(), Click = delegate { WidgetConfig.SetAutoStart(!WidgetConfig.IsAutoStartEnabled()); } },
                PopupMenuItem.Separator(),
                new PopupMenuItem { Text = "退出", Click = delegate { Close(); } }
            };
        }

        void ShowTrayMenu()
        {
            if (_activeMenu != null && !_activeMenu.IsDisposed)
            {
                _activeMenu.CloseTree();
                _activeMenu = null;
            }
            Color[] accentSw = LiquidGlassRenderer.GetThemeSwatch(_cfg.Theme);
            Color accent = _cfg.Theme == ColorTheme.Obsidian ? Color.FromArgb(203, 213, 225) : accentSw[1];
            _activeMenu = new ModernPopupMenu(BuildMenuModel(), _scale, accent, null);
            _activeMenu.FormClosed += delegate { _activeMenu = null; };
            _activeMenu.ShowAt(Cursor.Position);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _pollTimer.Stop(); _debounceTimer.Stop(); _animTimer.Stop(); _hoverDwellTimer.Stop(); _detailDwellTimer.Stop();
            if (_infoCard != null && !_infoCard.IsDisposed) { _infoCard.Close(); _infoCard.Dispose(); _infoCard = null; }
            if (_activeMenu != null && !_activeMenu.IsDisposed) { _activeMenu.CloseTree(); _activeMenu = null; }
            _tray.Visible = false; _tray.Dispose();
            if (_lastTrayIconObj != null) _lastTrayIconObj.Dispose();
            if (_lastTrayIcon != IntPtr.Zero) Native.DestroyIcon(_lastTrayIcon);
            base.OnFormClosing(e);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\PeripheralBatteryWidget_LiquidGlassV3", out createdNew))
            {
                if (!createdNew) return;
                try { Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
                catch { Native.SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new BatteryWidgetForm());
            }
        }
    }
}
