using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AntigravityCNInstaller
{
    public class ClientInfo
    {
        public string InstallDir;
        public string ExePath;
        public string ResourcesDir;
        public string AsarPath;
        public string BackupPath;
        public string ExeFileVersion;
        public string ExeProductVersion;
        public string AsarPackageVersion;
        public string AsarSha256;
        public bool BackupExists;
        public string BackupSha256;
        public string BackupPackageVersion;
        public int RunningProcessCount;
    }

    public static class AntigravityLocator
    {
        public static List<string> FindInstallations(string customDir)
        {
            List<string> candidates = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(customDir))
            {
                AddCandidate(candidates, seen, customDir);
            }

            try
            {
                Process[] procs = Process.GetProcessesByName("Antigravity");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        string exePath = procs[i].MainModule.FileName;
                        if (!string.IsNullOrEmpty(exePath))
                        {
                            AddCandidate(candidates, seen, Path.GetDirectoryName(exePath));
                        }
                    }
                    catch
                    {
                        // Ignore access denied on elevated processes
                    }
                    finally
                    {
                        procs[i].Dispose();
                    }
                }
            }
            catch
            {
                // Ignore enumeration error
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            AddCandidate(candidates, seen, Path.Combine(localAppData, @"Programs\antigravity"));
            AddCandidate(candidates, seen, Path.Combine(localAppData, @"Programs\Antigravity"));
            AddCandidate(candidates, seen, Path.Combine(programFiles, "Antigravity"));
            AddCandidate(candidates, seen, Path.Combine(programFilesX86, "Antigravity"));

            List<string> valid = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string dir = candidates[i];
                string exe = Path.Combine(dir, "Antigravity.exe");
                string asar = Path.Combine(dir, @"resources\app.asar");
                if (File.Exists(exe) && File.Exists(asar))
                {
                    valid.Add(dir);
                }
            }

            return valid;
        }

        private static void AddCandidate(List<string> list, HashSet<string> seen, string dir)
        {
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }
            try
            {
                string full = Path.GetFullPath(dir.Trim().Trim('"'));
                if (!seen.Contains(full))
                {
                    seen.Add(full);
                    list.Add(full);
                }
            }
            catch
            {
                // Ignore invalid path
            }
        }

        public static ClientInfo InspectClient(string installDir)
        {
            ClientInfo info = new ClientInfo();
            info.InstallDir = Path.GetFullPath(installDir);
            info.ExePath = Path.Combine(info.InstallDir, "Antigravity.exe");
            info.ResourcesDir = Path.Combine(info.InstallDir, "resources");
            info.AsarPath = Path.Combine(info.ResourcesDir, "app.asar");
            info.BackupPath = Path.Combine(info.ResourcesDir, "app.asar.bak");

            if (!File.Exists(info.ExePath))
            {
                throw new FileNotFoundException("找不到 Antigravity.exe", info.ExePath);
            }
            if (!File.Exists(info.AsarPath))
            {
                throw new FileNotFoundException("找不到 resources\\app.asar", info.AsarPath);
            }

            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(info.ExePath);
            info.ExeFileVersion = (fvi.FileVersion ?? string.Empty).Trim();
            info.ExeProductVersion = (fvi.ProductVersion ?? string.Empty).Trim();

            info.AsarPackageVersion = AsarReader.ReadPackageVersion(info.AsarPath);
            info.AsarSha256 = AsarReader.ComputeSha256(info.AsarPath);

            if (File.Exists(info.BackupPath))
            {
                info.BackupExists = true;
                try
                {
                    info.BackupSha256 = AsarReader.ComputeSha256(info.BackupPath);
                    info.BackupPackageVersion = AsarReader.ReadPackageVersion(info.BackupPath);
                }
                catch
                {
                    info.BackupPackageVersion = string.Empty;
                }
            }

            info.RunningProcessCount = CountRunningProcesses();
            return info;
        }

        public static int CountRunningProcesses()
        {
            Process[] procs = Process.GetProcessesByName("Antigravity");
            int count = procs.Length;
            for (int i = 0; i < procs.Length; i++)
            {
                procs[i].Dispose();
            }
            return count;
        }
    }
}
