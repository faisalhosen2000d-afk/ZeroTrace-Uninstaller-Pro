using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace ZeroTrace.Core.Execution
{
    public static class ProcessUnlocker
    {
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint pSessionHandle);

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames,
            uint nApplications, [In] RM_UNIQUE_PROCESS[]? rgApplications, uint nServices, string[]? rgsServiceNames);

        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded,
            ref uint pnProcInfo, [In, Out] RM_PROCESS_INFO[]? rgAffectedApps, ref uint lpdwRebootReasons);

        [StructLayout(LayoutKind.Sequential)]
        private struct RM_UNIQUE_PROCESS
        {
            public int dwProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string strServiceShortName;
            public int ApplicationType;
            public uint AppStatus;
            public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bRestartable;
        }

        /// <summary>
        /// নির্দিষ্ট ফোল্ডার বা অ্যাপের নামে চলা সব ব্যাকগ্রাউন্ড প্রসেস বন্ধ করে।
        /// </summary>
        public static void TerminateAppProcesses(string installLocation, string appName)
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.Id <= 4) continue;
                    string? exePath = proc.MainModule?.FileName;

                    bool matchByPath = !string.IsNullOrWhiteSpace(installLocation) &&
                                       !string.IsNullOrWhiteSpace(exePath) &&
                                       exePath.StartsWith(installLocation, StringComparison.OrdinalIgnoreCase);

                    bool matchByName = appName.Length >= 4 &&
                                       proc.ProcessName.Contains(appName.Split(' ')[0], StringComparison.OrdinalIgnoreCase) &&
                                       !proc.ProcessName.Equals("ZeroTrace.UI", StringComparison.OrdinalIgnoreCase);

                    if (matchByPath || matchByName)
                    {
                        proc.Kill(entireProcessTree: true);
                        proc.WaitForExit(3000);
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// Windows Restart Manager API ব্যবহার করে নির্দিষ্ট ফাইল লক করে রাখা প্রসেস আনলক করে।
        /// </summary>
        public static void UnlockFile(string filePath)
        {
            if (!File.Exists(filePath)) return;

            string key = Guid.NewGuid().ToString();
            if (RmStartSession(out uint handle, 0, key) != 0) return;

            try
            {
                string[] resources = { filePath };
                if (RmRegisterResources(handle, (uint)resources.Length, resources, 0, null, 0, null) != 0)
                    return;

                uint pnProcInfoNeeded = 0, pnProcInfo = 0, lpdwRebootReasons = 0;
                int res = RmGetList(handle, out pnProcInfoNeeded, ref pnProcInfo, null, ref lpdwRebootReasons);

                if (res == 234 && pnProcInfoNeeded > 0) // ERROR_MORE_DATA
                {
                    var processInfo = new RM_PROCESS_INFO[pnProcInfoNeeded];
                    pnProcInfo = pnProcInfoNeeded;

                    if (RmGetList(handle, out pnProcInfoNeeded, ref pnProcInfo, processInfo, ref lpdwRebootReasons) == 0)
                    {
                        for (int i = 0; i < pnProcInfo; i++)
                        {
                            try
                            {
                                int pid = processInfo[i].Process.dwProcessId;
                                var lockingProc = Process.GetProcessById(pid);
                                // explorer.exe বা সিস্টেম ক্রিটিক্যাল প্রসেস কিল করা থেকে বিরত থাকা
                                if (!lockingProc.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase) &&
                                    !lockingProc.ProcessName.Equals("ZeroTrace.UI", StringComparison.OrdinalIgnoreCase))
                                {
                                    lockingProc.Kill();
                                    lockingProc.WaitForExit(2000);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            finally
            {
                RmEndSession(handle);
            }
        }

        /// <summary>
        /// উইন্ডোজ ব্যাকগ্রাউন্ড সার্ভিস বন্ধ ও ডিলিট করে।
        /// </summary>
        public static void StopAndDeleteWindowsService(string serviceName)
        {
            try
            {
                using var sc = new ServiceController(serviceName);
                if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                }
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "sc.exe",
                    Arguments = $"delete \"{serviceName}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(4000);
            }
            catch { }
        }
    }
}
