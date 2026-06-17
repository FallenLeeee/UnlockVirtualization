using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;

namespace UnlockVirtualization.Services
{
    public class VirtualizationService
    {
        private static readonly HashSet<string> VirtualizationProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vmware", "vmware-vmx", "vmware-usbarbitrator", "vmware-hostd", "vmware-authd",
            "vmware-tray", "vmware-workstation", "vmplayer", "vmnat", "vmnetdhcp",
            "virtualbox", "vboxsvc", "vboxheadless", "vboxnetdhcp", "vboxnetadp",
            "vmmem", "vmwp", "vmcompute", "vmms", "vmicheartbeat", "vmicshutdown",
            "vmicvss", "vmictimesync", "vmicrdv", "vmickvpexchange",
            "wsl", "wslhost", "wslservice", "init", "plan9",
            "qemu-system", "qemu-img", "qemu-ga", "libvirtd", "virt-manager",
            "docker", "dockerd", "containerd", "docker-proxy",
            "hyperv", "hyper-v",
            "sandboxie", "sandboxierpcss",
            "bluestacks", "bdservicehost", "hd-player",
            "mumu", "nemu", "nmserver",
            "ldplayer", "dnplayer",
            "memu", "memuservice",
            "nox", "nox_adb",
            "genymotion", "player",
            "android emulator", "emulator", "qemu-system-x86_64", "qemu-system-aarch64"
        };

