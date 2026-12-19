# 游戏性能优化中心

**让 Windows 游戏更稳一点，而不是把系统改乱。**

按本机硬件生成优化项，应用前自动备份原值，每一项都能还原。WinUI 3 原生界面，便携免安装，无遥测、无后台上传。

[**下载最新便携版**](https://github.com/tianxiclaw/game-performance-optimizer/releases/latest) · [使用说明](USAGE.txt) · [问题反馈](https://github.com/tianxiclaw/game-performance-optimizer/issues)

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6.svg)](#系统要求)
[![Release](https://img.shields.io/github/v/release/tianxiclaw/game-performance-optimizer?label=release)](https://github.com/tianxiclaw/game-performance-optimizer/releases)

![概览](docs/overview.png)

## 它解决什么问题

- **网上教程抄来抄去，改完不知道改了什么。** 这里每个优化项都有当前值、目标值和风险等级，应用前可以完整预览。
- **优化完出问题，不知道怎么退回去。** 每次应用前自动生成 JSON 原值备份和 `.reg` 快照，支持单项还原、撤销最近一次、回放全部备份。
- **不同硬件一刀切。** 核显、独显、混合显卡、有无 Wi-Fi 都会影响可用项，程序只展示真正适用于这台机器的内容。
- **每次启动游戏都要手动设优先级。** 游戏库支持为每个游戏单独保存启动方案，点击启动时自动生效。

## 核心能力

| 能力 | 你能得到什么 |
| --- | --- |
| 硬件感知 | 自动识别 CPU、核显 / 独显 / 混合显卡、内存、网卡、电源方案；不适用的项目不会出现 |
| 30+ 项可逆优化 | GameDVR / 后台录制、HAGS、可变刷新率、电源计划、CPU 核心停车、网卡省电、PCIe 链路省电、Prefetch、视觉特效等 |
| 双备份与回滚 | 应用前生成 `backups/backup_*.json` 与 `backups/reg_*/` 快照；支持单项、最近一次、全部回放 |
| 游戏库 | 自动识别 Steam / Epic / WeGame，也可手动添加任意 exe；每个游戏单独保存优先级、亲和性、全屏优化、高性能 GPU、管理员启动与启动参数 |
| 只读诊断 | VBS / HVCI、内存 XMP / EXPO、PCIe 链路、NVMe 健康、系统盘空间、电源方案；可导出诊断包 |
| 驱动中心 | 设备与驱动仓库逐项比对；可重新绑定当前驱动、切换仓库驱动包、清理旧包，操作前后自动恢复音频静音状态 |
| GUI 与 CLI 共用内核 | 桌面界面与 `gpc` 单文件 CLI 共用 Core 执行/备份/还原逻辑；PowerShell 引擎保留为项目录检测与桌面端兜底，双方 Kind 由测试保持同步 |
| 中英文界面 | 顶栏右侧“A 文”图标一键切换，运行期立即生效、无需重启，选择持久化到 `gui-settings.json` |

## 界面

优化项页：按分类、状态、风险筛选，勾选后先预览再应用。

![优化项](docs/items.png)

游戏库：自动识别常见平台，行内即可编辑并保存单游戏方案。

![游戏库](docs/games.png)

设置页可在“深空 / 云母 / 云母 Alt / 液态玻璃”四种窗口材质间切换；云母与液态玻璃使用 Windows 11 系统合成层，系统不支持时自动回退深空，卡片始终保持实色以保证正文对比度。

顶栏右侧的“A 文”图标用于切换中文与 English。界面文案在运行期直接替换，不需要重启；语言选择与主题、材质一样保存在 `gui-settings.json`。优化项的分类、名称、说明、目标值，以及启动项来源、进程状态等引擎数据也会跟着切换；设备名、路径、注册表值这类本机事实保持原样。诊断页条目明细目前仍只有中文，这是有意的取舍：条目数量多且变动频繁，翻译收益低。

## 30 秒上手

1. 打开 [Releases](https://github.com/tianxiclaw/game-performance-optimizer/releases/latest)，下载最新的「便携版」zip。
2. 解压到一个固定文件夹，不要在压缩包里直接双击。
3. 双击 `GamePerfCenter.exe`，Windows 弹出管理员权限请求时点“是”。
4. 在“概览”确认硬件，到“优化项”按需勾选，点“预览变更”，确认后再“应用所选”。
5. 需要撤销时，到“备份还原”页还原对应项目或回放备份。

原生界面已统一为 WinUI 3，不再随包提供旧版 WinForms 入口。如果界面无法启动，请先确认 zip 已完整解压，再查看 `data` 目录下的 `crash.log` / `engine.log` 反馈问题。

如果提示“优化引擎无法启动”，请先确认用的是当前最新版本。早期版本的 `engine-bridge.ps1` 缺少 UTF-8 BOM，在中文（GBK）或英文代码页的 Windows 上会把中文引擎文件名读成乱码，桥接进程因此误报引擎缺失；现在发布链与 CI 都会强制校验脚本 BOM，故障报告的“脚本编码”一项也会直接标出这类问题。

首次打开时优化项会先显示“检测中”，约 1 秒后自动补全真实状态，不需要手动刷新。预览只会列出真正需要变更的项目，已处于推荐值的项不会重复出现。

## 为什么可以放心用

- **每一项都可回滚。** 应用前自动备份原值；还原按逆序回放，按位修改的项可以精确恢复。
- **不碰高风险区域。** 不修改 Defender、不关闭系统服务、不改 BCD、不超频、不改 DNS / hosts。
- **只做一次版本查询。** 启动后在后台静默查询一次 GitHub Releases 的最新版本（每 24 小时最多一次），只取版本号与发布说明，不上传任何数据；设置页可关闭。除此之外程序不联网、不下载、不安装。
- **数据留在本地。** 设置、备份、日志都保存在程序目录；便携包不包含作者本机的任何数据。
- **开源可审计。** MIT 许可证，全部引擎与界面源码都在仓库里，可逐行检查。
- **可校验。** 每个便携包内附 `SHA256.txt`，下载后可自行核对。

## 游戏库

- 自动扫描 Steam（`steamapps/appmanifest_*.acf`）、Epic（Manifests）与 WeGame（`WeGameApps/rail_apps`）。
- WeGame 会读取 `rail_game_identify.json` 获取游戏 ID，并从 `Binaries/Win64` 中挑选真正的主程序，排除启动器、反作弊、安装器等。
- 也可以手动添加任意 exe，支持去重、路径校验和移除条目（只删库记录，不删游戏文件）。
- 每个游戏可单独设置：CPU 优先级、核心亲和性、全屏独占、高性能 GPU、管理员启动、启动参数。
  “仅物理核心”按 CPU 拓扑每核保留一个逻辑线程；没有超线程的 CPU 会提示该选项不改变核心数量。
- 优先级与亲和性只在“启动游戏”时对本次进程生效，不常驻、不写全局策略。

## 系统要求

| 项目 | 要求 |
| --- | --- |
| 系统 | Windows 10 1809 / 11，64 位 |
| 运行时 | PowerShell 7.6 LTS（随包携带）；随包运行时缺失时使用系统安装的 PowerShell 7，最后回退系统自带的 5.1 |
| 权限 | 应用优化项时需要管理员权限；只读查看不需要。取消 UAC 后仍会以标准用户进入只读模式，顶部常驻提示并可一键重启提权；设置页可关闭启动时的提权请求 |
| 显示 | 建议 1920×1080 及以上；界面会按系统缩放自动适配 |
| 依赖 | 便携版已自包含 .NET、Windows App SDK 与 PowerShell 7.6，无需单独安装运行时 |

## 常见问题

**提示“Windows 已保护你的电脑”？**
便携版暂未使用商业代码签名证书，首次运行可能出现 SmartScreen 提示。确认文件来自本仓库 Release、并核对包内 `SHA256.txt` 后，点“更多信息” → “仍要运行”。发布脚本已支持 `-Sign`，配置证书后会在打包前强制校验签名有效性。

**杀毒软件报警？**
脚本需要写注册表和电源方案，行为上跟优化工具类似，可能被启发式规则拦截。全部源码都在仓库里，可以逐行查看；也可以只使用只读诊断功能先验证。

**提示脚本被系统禁止？**
右键 zip → 属性 → 勾选“解除锁定” → 确定，再重新解压。启动器也会自动执行 `Unblock-File`。

**应用之后怎么回退？**
到“备份还原”页，支持单项还原、撤销最近一次、回放全部备份，也可以删除单份备份或清理旧备份（保留最近 10 份）。涉及重启才生效的项目会明确标注。

**点“预览变更”后提示没有需要变更的项目？**
说明所选项目当前都已处于推荐值，不需要重复应用。

**高缩放屏幕上界面模糊？**
WinUI 3 界面会按系统缩放自动适配，无需额外设置；如果异常，请确认显示缩放为整数比例并重启程序。

## 命令行

桌面界面与新版 `gpc` CLI 共用 Core 执行内核，批量处理或排查问题时可复现同一套行为。PowerShell 引擎仍负责项目录检测，并为桌面端提供兜底执行；两边的 Kind 处理器由仓库测试做一致性校验。`gpc` 是自包含单文件，发布脚本会单独生成 `gpc.exe` 压缩包（内含引擎脚本）；CLI 使用系统安装的 PowerShell 7，未安装时回退 Windows PowerShell 5.1。

```powershell
# 交互式控制台
powershell -ExecutionPolicy Bypass -File .\engine.ps1

# 导出当前硬件与各项状态（只读）
powershell -ExecutionPolicy Bypass -File .\engine.ps1 -Status -OutFile status.json

# 预演推荐项，不写入系统
powershell -ExecutionPolicy Bypass -File .\engine.ps1 -DryRun -ApplyRecommended

# 撤销最近一次应用
powershell -ExecutionPolicy Bypass -File .\engine.ps1 -RestoreLatest

# 按时间倒序回放全部备份
powershell -ExecutionPolicy Bypass -File .\engine.ps1 -RestoreAll
```

常用参数：

| 参数 | 说明 |
| --- | --- |
| `-Status` | 输出状态快照 JSON，可配合 `-OutFile` 写入文件 |
| `-Report` | 导出只读诊断报告 |
| `-DryRun` | 只预览，不写入系统 |
| `-ApplyRecommended` | 选中全部低风险推荐项 |
| `-Profile <名称>` | 载入预设方案 |
| `-RestoreLatest` | 撤销最近一次应用 |
| `-RestoreAll` | 按时间倒序回放全部备份 |
| `-RestorePoint` | 应用前创建系统还原点 |
| `-Yes` | 跳过确认 |
| `-NoElevate` | 不自动提权（只读查询时常用） |

新版 `gpc` CLI（与桌面界面共用 Core 执行内核）：

```powershell
# 列出本机适用的优化项，并检测当前状态
gpc items list --status

# 预览推荐项，不写入系统
gpc items apply --dry-run

# 写入系统并生成备份；可选先创建系统还原点
gpc items apply --yes --restore-point

# 校验备份能否还原，再实际还原
gpc items restore --latest --dry-run
gpc items restore --latest

# 驱动清单与操作（写操作默认需要 --yes）
gpc drivers scan
gpc drivers reinstall "设备名" --dry-run
gpc drivers switch oem42.inf --device "设备名" --yes
gpc drivers delete oem42.inf --device "设备名" --yes

# 查看活动音频端点；restore 恢复本次捕获到的静音状态
gpc audio restore
```

驱动操作会先捕获音频端点静音状态，结束后自动恢复，避免重新枚举设备后麦克风或扬声器被静音。

## 项目结构

| 文件 | 作用 |
| --- | --- |
| `src/GamePerfCenter/` | WinUI 3 桌面界面（.NET 10，自包含发布） |
| `src/GamePerfCenter/engine-bridge.ps1` | 界面与 PowerShell 引擎的常驻进程桥 |
| `src/GamePerfCenter.Core/` | 共享核心：驱动清单 / 操作、优化项执行、备份还原、音频静音保护 |
| `src/GamePerfCenter.Cli/` | `gpc` 单文件 CLI，复用 Core 能力 |
| `engine.ps1` | 引擎：优化项定义、硬件检测、状态检查、诊断与快照 |
| `docs/legacy/` | 已停用的 WinForms 旧界面与启动器，仅作历史归档，不再随包分发 |
| `support-qr.png` | 支持作者（可选） |
| `USAGE.txt` | 随包分发的说明 |
| `docs/` | README 截图 |
| `scripts/publish.ps1` | 构建 WinUI 便携包与单文件 CLI，生成 SHA256，可选代码签名 |
| `scripts/install-local.ps1` | 把最新构建同步到桌面快捷方式指向的安装目录 |
| `LICENSE` | MIT 许可证 |

## 开发与验证

```powershell
# 构建全部项目（Core / CLI / WinUI / 测试）
dotnet build GamePerfCenter.sln -c Release -p:Platform=x64

# 功能测试：备份/还原、备份失败中止、Kind 一致性、筛选规则、中英文词条覆盖、版本一致性
dotnet run --project src/GamePerfCenter.Tests -c Release
```

GitHub Actions 的 `Build` 工作流会在每次 push 与 PR 时执行 WinUI 构建、功能测试和脚本编码检查；打标签发布时由 `Build and Release` 工作流生成便携包。

需要桌面会话的界面回归（CI 的静态词条检查之外，发版前本地跑一次）：

```powershell
# 逐页执行 中文 → English → 中文，扫描残留英文与未翻译中文；退出码 0 表示通过
src\GamePerfCenter\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\GamePerfCenter.exe --lang-audit --no-elevate
```

审计结果写入同目录 `data\lang-audit.log`。该模式不激活窗口，也不写设置文件。

发版前按顺序执行：解决方案构建 → 功能测试 → 语言审计 → `publish.ps1`。需要 ARM64 时再加跑一次 `publish.ps1 -Runtime win-arm64`；任一步失败都不要打标签。

## 发布产物

发布件固定输出到仓库根目录的 `release` 文件夹：

| 文件 | 用途 |
| --- | --- |
| `GamePerfCenter_portable.zip` | 固定名称，始终是最新构建，适合直接分享 |
| `GamePerfCenter_v<版本>_portable.zip` | 带版本号，便于归档和回滚 |
| `GamePerfCenter_v<版本>_setup.exe` | Inno Setup 安装包，装到本机并写入开始菜单与卸载入口 |
| `GamePerfCenter_v<版本>_arm64_setup.exe` | ARM64 安装包，需 `publish.ps1 -Runtime win-arm64` 才会生成 |
| `GamePerfCenter_CLI_v<版本>_win-x64.zip` | 单文件 CLI |

安装包由发布脚本自动调用 Inno Setup 6 编译，中文界面语言文件随仓库提供。找不到 `ISCC.exe` 时脚本会提示并跳过安装包，可用环境变量 `INNO_SETUP_ISCC` 指定路径，或用 `-SkipInstaller` 显式跳过。安装包与 `GamePerfCenter.exe` 放在同一目录，程序启动时会自动识别，设置页“分享与便携包”一栏提供“打开安装包位置”入口。

构建中间产物统一放在 `dist\build`，可以随时删除。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish.ps1
```

需要换位置时用 `-OutputDir` 指定；不指定时始终是 `release`。

版本号采用年份 + 年内改动序号：2026 年第 1 次改动为 `26.1`，之后依次为 `26.2`、`26.3`，跨年后从 `27.1` 重新计数。修复 Bug、完善体验的更新沿用当前版本号，不单独递增；只有新增功能或需要区分归档时才升版本。

### 代码签名（可选）

有证书时在发布命令后加 `-Sign`，并在打包前完成签名与回读校验：

```powershell
# PFX 文件
scripts\publish.ps1 -Sign -PfxPath C:\keys\codesign.pfx -PfxPassword ******

# 已安装到证书存储时按指纹选择
scripts\publish.ps1 -Sign -CertificateThumbprint 0123456789ABCDEF0123456789ABCDEF01234567
```

默认只签 `GamePerfCenter.exe`；加 `-SignAll` 会签名发布目录下所有 exe/dll。时间戳服务器默认 `http://timestamp.digicert.com`，可用 `-TimestampUrl` 替换。每个签名完成后脚本都会调用 `Get-AuthenticodeSignature` 校验，只有状态为 `Valid` 才继续打包；证书链不受信任、时间戳失败或摘要算法不符都会直接终止发布。便携目录同步完成后还会再校验一次，确保复制到 `dist\build` 的文件仍带有效签名。

没有证书时不要加 `-Sign`，脚本会提示未签名并继续构建。此时发布包依赖包内 `SHA256.txt` 与仓库 Release 页核对来源。

仓库建议放在短路径下（例如 `D:\GamePerfCenter`）。构建产物与脚本都按仓库相对路径解析，移动仓库后重新构建即可，不需要改脚本。

## 本地安装

桌面快捷方式指向仓库内的稳定安装目录 `release\GamePerfCenter`。发布新版本后执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-local.ps1
```

脚本会从 `release` 或 `dist\build` 里挑选版本号最高的构建覆盖到该目录，保留 `data`、`backups`、`diagnostics` 与 `gui-settings.json`，并校正快捷方式指向。更新前需先关闭程序。

## 兼容性

Intel / NVIDIA / AMD / Qualcomm 显卡；核显、独显、混合显卡自动判定。没有 Wi-Fi 的台式机不会出现无线相关项，纯核显机器不会出现独显项。笔记本电池供电时请谨慎启用“独显常开 / 核心停车”这类会增加功耗的项。

优化效果因硬件、系统版本与游戏而异。涉及注册表或服务的改动都会在应用前备份，可在“备份还原”中回滚。

## English

A local, reversible game performance optimizer for Windows 10/11. It detects the installed GPU / iGPU / dGPU and only offers tweaks that apply to the machine: GameDVR and background recording, HAGS, variable refresh rate, power plans, CPU core parking, NIC power saving, PCIe link power management, Prefetch and visual effects. Every change is backed up as JSON plus a `.reg` snapshot and can be reverted. The game library detects Steam, Epic and WeGame titles and can save a per-title launch profile. No telemetry, no background upload, no background service.

Keywords: Windows game optimizer, gaming performance tweaks, FPS and latency, PowerShell GUI, reversible registry tweaks, Intel Arc / NVIDIA / AMD, WeGame.

## 支持作者

如果这个工具帮你省下了折腾的时间，欢迎扫码请作者喝一杯。完全自愿，不影响任何功能。

点一个 Star、提一个 Issue，或者把项目分享给需要的人，同样是对这个项目最直接的帮助。

<img src="support-qr.png" width="260" alt="赞赏码">

## 免责声明

本项目按“现状”提供，不提供任何明示或暗示的担保。修改系统设置存在风险，请先创建还原点并自行评估。因使用本工具造成的任何损失，作者不承担责任。

## 许可证

[MIT](LICENSE)
