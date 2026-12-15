using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace AntigravityCNInstaller
{
    public static class PatchManager
    {
        public static bool VersionsMatch(string exeVersion, string asarVersion)
        {
            if (string.IsNullOrEmpty(asarVersion))
            {
                return false;
            }
            if (string.IsNullOrEmpty(exeVersion))
            {
                return true;
            }

            string normExe = NormalizeThreePartVersion(exeVersion);
            string normAsar = NormalizeThreePartVersion(asarVersion);
            return string.Equals(normExe, normAsar, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeThreePartVersion(string ver)
        {
            string[] parts = ver.Trim().Split('.');
            if (parts.Length == 4 && parts[3] == "0")
            {
                return string.Format("{0}.{1}.{2}", parts[0], parts[1], parts[2]);
            }
            return ver.Trim();
        }

        public static bool ValidateCompatibility(ClientInfo client, ReleaseInfo release, out string reason)
        {
            if (!Environment.Is64BitOperatingSystem)
            {
                reason = "当前操作系统不是 64 位 Windows，暂不支持自动安装。";
                return false;
            }

            if (string.IsNullOrEmpty(client.AsarPackageVersion))
            {
                reason = "无法确认本地 resources\\app.asar 内部的客户端版本号。";
                return false;
            }

            if (!VersionsMatch(client.ExeFileVersion, client.AsarPackageVersion))
            {
                reason = string.Format(
                    "本地 Antigravity.exe 版本 ({0}) 与 app.asar 版本 ({1}) 不一致，为避免损坏客户端已停止。",
                    client.ExeFileVersion,
                    client.AsarPackageVersion);
                return false;
            }

            if (release == null || !release.Exists)
            {
                reason = (release != null && !string.IsNullOrEmpty(release.ErrorMessage))
                    ? release.ErrorMessage
                    : "未找到匹配的 GitHub Release。";
                return false;
            }

            if (!release.ExplicitlySupportsClient)
            {
                reason = string.Format(
                    "Release {0} 的发布说明未明确声明支持当前版本 {1}，已停止操作。",
                    release.TagName,
                    client.AsarPackageVersion);
                return false;
            }

            if (!string.IsNullOrEmpty(release.ErrorMessage))
            {
                reason = release.ErrorMessage;
                return false;
            }

            reason = "版本完全匹配。";
            return true;
        }

        public static void EnsureCleanBackup(ClientInfo client, ReleaseInfo release)
        {
            AsarReader.AssertNotReparsePoint(client.AsarPath, "app.asar");
            AsarReader.AssertNotReparsePoint(client.BackupPath, "app.asar.bak");

            bool currentIsPatched = string.Equals(
                client.AsarSha256, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase);

            if (!client.BackupExists)
            {
                if (currentIsPatched)
                {
                    throw new InvalidOperationException(
                        "检测到当前 app.asar 已经是该版本汉化包且不存在 app.asar.bak，为防止污染备份已跳过创建。");
                }

                CreateAtomicBackup(client.AsarPath, client.BackupPath, client.AsarSha256);
                client.BackupExists = true;
                client.BackupSha256 = client.AsarSha256;
                client.BackupPackageVersion = client.AsarPackageVersion;
                ConsoleHelper.WriteSuccess("已创建原版纯净备份: " + client.BackupPath);
                return;
            }

            // Backup exists: verify it matches current client version
            bool backupVersionValid = string.Equals(
                client.BackupPackageVersion, client.AsarPackageVersion, StringComparison.OrdinalIgnoreCase);
            bool backupIsPolluted = string.Equals(
                client.BackupSha256, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase);

            if (backupVersionValid && !backupIsPolluted)
            {
                ConsoleHelper.WriteInfo("检测到同版本原版备份已存在且校验有效，保留现有备份: " + client.BackupPath);
                return;
            }

            if (!currentIsPatched)
            {
                ConsoleHelper.WriteWarn("检测到现有 app.asar.bak 版本过期或无效，正在使用当前官方原版更新备份...");
                CreateAtomicBackup(client.AsarPath, client.BackupPath, client.AsarSha256);
                client.BackupSha256 = client.AsarSha256;
                client.BackupPackageVersion = client.AsarPackageVersion;
                ConsoleHelper.WriteSuccess("已刷新原版纯净备份: " + client.BackupPath);
            }
            else if (backupIsPolluted)
            {
                throw new InvalidOperationException(
                    "当前 app.asar 与 app.asar.bak 均为已汉化版本，无法提取官方原版备份。建议先通过官方安装包修复后再试。");
            }
            else
            {
                throw new InvalidOperationException(
                    string.Format(
                        "现有备份 app.asar.bak 版本 ({0}) 与当前客户端版本 ({1}) 不一致，且当前 app.asar 已汉化。请先核对备份状态。",
                        string.IsNullOrEmpty(client.BackupPackageVersion) ? "未知" : client.BackupPackageVersion,
                        client.AsarPackageVersion));
            }
        }

        private static void CreateAtomicBackup(string sourceAsar, string backupPath, string expectedHash)
        {
            string stagePath = backupPath + ".stage." + Process.GetCurrentProcess().Id;
            try
            {
                File.Copy(sourceAsar, stagePath, true);
                string actualHash = AsarReader.ComputeSha256(stagePath);
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("备份文件 SHA-256 校验不一致。");
                }

                if (File.Exists(backupPath))
                {
                    File.Delete(backupPath);
                }
                File.Move(stagePath, backupPath);
            }
            finally
            {
                if (File.Exists(stagePath))
                {
                    try { File.Delete(stagePath); } catch { }
                }
            }
        }

        public static void InstallPatch(ClientInfo client, ReleaseInfo release, bool autoConfirm, bool noRestart)
        {
            string reason;
            if (!ValidateCompatibility(client, release, out reason))
            {
                ConsoleHelper.WriteError("版本校验未通过，已停止安装：" + reason);
                ConsoleHelper.WriteWarn("未关闭客户端，也未修改或覆盖任何本地文件。");
                return;
            }

            if (string.Equals(client.AsarSha256, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                ConsoleHelper.WriteSuccess(string.Format(
                    "当前 Antigravity ({0}) 已安装对应版本的最新汉化补丁，SHA-256 一致，无需重复覆盖。",
                    client.AsarPackageVersion));
                return;
            }

            ConsoleHelper.WriteInfo("正在准备原版备份...");
            EnsureCleanBackup(client, release);

            string cacheDir = Path.Combine(
                Path.GetTempPath(), "AntigravityCNInstaller", release.TagName);
            string downloadedAsar = Path.Combine(cacheDir, "app.asar");

            bool needDownload = true;
            if (File.Exists(downloadedAsar))
            {
                string cachedHash = AsarReader.ComputeSha256(downloadedAsar);
                if (string.Equals(cachedHash, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    ConsoleHelper.WriteInfo("复用已缓存并通过校验的汉化包: " + downloadedAsar);
                    needDownload = false;
                }
            }

            if (needDownload)
            {
                ConsoleHelper.WriteInfo("正在下载汉化包: " + release.AppAsarUrl);
                GitHubReleaseClient.DownloadFileWithProgress(release.AppAsarUrl, downloadedAsar);
            }

            string downloadedHash = AsarReader.ComputeSha256(downloadedAsar);
            if (!string.Equals(downloadedHash, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(string.Format(
                    "下载的 app.asar SHA-256 校验失败！期望: {0}，实际: {1}",
                    release.ExpectedSha256, downloadedHash));
            }

            string downloadedVer = AsarReader.ReadPackageVersion(downloadedAsar);
            if (!string.Equals(downloadedVer, client.AsarPackageVersion, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(string.Format(
                    "下载的 app.asar 内部版本号 ({0}) 与本地客户端 ({1}) 不一致，已中止覆盖！",
                    downloadedVer, client.AsarPackageVersion));
            }

            ConsoleHelper.WriteSuccess("汉化包 SHA-256 与内部版本号双重校验通过！");

            int running = AntigravityLocator.CountRunningProcesses();
            if (running > 0)
            {
                ConsoleHelper.WriteWarn(string.Format(
                    "检测到当前有 {0} 个 Antigravity 进程正在运行，替换文件前需要关闭客户端。", running));
                if (!autoConfirm && !ConsoleHelper.Confirm("是否立即关闭 Antigravity 并完成汉化安装？"))
                {
                    ConsoleHelper.WriteWarn("用户取消操作，未关闭客户端或覆盖 app.asar。");
                    return;
                }
                StopAntigravityProcesses();
            }

            ReplaceAsarWithRollback(downloadedAsar, client.AsarPath, client.BackupPath, release.ExpectedSha256);
            ConsoleHelper.WriteSuccess("汉化补丁安装成功！");

            if (!noRestart)
            {
                LaunchAntigravity(client.ExePath, client.InstallDir);
            }
        }

        public static void RestoreOriginal(ClientInfo client, bool autoConfirm, bool noRestart)
        {
            if (!client.BackupExists)
            {
                ConsoleHelper.WriteError("未找到原版备份文件: " + client.BackupPath);
                return;
            }

            AsarReader.AssertNotReparsePoint(client.AsarPath, "app.asar");
            AsarReader.AssertNotReparsePoint(client.BackupPath, "app.asar.bak");

            if (string.IsNullOrEmpty(client.BackupPackageVersion) ||
                !string.Equals(client.BackupPackageVersion, client.AsarPackageVersion, StringComparison.OrdinalIgnoreCase))
            {
                ConsoleHelper.WriteError(string.Format(
                    "备份文件版本 ({0}) 与当前客户端版本 ({1}) 不一致，禁止直接覆盖还原，请使用官方安装包重装。",
                    string.IsNullOrEmpty(client.BackupPackageVersion) ? "未知" : client.BackupPackageVersion,
                    client.AsarPackageVersion));
                return;
            }

            if (string.Equals(client.AsarSha256, client.BackupSha256, StringComparison.OrdinalIgnoreCase))
            {
                ConsoleHelper.WriteSuccess("当前 app.asar 与原版备份完全一致，无需还原。");
                return;
            }

            int running = AntigravityLocator.CountRunningProcesses();
            if (running > 0)
            {
                ConsoleHelper.WriteWarn(string.Format(
                    "检测到当前有 {0} 个 Antigravity 进程正在运行，还原前需要关闭客户端。", running));
                if (!autoConfirm && !ConsoleHelper.Confirm("是否立即关闭 Antigravity 并还原官方英文原版？"))
                {
                    ConsoleHelper.WriteWarn("用户取消还原操作。");
                    return;
                }
                StopAntigravityProcesses();
            }

            ReplaceAsarWithRollback(client.BackupPath, client.AsarPath, client.BackupPath, client.BackupSha256);
            ConsoleHelper.WriteSuccess("已成功还原官方英文原版！");

            if (!noRestart)
            {
                LaunchAntigravity(client.ExePath, client.InstallDir);
            }
        }

        private static void StopAntigravityProcesses()
        {
            ConsoleHelper.WriteInfo("正在关闭 Antigravity 进程...");
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);

            while (DateTime.UtcNow < deadline)
            {
                Process[] procs = Process.GetProcessesByName("Antigravity");
                if (procs.Length == 0)
                {
                    Thread.Sleep(600);
                    ConsoleHelper.WriteSuccess("Antigravity 已全部退出。");
                    return;
                }

                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (!procs[i].HasExited)
                        {
                            procs[i].Kill();
                        }
                    }
                    catch
                    {
                        // Ignore race on exit
                    }
                    finally
                    {
                        procs[i].Dispose();
                    }
                }
                Thread.Sleep(350);
            }

            if (AntigravityLocator.CountRunningProcesses() > 0)
            {
                throw new TimeoutException("等待 Antigravity 进程退出超时（20 秒），已中止覆盖。");
            }
        }

        private static void ReplaceAsarWithRollback(
            string sourcePath, string targetPath, string backupPath, string expectedHash)
        {
            Exception lastError = null;
            for (int attempt = 1; attempt <= 10; attempt++)
            {
                try
                {
                    File.Copy(sourcePath, targetPath, true);
                    string actualHash = AsarReader.ComputeSha256(targetPath);
                    if (string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                    lastError = new IOException("替换后 SHA-256 校验不匹配。");
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
                Thread.Sleep(500);
            }

            // Attempt rollback if source wasn't already backup
            if (!string.Equals(sourcePath, backupPath, StringComparison.OrdinalIgnoreCase) && File.Exists(backupPath))
            {
                try
                {
                    ConsoleHelper.WriteWarn("写入失败，正在从 app.asar.bak 自动回滚...");
                    File.Copy(backupPath, targetPath, true);
                }
                catch
                {
                    // Best effort rollback
                }
            }

            throw new IOException(
                "替换 resources\\app.asar 失败: " + (lastError != null ? lastError.Message : "未知错误"));
        }

        private static void LaunchAntigravity(string exePath, string workingDir)
        {
            ConsoleHelper.WriteInfo("正在重启 Antigravity...");
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exePath;
            psi.WorkingDirectory = workingDir;
            psi.UseShellExecute = true;
            Process.Start(psi);
            ConsoleHelper.WriteSuccess("已启动 Antigravity。");
        }
    }
}
