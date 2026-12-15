# Antigravity 中文汉化安全安装器 (Windows)

一个轻量级、单文件、带严格版本门禁与 SHA-256 校验的 Windows 汉化安装与还原工具，专为开源汉化项目 [`antigravity-cn-community/Antigravity-Chinese-Localization`](https://github.com/antigravity-cn-community/Antigravity-Chinese-Localization) 打造。

编译产物 `AntigravityCNInstaller.exe` 基于 Windows 系统自带 .NET Framework 构建（约 **27 KB**），无需安装 Python、Node.js 或额外运行库，双击即可运行。

---

## 核心特性

- **双源本地版本核验**
  - 自动定位 Antigravity 安装目录（支持默认目录与运行中进程路径识别，也支持 `--path` 手动指定）。
  - 同时读取 `Antigravity.exe` 文件版本与解析 `resources\app.asar` 二进制索引内的 `package.json` 版本号，确保版本完全一致。
- **GitHub Releases 精准匹配与抗限流**
  - 直接核验上游对应版本标签 `releases/tag/v<版本号>` 与发布说明，规避未认证 GitHub REST API 限流问题。
  - 若本地版本无法确认或上游尚未发布对应版本，**立即中止并提示原因**，绝不关闭客户端或覆盖文件。
- **纯净原版备份与防污染机制**
  - 覆盖前自动将官方原版 `resources\app.asar` 原子备份为 `resources\app.asar.bak`。
  - 通过 SHA-256 去重与版本号校验，避免把已汉化或过期文件写入备份；支持一键还原官方英文原版。
- **下载校验与自动回滚**
  - 自动拉取匹配版本的 `SHA256SUMS.txt`，在下载后双重校验 `app.asar` 的 SHA-256 与内部版本号。
  - 关闭客户端并替换 `resources\app.asar` 后再次校验哈希；若写入异常则自动从 `app.asar.bak` 回滚，确认无误后重启 Antigravity。
- **支持交互菜单与命令行**
  - 支持直接双击启动中文交互菜单，也支持自动化 CLI 参数调用。

---

## 快速使用

### 1. 直接运行 EXE（推荐）

前往项目的 [Releases](../../releases) 下载或使用仓库中预构建的 `dist/AntigravityCNInstaller.exe`，双击运行即可看到菜单：

```text
============================================================
  Antigravity 中文汉化安全安装器 (Windows)
  上游词库: antigravity-cn-community/Antigravity-Chinese-Localization
============================================================
[信息] 正在查询 GitHub Releases 版本适配信息...

  操作系统       : Windows 11 Pro (Build 26200, 64位)
  安装目录       : C:\Users\...\AppData\Local\Programs\antigravity
  EXE 文件版本   : 2.40.0 (Product: 2.40.0.0)
  ASAR 内部版本  : 2.40.0
  当前 ASAR SHA  : ...
  运行中进程数   : 9
  原版备份状态   : 尚无 app.asar.bak
  匹配 Release   : v2.40.0 (存在)
  Release SHA256 : 76C11F9944570BF8BDF2D1400F70320EAD02F19B70F6181F3745209B959D0CAD
  当前汉化状态   : 未安装 / 官方原版或旧版

请选择操作:
  [1] 重新检查版本与适配状态
  [2] 安装 / 更新中文汉化补丁 (自动备份原版)
  [3] 还原官方英文原版 (使用 app.asar.bak)
  [0] 退出
```

### 2. 命令行参数

```powershell
# 仅检查操作系统、本机客户端版本与上游 Release 是否完全匹配（只读，不改文件）
.\AntigravityCNInstaller.exe --check

# 检查匹配后自动备份原版并安装汉化（如 Antigravity 正在运行会提示确认关闭）
.\AntigravityCNInstaller.exe --install

# 静默确认关闭客户端并安装汉化
.\AntigravityCNInstaller.exe --install --yes

# 从 resources\app.asar.bak 还原官方英文原版
.\AntigravityCNInstaller.exe --restore

# 指定自定义安装目录并仅检查
.\AntigravityCNInstaller.exe --check --path "D:\Programs\Antigravity"
```

| 参数 | 缩写 | 说明 |
| :--- | :--- | :--- |
| `--check` | `-c` | 仅执行版本与适配校验，不关闭进程或修改文件 |
| `--install` | `-i` | 执行版本校验、原版备份、下载校验与替换重启 |
| `--restore` | `-r` | 使用同版本 `app.asar.bak` 还原官方英文原版 |
| `--path <dir>` | - | 手动指定 Antigravity 安装目录（包含 `Antigravity.exe`） |
| `--yes` | `-y` | 自动确认关闭运行中的 `Antigravity` 进程 |
| `--no-restart` | - | 安装或还原完成后不自动重启客户端 |
| `--help` | `-h` | 显示命令行帮助 |

---

## 安全机制说明

1. **版本不一致即止**：若 `Antigravity.exe` 与 `resources\app.asar` 内部版本不一致，或 GitHub Releases 无对应 `v<版本号>` 标签及 `SHA256SUMS.txt`，程序将直接报错退出，**不关闭客户端、不写入任何文件**。
2. **符号链接拦截**：操作 `app.asar` 与 `app.asar.bak` 前检测 `ReparsePoint` 属性，防止符号链接/联接点劫持。
3. **官方升级后还原保护**：若客户端已自动升级但 `app.asar.bak` 仍为旧版，还原命令会拒绝跨版本覆盖，防止因版本错配导致白屏或无法启动。
4. **注意**：若你正在 Antigravity 内置终端中直接运行 `--install --yes` 或 `--restore --yes`，替换流程会结束当前运行的 Antigravity 进程，建议在系统外部终端（PowerShell / CMD）或直接双击运行本程序。

---

## 本地编译构建

本项目代码严格兼容 **C# 5** 与 **.NET Framework 4.x**，任意 Windows 10/11 电脑无需安装 Visual Studio 或 .NET SDK，直接运行仓库根目录脚本即可编译：

```cmd
build.bat
```

编译成功后将生成 `dist\AntigravityCNInstaller.exe`。

如果你已安装 .NET SDK，也可以使用标准项目文件构建：

```powershell
dotnet build AntigravityCNInstaller.csproj -c Release
```

---

## 项目结构

```text
Antigravity-CN-Installer/
├── .github/
│   └── workflows/
│       └── build.yml               # GitHub Actions 自动编译与 Release 产物上传
├── dist/
│   └── AntigravityCNInstaller.exe  # 预编译单文件可执行程序
├── src/
│   ├── AntigravityLocator.cs       # 客户端路径探测与进程检测
│   ├── AsarReader.cs               # Electron ASAR 二进制头解析与 SHA-256 计算
│   ├── GitHubReleaseClient.cs      # GitHub Releases 匹配、校验清单解析与流式下载
│   ├── PatchManager.cs             # 版本门禁、原子备份、进程管理与回滚逻辑
│   └── Program.cs                  # 交互式菜单与 CLI 参数入口
├── AntigravityCNInstaller.csproj   # .NET 项目文件
├── app.manifest                    # Windows 10/11 系统版本清单
├── build.bat                       # 零依赖 csc.exe 一键编译脚本
├── LICENSE                         # MIT 开源协议
└── README.md
```

---

## 致谢与声明

- 汉化词典、核心补丁及预制 `app.asar` 均来自开源社区项目：[`antigravity-cn-community/Antigravity-Chinese-Localization`](https://github.com/antigravity-cn-community/Antigravity-Chinese-Localization)。
- 本工具仅作为其官方 Release 资产的 Windows 安全校验安装与备份还原器使用，不修改或分发第三方闭源客户端本体。
- 本项目采用 [MIT License](LICENSE) 开源。
