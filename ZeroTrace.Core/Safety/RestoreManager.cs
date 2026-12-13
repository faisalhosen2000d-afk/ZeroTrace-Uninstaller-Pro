using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Threading.Tasks;

namespace ZeroTrace.Core.Safety
{
    public static class RestoreManager
    {
        private static readonly string BackupFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "ZeroTraceUninstaller", "Backups");

        public static async Task<(bool Success, string Message)> CreateSystemRestorePointAsync(string appName)
        {
            return await Task.Run(() =>
            {
                try
                {
                    ManagementScope scope = new(@"\\localhost\root\default");
                    ManagementPath path = new("SystemRestore");
                    ObjectGetOptions options = new();

                    using ManagementClass restoreClass = new(scope, path, options);
                    using ManagementBaseObject inParams = restoreClass.GetMethodParameters("CreateRestorePoint");

                    inParams["Description"] = $"ZeroTrace: Before removing {appName}";
                    inParams["RestorePointType"] = 12;
                    inParams["EventType"] = 100;

                    using ManagementBaseObject outParams = restoreClass.InvokeMethod("CreateRestorePoint", inParams, null);
                    uint returnValue = Convert.ToUInt32(outParams["ReturnValue"]);

                    if (returnValue == 0)
                        return (true, "System Restore Point successfully created.");
                    
                    return (false, $"Restore Point skipped or disabled by Windows (Code: {returnValue}).");
                }
                catch (Exception ex)
                {
                    return (false, $"Restore Point warning: {ex.Message}");
                }
            });
        }

        public static bool ExportRegistryKeyBackup(string registryPath, string appName)
        {
            try
            {
                string appBackupDir = Path.Combine(BackupFolder, SanitizeFileName(appName), DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(appBackupDir);

                string safeKeyName = SanitizeFileName(registryPath);
                string exportFile = Path.Combine(appBackupDir, $"{safeKeyName}.reg");

                ProcessStartInfo psi = new()
                {
                    FileName = "reg.exe",
                    Arguments = $"export \"{registryPath}\" \"{exportFile}\" /y",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using Process? process = Process.Start(psi);
                process?.WaitForExit(5000);
                return File.Exists(exportFile);
            }
            catch
            {
                return false;
            }
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name.Length > 50 ? name[..50] : name;
        }
    }
}