        private static readonly HashSet<string> CriticalSystemProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "csrss", "wininit", "winlogon", "services", "lsass", "lsm",
            "smss", "svchost", "explorer", "dwm", "fontdrvhost"
        };

        private static readonly Dictionary<string, string> TypeIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["VMware"] = "\uE9F5",
            ["VirtualBox"] = "\uE9F5",
            ["Hyper-V"] = "\uE7F4",
            ["WSL2"] = "\uE9F5",
            ["Docker"] = "\uE9F5",
            ["QEMU/KVM"] = "\uE9F5",
            ["BlueStacks"] = "\uE9F5",
            ["MuMu模拟器"] = "\uE9F5",
            ["雷电模拟器"] = "\uE9F5",
            ["MEmu模拟器"] = "\uE9F5",
            ["夜神模拟器"] = "\uE9F5",
            ["Sandboxie"] = "\uE9F5",
            ["Genymotion"] = "\uE9F5",
            ["虚拟化应用"] = "\uE7F4",
            ["系统服务"] = "\uE713"
        };

        private static readonly HashSet<string> SystemServiceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vmcompute", "vmms", "vmicheartbeat", "vmicshutdown", "vmicvss",
            "vmictimesync", "vmicrdv", "vmickvpexchange", "vmicguestinterface",
            "vmichealthmonitor", "vmicvmsession", "HNS", "HcsSvc",
            "LxssManager", "LxssManagerUser",
            "VMwareHostd", "VMwareAuthdService", "VMware NAT Service", "VMware DHCP Service",
            "VBoxSDS", "VBoxSVC",
            "DockerEngine", "com.docker.service",
            "BluestacksAndroid", "BstHdAndroid", "BstHdDrvSvc"
        };

        private string GetExecutablePathSafe(Process process)
        {
            try
            {
                return process.MainModule?.FileName ?? "";
            }
            catch
            {
                return "";
            }
        }

        private string GetProcessDescriptionSafe(Process process)
        {
            try
            {
                var filePath = GetExecutablePathSafe(process);
                if (!string.IsNullOrEmpty(filePath))
                {
                    var versionInfo = FileVersionInfo.GetVersionInfo(filePath);
                    if (!string.IsNullOrEmpty(versionInfo.FileDescription))
                        return versionInfo.FileDescription;
                }
            }
            catch { }
            return process.ProcessName;
        }

        public List<VirtualizationProcess> GetVirtualizationProcesses()
        {
            var processes = new List<VirtualizationProcess>();
            var seenPids = new HashSet<int>();

            try
            {
                foreach (var process in Process.GetProcesses())
                {
                    try
                    {
                        if (seenPids.Contains(process.Id)) continue;

                        string processName = process.ProcessName.ToLowerInvariant();
                        bool isVirtualizationProcess = false;
                        string virtType = "";
                        string execPath = "";

                        foreach (var virtName in VirtualizationProcesses)
                        {
                            if (processName.Contains(virtName.ToLowerInvariant()) ||
                                processName.Equals(virtName, StringComparison.OrdinalIgnoreCase))
                            {
                                isVirtualizationProcess = true;
                                virtType = GetVirtualizationType(processName);
                                break;
                            }
                        }

                        if (isVirtualizationProcess && !seenPids.Contains(process.Id))
                        {
                            if (processName.Equals("wininit", StringComparison.OrdinalIgnoreCase))
                                continue;

                            seenPids.Add(process.Id);

                            try
                            {
                                execPath = GetExecutablePathSafe(process);
                            }
                            catch { }

                            bool canTerminate = !CriticalSystemProcesses.Contains(processName);

                            processes.Add(new VirtualizationProcess
                            {
                                ProcessId = process.Id,
                                ProcessName = process.ProcessName,
                                Description = GetProcessDescriptionSafe(process),
                                MemoryUsage = process.WorkingSet64,
                                CanTerminate = canTerminate,
                                VirtualizationType = virtType,
                                ExecutablePath = execPath,
                                IconGlyph = GetProcessIcon(virtType, processName, execPath),
                                IconFilePath = null
                            });
                        }
                    }
                    catch { }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"获取进程失败: {ex.Message}");
            }

            return processes;
        }

        public async Task<List<VirtualizationProcess>> GetVirtualizationProcessesAsync()
        {
            return await Task.Run(() => GetVirtualizationProcesses());
        }

        public async Task<string?> GetIconPathForProcess(string executablePath)
        {
            if (string.IsNullOrEmpty(executablePath) || !File.Exists(executablePath))
                return null;

            return await IconExtractor.ExtractIconToFileAsync(executablePath);
        }

        public List<string> GetVirtualizationServices()
        {
            var services = new List<string>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT * FROM Win32_Service WHERE Name LIKE '%Hyper%' OR Name LIKE '%VM%' OR Name LIKE '%Virtual%' OR Name LIKE '%Container%' OR Name LIKE '%HNS%' OR Name LIKE '%WSL%'");

                foreach (ManagementObject service in searcher.Get())
                {
                    string name = service["Name"]?.ToString() ?? "";
                    string displayName = service["DisplayName"]?.ToString() ?? "";
                    string state = service["State"]?.ToString() ?? "";

                    if (IsVirtualizationService(name))
                    {
                        services.Add($"{displayName} ({name}): {state}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"获取服务失败: {ex.Message}");
            }

            return services;
        }

        private string GetVirtualizationType(string processName)
        {
            processName = processName.ToLower();

            if (processName.Contains("vmware"))
                return "VMware";
            if (processName.Contains("vbox") || processName.Contains("virtualbox"))
                return "VirtualBox";
            if (processName.Contains("vm") && !processName.Contains("vmware"))
                return "Hyper-V";
            if (processName.Contains("wsl"))
                return "WSL2";
            if (processName.Contains("docker") || processName.Contains("container"))
                return "Docker";
            if (processName.Contains("qemu"))
                return "QEMU/KVM";
            if (processName.Contains("bluestacks"))
                return "BlueStacks";
            if (processName.Contains("mumu") || processName.Contains("nemu"))
                return "MuMu模拟器";
            if (processName.Contains("ldplayer"))
                return "雷电模拟器";
            if (processName.Contains("memu"))
                return "MEmu模拟器";
            if (processName.Contains("nox"))
                return "夜神模拟器";
            if (processName.Contains("sandboxie"))
                return "Sandboxie";
            if (processName.Contains("genymotion"))
                return "Genymotion";

            return "虚拟化应用";
        }

        private string GetProcessIcon(string virtType, string processName, string execPath)
        {
            if (!string.IsNullOrEmpty(execPath) && execPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return "\uE7F4";
            }

            if (SystemServiceNames.Contains(processName))
            {
                return "\uE713";
            }

            return TypeIcons.TryGetValue(virtType, out string? icon) ? icon : "\uE7F4";
        }

        private bool IsVirtualizationService(string serviceName)
        {
            string[] virtualServices = {
                "vmms", "vmcompute", "HNS", "HcsSvc", "vmicheartbeat", "vmicshutdown",
                "vmicvss", "vmictimesync", "vmicrdv", "vmickvpexchange", "vmicguestinterface",
                "vmichealthmonitor", "vmickvpexchange", "vmicvmsession",
                "LxssManager", "LxssManagerUser",
                "VMwareHostd", "VMwareAuthdService", "VMware NAT Service", "VMware DHCP Service",
                "VBoxSDS", "VBoxSVC",
                "docker", "DockerEngine", "com.docker.service",
                "BluestacksAndroid", "BstHdAndroid", "BstHdDrvSvc"
            };

            foreach (var service in virtualServices)
            {
                if (serviceName.Equals(service, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        public bool TerminateProcess(int processId)
        {
            try
            {
                var process = Process.GetProcessById(processId);
                process.Kill();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task<int> TerminateAllProcesses(List<int> processIds)
        {
            int terminatedCount = 0;

            foreach (var pid in processIds)
            {
                if (TerminateProcess(pid))
                {
                    terminatedCount++;
                }
                await Task.Delay(100);
            }

            return terminatedCount;
        }

        public async Task<List<VirtualizationProcess>> GetVirtualizationProcessesDeepAsync()
        {
            var results = await Task.Run(() => GetVirtualizationProcesses());
            var knownPids = new HashSet<int>(results.Select(p => p.ProcessId));
            var kernel = new KernelScanner();

            int totalProcCount = 0;
            try { totalProcCount = Process.GetProcesses().Length; } catch { }

            var driverInfo = await Task.Run(() => kernel.GetLoadedVirtDrivers());

            var exePathResults = await Task.Run(() => kernel.ScanByExecutablePath(knownPids));
            foreach (var p in exePathResults)
            {
                if (knownPids.Add(p.ProcessId))
                {
                    if (string.IsNullOrEmpty(p.Description))
                        p.Description = "内核路径扫描";
                    results.Add(p);
                }
            }

            var cmdLineResults = await Task.Run(() => kernel.ScanByCommandLine(knownPids));
            foreach (var p in cmdLineResults)
            {
                if (knownPids.Add(p.ProcessId))
                    results.Add(p);
            }

            var parentResults = await Task.Run(() => kernel.ScanByParentChain(knownPids));
            foreach (var p in parentResults)
            {
                if (knownPids.Add(p.ProcessId))
                    results.Add(p);
            }

            return results;
        }
    }
}
