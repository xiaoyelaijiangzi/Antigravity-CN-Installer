using System;
using System.Collections.Generic;
using System.Text;

namespace AntigravityCNInstaller
{
    public static class ConsoleHelper
    {
        public static void WriteHeader(string text)
        {
            ConsoleColor prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(text);
            Console.ForegroundColor = prev;
        }

        public static void WriteInfo(string text)
        {
            Console.WriteLine("[信息] " + text);
        }

        public static void WriteSuccess(string text)
        {
            ConsoleColor prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("[成功] " + text);
            Console.ForegroundColor = prev;
        }

        public static void WriteWarn(string text)
        {
            ConsoleColor prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("[警告] " + text);
            Console.ForegroundColor = prev;
        }

        public static void WriteError(string text)
        {
            ConsoleColor prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("[错误] " + text);
            Console.ForegroundColor = prev;
        }

        public static bool Confirm(string prompt)
        {
            Console.Write(prompt + " [y/N]: ");
            string input = Console.ReadLine();
            if (string.IsNullOrEmpty(input))
            {
                return false;
            }
            string trimmed = input.Trim();
            return string.Equals(trimmed, "y", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal class Program
    {
        private enum ActionMode
        {
            Interactive,
            Check,
            Install,
            Restore,
            Help
        }

        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                Console.InputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Ignore if console handle does not support encoding change
            }

            ActionMode mode = ActionMode.Interactive;
            bool autoConfirm = false;
            bool noRestart = false;
            string customPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].Trim();
                if (arg == "--check" || arg == "-c")
                {
                    mode = ActionMode.Check;
                }
                else if (arg == "--install" || arg == "-i")
                {
                    mode = ActionMode.Install;
                }
                else if (arg == "--restore" || arg == "-r")
                {
                    mode = ActionMode.Restore;
                }
                else if (arg == "--yes" || arg == "-y")
                {
                    autoConfirm = true;
                }
                else if (arg == "--no-restart")
                {
                    noRestart = true;
                }
                else if (arg == "--help" || arg == "-h" || arg == "/?")
                {
                    mode = ActionMode.Help;
                }
                else if (arg == "--path" && i + 1 < args.Length)
                {
                    customPath = args[++i];
                }
                else
                {
                    ConsoleHelper.WriteError("未知参数: " + arg);
                    PrintHelp();
                    return 1;
                }
            }

            if (mode == ActionMode.Help)
            {
                PrintHelp();
                return 0;
            }

            PrintBanner();

            try
            {
                if (mode == ActionMode.Interactive)
                {
                    return RunInteractive(customPath, autoConfirm, noRestart);
                }

                ClientInfo client = ResolveClient(customPath);
                if (client == null)
                {
                    return 2;
                }

                if (mode == ActionMode.Restore)
                {
                    PrintEnvironmentReport(client, null);
                    PatchManager.RestoreOriginal(client, autoConfirm, noRestart);
                    return 0;
                }

                ConsoleHelper.WriteInfo("正在查询 GitHub Releases 版本适配信息...");
                ReleaseInfo release = GitHubReleaseClient.FindReleaseForVersion(client.AsarPackageVersion);
                PrintEnvironmentReport(client, release);

                if (mode == ActionMode.Check)
                {
                    string reason;
                    bool ok = PatchManager.ValidateCompatibility(client, release, out reason);
                    if (ok)
                    {
                        ConsoleHelper.WriteSuccess("校验结果: " + reason);
                        return 0;
                    }
                    ConsoleHelper.WriteError("校验结果: " + reason);
                    return 2;
                }

                if (mode == ActionMode.Install)
                {
                    PatchManager.InstallPatch(client, release, autoConfirm, noRestart);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                ConsoleHelper.WriteError(ex.Message);
                return 1;
            }

            return 0;
        }

        private static int RunInteractive(string customPath, bool autoConfirm, bool noRestart)
        {
            ClientInfo client = ResolveClient(customPath);
            if (client == null)
            {
                PauseIfInteractive();
                return 2;
            }

            ConsoleHelper.WriteInfo("正在查询 GitHub Releases 版本适配信息...");
            ReleaseInfo release = GitHubReleaseClient.FindReleaseForVersion(client.AsarPackageVersion);
            PrintEnvironmentReport(client, release);

            while (true)
            {
                Console.WriteLine();
                ConsoleHelper.WriteHeader("请选择操作:");
                Console.WriteLine("  [1] 重新检查版本与适配状态");
                Console.WriteLine("  [2] 安装 / 更新中文汉化补丁 (自动备份原版)");
                Console.WriteLine("  [3] 还原官方英文原版 (使用 app.asar.bak)");
                Console.WriteLine("  [0] 退出");
                Console.Write("请输入选项编号: ");

                string choice = Console.ReadLine();
                if (choice == null)
                {
                    break;
                }
                choice = choice.Trim();

                if (choice == "0")
                {
                    break;
                }
                else if (choice == "1")
                {
                    client = AntigravityLocator.InspectClient(client.InstallDir);
                    release = GitHubReleaseClient.FindReleaseForVersion(client.AsarPackageVersion);
                    PrintEnvironmentReport(client, release);
                }
                else if (choice == "2")
                {
                    try
                    {
                        client = AntigravityLocator.InspectClient(client.InstallDir);
                        release = GitHubReleaseClient.FindReleaseForVersion(client.AsarPackageVersion);
                        PatchManager.InstallPatch(client, release, autoConfirm, noRestart);
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteError(ex.Message);
                    }
                }
                else if (choice == "3")
                {
                    try
                    {
                        client = AntigravityLocator.InspectClient(client.InstallDir);
                        PatchManager.RestoreOriginal(client, autoConfirm, noRestart);
                    }
                    catch (Exception ex)
                    {
                        ConsoleHelper.WriteError(ex.Message);
                    }
                }
                else
                {
                    ConsoleHelper.WriteWarn("无效选项，请输入 0-3。");
                }
            }

            return 0;
        }

