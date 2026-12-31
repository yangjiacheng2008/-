using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace TouchpadSwitch
{
    public enum TouchpadState
    {
        NotFound,
        Enabled,
        Disabled,
        Problem
    }

    public sealed class HidUsageInfo
    {
        public ushort UsagePage;
        public ushort Usage;
        public string Path = "";
    }

    public sealed class DeviceNode
    {
        public string InstanceId = "";
        public string Name = "";
        public string Description = "";
        public string ClassName = "";
        public string ParentId = "";
        public string[] HardwareIds = new string[0];
        public string[] CompatibleIds = new string[0];
        public bool StatusAvailable;
        public uint StatusFlags;
        public uint ProblemCode;
        public uint ConfigFlags;
        public ushort UsagePage;
        public ushort Usage;
        public bool UsageKnown;
        public bool IsTouchpad;
        public bool IsAuxiliary;
        public bool IsRecorded;
        public string MatchReason = "";

        public bool IsDisabled
        {
            get
            {
                return (StatusAvailable && ProblemCode == Native.CM_PROB_DISABLED) || (ConfigFlags & 1u) != 0;
            }
        }

        public bool IsStarted
        {
            get { return StatusAvailable && (StatusFlags & Native.DN_STARTED) != 0 && !IsDisabled; }
        }

        public bool IsPhantom
        {
            get { return StatusAvailable && ProblemCode == Native.CM_PROB_PHANTOM; }
        }

        public bool HasOtherProblem
        {
            get
            {
                return StatusAvailable && !IsDisabled && !IsPhantom &&
                       ((StatusFlags & Native.DN_HAS_PROBLEM) != 0 || ProblemCode != 0);
            }
        }

        public bool IsDisableable
        {
            get { return (StatusFlags & Native.DN_DISABLEABLE) != 0; }
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Name)) return Name;
                if (!string.IsNullOrWhiteSpace(Description)) return Description;
                return InstanceId;
            }
        }
    }

    public sealed class DeviceSnapshot
    {
        public List<DeviceNode> All = new List<DeviceNode>();
        public List<DeviceNode> Primary = new List<DeviceNode>();
        public List<DeviceNode> Targets = new List<DeviceNode>();
        public TouchpadState State = TouchpadState.NotFound;
        public string PrimaryName = "";
        public string ScanError = "";

        public int DisabledCount
        {
            get { return Targets.Count(t => t.IsDisabled); }
        }
    }

    public sealed class DeviceOperationResult
    {
        public bool Success;
        public string Message = "";
        public bool Cancelled;
        public List<string> ChangedIds = new List<string>();
        public List<string> FailedIds = new List<string>();
        public TouchpadState StateAfter = TouchpadState.NotFound;
    }

    /// <summary>
    /// 通过 PnP 设备节点（CfgMgr32）启用 / 禁用触控板。
    /// 启用和禁用只影响设备节点的启动状态，不修改驱动、不写设备注册表。
    /// </summary>
    public static class DeviceManager
    {
        private static readonly Regex TouchpadNameRegex = new Regex(
            @"touch[\s\-_]?pad|track[\s\-_]?pad|touch[\s\-_]?board|click[\s\-_]?pad|glidepoint|precision[\s\-_]?touch|触控板|触摸板",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TouchpadExcludeRegex = new Regex(
            @"touch[\s\-_]?screen|touch[\s\-_]?panel|触摸屏|pen\s*input|stylus",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LegacyVendorRegex = new Regex(
            @"synaptics|elan|alps|glidepoint|touchpad",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HidMouseNameRegex = new Regex(
            @"hid[-\s]*compliant\s+mouse|符合\s*hid\s*标准的鼠标|hid\s*mouse",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ------------------------------------------------------------------
        // 读取设备
        // ------------------------------------------------------------------

        private static string FirstOr(string[] values, string fallback)
        {
            return values != null && values.Length > 0 && !string.IsNullOrEmpty(values[0]) ? values[0] : fallback;
        }

        private static string[] ReadMultiString(IntPtr set, ref Native.SP_DEVINFO_DATA info, int property)
        {
            try
            {
                int type;
                int required = 0;
                Native.SetupDiGetDeviceRegistryProperty(set, ref info, property, out type, null, 0, out required);
                if (required <= 0) return new string[0];
                byte[] buffer = new byte[required];
                if (!Native.SetupDiGetDeviceRegistryProperty(set, ref info, property, out type, buffer, buffer.Length, out required))
                    return new string[0];
                if (required <= 0) return new string[0];
                string text = Encoding.Unicode.GetString(buffer, 0, required);
                return text.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries)
                           .Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            }
            catch
            {
                return new string[0];
            }
        }

        private static string GetInstanceId(IntPtr set, ref Native.SP_DEVINFO_DATA info)
        {
            var sb = new StringBuilder(512);
            int required;
            if (Native.SetupDiGetDeviceInstanceId(set, ref info, sb, sb.Capacity, out required))
                return sb.ToString();
            if (required > sb.Capacity)
            {
                sb = new StringBuilder(required + 1);
                if (Native.SetupDiGetDeviceInstanceId(set, ref info, sb, sb.Capacity, out required))
                    return sb.ToString();
            }
            return "";
        }

        private static string GetDeviceId(uint devInst)
        {
            int len;
            if (Native.CM_Get_Device_ID_Size(out len, devInst, 0) != 0 || len <= 0) return "";
            var sb = new StringBuilder(len + 2);
            if (Native.CM_Get_Device_ID(devInst, sb, sb.Capacity, 0) != 0) return "";
            return sb.ToString();
        }

        private static DeviceNode ReadNode(IntPtr set, ref Native.SP_DEVINFO_DATA info, string instanceId)
        {
            var node = new DeviceNode { InstanceId = instanceId };
            node.Name = FirstOr(ReadMultiString(set, ref info, Native.SPDRP_FRIENDLYNAME), "");
            node.Description = FirstOr(ReadMultiString(set, ref info, Native.SPDRP_DEVICEDESC), "");
            node.ClassName = FirstOr(ReadMultiString(set, ref info, Native.SPDRP_CLASS), "");
            node.HardwareIds = ReadMultiString(set, ref info, Native.SPDRP_HARDWAREID);
            node.CompatibleIds = ReadMultiString(set, ref info, Native.SPDRP_COMPATIBLEIDS);

            uint status, problem;
            int cr = Native.CM_Get_DevNode_Status(out status, out problem, (uint)info.DevInst, 0);
            if (cr == Native.CR_SUCCESS)
            {
                node.StatusAvailable = true;
                node.StatusFlags = status;
                node.ProblemCode = problem;
            }

            uint parent;
            if (Native.CM_Get_Parent(out parent, (uint)info.DevInst, 0) == Native.CR_SUCCESS)
                node.ParentId = GetDeviceId(parent);

            // 读 CONFIGFLAG_DISABLED（部分系统的状态接口不会给出 problem=22）
            node.ConfigFlags = ReadConfigFlags(set, ref info);
            return node;
        }

        private static uint ReadConfigFlags(IntPtr set, ref Native.SP_DEVINFO_DATA info)
        {
            try
            {
                var flags = new byte[4];
                int type, required;
                if (!Native.SetupDiGetDeviceRegistryProperty(set, ref info, Native.SPDRP_CONFIGFLAGS, out type, flags, 4, out required))
                    return 0;
                if (required >= 4) return BitConverter.ToUInt32(flags, 0);
                if (required >= 2) return BitConverter.ToUInt16(flags, 0);
                return 0;
            }
            catch
            {
                return 0;
            }
        }

        private static DeviceNode ReadNodeBySetupDi(IntPtr set, ref Native.SP_DEVINFO_DATA info)
        {
            string id = GetInstanceId(set, ref info);
            if (string.IsNullOrEmpty(id)) return null;
            return ReadNode(set, ref info, id);
        }

        private static List<DeviceNode> EnumerateDevices()
        {
            Dictionary<string, HidUsageInfo> usages;
            try { usages = ReadHidUsages(); }
            catch { usages = new Dictionary<string, HidUsageInfo>(StringComparer.OrdinalIgnoreCase); }

            var nodes = new List<DeviceNode>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Guid[] classes = new[] { Native.GUID_DEVCLASS_HIDCLASS, Native.GUID_DEVCLASS_MOUSE };

            for (int ci = 0; ci < classes.Length; ci++)
            {
                Guid classGuid = classes[ci];
                IntPtr set = Native.SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, 0);
                if (set == IntPtr.Zero || set == new IntPtr(-1)) continue;
                try
                {
                    for (int i = 0; ; i++)
                    {
                        var info = new Native.SP_DEVINFO_DATA();
                        info.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                        if (!Native.SetupDiEnumDeviceInfo(set, i, ref info)) break;
                        DeviceNode node = ReadNodeBySetupDi(set, ref info);
                        if (node == null || !seen.Add(node.InstanceId)) continue;
                        HidUsageInfo usage;
                        if (usages.TryGetValue(node.InstanceId, out usage))
                        {
                            node.UsagePage = usage.UsagePage;
                            node.Usage = usage.Usage;
                            node.UsageKnown = true;
                        }
                        nodes.Add(node);
                    }
                }
                finally
                {
                    Native.SetupDiDestroyDeviceInfoList(set);
                }
            }
            return nodes;
        }

        /// <summary>
        /// 枚举当前存在的 HID 设备接口，读取每个顶层集合的 Usage Page / Usage。
        /// 精确触控板的触摸集合用法为 (0x0D, 0x05)。
        /// </summary>
        public static Dictionary<string, HidUsageInfo> ReadHidUsages()
        {
            var result = new Dictionary<string, HidUsageInfo>(StringComparer.OrdinalIgnoreCase);
            Guid guid = Native.GUID_DEVINTERFACE_HID;
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
            try
            {
                for (int index = 0; ; index++)
                {
                    var iface = new Native.SP_DEVICE_INTERFACE_DATA();
                    iface.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref iface))
                        break;

                    var info = new Native.SP_DEVINFO_DATA();
                    info.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                    int required = 0;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out required, ref info);
                    if (required <= 0) continue;

                    IntPtr buffer = Marshal.AllocHGlobal(required);
                    try
                    {
                        Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref iface, buffer, required, out required, ref info))
                            continue;

                        string path = ReadInterfacePath(buffer);
                        if (string.IsNullOrEmpty(path)) continue;
                        string instanceId = GetInstanceId(set, ref info);
                        if (string.IsNullOrEmpty(instanceId)) continue;

                        HidUsageInfo usage = TryReadUsage(path);
                        if (usage != null)
                        {
                            usage.Path = path;
                            result[instanceId] = usage;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return result;
        }

        private static string ReadInterfacePath(IntPtr buffer)
        {
            // 不同位数的系统上 SP_DEVICE_INTERFACE_DETAIL_DATA 的 DevicePath 偏移不同；两种都尝试。
            foreach (int offset in new[] { 4, 8 })
            {
                try
                {
                    string s = Marshal.PtrToStringUni(IntPtr.Add(buffer, offset));
                    if (!string.IsNullOrEmpty(s) && s[0] == '\\') return s;
                }
                catch
                {
                    // 尝试下一个偏移
                }
            }
            return "";
        }

        private static HidUsageInfo TryReadUsage(string path)
        {
            SafeFileHandle handle = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                handle = Native.CreateFile(path, Native.GENERIC_READ, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                    IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            }
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            try
            {
                IntPtr preparsed;
                if (!Native.HidD_GetPreparsedData(handle, out preparsed)) return null;
                try
                {
                    IntPtr caps = Marshal.AllocHGlobal(256);
                    try
                    {
                        for (int i = 0; i < 256; i += 8) Marshal.WriteInt64(caps, i, 0);
                        int status = Native.HidP_GetCaps(preparsed, caps);
                        if (status != Native.HIDP_STATUS_SUCCESS) return null;
                        var info = new HidUsageInfo();
                        info.Usage = (ushort)Marshal.ReadInt16(caps, 0);
                        info.UsagePage = (ushort)Marshal.ReadInt16(caps, 2);
                        return info;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(caps);
                    }
                }
                finally
                {
                    Native.HidD_FreePreparsedData(preparsed);
                }
            }
            finally
            {
                handle.Dispose();
            }
        }

        // ------------------------------------------------------------------
        // 识别
        // ------------------------------------------------------------------

        public static DeviceSnapshot Scan(IEnumerable<string> recordedDisabledIds)
        {
            var snapshot = new DeviceSnapshot();
            try
            {
                snapshot.All = EnumerateDevices();
            }
            catch (Exception ex)
            {
                snapshot.ScanError = ex.Message;
                return snapshot;
            }
            return BuildSnapshot(snapshot.All, recordedDisabledIds == null ? new List<string>() : recordedDisabledIds.ToList());
        }

        /// <summary>纯分类逻辑（不依赖系统 API，便于自测）。</summary>
        public static DeviceSnapshot BuildSnapshot(List<DeviceNode> nodes, List<string> recordedIds)
        {
            var snapshot = new DeviceSnapshot { All = nodes };
            if (nodes == null) return snapshot;
            if (recordedIds == null) recordedIds = new List<string>();

            foreach (DeviceNode node in nodes)
            {
                node.IsTouchpad = false;
                node.IsAuxiliary = false;
                node.IsRecorded = false;
                node.MatchReason = "";

                string hay = (node.Name + " | " + node.Description + " | " + string.Join(" ", node.HardwareIds)).Trim();

                if (node.UsageKnown && node.UsagePage == 0x0D && node.Usage == 0x05)
                {
                    node.IsTouchpad = true;
                    node.MatchReason = "HID Usage 0x0D/0x05";
                }
                else if (TouchpadNameRegex.IsMatch(hay) && !TouchpadExcludeRegex.IsMatch(hay))
                {
                    node.IsTouchpad = true;
                    node.MatchReason = "名称关键词";
                }
                else if (string.Equals(node.ClassName, "Mouse", StringComparison.OrdinalIgnoreCase) &&
                         LegacyVendorRegex.IsMatch(hay) && !TouchpadExcludeRegex.IsMatch(hay))
                {
                    node.IsTouchpad = true;
                    node.MatchReason = "厂商触控板";
                }
            }

            snapshot.Primary = nodes.Where(n => n.IsTouchpad && !n.IsPhantom).ToList();

            // 精确触控板常常同时暴露“触控板集合”和同一物理设备的“鼠标兼容集合”。
            // 只禁用触控板集合可能仍能移动光标，因此把同一父设备下的鼠标集合一并作为目标。
            foreach (DeviceNode primary in snapshot.Primary)
            {
                if (!(primary.UsageKnown && primary.UsagePage == 0x0D && primary.Usage == 0x05)) continue;
                if (string.IsNullOrEmpty(primary.ParentId)) continue;
                foreach (DeviceNode sibling in nodes)
                {
                    if (ReferenceEquals(sibling, primary) || sibling.IsTouchpad || sibling.IsPhantom) continue;
                    if (!string.Equals(sibling.ParentId, primary.ParentId, StringComparison.OrdinalIgnoreCase)) continue;
                    bool isMouseUsage = sibling.UsageKnown && sibling.UsagePage == 0x01 && sibling.Usage == 0x02;
                    bool isMouseName = HidMouseNameRegex.IsMatch((sibling.Name + " " + sibling.Description).Trim());
                    if (isMouseUsage || isMouseName)
                    {
                        sibling.IsAuxiliary = true;
                        sibling.MatchReason = "触控板的鼠标兼容集合";
                    }
                }
            }

            foreach (string id in recordedIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                DeviceNode node = nodes.FirstOrDefault(n => string.Equals(n.InstanceId, id, StringComparison.OrdinalIgnoreCase));
                if (node != null && !node.IsPhantom)
                {
                    node.IsRecorded = true;
                    if (!node.IsTouchpad) node.MatchReason = "禁用记录";
                }
            }

            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DeviceNode n in snapshot.Primary) targets.Add(n.InstanceId);
            foreach (DeviceNode n in nodes.Where(n => n.IsAuxiliary || n.IsRecorded)) targets.Add(n.InstanceId);
            snapshot.Targets = nodes.Where(n => targets.Contains(n.InstanceId) && !n.IsPhantom).ToList();
            snapshot.PrimaryName = snapshot.Primary.Count > 0 ? snapshot.Primary[0].DisplayName : "";

            if (snapshot.Primary.Count == 0)
            {
                snapshot.State = TouchpadState.NotFound;
            }
            else if (snapshot.Targets.Any(t => t.IsDisabled))
            {
                snapshot.State = TouchpadState.Disabled;
            }
            else if (snapshot.Primary.All(p => p.IsStarted))
            {
                snapshot.State = TouchpadState.Enabled;
            }
            else
            {
                snapshot.State = TouchpadState.Problem;
            }
            return snapshot;
        }

        // ------------------------------------------------------------------
        // 启用 / 禁用
        // ------------------------------------------------------------------

        private static int ResolveDeviceInstance(string instanceId, out uint devInst)
        {
            int cr = Native.CM_Locate_DevNode(out devInst, instanceId, 0);
            if (cr != Native.CR_SUCCESS) cr = Native.CM_Locate_DevNode(out devInst, instanceId, 1 /* PHANTOM */);
            return cr;
        }

        public static string DescribeError(int cr)
        {
            switch (cr)
            {
                case Native.CR_SUCCESS: return "成功";
                case Native.CR_NO_SUCH_DEVNODE: return "找不到该设备";
                case Native.CR_ACCESS_DENIED: return "没有权限（需要管理员权限）";
                case Native.CR_NOT_DISABLEABLE: return "该设备不支持禁用";
                case Native.CR_REQUIRES_RESTART: return "需要重启电脑后生效";
                default: return "Windows 返回错误码 " + cr;
            }
        }

        public static DeviceOperationResult Disable(DeviceSnapshot snapshot, bool persistAcrossReboot)
        {
            var result = new DeviceOperationResult();
            if (snapshot == null) { result.Message = "设备状态未知。"; return result; }
            if (snapshot.ScanError != "") { result.Message = "扫描设备失败：" + snapshot.ScanError; return result; }
            if (snapshot.Primary.Count == 0)
            {
                result.Message = "未检测到触控板。";
                return result;
            }

            List<DeviceNode> toDisable = snapshot.Targets.Where(t => !t.IsDisabled && !t.IsPhantom).ToList();
            if (toDisable.Count == 0)
            {
                result.Success = true;
                result.Message = "触控板已经处于禁用状态。";
                result.StateAfter = snapshot.State;
                return result;
            }

            uint flags = Native.CM_DISABLE_UI_NOT_OK | (persistAcrossReboot ? Native.CM_DISABLE_PERSIST : 0u);
            var changed = new List<string>();
            foreach (DeviceNode node in toDisable)
            {
                uint devInst;
                int cr = ResolveDeviceInstance(node.InstanceId, out devInst);
                if (cr == Native.CR_SUCCESS) cr = Native.CM_Disable_DevNode(devInst, flags);
                if (cr != Native.CR_SUCCESS)
                {
                    // 失败则回滚刚刚禁用的节点，避免留下半禁用状态。
                    foreach (string id in changed)
                    {
                        uint inst;
                        if (ResolveDeviceInstance(id, out inst) == Native.CR_SUCCESS)
                            Native.CM_Enable_DevNode(inst, 0);
                    }
                    result.Success = false;
                    result.Message = "无法禁用「" + node.DisplayName + "」：" + DescribeError(cr) + "。已撤销本次更改。";
                    result.FailedIds.Add(node.InstanceId);
                    return result;
                }
                changed.Add(node.InstanceId);
            }

            result.Success = true;
            result.ChangedIds = changed;
            result.Message = "触控板已禁用。";
            result.StateAfter = TouchpadState.Disabled;
            return result;
        }

        public static DeviceOperationResult Enable(IEnumerable<string> extraIds)
        {
            var result = new DeviceOperationResult();
            var recorded = extraIds == null ? new List<string>() : extraIds.Where(s => !string.IsNullOrEmpty(s)).ToList();
            DeviceSnapshot snapshot = Scan(recorded);

            var ids = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DeviceNode node in snapshot.Targets)
            {
                if (!node.IsDisabled) continue;
                if (seen.Add(node.InstanceId)) ids.Add(node.InstanceId);
            }
            foreach (string id in recorded)
            {
                if (seen.Add(id)) ids.Add(id);
            }

            if (ids.Count == 0)
            {
                result.Success = true;
                result.Message = "触控板当前已处于启用状态。";
                result.StateAfter = snapshot.State == TouchpadState.NotFound ? TouchpadState.NotFound : TouchpadState.Enabled;
                return result;
            }

            var failed = new List<string>();
            var succeeded = new List<string>();
            foreach (string id in ids)
            {
                uint devInst;
                int cr = ResolveDeviceInstance(id, out devInst);
                if (cr != Native.CR_SUCCESS)
                {
                    // 设备可能已被移除，不需要恢复；仅当记录无法定位时按失败处理。
                    failed.Add(id);
                    continue;
                }
                uint status, problem;
                int sr = Native.CM_Get_DevNode_Status(out status, out problem, devInst, 0);
                if (sr == Native.CR_SUCCESS && problem != Native.CM_PROB_DISABLED)
                {
                    // 已经是启用状态（或已不存在此问题），跳过。
                    continue;
                }
                cr = Native.CM_Enable_DevNode(devInst, 0);
                if (cr == Native.CR_SUCCESS) succeeded.Add(id);
                else failed.Add(id);
            }

            result.ChangedIds = succeeded;
            result.FailedIds = failed;
            if (failed.Count > 0)
            {
                result.Success = false;
                result.Message = "有 " + failed.Count + " 个设备节点未能恢复，可尝试重启电脑或重新打开本程序。";
                result.StateAfter = TouchpadState.Disabled;
                return result;
            }

            result.Success = true;
            result.Message = "触控板已恢复。";
            result.StateAfter = TouchpadState.Enabled;
            return result;
        }

        /// <summary>把快照整理成可读诊断文本（用于 --diagnose）。</summary>
        public static string FormatDiagnostics(DeviceSnapshot snapshot)
        {
            var sb = new StringBuilder();
            sb.AppendLine("TouchpadSwitch 诊断");
            sb.AppendLine("状态: " + snapshot.State);
            if (snapshot.ScanError != "") sb.AppendLine("扫描错误: " + snapshot.ScanError);
            sb.AppendLine("设备节点数: " + snapshot.All.Count);
            sb.AppendLine("识别到的触控板: " + snapshot.Primary.Count + " -> " + snapshot.PrimaryName);
            sb.AppendLine();
            foreach (DeviceNode n in snapshot.All)
            {
                bool interesting = n.IsTouchpad || n.IsAuxiliary || n.IsRecorded || n.IsDisabled;
                if (!interesting) continue;
                sb.AppendLine("[" + (n.IsTouchpad ? "触控板" : n.IsAuxiliary ? "配对鼠标集合" : n.IsRecorded ? "禁用记录" : "其他") + "] " + n.DisplayName);
                sb.AppendLine("    InstanceId: " + n.InstanceId);
                sb.AppendLine("    Class: " + n.ClassName + " | Usage: " + (n.UsageKnown ? "0x" + n.UsagePage.ToString("X4") + "/0x" + n.Usage.ToString("X4") : "未知"));
                sb.AppendLine("    Status: flags=0x" + n.StatusFlags.ToString("X8") + " problem=" + n.ProblemCode + " config=0x" + n.ConfigFlags.ToString("X") + " started=" + n.IsStarted + " disabled=" + n.IsDisabled + " disableable=" + n.IsDisableable);
                sb.AppendLine("    Parent: " + n.ParentId + " | " + n.MatchReason);
                if (n.HardwareIds.Length > 0) sb.AppendLine("    HWIDs: " + string.Join(", ", n.HardwareIds));
            }
            sb.AppendLine();
            sb.AppendLine("全部设备：");
            foreach (DeviceNode n in snapshot.All)
            {
                sb.AppendLine("  " + (n.IsDisabled ? "DISABLED " : n.IsStarted ? "STARTED  " : "OTHER    ") + n.ClassName + " | " + n.DisplayName + " | " + n.InstanceId);
            }
            return sb.ToString();
        }
    }
}
