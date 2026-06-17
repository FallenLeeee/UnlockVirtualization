using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace UnlockVirtualization.Services
{
    public class KernelScanner
    {
        private static readonly Dictionary<string, string> KnownVirtDrivers = new(StringComparer.OrdinalIgnoreCase)
        {
            ["vmx86.sys"] = "VMware", ["hcmon.sys"] = "VMware", ["vmci.sys"] = "VMware",
            ["vsock.sys"] = "VMware", ["vmkbd.sys"] = "VMware", ["vmmouse.sys"] = "VMware",
            ["VBoxDrv.sys"] = "VirtualBox", ["VBoxNetAdp.sys"] = "VirtualBox",
            ["VBoxNetLwf.sys"] = "VirtualBox", ["VBoxUSBMon.sys"] = "VirtualBox",
            ["winhv.sys"] = "Hyper-V", ["winhvco.sys"] = "Hyper-V",
            ["hvix64.sys"] = "Hyper-V", ["hvax64.sys"] = "Hyper-V",
            ["vmemm.sys"] = "Hyper-V", ["vmotherbm.sys"] = "Hyper-V",
            ["docker.sys"] = "Docker", ["lxss.sys"] = "WSL2", ["LXCORE.SYS"] = "WSL2",
            ["BstkDrv.sys"] = "BlueStacks", ["BstkDrv_g.sys"] = "BlueStacks",
            ["MumuDrv.sys"] = "MuMu", ["mumudrv.sys"] = "MuMu",
            ["SbieDrv.sys"] = "Sandboxie", ["SboxieDrv.sys"] = "Sandboxie",
        };

        private static readonly Dictionary<string, string> VendorPathPatterns = new(StringComparer.OrdinalIgnoreCase)
        {
            { "VMware", "VMware" },
            { "Oracle", "VirtualBox" }, { "VirtualBox", "VirtualBox" },
            { "Docker", "Docker" },
            { "BlueStacks", "BlueStacks" },
            { "Nemu", "MuMu" },
            { "LDPlayer", "雷电模拟器" }, { "dnplayer", "雷电模拟器" },
            { "Microvirt", "MEmu" },
            { "Nox", "夜神模拟器" },
        };

        private static readonly HashSet<string> KnownVirtExeNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "vmware-vmx", "vmware", "vmplayer", "vmware-workstation", "vmware-tray",
            "vboxheadless", "virtualbox", "vboxsvc",
            "qemu-system-x86_64", "qemu-system-aarch64", "qemu-img",
            "docker", "dockerd", "containerd",
            "wsl", "wslhost",
            "bluestacks", "hd-player", "bdservicehost",
            "mumu", "nemu", "nmserver",
            "ldplayer", "dnplayer",
            "nox", "nox_adb",
        };

        private static readonly string[] VmExePathMarkers =
        {
            "\\VMware\\", "\\VirtualBox\\", "\\Oracle\\VirtualBox\\",
            "\\Docker\\", "\\BlueStacks\\", "\\LDPlayer\\",
            "\\Nemu\\", "\\Microvirt\\", "\\Nox\\",
            "\\QEMU\\", "\\qemu\\",
        };

        private static readonly string[] VmCommandLinePatterns =
        {
            "-accel", "-enable-kvm", "-machine virt", "-cpu host", "-smp", "-m ",
            "-vmid", "-virt", "--vm", "--virtualization",
            "qemu-system", "qemu-img", "qemu-ga",
            "-vmx", "-vmx",
            "-hda ", "-hdb ", "-cdrom ", "-vga ", "-netdev ",
            "\\vmware-vmx", "-x \"",
        };

        public int EnumDeviceDriverCount()
        {
            try
            {
                uint cbNeeded = 0;
                if (!EnumDeviceDrivers(null, 0, out cbNeeded)) return -1;
                return (int)(cbNeeded / IntPtr.Size);
            }
            catch { return -2; }
        }

        public List<string> GetLoadedVirtDrivers()
        {
            var found = new List<string>();
            try
            {
                uint cbNeeded = 0;
                if (!EnumDeviceDrivers(null, 0, out cbNeeded)) return found;
                if (cbNeeded == 0) return found;

                int count = (int)(cbNeeded / IntPtr.Size);
                var addresses = new IntPtr[count];
                if (!EnumDeviceDrivers(addresses, (uint)(count * IntPtr.Size), out _)) return found;

                var sb = new StringBuilder(256);
                foreach (var addr in addresses)
                {
                    if (addr == IntPtr.Zero) continue;
                    sb.Clear();
                    if (GetDeviceDriverBaseNameW(addr, sb, (uint)sb.Capacity) == 0) continue;
                    string name = sb.ToString();
                    if (KnownVirtDrivers.TryGetValue(name, out string? vt))
                        found.Add($"{name} → {vt}");
                }
            }
            catch { }
            return found;
        }

        public List<VirtualizationProcess> ScanByExecutablePath(HashSet<int> knownPids)
        {
            var results = new List<VirtualizationProcess>();
            try
            {
                foreach (var proc in Process.GetProcesses())
                {
                    try
                    {
                        int pid = proc.Id;
                        if (knownPids.Contains(pid)) continue;

                        string? exePath;
                        try { exePath = proc.MainModule?.FileName; } catch { exePath = null; }
                        if (string.IsNullOrEmpty(exePath)) continue;

                        string name = proc.ProcessName;
                        if (CriticalProcesses.Contains(name.ToLowerInvariant())) continue;

                        // 按可执行路径目录名匹配
                        foreach (var marker in VmExePathMarkers)
                        {
                            if (exePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                string virtType = "虚拟化";
                                foreach (var kv in VendorPathPatterns)
                                    if (exePath.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                                    { virtType = kv.Value; break; }

                                if (name.EndsWith(".exe")) name = name[..^4];
                                results.Add(new VirtualizationProcess
                                {
                                    ProcessId = pid,
                                    ProcessName = name,
                                    Description = $"路径: {exePath}",
                                    VirtualizationType = $"内核路径·{virtType}",
                                    IconGlyph = "\uE7F4",
                                    CanTerminate = true,
                                    ExecutablePath = exePath,
                                    IsDeepScanResult = true,
                                });
                                break;
                            }
                        }
                    }
                    catch { }
                    finally { proc.Dispose(); }
                }
            }
            catch { }
            return results;
        }

        public List<VirtualizationProcess> ScanByCommandLine(HashSet<int> knownPids)
        {
            var results = new List<VirtualizationProcess>();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, ProcessName, CommandLine, ExecutablePath FROM Win32_Process");
                foreach (ManagementObject obj in searcher.Get())
                {
                    try
                    {
                        int pid = Convert.ToInt32(obj["ProcessId"]);
                        if (knownPids.Contains(pid)) continue;
                        string name = obj["ProcessName"]?.ToString() ?? "";
                        string cmdLine = obj["CommandLine"]?.ToString() ?? "";
                        string exePath = obj["ExecutablePath"]?.ToString() ?? "";

                        if (string.IsNullOrEmpty(cmdLine)) continue;
                        if (CriticalProcesses.Contains(name.ToLowerInvariant().Replace(".exe", ""))) continue;

                        foreach (var pattern in VmCommandLinePatterns)
                        {
                            if (cmdLine.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (name.EndsWith(".exe")) name = name[..^4];
                                results.Add(new VirtualizationProcess
                                {
                                    ProcessId = pid,
                                    ProcessName = name,
                                    Description = $"命令行匹配: {Truncate(cmdLine, 80)}",
                                    VirtualizationType = "内核命令行",
                                    IconGlyph = "\uE9F5",
                                    CanTerminate = true,
                                    ExecutablePath = exePath,
                                    IsDeepScanResult = true,
                                });
                                break;
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return results;
        }

        public List<VirtualizationProcess> ScanByParentChain(HashSet<int> knownPids)
        {
            var results = new List<VirtualizationProcess>();
            try
            {
                var parentMap = new Dictionary<int, int>();
                var nameMap = new Dictionary<int, string>();
                using var searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, ParentProcessId, ProcessName FROM Win32_Process");
                foreach (ManagementObject obj in searcher.Get())
                {
                    int pid = Convert.ToInt32(obj["ProcessId"]);
                    int ppid = Convert.ToInt32(obj["ParentProcessId"]);
                    string pname = obj["ProcessName"]?.ToString()?.Replace(".exe", "") ?? "";
                    parentMap[pid] = ppid;
                    nameMap[pid] = pname;
                }

                foreach (var kv in nameMap)
                {
                    int pid = kv.Key;
                    string name = kv.Value;
                    if (knownPids.Contains(pid)) continue;
                    if (string.IsNullOrEmpty(name) || CriticalProcesses.Contains(name.ToLowerInvariant())) continue;

                    int cur = pid;
                    bool found = false;
                    for (int depth = 0; depth < 4 && parentMap.TryGetValue(cur, out int pp) && pp > 0 && pp != cur; depth++)
                    {
                        if (knownPids.Contains(pp) || KnownVirtExeNames.Contains(nameMap.GetValueOrDefault(pp, "")))
                        {
                            results.Add(new VirtualizationProcess
                            {
                                ProcessId = pid,
                                ProcessName = name,
                                Description = $"父进程(深度{depth + 1}) → {nameMap.GetValueOrDefault(pp, pp.ToString())} (PID {pp})",
                                VirtualizationType = "内核父进程链",
                                IconGlyph = "\uE9F5",
                                CanTerminate = true,
                                ExecutablePath = "",
                                IsDeepScanResult = true,
                            });
                            found = true;
                            break;
                        }
                        cur = pp;
                    }
                    if (found) continue;
                }
            }
            catch { }
            return results;
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

        private static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "csrss", "wininit", "winlogon", "services", "lsass", "lsm",
            "smss", "svchost", "explorer", "dwm", "fontdrvhost",
        };

        public static void WriteDiagnosticLog(HashSet<int> knownPids, List<string> driverInfo, int totalProcCount)
        {
            var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KernelScannerDebug.log");
            try
            {
                using var sw = new System.IO.StreamWriter(logPath, false);
                sw.WriteLine($"[{DateTime.Now:HH:mm:ss}] === 内核扫描诊断 ===");
                sw.WriteLine($"总进程数={totalProcCount}, knownPids数={knownPids.Count}");
                sw.WriteLine($"匹配虚拟化驱动数={driverInfo.Count}");
                if (driverInfo.Count > 0)
                    sw.WriteLine($"  驱动列表: {string.Join("; ", driverInfo)}");

                sw.WriteLine("\n--- ScanByExecutablePath 诊断 ---");
                foreach (var proc in Process.GetProcesses())
                {
                    try
                    {
                        int pid = proc.Id;
                        string? exePath;
                        try { exePath = proc.MainModule?.FileName; } catch { exePath = null; }
                        string name = proc.ProcessName;
                        bool inCritical = CriticalProcesses.Contains(name.ToLowerInvariant());
                        if (exePath != null)
                        {
                            bool pathMatch = false;
                            foreach (var marker in VmExePathMarkers)
                                if (exePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0) { pathMatch = true; break; }
                            if (pathMatch)
                                sw.WriteLine($"  [命中] PID={pid} name={name} exe=[{exePath}] critical={inCritical}");
                            else if (name.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) >= 0)
                                sw.WriteLine($"  [vmware但路径不匹配] PID={pid} name={name} exe=[{exePath}] critical={inCritical}");
                        }
                        else if (name.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) >= 0)
                            sw.WriteLine($"  [vmware但MainModule失败] PID={pid} name={name} exe=null critical={inCritical}");
                    }
                    catch { }
                    finally { proc.Dispose(); }
                }

                sw.WriteLine("\n--- ScanByCommandLine WMI诊断 ---");
                try
                {
                    int wmiTotal = 0;
                    using var searcher = new ManagementObjectSearcher("SELECT ProcessId, ProcessName, CommandLine, ExecutablePath FROM Win32_Process");
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        wmiTotal++;
                        string name = obj["ProcessName"]?.ToString() ?? "";
                        if (name.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) < 0 &&
                            obj["CommandLine"]?.ToString()?.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        int pid = Convert.ToInt32(obj["ProcessId"]);
                        string cmdLine = obj["CommandLine"]?.ToString() ?? "(空)";
                        string exePath = obj["ExecutablePath"]?.ToString() ?? "(空)";
                        sw.WriteLine($"  WMI: PID={pid} name={name} exe=[{exePath}]");
                        sw.WriteLine($"    cmd=[{cmdLine}]");
                        foreach (var pat in VmCommandLinePatterns)
                            if (cmdLine.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0)
                                sw.WriteLine($"    -> 匹配模式: [{pat}]");
                    }
                    sw.WriteLine($"  WMI总行数={wmiTotal}");
                }
                catch (Exception ex) { sw.WriteLine($"  WMI异常: {ex.Message}"); }

                sw.WriteLine("\n--- ScanByParentChain WMI诊断 ---");
                try
                {
                    using var searcher2 = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, ProcessName FROM Win32_Process");
                    foreach (ManagementObject obj in searcher2.Get())
                    {
                        string name = obj["ProcessName"]?.ToString() ?? "";
                        if (name.IndexOf("vmware", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        int pid = Convert.ToInt32(obj["ProcessId"]);
                        int ppid = Convert.ToInt32(obj["ParentProcessId"]);
                        sw.WriteLine($"  PID={pid} name={name} PPID={ppid}");
                    }
                }
                catch (Exception ex) { sw.WriteLine($"  WMI异常: {ex.Message}"); }

                sw.WriteLine("\n--- 所有驱动名称(前50个) ---");
                try
                {
                    uint cbNeeded = 0;
                    if (!EnumDeviceDrivers(null, 0, out cbNeeded) || cbNeeded == 0) sw.WriteLine("  EnumDeviceDrivers返回空");
                    else
                    {
                        int cnt = (int)(cbNeeded / IntPtr.Size);
                        var addrs = new IntPtr[Math.Min(cnt, 50)];
                        if (EnumDeviceDrivers(addrs, (uint)(addrs.Length * IntPtr.Size), out _))
                        {
                            var sb = new StringBuilder(256);
                            foreach (var addr in addrs)
                            {
                                if (addr == IntPtr.Zero) continue;
                                sb.Clear();
                                if (GetDeviceDriverBaseNameW(addr, sb, (uint)sb.Capacity) > 0)
                                    sw.WriteLine($"  {sb}");
                            }
                        }
                    }
                }
                catch (Exception ex) { sw.WriteLine($"  枚举驱动异常: {ex.Message}"); }

                sw.WriteLine("\n=== 诊断结束 ===");
            }
            catch { }
        }

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EnumDeviceDrivers(IntPtr[]? lpImageBase, uint cb, out uint lpcbNeeded);

        [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetDeviceDriverBaseNameW(IntPtr ImageBase, StringBuilder lpBaseName, uint nSize);
    }
}