        private static ClientInfo ResolveClient(string customPath)
        {
            List<string> dirs = AntigravityLocator.FindInstallations(customPath);
            if (dirs.Count == 0)
            {
                ConsoleHelper.WriteError("未能自动检测到 Antigravity 安装目录。");
                Console.Write("请输入 Antigravity 安装目录路径（包含 Antigravity.exe 的文件夹，回车退出）: ");
                string input = Console.ReadLine();
                if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(input.Trim()))
                {
                    return null;
                }
                dirs = AntigravityLocator.FindInstallations(input.Trim());
                if (dirs.Count == 0)
                {
                    ConsoleHelper.WriteError("指定目录无效，未找到 Antigravity.exe 与 resources\\app.asar。");
                    return null;
                }
            }

            return AntigravityLocator.InspectClient(dirs[0]);
        }

        private static void PrintBanner()
        {
            ConsoleHelper.WriteHeader("============================================================");
            ConsoleHelper.WriteHeader("  Antigravity 中文汉化安全安装器 (Windows)");
            ConsoleHelper.WriteHeader("  上游词库: antigravity-cn-community/Antigravity-Chinese-Localization");
            ConsoleHelper.WriteHeader("============================================================");
        }

        private static void PrintEnvironmentReport(ClientInfo client, ReleaseInfo release)
        {
            Console.WriteLine();
            Console.WriteLine("  操作系统       : " + GetFriendlyOsVersion());
            Console.WriteLine("  安装目录       : " + client.InstallDir);
            Console.WriteLine("  EXE 文件版本   : " + client.ExeFileVersion + " (Product: " + client.ExeProductVersion + ")");
            Console.WriteLine("  ASAR 内部版本  : " + client.AsarPackageVersion);
            Console.WriteLine("  当前 ASAR SHA  : " + client.AsarSha256);
            Console.WriteLine("  运行中进程数   : " + client.RunningProcessCount);
            Console.WriteLine("  原版备份状态   : " + (client.BackupExists
                ? string.Format("存在 (版本 {0}, SHA: {1}...)",
                    string.IsNullOrEmpty(client.BackupPackageVersion) ? "未知" : client.BackupPackageVersion,
                    client.BackupSha256.Substring(0, 12))
                : "尚无 app.asar.bak"));

            if (release != null)
            {
                Console.WriteLine("  匹配 Release   : " + release.TagName + (release.Exists ? " (存在)" : " (未找到)"));
                if (release.Exists && !string.IsNullOrEmpty(release.ExpectedSha256))
                {
                    Console.WriteLine("  Release SHA256 : " + release.ExpectedSha256);
                    bool patched = string.Equals(
                        client.AsarSha256, release.ExpectedSha256, StringComparison.OrdinalIgnoreCase);
                    Console.WriteLine("  当前汉化状态   : " + (patched ? "已安装对应版本汉化" : "未安装 / 官方原版或旧版"));
                }
                else if (release.AvailableTags.Count > 0)
                {
                    Console.WriteLine("  最近可用版本   : " + string.Join(", ", release.AvailableTags.ToArray()));
                }
            }
        }

        private static string GetFriendlyOsVersion()
        {
            string arch = Environment.Is64BitOperatingSystem ? "64位" : "32位";
            try
            {
                const string regKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                object productObj = Microsoft.Win32.Registry.GetValue(regKey, "ProductName", null);
                object buildObj = Microsoft.Win32.Registry.GetValue(regKey, "CurrentBuildNumber", null);
                string product = productObj != null ? productObj.ToString() : "Windows";
                int buildNum = 0;
                if (buildObj != null)
                {
                    int.TryParse(buildObj.ToString(), out buildNum);
                }
                if (buildNum >= 22000 && product.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    product = product.Replace("Windows 10", "Windows 11");
                }
                if (buildNum > 0)
                {
                    return string.Format("{0} (Build {1}, {2})", product, buildNum, arch);
                }
                return string.Format("{0} ({1})", product, arch);
            }
            catch
            {
                return string.Format("{0} ({1})", Environment.OSVersion.VersionString, arch);
            }
        }

        private static void PrintHelp()
        {
            Console.WriteLine("用法: AntigravityCNInstaller.exe [选项]");
            Console.WriteLine("  (无参数)        启动交互式菜单");
            Console.WriteLine("  --check, -c     仅检查系统、客户端版本与 Release 适配情况（不修改文件）");
            Console.WriteLine("  --install, -i   检查版本匹配后备份原版并安装汉化补丁");
            Console.WriteLine("  --restore, -r   从 app.asar.bak 还原官方英文原版");
            Console.WriteLine("  --path <dir>    指定 Antigravity 安装目录");
            Console.WriteLine("  --yes, -y       自动确认关闭运行中的 Antigravity 进程");
            Console.WriteLine("  --no-restart    安装或还原后不自动重启 Antigravity");
            Console.WriteLine("  --help, -h      显示帮助信息");
        }

        private static void PauseIfInteractive()
        {
            try
            {
                if (!Console.IsInputRedirected)
                {
                    Console.WriteLine();
                    Console.Write("按回车键退出...");
                    Console.ReadLine();
                }
            }
            catch
            {
                // Ignore
            }
        }
    }
}
